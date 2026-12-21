// Generated from contracts/bridge.json by cli/scripts/gen.mjs. Do not edit.
// Channel: web | both. Generated payload types come from the contract micro-schema.

export const PROTOCOL = 1;
export const SCHEMA_VERSION = 1;

export const BRIDGE_NAMES = {
  gameObject: 'Bridge',
  entryMethod: 'OnBridgeMessage',
  pageHost: 'window.__frameworkBridge',
  pageHostMethod: 'onUpstream',
} as const;

export interface BridgeTransportStats { sent: number; dropped: number; unattached: number; malformed: number; unknown: number; }

export interface Circuit3dEndpoint { id: number; pin: string; }

export interface Circuit3dTerminal { pin: string; connected: boolean; }

export interface Circuit3dElement { id: number; typeKey: string; stateText: string; terminals: Circuit3dTerminal[]; }

export interface Circuit3dWire { id: number; label: string; from: Circuit3dEndpoint; to: Circuit3dEndpoint; }

export interface Circuit3dNetVoltage { net: number; magnitude: number; phaseDeg: number; }

export interface Circuit3dMotorLineCurrent { motorId: number; phase: number; magnitude: number; }

export interface Circuit3dDiagnosis { code: string; layer: string; level: string; relatedElements: number[]; relatedPins: number[]; relatedLines: number[]; relatedNets: number[]; messageKey: string; params: unknown[]; }

export interface Circuit3dReadings { netVoltages: Circuit3dNetVoltage[]; motorLineCurrents: Circuit3dMotorLineCurrent[]; diagnoses: Circuit3dDiagnosis[]; }

export interface Circuit3dSnapshot { time: number; elements: Circuit3dElement[]; wires: Circuit3dWire[]; readings: Circuit3dReadings; }

export const UPSTREAM_TYPES = ['bridge.hello', 'boot.ready', 'data.loaded', 'state.snapshot', 'task.request', 'task.entered', 'task.completed', 'step.enter', 'step.complete', 'command.result', 'loading.start', 'loading.end', 'error.report', 'chain.started', 'chain.completed', 'process.enter', 'hud.panel.show', 'hud.drag.start', 'interact.drop.result', 'quiz.show', 'quiz.result'] as const;
export const DOWNSTREAM_TYPES = ['bridge.hello', 'state.query', 'task.start', 'step.next', 'app.pause', 'hud.panel.confirm', 'interact.drop', 'quiz.submit', 'step.jump', 'process.jump'] as const;

export type UpstreamType = (typeof UPSTREAM_TYPES)[number];
export type DownstreamType = (typeof DOWNSTREAM_TYPES)[number];
export type BridgeType = UpstreamType | DownstreamType;

export interface UpstreamPayloads {
  'bridge.hello': { protocol: number; buildId: string; capabilities: string[]; };
  'boot.ready': Record<string, never>;
  'data.loaded': { schemaVersion: number; dataVersion: string; source: string; files: { path: string; sha256: string; }[]; };
  'state.snapshot': { phase: string; playing: boolean; clipId?: string; taskType?: string; stepId?: string; bridge: BridgeTransportStats; circuit3d?: Circuit3dSnapshot; };
  'task.request': { clipId: string; source: string; };
  'task.entered': { clipId: string; taskType: string; };
  'task.completed': { clipId: string; taskType: string; };
  'step.enter': { stepId: string; displayId: string; processIndex: number; stepIndex: number; index: number; total: number; };
  'step.complete': { stepId: string; displayId: string; processIndex: number; stepIndex: number; index: number; total: number; };
  'command.result': { id: string; ok: boolean; code: string; message: string; };
  'loading.start': { reason: string; };
  'loading.end': { reason: string; };
  'error.report': { code: string; message: string; severity: string; };
  'chain.started': { clipId: string; processCount: number; totalSteps: number; };
  'chain.completed': { clipId: string; totalSteps: number; };
  'process.enter': { processIndex: number; processId: string; titleKey?: string; };
  'hud.panel.show': { displayId: string; panelId: string; contentId: string; imageId?: string; };
  'hud.drag.start': { displayId: string; iconId: string; };
  'interact.drop.result': { ok: boolean; targetId?: string; reason?: string; };
  'quiz.show': { displayId: string; questionId: string; };
  'quiz.result': { questionId: string; correct: boolean; answers: string[]; };
}

