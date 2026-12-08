// Assistant panel: a bottom-right floating layer over the canvas (design §14).
// States mirror ui-mockups/page-assistant.html; text is always set via textContent.

import {
  AssistantError,
  cancelTurn,
  createSession,
  fetchHealth,
  fetchUsage,
  postToolResult,
  streamChat,
  updateVision,
  type AssistantFrame,
} from './client';
import { composeCardState, type ImageMeta } from './cardState';
import { withDeadline } from './deadline';
import { executeClientTool, type Shot, type ToolCommandResult } from './executor';
import { createSpeaker, type Speaker } from './speech';

export interface PanelOptions {
  base?: string;
  getView(): string;
  getViews(): string[];
  navigate(view: string): void;
  getState(): Record<string, unknown>;
  /** Whether the Unity bridge is mounted right now (goes into `[context] bridge=`). */
  bridge(): boolean;
  snapshot(view: string, detail: 'summary' | 'full'): { nodes: Array<Record<string, string>>; truncated: boolean };
  sendCommand(type: string, payload: Record<string, unknown>, commandId?: string): Promise<ToolCommandResult>;
  capture(): Promise<Shot>;
  /** User preference only; the screenshot permission itself lives on the server (#39). */
  voiceEnabled(): boolean;
  setVoiceEnabled(value: boolean): void;
}

export interface AssistantPanel {
  mount(): void;
  destroy(): void;
  toggle(force?: boolean): void;
}

type ConfirmChoice = 'allow-once' | 'allow-session' | 'deny';

const HTML = `
  <button class="ai-pill" type="button" aria-expanded="false">
    <span class="ai-dot" data-on="false"></span>
    <span class="ai-pill__label">运行时助手</span>
    <span class="ai-badge" hidden></span>
  </button>
  <section class="ai-panel" role="dialog" aria-label="运行时助手" hidden>
    <header class="ai-head">
      <span class="ai-dot" data-on="false"></span>
      <span class="ai-title">运行时助手</span>
      <span class="ai-tag" data-tools>工具</span>
      <button class="ai-min" type="button" data-new aria-label="新会话">新会话</button>
      <button class="ai-min" type="button" aria-label="收起">收起</button>
    </header>
    <div class="ai-body" aria-live="polite"></div>
    <div class="ai-usage" hidden></div>
    <footer class="ai-foot">
      <textarea class="ai-input" rows="1" placeholder="问点什么，Enter 发送，Shift+Enter 换行"></textarea>
      <div class="ai-actions">
        <button class="ai-toggle" data-voice type="button" aria-pressed="false">语音 关</button>
        <button class="ai-toggle" data-vision type="button" aria-pressed="false">截图 关</button>
        <span class="ai-spacer"></span>
        <button class="ai-send" type="button">发送</button>
        <button class="ai-stop" type="button" hidden>停止</button>
      </div>
    </footer>
  </section>
`;

