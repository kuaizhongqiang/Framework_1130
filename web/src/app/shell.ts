// Single-window shell: owns the host, the canvas layer and the view root.
// Invariant (plan §3.8): #unity-canvas stays the bottom layer and is never re-created
// by a view switch, so the 3D context survives navigation.
export interface Shell {
  readonly canvas: HTMLCanvasElement;
  readonly viewRoot: HTMLElement;
}

export function createShell(root: HTMLElement): Shell {
  root.innerHTML = `
    <div class="fw-stage"><canvas id="unity-canvas" aria-hidden="true"></canvas></div>
    <main class="fw-view" role="main"></main>
  `;

  const canvas = root.querySelector<HTMLCanvasElement>('#unity-canvas');
  const viewRoot = root.querySelector<HTMLElement>('.fw-view');
  if (!canvas || !viewRoot) throw new Error('shell markup failed');

  return { canvas, viewRoot };
}
