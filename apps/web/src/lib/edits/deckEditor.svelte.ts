import type { ApiClient } from '../api/client';
import { toApiError, type ApiError } from '../api/problem';
import type { ApplyResult, HistoryResult, Operation } from '../api/types';
import { announcer } from '../shell/announcer.svelte';
import { notices } from '../shell/noticeList.svelte';
import { describeConflict, isConflict, type Conflict } from '../state/conflicts';
import type { StateStore } from '../state/store.svelte';

export interface Failed {
  error: ApiError;
  /** What changed meanwhile, when that is why the server refused the change. */
  conflict: Conflict | null;
}

export type Outcome<T> = { result: T } | Failed;

/**
 * Sends the changes of the person to the server, one at a time and each for the version of the deck that the person saw (FR-AGT-430, FR-AGT-433). The app never changes what it
 * shows of the deck on its own: the state of the server comes back after each change, and after a refused one too.
 */
export class DeckEditor {
  isSending = $state(false);
  /** The last change that was refused because the deck had changed. It stays until the person closes it. */
  conflict = $state.raw<Conflict | null>(null);

  constructor(
    private readonly workspace: string,
    private readonly api: Pick<ApiClient, 'apply' | 'history' | 'restore' | 'changes'>,
    private readonly store: Pick<StateStore, 'current' | 'reload'>,
  ) {}

  /** Makes a change and gives a failure back, for a form that shows it itself. */
  async attempt(what: string, version: number, operations: readonly Operation[]): Promise<Outcome<ApplyResult>> {
    return this.send(what, version, () => this.api.apply(this.workspace, version, operations));
  }

  /** Makes a change that no form belongs to. Gives null when it did not happen, and then the page says why. */
  async change(what: string, version: number, operations: readonly Operation[], said: string): Promise<ApplyResult | null> {
    return this.show(what, said, await this.attempt(what, version, operations));
  }

  async history(what: string, direction: 'undo' | 'redo', version: number, steps: number, said: string): Promise<HistoryResult | null> {
    return this.show(what, said, await this.send(what, version, () => this.api.history(this.workspace, direction, version, steps)));
  }

  async restore(what: string, snapshot: number, version: number, said: string): Promise<HistoryResult | null> {
    return this.show(what, said, await this.send(what, version, () => this.api.restore(this.workspace, snapshot, version)));
  }

  private async send<T extends { versionAfter: number }>(what: string, version: number, call: () => Promise<T>): Promise<Outcome<T>> {
    this.isSending = true;
    this.conflict = null;
    try {
      const result = await call();
      // The next change is made for the deck with this one in it, and the stream may be slower than the person.
      if ((this.store.current?.workspace.version ?? 0) < result.versionAfter) await this.store.reload().catch(() => undefined);
      return { result };
    } catch (thrown) {
      const error = toApiError(thrown);
      if (!isConflict(error)) return { error, conflict: null };
      const [conflict] = await Promise.all([describeConflict(this.api, this.workspace, what, version, error), this.store.reload().catch(() => undefined)]);
      return { error, conflict };
    } finally {
      this.isSending = false;
    }
  }

  private show<T>(what: string, said: string, outcome: Outcome<T>): T | null {
    if ('result' in outcome) {
      announcer.say(said);
      return outcome.result;
    }
    if (outcome.conflict === null) notices.add(what, outcome.error);
    else this.conflict = outcome.conflict;
    return null;
  }
}