export function createAssistantPanel(options: PanelOptions): AssistantPanel {
  const root = document.createElement('div');
  root.className = 'ai';
  root.innerHTML = HTML;

  const pill = root.querySelector<HTMLButtonElement>('.ai-pill')!;
  const panel = root.querySelector<HTMLElement>('.ai-panel')!;
  const dots = root.querySelectorAll<HTMLElement>('.ai-dot');
  const toolsTag = root.querySelector<HTMLElement>('[data-tools]')!;
  const body = root.querySelector<HTMLElement>('.ai-body')!;
  const usageBox = root.querySelector<HTMLElement>('.ai-usage')!;
  const input = root.querySelector<HTMLTextAreaElement>('.ai-input')!;
  const sendButton = root.querySelector<HTMLButtonElement>('.ai-send')!;
  const stopButton = root.querySelector<HTMLButtonElement>('.ai-stop')!;
  const voiceButton = root.querySelector<HTMLButtonElement>('[data-voice]')!;
  const visionButton = root.querySelector<HTMLButtonElement>('[data-vision]')!;

  const speaker: Speaker = createSpeaker();
  const allowSession = new Set<string>();
  /** null = unknown (before health); false disables the voice toggle. */
  let voiceAvailable: boolean | null = null;
  /** Server-side permission, mirrored here for the toggle label and the executor gate. */
  let visionOn = false;
  let visionAvailable: boolean | null = null;
  let sessionId: string | null = null;
  let busy = false;
  let abort: AbortController | null = null;
  let turnId: string | null = null;
  let queue: Promise<void> = Promise.resolve();
  let botText = '';
  let botBubble: HTMLElement | null = null;

  const setDot = (state: 'ready' | 'down' | 'busy') => {
    dots.forEach((dot) => {
      dot.dataset.on = state === 'ready' ? 'true' : 'false';
      dot.dataset.busy = state === 'busy' ? 'true' : 'false';
    });
  };

  const scroll = () => {
    body.scrollTop = body.scrollHeight;
  };

  const addLine = (className: string, text: string): HTMLElement => {
    const element = document.createElement('div');
    element.className = className;
    element.textContent = text;
    body.append(element);
    scroll();
    return element;
  };

  const addBubble = (role: 'user' | 'bot', text: string): HTMLElement => {
    const bubble = document.createElement('div');
    bubble.className = `ai-msg ai-msg--${role}`;
    bubble.textContent = text;
    body.append(bubble);
    scroll();
    return bubble;
  };

  const addCursor = (bubble: HTMLElement): HTMLElement => {
    const cursor = document.createElement('span');
    cursor.className = 'ai-cursor';
    bubble.append(cursor);
    return cursor;
  };

  const addError = (code: string, message: string) => {
    const line = addLine('ai-err', '');
    const codeEl = document.createElement('span');
    codeEl.className = 'ai-err__code';
    codeEl.textContent = code;
    const textEl = document.createElement('span');
    textEl.textContent = message;
    line.append(textEl, codeEl);
    pill.querySelector('.ai-badge')?.removeAttribute('hidden');
  };

  const addCard = (name: string, args: Record<string, unknown>, label: string): HTMLElement => {
    const card = document.createElement('div');
    card.className = 'ai-tool';
    card.dataset.state = 'pending';
    const head = document.createElement('div');
    head.className = 'ai-tool__top';
    const nameEl = document.createElement('span');
    nameEl.className = 'ai-tool__name';
    nameEl.textContent = name;
    const stateEl = document.createElement('span');
    stateEl.className = 'ai-tool__state';
    stateEl.textContent = label;
    card.dataset.code = label;
    head.append(nameEl, stateEl);
    const argsEl = document.createElement('div');
    argsEl.className = 'ai-tool__args';
    argsEl.textContent = Object.keys(args).length ? JSON.stringify(args) : '(无参数)';
    card.append(head, argsEl);
    body.append(card);
    scroll();
    return card;
  };

  // Screenshot metadata arrives in its own event, possibly *before* tool.result, so the card
  // keeps both and repaints from `data-code` + this map (issue #41).
  const imageMeta = new Map<string, ImageMeta>();

  const paintCardState = (card: HTMLElement) => {
    const stateEl = card.querySelector<HTMLElement>('.ai-tool__state');
    if (!stateEl) return;
    stateEl.textContent = composeCardState(card.dataset.code ?? 'pending', card.dataset.callId ? imageMeta.get(card.dataset.callId) : undefined);
  };

  const settleCard = (card: HTMLElement | undefined, outcome: string, code: string) => {
    if (!card) return;
    card.dataset.state = outcome === 'ok' ? 'ok' : outcome === 'denied' ? 'denied' : 'error';
    card.dataset.code = code;
    paintCardState(card);
  };

  // One dialog at a time; resolved by the user, by the turn ending, or by a deadline.
  let cancelConfirm: ((choice: ConfirmChoice) => void) | null = null;

  const confirmDialog = (name: string, deadlineMs = 6000): Promise<ConfirmChoice> =>
    new Promise((resolve) => {
      const box = document.createElement('div');
      box.className = 'ai-confirm';
      const question = document.createElement('div');
      question.className = 'ai-confirm__q';
      question.textContent = `允许执行 ${name} 吗？（${Math.round(deadlineMs / 1000)} 秒内不选按拒绝处理）`;
      const actions = document.createElement('div');
      actions.className = 'ai-confirm__acts';

      const finish = (choice: ConfirmChoice) => {
        if (!box.isConnected) return;
        box.remove();
        clearTimeout(timer);
        if (cancelConfirm === finish) cancelConfirm = null;
        resolve(choice);
      };
      const make = (label: string, choice: ConfirmChoice, cls: string) => {
        const button = document.createElement('button');
        button.type = 'button';
        button.className = `btn btn--sm ${cls}`;
        button.textContent = label;
        button.addEventListener('click', () => finish(choice));
        return button;
      };
      actions.append(
        make('允许一次', 'allow-once', 'btn--primary'),
        make('本页面实例允许', 'allow-session', 'btn--ghost'),
        make('拒绝', 'deny', 'btn--quiet'),
      );
      box.append(question, actions);
      body.append(box);
      scroll();
      box.scrollIntoView({ block: 'nearest' });

      const timer = setTimeout(() => finish('deny'), deadlineMs);
      cancelConfirm = finish;
    });

  const approve = async (name: string, policy: string): Promise<ConfirmChoice> => {
    if (policy !== 'ask' || allowSession.has(name)) return 'allow-once';
    const choice = await confirmDialog(name);
    if (choice === 'allow-session') allowSession.add(name);
    return choice;
  };

  const ensureSession = async (): Promise<string> => {
    if (sessionId) return sessionId;
    const created = await createSession(options.base);
    sessionId = created.sessionId;
    return sessionId;
  };

  const handleToolCall = async (card: HTMLElement, frame: AssistantFrame): Promise<void> => {
    const name = String(frame.data.name ?? '');
    const callId = String(frame.data.callId ?? '');
    const args = (frame.data.args && typeof frame.data.args === 'object' ? frame.data.args : {}) as Record<string, unknown>;
    const exec = String(frame.data.exec ?? 'server');
    const policy = String(frame.data.policy ?? 'auto');

    if (exec === 'server' && policy !== 'ask') {
      settleCard(card, 'pending', '服务端执行中');
      return;
    }

    let outcome: 'ok' | 'denied' = 'ok';
    if (policy === 'ask') {
      const choice = await approve(name, policy);
      outcome = choice === 'deny' ? 'denied' : 'ok';
    }

    if (outcome === 'denied') {
      settleCard(card, 'denied', 'permission_denied');
      await replyTool({ turnId: turnId ?? '', callId, outcome: 'denied', code: 'permission_denied' });
      return;
    }

    if (exec === 'server') {
      // approval only: the server executes after this reply
      settleCard(card, 'pending', '已允许，执行中');
      await replyTool({ turnId: turnId ?? '', callId, outcome: 'ok' });
      return;
    }

    // A bridge command can block for 15s; never let one tool freeze the whole panel.
    // `value.unknown` tells the model the command may still have taken effect (issue #53).
    const task = executeClientTool(name, args, host);
    const result = await withDeadline(task, 8000, {
      outcome: 'error',
      code: 'timeout',
      value: { unknown: true },
    } as const);
    settleCard(card, result.outcome, result.code);
    await replyTool({ turnId: turnId ?? '', callId, outcome: result.outcome, code: result.code, value: result.value });

    if (result.code === 'timeout') {
      // The UI is released, but the bridge may still answer inside the server grace window;
      // report the real outcome so the audit trail stops saying "unknown" (issue #53).
      const myTurn = turnId;
      void task
        .then((late) => {
          if (!myTurn || myTurn !== turnId) return;
          settleCard(card, late.outcome, late.code);
          return replyTool({ turnId: myTurn, callId, outcome: late.outcome, code: late.code, value: late.value });
        })
        .catch(() => undefined);
    }
  };

  /**
   * Reply late is normal (user stopped the turn, server already cleaned up): a 409 means
   * "nobody is waiting", not an error worth showing in the transcript.
   */
  const replyTool = async (payload: Parameters<typeof postToolResult>[0]): Promise<void> => {
    try {
      await postToolResult(payload, options.base);
    } catch (error) {
      if (error instanceof AssistantError && error.status === 409) return;
      throw error;
    }
  };

  const host = {
    view: () => options.getView(),
    views: () => options.getViews(),
    navigate: (view: string) => options.navigate(view),
    state: () => options.getState(),
    snapshot: (view: string, detail: 'summary' | 'full') => options.snapshot(view, detail),
    sendCommand: (type: string, payload: Record<string, unknown>, commandId?: string) => options.sendCommand(type, payload, commandId),
    capture: () => options.capture(),
    visionEnabled: () => visionOn,
  };

  const onFrame = (frame: AssistantFrame) => {
    armWatchdog();
    switch (frame.event) {
      case 'turn.start': {
        turnId = String(frame.data.turnId ?? '');
        setDot('busy');
        return;
      }
      case 'message.delta': {
        const text = String(frame.data.text ?? '');
        botText += text;
        if (botBubble) {
          const cursor = botBubble.querySelector('.ai-cursor');
          cursor ? botBubble.insertBefore(document.createTextNode(text), cursor) : botBubble.append(document.createTextNode(text));
        }
        scroll();
        return;
      }
      case 'tool.call': {
        const name = String(frame.data.name ?? '');
        const args = (frame.data.args && typeof frame.data.args === 'object' ? frame.data.args : {}) as Record<string, unknown>;
        const policy = String(frame.data.policy ?? 'auto');
        const card = addCard(name, args, policy === 'ask' ? '等待确认' : '执行中');
        const callId = String(frame.data.callId ?? '');
        card.dataset.callId = callId;
        queue = queue
          .then(() => handleToolCall(card, frame))
          .catch((error: unknown) => addError('exception', String((error as Error)?.message ?? error)));
        return;
      }
      case 'tool.result': {
        const callId = String(frame.data.callId ?? '');
        const card = body.querySelector<HTMLElement>(`.ai-tool[data-call-id="${callId}"]`);
        settleCard(card ?? undefined, String(frame.data.outcome ?? 'error'), String(frame.data.code ?? 'exception'));
        return;
      }
      case 'image.taken': {
        // Metadata only (design §8): never a data URL on the wire.
        const callId = String(frame.data.callId ?? '');
        imageMeta.set(callId, {
          width: Number(frame.data.width ?? 0),
          height: Number(frame.data.height ?? 0),
          bytes: Number(frame.data.bytes ?? 0),
        });
        const card = body.querySelector<HTMLElement>(`.ai-tool[data-call-id="${callId}"]`);
        if (card) paintCardState(card);
        return;
      }
      case 'usage': {
        const input = Number(frame.data.in ?? 0);
        const output = Number(frame.data.out ?? 0);
        const hit = Number(frame.data.cacheHit ?? 0);
        usageBox.hidden = false;
        usageBox.textContent = `本轮 in ${input} / out ${output} / cache hit ${hit}`;
        return;
      }
      case 'error': {
        addError(String(frame.data.code ?? 'exception'), String(frame.data.message ?? ''));
        // A provider error always ends the turn; unlock now instead of waiting for the socket.
        finishTurn();
        return;
      }
      case 'message.done': {
        const reason = String(frame.data.finishReason ?? 'stop');
        finishTurn();
        const sources = Array.isArray(frame.data.sources) ? frame.data.sources : [];
        const cites = sources
          .map((entry) => (entry && typeof entry === 'object' ? entry as Record<string, unknown> : {}))
          .filter((entry) => typeof entry.path === 'string')
          .slice(0, 5)
          .map((entry) => `knowledge/${String(entry.path)}:${Number(entry.line ?? 0)}`);
        // Turn total (all steps), not just the last request (issue #60).
        const turnUsage = frame.data.usage as Record<string, number> | undefined;
        if (turnUsage) {
          usageBox.hidden = false;
          usageBox.textContent = `本轮合计 in ${Number(turnUsage.in ?? 0)} / out ${Number(turnUsage.out ?? 0)} / cache hit ${Number(
            turnUsage.cacheHit ?? 0,
          )} / miss ${Number(turnUsage.cacheMiss ?? 0)}${turnUsage.estimated ? ' / 估算' : ''}`;
        }
        if (cites.length) addLine('ai-note', `依据：${cites.join(' · ')}`);
        if (frame.data.windowShifted === true) addLine('ai-note', '上下文已裁剪到最近若干轮，建议点「新会话」以保持缓存命中');
        if (reason === 'cancelled') addLine('ai-note', '已停止');
        if (options.voiceEnabled() && botText.trim()) {
          void speaker.speak(botText).catch((error: unknown) => {
            const code = error instanceof AssistantError ? error.code : 'assistant.voice_unsupported';
            addError(code, error instanceof Error ? error.message : 'TTS failed');
          });
        }
        return;
      }
      default:
        return;
    }
  };

  const refreshUsage = async () => {
    try {
      const usage = await fetchUsage(options.base);
      const credit = usage.totals.credit;
      usageBox.hidden = false;
      usageBox.textContent = `累计 in ${usage.totals.in} / out ${usage.totals.out} / 轮次 ${usage.totals.turns}${
        usage.quota.enforced ? ` / 剩余额度 ${usage.quota.remainingCredit ?? 0}` : ' / 额度未启用'
      }${credit ? ` / credit ${credit}` : ''}`;
    } catch {
      /* usage display is optional */
    }
  };

  const setBusy = (next: boolean) => {
    busy = next;
    sendButton.hidden = next;
    stopButton.hidden = !next;
    input.disabled = next;
    if (!next) setDot('ready');
    if (next) input.focus();
  };

  let watchdog: ReturnType<typeof setTimeout> | null = null;

  /** Single teardown for a turn: drop dialogs/cursors/watchdog and unlock input. */
  const finishTurn = () => {
    cancelConfirm?.('deny');
    cancelConfirm = null;
    if (watchdog) {
      clearTimeout(watchdog);
      watchdog = null;
    }
    body.querySelectorAll('.ai-cursor').forEach((cursor) => cursor.remove());
    queue = Promise.resolve();
    if (busy) setBusy(false);
  };

  const armWatchdog = () => {
    if (watchdog) clearTimeout(watchdog);
    watchdog = setTimeout(() => {
      watchdog = null;
      if (!busy) return;
      addLine('ai-note', '长时间无响应，已停止');
      abort?.abort();
      finishTurn();
    }, 65_000);
    (watchdog as unknown as { unref?: () => void }).unref?.();
  };

  const send = async (text: string) => {
    if (busy || !text.trim()) return;
    body.querySelector('.ai-empty')?.remove();
    addBubble('user', text);
    botText = '';
    botBubble = addBubble('bot', '');
    const cursor = addCursor(botBubble);

    turnId = null;
    setBusy(true);
    armWatchdog();
    abort = new AbortController();
    try {
      const id = await ensureSession();
      await streamChat({
        sessionId:         id,
        text,
        view: options.getView(),
        bridge: options.bridge(),
        base: options.base,
        signal: abort.signal,
        onFrame,
      });
    } catch (error) {
      cursor.remove();
      if (error instanceof AssistantError) addError(error.code, error.message);
      else if ((error as Error)?.name === 'AbortError') {
        /* stop() / watchdog already wrote the note */
      } else addError('assistant.upstream_error', String((error as Error)?.message ?? error));
    } finally {
      abort = null;
      finishTurn();
      void refreshUsage();
    }
  };

  const open = (next: boolean) => {
    panel.hidden = !next;
    pill.hidden = next;
    pill.setAttribute('aria-expanded', String(next));
    root.dataset.open = next ? 'true' : 'false';
    if (next) {
      input.focus();
      void fetchHealth(options.base)
        .then((health) => {
          setDot(health.ok ? 'ready' : 'down');
          toolsTag.textContent = `${health.toolsVisible}/${health.tools ?? health.toolsVisible}`;
          voiceAvailable = Boolean(health.voice?.supported);
          visionOn = Boolean(health.vision?.enabled);
          visionAvailable = Boolean(health.vision?.supported);
          syncToggles();
        })
        .catch((error: unknown) => {
          setDot('down');
          addError(error instanceof AssistantError ? error.code : 'assistant.no_provider', '助手服务不可达');
        });
      if (!body.childElementCount) {
        const intro = document.createElement('div');
        intro.className = 'ai-msg ai-msg--bot ai-empty';
        intro.textContent = '可以问我：这个项目是什么、这页能做什么、带我去某个内容。';
        body.append(intro);
      }
    } else {
      speaker.cancel();
    }
  };

  const stop = async () => {
    if (!busy) return;
    // Unlock the panel first: the user pressed stop, waiting on the socket is our problem.
    finishTurn();
    addLine('ai-note', '已停止');
    abort?.abort();
    if (turnId) {
      try {
        await cancelTurn(turnId, options.base);
      } catch {
        /* the abort above already ends the stream */
      }
    }
  };

  /** Drop the current session and every "allow this web instance" grant (issue #45). */
  const newSession = () => {
    if (busy) return;
    sessionId = null;
    allowSession.clear();
    speaker.cancel();
    body.replaceChildren();
    const intro = document.createElement('div');
    intro.className = 'ai-msg ai-msg--bot ai-empty';
    intro.textContent = '新会话已开始：历史与「本页面实例允许」都已清空。';
    body.append(intro);
    input.value = '';
    input.focus();
  };

  const syncToggles = () => {
    const voice = options.voiceEnabled();
    voiceButton.textContent = voice ? '语音 开' : '语音 关';
    voiceButton.dataset.on = String(voice);
    voiceButton.setAttribute('aria-pressed', String(voice));
    voiceButton.disabled = !speaker.supported() || voiceAvailable === false;
    visionButton.textContent = visionOn ? '截图 开' : '截图 关';
    visionButton.dataset.on = String(visionOn);
    visionButton.setAttribute('aria-pressed', String(visionOn));
    // The toggle is a server setting; if the model cannot read images it stays read-only.
    visionButton.disabled = visionAvailable === false;
  };

  const onKeydown = (event: KeyboardEvent) => {
    if ((event.ctrlKey || event.metaKey) && event.key === '/') {
      event.preventDefault();
      open(panel.hidden);
      return;
    }
    if (event.key === 'Escape' && !panel.hidden) {
      open(false);
    }
  };

  pill.addEventListener('click', () => open(true));
  root.querySelector('.ai-min[aria-label="收起"]')?.addEventListener('click', () => open(false));
  root.querySelector('[data-new]')?.addEventListener('click', () => newSession());
  sendButton.addEventListener('click', () => {
    const text = input.value;
    input.value = '';
    void send(text);
  });
  stopButton.addEventListener('click', () => void stop());
  input.addEventListener('keydown', (event) => {
    if (event.key === 'Enter' && !event.shiftKey) {
      event.preventDefault();
      const text = input.value;
      input.value = '';
      void send(text);
    }
  });
  voiceButton.addEventListener('click', () => {
    options.setVoiceEnabled(!options.voiceEnabled());
    syncToggles();
  });
  visionButton.addEventListener('click', () => {
    if (visionButton.disabled) return;
    const next = !visionOn;
    visionButton.disabled = true;
    void updateVision(next, options.base)
      .then((result) => {
        visionOn = result.vision.enabled;
        visionAvailable = Boolean(result.vision.supported);
        toolsTag.textContent = `${result.toolsVisible}/${toolsTag.textContent?.split('/')[1] ?? result.toolsVisible}`;
      })
      .catch((error: unknown) => {
        addError(error instanceof AssistantError ? error.code : 'assistant.upstream_error', '截图开关保存失败');
      })
      .finally(() => {
        visionButton.disabled = visionAvailable === false;
        syncToggles();
      });
  });

  return {
    mount() {
      syncToggles();
      document.body.append(root);
      document.addEventListener('keydown', onKeydown);
    },
    destroy() {
      speaker.cancel();
      document.removeEventListener('keydown', onKeydown);
      root.remove();
    },
    toggle(force?: boolean) {
      open(force ?? panel.hidden);
    },
  };
}