export interface DownstreamPayloads {
  'bridge.hello': { protocol: number; buildId: string; capabilities: string[]; };
  'state.query': Record<string, never>;
  'task.start': { clipId: string; };
  'step.next': { stepId?: string; };
  'app.pause': { paused: boolean; };
  'hud.panel.confirm': { panelId: string; };
  'interact.drop': { x: number; y: number; };
  'quiz.submit': { questionId: string; selected: string[]; };
  'step.jump': { process: number; step: number; };
  'process.jump': { process: number; };
}

export interface PayloadFields { required: readonly string[]; optional: readonly string[] }
export const PAYLOAD_FIELDS: Record<string, PayloadFields> = {
  'upstream:bridge.hello': { required: ["protocol","buildId","capabilities"], optional: [] },
  'upstream:boot.ready': { required: [], optional: [] },
  'upstream:data.loaded': { required: ["schemaVersion","dataVersion","source","files"], optional: [] },
  'upstream:state.snapshot': { required: ["phase","playing","bridge"], optional: ["clipId","taskType","stepId","circuit3d"] },
  'upstream:task.request': { required: ["clipId","source"], optional: [] },
  'upstream:task.entered': { required: ["clipId","taskType"], optional: [] },
  'upstream:task.completed': { required: ["clipId","taskType"], optional: [] },
  'upstream:step.enter': { required: ["stepId","displayId","processIndex","stepIndex","index","total"], optional: [] },
  'upstream:step.complete': { required: ["stepId","displayId","processIndex","stepIndex","index","total"], optional: [] },
  'upstream:command.result': { required: ["id","ok","code","message"], optional: [] },
  'upstream:loading.start': { required: ["reason"], optional: [] },
  'upstream:loading.end': { required: ["reason"], optional: [] },
  'upstream:error.report': { required: ["code","message","severity"], optional: [] },
  'upstream:chain.started': { required: ["clipId","processCount","totalSteps"], optional: [] },
  'upstream:chain.completed': { required: ["clipId","totalSteps"], optional: [] },
  'upstream:process.enter': { required: ["processIndex","processId"], optional: ["titleKey"] },
  'upstream:hud.panel.show': { required: ["displayId","panelId","contentId"], optional: ["imageId"] },
  'upstream:hud.drag.start': { required: ["displayId","iconId"], optional: [] },
  'upstream:interact.drop.result': { required: ["ok"], optional: ["targetId","reason"] },
  'upstream:quiz.show': { required: ["displayId","questionId"], optional: [] },
  'upstream:quiz.result': { required: ["questionId","correct","answers"], optional: [] },
  'downstream:bridge.hello': { required: ["protocol","buildId","capabilities"], optional: [] },
  'downstream:state.query': { required: [], optional: [] },
  'downstream:task.start': { required: ["clipId"], optional: [] },
  'downstream:step.next': { required: [], optional: ["stepId"] },
  'downstream:app.pause': { required: ["paused"], optional: [] },
  'downstream:hud.panel.confirm': { required: ["panelId"], optional: [] },
  'downstream:interact.drop': { required: ["x","y"], optional: [] },
  'downstream:quiz.submit': { required: ["questionId","selected"], optional: [] },
  'downstream:step.jump': { required: ["process","step"], optional: [] },
  'downstream:process.jump': { required: ["process"], optional: [] },
};

export const ERROR_CODES = [
  'ok',
  'unknown_command',
  'missing_param',
  'bad_param',
  'not_ready',
  'unknown_element',
  'unsupported_operation',
  'duplicate_editor',
  'step_mismatch',
  'unknown_step',
  'unknown_process',
  'at_start',
  'chain_failed',
  'permission_denied',
  'pending',
  'timeout',
  'overflow',
  'exception',
] as const;
export type ErrorCode = (typeof ERROR_CODES)[number];
