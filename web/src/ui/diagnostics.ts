// Diagnostics overlay: three fixed lines (channel / host / buildStamp + counters).
// The provider is registered by main.ts so this file stays free of bridge imports.
import { BRIDGE_NAMES } from '../../contracts/index';
import type { BridgeStats } from '../unity/envelope';

export interface DiagnosticsSnapshot {
  channel: string;
  hostMounted: boolean;
  buildStamp: string;
  stats: BridgeStats;
}

let provider: (() => DiagnosticsSnapshot) | null = null;

export function registerDiagnostics(next: () => DiagnosticsSnapshot): void {
  provider = next;
}

function close(): void {
  document.querySelector('[data-diagnostics]')?.remove();
}

/** Open (or replace) the diagnostics modal. Renders into body, closes on Esc/backdrop. */
export function openDiagnostics(): void {
  close();
  const snapshot = provider
    ? provider()
    : { channel: 'n/a', hostMounted: false, buildStamp: '', stats: { sent: 0, dropped: 0, unattached: 0, malformed: 0, unknown: 0 } };

  const { stats } = snapshot;
  const overlay = document.createElement('div');
  overlay.className = 'k-modal';
  overlay.dataset.diagnostics = '1';
  overlay.innerHTML = `
    <section class="panel k-f" role="dialog" aria-modal="true">
      <header class="k-mh"><strong>桥诊断</strong>
        <button type="button" class="btn btn--ghost btn--sm" data-close="1">关闭</button>
      </header>
      <ul class="k-kv2">
        <li>通道：${snapshot.channel}</li>
        <li>页面宿主：${snapshot.hostMounted ? `已挂载 ${BRIDGE_NAMES.pageHost}` : '未挂载'}</li>
        <li>buildStamp：${snapshot.buildStamp || '（无产物）'}</li>
        <li>计数：sent=${stats.sent} dropped=${stats.dropped} unattached=${stats.unattached} malformed=${stats.malformed} unknown=${stats.unknown}</li>
      </ul>
    </section>
  `;

  overlay.addEventListener('click', (event) => {
    const target = event.target as HTMLElement;
    if (target === overlay || target.dataset.close) close();
  });

  const onKey = (event: KeyboardEvent) => {
    if (event.key === 'Escape') {
      close();
      document.removeEventListener('keydown', onKey);
    }
  };
  document.addEventListener('keydown', onKey);
  document.body.appendChild(overlay);
}
