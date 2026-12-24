// The contracts of the agent server that the app uses. The JSON Schemas in ../schemas are exported by the server (FR-AGT-362); types.test.ts
// checks samples of these types against them.

export type Ref = string;

export interface Problem {
  type: string;
  title: string;
  status: number;
  detail?: string | null;
  code?: string | null;
  hint?: string | null;
  pointer?: string | null;
  errors?: unknown;
  deckVersion?: number | null;
}

export interface ExportFormat {
  format: string;
  mediaType: string;
  extension: string;
  available: boolean;
  multiFile: boolean;
}

export interface Config {
  version: string;
  authentication: { mode: 'loopback' | 'bearer'; authority?: string | null; clientId?: string | null; scopes: string[] };
  model?: { displayName: string } | null;
  doors: { agUi: boolean; mcp: boolean; a2A: boolean };
  limits: {
    requestBytes: number;
    deckUploadBytes: number;
    fileUploadBytes: number;
    uploadsPerWorkspace: number;
    artifactBytesPerWorkspace: number;
    workspacesPerPrincipal: number;
    threadsPerWorkspace: number;
    runsPerPrincipal: number;
    streamsPerPrincipal: number;
    requestsPerMinute: number;
  };
  exportFormats: { formats: ExportFormat[] };
}

export interface WorkspaceInfo {
  id: string;
  title: string;
  createdAt: string;
  updatedAt: string;
  deckVersion: number;
  slideCount: number;
  isLoaded: boolean;
  hasUnsavedChanges: boolean;
  canUndo: boolean;
  canRedo: boolean;
  errorCode?: string | null;
}

export interface TemplateInfo {
  id: string;
  name: string;
}

export interface Counts {
  error: number;
  warning: number;
  info: number;
}

export interface SlideSummary {
  ref: Ref;
  /** The place in the deck; the first slide has 1. */
  index: number;
  title?: string;
  hidden: boolean;
  layout?: string;
  rev: number;
  lint: Counts;
}

export type RunState = 'running' | 'waiting' | 'completed' | 'failed' | 'cancelled';

export interface RunInfo {
  id: string;
  threadId: string;
  state: RunState;
  channel: string;
  startedAt: string;
  usage: { modelCalls: number; toolCalls: number; inputTokens: number; outputTokens: number; durationMs?: number };
  versions: number[];
}

export type InteractionKind = 'approval' | 'outlineReview' | 'input' | 'choice';

export interface InteractionSummary {
  id: string;
  kind: InteractionKind;
  title: string;
  expiresAt: string;
  toolCallId?: string;
}

export interface ArtifactSummary {
  id: string;
  name: string;
  mediaType: string;
  size: number;
  version?: number;
}

/** The shared state of a workspace (spec 41 section 5.2). Only the server changes it. */
export interface AgentUiState {
  schemaVersion: 1;
  seq: number;
  workspace: {
    id: string;
    title: string;
    version: number;
    etag: string;
    slideSize: { widthEmu: number; heightEmu: number };
    canUndo: boolean;
    canRedo: boolean;
    saved: boolean;
    error: string | null;
  };
  slides: SlideSummary[];
  run: RunInfo | null;
  interactions: InteractionSummary[];
  lint: { counts: Counts; truncated: boolean; top: { code: string; severity: string; ref: Ref; message: string }[] };
  artifacts: ArtifactSummary[];
  plan: { steps: { text: string; status: 'pending' | 'active' | 'done' }[] } | null;
  focus: { slide: Ref; refs: Ref[] } | null;
}

/** What the person looks at; the only part of the state that a client may send. */
export interface ClientState {
  currentSlide?: Ref | null;
  selection: Ref[];
  view?: { zoom?: number } | null;
}

export interface ThreadInfo {
  id: string;
  createdAt: string;
  updatedAt: string;
  messageCount: number;
}

interface StoredMessage {
  id: string;
  createdAt: string;
  runId?: string | null;
  isDetached?: boolean;
}

export type ThreadMessage = StoredMessage &
  (
    | { role: 'user'; text: string; uploads: string[] }
    | { role: 'assistant'; text: string; toolCalls: { id: string; name: string; arguments: string }[] }
    | { role: 'tool'; toolCallId: string; result: string; isError?: boolean }
    | {
        role: 'interaction';
        interactionId: string;
        kind: InteractionKind;
        title: string;
        status: 'resolved' | 'cancelled';
        response?: string | null;
        isExpired?: boolean;
      }
  );

export interface UploadInfo {
  id: string;
  name: string;
  type: 'deck' | 'image' | 'text';
  mediaType: string;
  size: number;
}

export interface OutlineBullet {
  text: string;
  items?: OutlineBullet[];
}

export interface OutlineColumn {
  heading?: string | null;
  bullets?: OutlineBullet[];
  [member: string]: unknown;
}

export interface OutlineSlide {
  kind?: string | null;
  title?: string | null;
  bullets?: OutlineBullet[];
  left?: OutlineColumn | null;
  right?: OutlineColumn | null;
  [member: string]: unknown;
}

export interface Outline {
  title?: string | null;
  slides?: OutlineSlide[];
  sections?: { name: string; slides?: OutlineSlide[] }[];
  [member: string]: unknown;
}

export interface InputField {
  name: string;
  label: string;
  type: 'string' | 'number' | 'integer' | 'boolean' | 'enum';
  required: boolean;
  values?: string[] | null;
  format?: string | null;
}

export interface ApprovalPayload {
  type: 'approval';
  tool: string;
  summary: string;
  slides: { slide: Ref; change: 'created' | 'changed' | 'deleted'; index?: number | null; created: number; changed: number; deleted: number }[];
  deckVersion: number;
  digest: string;
  explanation?: string | null;
  previews?: { slide: Ref; before?: number | null; after?: number | null }[] | null;
  moreSlidesWithoutPreview?: number;
}

export type InteractionPayload =
  | ApprovalPayload
  | { type: 'outlineReview'; outline: Outline; replacedSlides: number; deckVersion: number; digest: string; explanation?: string | null }
  | { type: 'input'; fields: InputField[] }
  | { type: 'choice'; options: { id: string; label: string }[] };

export interface Interaction {
  id: string;
  kind: InteractionKind;
  title: string;
  message?: string | null;
  responseSchema: unknown;
  expiresAt: string;
  payload: InteractionPayload;
  toolCallId?: string | null;
}

/** An answer to an interaction, in the form of a resume entry of AG-UI. */
export interface ResumeEntry {
  interruptId: string;
  status: 'resolved' | 'cancelled';
  payload?: unknown;
}

export interface HitMapEntry {
  ref: Ref;
  kind: string;
  bounds: { x: number; y: number; width: number; height: number };
}

export interface HitMap {
  slide: Ref;
  rev: number;
  deckVersion: number;
  width: number;
  height: number;
  scale: number;
  scope: string;
  entries: HitMapEntry[];
}
