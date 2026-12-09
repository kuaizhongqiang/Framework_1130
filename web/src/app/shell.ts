// Single-window shell: owns the host, the permanent stage layer and the page layer.
// Invariant (plan §4.6): #unity-canvas is app-level and is never re-created by a view
// switch, so the 3D context survives navigation. Views only toggle its visibility.
export type PageLayout = 'stage' | 'doc' | 'center';

export interface Shell {
  readonly canvas: HTMLCanvasElement;
  readonly stage: HTMLElement;
  readonly viewRoot: HTMLElement;
  /** Switch the page layout. Stage visibility is a separate concern (see showStage). */
  setLayout(layout: PageLayout): void;
  /**
   * Hide/show the stage layer without removing it from layout.
   * Uses `visibility`, not `display:none`: Unity needs a non-zero client size even while
   * a cover page is in front, otherwise its first frame renders into a 0x0 canvas.
   */
  showStage(visible: boolean): void;
}

export function createShell(root: HTMLElement): Shell {
  root.innerHTML = `
    <div class="fw-app">
      <div class="fw-stage"><canvas id="unity-canvas" aria-hidden="true"></canvas></div>
      <div class="fw-page" data-layout="doc" role="main"></div>
    </div>
  `;

  const canvas = root.querySelector<HTMLCanvasElement>('#unity-canvas');
  const stage = root.querySelector<HTMLElement>('.fw-stage');
  const viewRoot = root.querySelector<HTMLElement>('.fw-page');
  if (!canvas || !stage || !viewRoot) throw new Error('shell markup failed');

  return {
    canvas,
    stage,
    viewRoot,
    setLayout(layout) {
      viewRoot.dataset.layout = layout;
    },
    showStage(visible) {
      stage.style.visibility = visible ? '' : 'hidden';
      stage.style.opacity = visible ? '' : '0';
      stage.style.pointerEvents = visible ? '' : 'none';
    },
  };
}
