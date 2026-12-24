import type { AgentUiState } from '../api/types';
import { applyPatch, sequenceOf, type PatchOperation } from './patch';

const loadOf = (state: AgentUiState): string => state.workspace.etag.split('-')[0] ?? '';

/**
 * The state of one workspace, as the server tells it (FR-AGT-410). Two streams feed it, the one of a run and the one of the workspace, and both have every update. An update
 * that is already here is left alone, and a gap makes the store load the whole state. Nothing in the app writes to it or works out facts about the deck on its own.
 */
export class StateStore {
  current = $state.raw<AgentUiState | null>(null);

  private loading: Promise<void> | null = null;

  /**
   * @param load Gets the whole state from the server.
   * @param failed Takes the failure of a load that no caller waits for.
   */
  constructor(
    private readonly load: () => Promise<AgentUiState>,
    private readonly failed: (error: unknown) => void,
  ) {}

  /** Loads the whole state. Calls at the same time share one request. */
  reload(): Promise<void> {
    this.loading ??= this.load()
      .then((state) => this.snapshot(state))
      .finally(() => (this.loading = null));
    return this.loading;
  }

  /** Takes a whole state, unless a newer one is here. */
  snapshot(state: AgentUiState): void {
    const current = this.current;
    // After a restart of the server the deck is loaded anew and the numbers may begin elsewhere.
    if (current === null || state.seq > current.seq || loadOf(state) !== loadOf(current)) this.current = withoutClient(state);
  }

  /** Takes an update. */
  patch(patch: readonly PatchOperation[]): void {
    const current = this.current;
    const seq = sequenceOf(patch);
    if (current !== null && seq !== null) {
      if (seq <= current.seq) return;
      if (seq === current.seq + 1) {
        try {
          this.current = applyPatch(current, patch);
          return;
        } catch {
          // A patch that does not fit says that this is not the state that the server had.
        }
      }
    }
    this.reload().catch(this.failed);
  }
}

// The stream of a run has the person's own selection in its snapshots (FR-AGT-207). The app knows that better.
function withoutClient(state: AgentUiState): AgentUiState {
  if (!('client' in state)) return state;
  const { client: _, ...rest } = state as AgentUiState & { client: unknown };
  return rest;
}
