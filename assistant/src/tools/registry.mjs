// Tool registry: the ONLY place where a tool becomes callable.
// The gate compares this table against contracts/assistant.json, so the duplication
// here is deliberate: drift must be a red gate, not a silent behaviour change.
// P0: metadata only (no execute). P3 attaches implementations.

export const TOOLS = [
  { name: 'kb.list', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'kb.search', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'kb.read', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'ui.list_views', exec: 'client', policy: 'auto', permission: 'read' },
  { name: 'ui.navigate', exec: 'client', policy: 'auto', permission: 'control' },
  { name: 'ui.snapshot', exec: 'client', policy: 'auto', permission: 'read' },
  { name: 'ui.screenshot', exec: 'client', policy: 'toggle', permission: 'control' },
  { name: 'state.read', exec: 'client', policy: 'auto', permission: 'read' },
  { name: 'step.next', exec: 'client', policy: 'ask', permission: 'control' },
  { name: 'step.jump', exec: 'client', policy: 'ask', permission: 'control' },
  { name: 'process.jump', exec: 'client', policy: 'ask', permission: 'control' },
  { name: 'task.start', exec: 'client', policy: 'ask', permission: 'control' },
  { name: 'cli.health', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'cli.state', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'cli.log', exec: 'server', policy: 'auto', permission: 'read' },
  { name: 'cli.command', exec: 'server', policy: 'ask', permission: 'control' },
];

export const TOOL_NAMES = TOOLS.map((tool) => tool.name);
