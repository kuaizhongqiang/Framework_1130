// Types for the UI data contract. Field truth lives in Docs/design/ui-schema.md;
// this file must change in the same batch as that document (C-06).

export type Provider = 'three' | 'unity' | 'none';
export type Layout = 'stage' | 'doc' | 'center';
export type Region = 'top' | 'left' | 'right' | 'center' | 'bottom' | 'dock';
export type PageKind = 'welcome' | 'start' | 'loading' | 'menu' | 'info' | 'training' | 'knowledge';

export interface NavItem {
  id: string;
  labelKey: string;
  pageId: string;
  iconId?: string;
}

export interface FlowConfig {
  entry: string;
  entrySecond: string;
  home: string;
  afterLoading: string;
}

export interface LoadingConfig {
  steps: string[];
  preload?: string[];
  minVisibleMs: number;
  timeoutMs: number;
}

export interface StageConfig {
  providers: Provider[];
  environmentUrl?: string;
}

export interface AppModel {
  schemaVersion: number;
  id: string;
  titleKey: string;
  titleEn?: string;
  locale: { default: string; fallback: string };
  theme: { default: string; allowToggle: boolean };
  nav: NavItem[];
  flow: FlowConfig;
  loading: LoadingConfig;
  stage: StageConfig;
  features: { assistant: boolean; bridge: boolean };
}

export interface WhenClause {
  status?: string[];
  minWidth?: number;
  providerIn?: string[];
}

export interface BlockModel {
  id: string;
  type: string;
  region?: Region;
  props: Record<string, unknown>;
  when?: WhenClause;
}

export interface PageStage {
  provider: Provider;
  assetId?: string;
  clipId?: string;
}

export interface PageHero {
  imageId?: string;
  blurStates?: Record<string, number>;
}

export interface PageModel {
  schemaVersion: number;
  id: string;
  kind: PageKind;
  layout: Layout;
  titleKey: string;
  subtitleKey?: string;
  stage?: PageStage;
  hero?: PageHero;
  blocks: BlockModel[];
}

export interface UiModel {
  app: AppModel;
  pages: Record<string, PageModel>;
  i18n: Record<string, string>;
}

export type IssueLevel = 'fatal' | 'degrade';

export interface SchemaIssue {
  level: IssueLevel;
  file: string;
  pointer: string;
  message: string;
}

export interface UiParseResult {
  /** Null only when the app shell itself is unusable. */
  model: UiModel | null;
  issues: SchemaIssue[];
}

/** Runtime status of the UI data layer (separate from the Unity session status). */
export type UiStatus = 'idle' | 'loading' | 'ready' | 'failed';

export interface UiState {
  status: UiStatus;
  model: UiModel | null;
  progress: number;
  reason?: 'missing' | 'http' | 'shape' | 'dangling' | 'timeout';
  message?: string;
  /** Coarse loading phase; the overlay labels its two real segments with this. */
  phase?: 'manifest' | 'files' | 'render' | 'done';
  /** Completed files / total files (`data` segment). */
  filesLoaded?: number;
  filesTotal?: number;
  /** Wall-clock time from the first request to ready/failed, in ms. */
  elapsedMs?: number;
}
