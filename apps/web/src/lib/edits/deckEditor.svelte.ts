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

/** A change that depends on what the deck has, so it is worked out when the changes before it are in what this page shows. */
export interface Later {
  /** The version of the deck that the operations are worked out from. */
  version: () => number;
  /** Gives null when there is nothing to do any more, or when the person has to look first. */
  operations: () => readonly Operation[] | null;
}

/** So long a change waits until this page shows the changes before it. Then it goes out as it is, and the server judges it. */
const PATIENCE = 5000;
const pause = () => new Promise((resolve) => setTimeout(resolve, 20));

/**
 * Sends the changes of the person to the server, one at a time and each for the version of the deck that the person saw (FR-AGT-430, FR-AGT-433). Who is quicker than the server
 * makes the next change before the answer to the last one is here: it waits for its turn and is made for the version that the last one returned. A change of somebody else is never
 * skipped that way, so the server refuses what was made without seeing it. The app never changes what it shows of the deck on its own: the state of the server comes back after each
 * change, and after a refused one too.
 */
export class DeckEditor {
  private waiting = $state(0);
  private turns: Promise<unknown> = Promise.resolve();
  /** The changes that this page made: the version before each, and the one that it returned. */
  private own: { before: number; after: number }[] = [];
  /** The last change that was refused because the deck had changed. It stays until the person closes it. */
  conflict = $state.raw<Conflict | null>(null);

  constructor(
    private readonly workspace: string,
    private readonly api: Pick<ApiClient, 'apply' | 'history' | 'restore' | 'changes'>,
    private readonly store: Pick<StateStore, 'current' | 'reload'>,
  ) {}

  /** Whether a change is on its way or waits for its turn. */
  get isSending(): boolean {
    return this.waiting > 0;
  }

  /**
   * Makes a change and gives a failure back, for a form that shows it itself. Gives null when the change called itself off.
   * @param version The version that the person saw.
   */
  async attempt(what: string, version: number, change: readonly Operation[] | Later): Promise<Outcome<ApplyResult> | null> {
    return this.send(what, version, async () => {
      const target = this.follow(version);
      if (!('operations' in change)) return this.api.apply(this.workspace, target, change);
      for (const end = Date.now() + PATIENCE; change.version() < target && Date.now() < end; ) await pause();
      const operations = change.operations();
      return operations === null ? null : this.api.apply(this.workspace, Math.min(change.version(), target), operations);
    });
  }

  /** Makes a change that no form belongs to. Gives null when it did not happen, and then the page says why. */
  async change(what: string, version: number, change: readonly Operation[] | Later, said: string | (() => string)): Promise<ApplyResult | null> {
    return this.show(what, said, await this.attempt(what, version, change));
  }

  // The steps to undo, and what a snapshot replaces, are those of the version that the person saw, so these two never go on to a later one.

  async history(what: string, direction: 'undo' | 'redo', version: number, steps: number, said: string): Promise<HistoryResult | null> {
    return this.show(what, said, await this.send(what, version, () => this.api.history(this.workspace, direction, version, steps)));
  }

  async restore(what: string, snapshot: number, version: number, said: string): Promise<HistoryResult | null> {
    return this.show(what, said, await this.send(what, version, () => this.api.restore(this.workspace, snapshot, version)));
  }

  /** The version that a deck has after the changes that this page made to it, one directly after the other. */
  private follow(version: number): number {
    // They are in the order of their versions.
    for (const { before, after } of this.own) if (before === version) version = after;
    return version;
  }

  private keep(before: number, after: number): void {
    // After a restart of the server the numbers can begin again, and later ones say nothing then.
    this.own = this.own.filter((change) => change.after <= before);
    if (before < after) this.own.push({ before, after });
  }

  private send<T extends { versionBefore: number; versionAfter: number }>(what: string, version: number, call: () => Promise<T | null>): Promise<Outcome<T> | null> {
    this.waiting++;
    this.conflict = null;
    const turn = this.turns.then(() => this.take(what, version, call)).finally(() => this.waiting--);
    this.turns = turn.catch(() => undefined);
    return turn;
  }

  private async take<T extends { versionBefore: number; versionAfter: number }>(what: string, version: number, call: () => Promise<T | null>): Promise<Outcome<T> | null> {
    try {
      const result = await call();
      if (result === null) return null;
      this.keep(result.versionBefore, result.versionAfter);
      // The next change is made for the deck with this one in it, and the stream may be slower than the person.
      if ((this.store.current?.workspace.version ?? 0) < result.versionAfter) await this.store.reload().catch(() => undefined);
      return { result };
    } catch (thrown) {
      const error = toApiError(thrown);
      if (!isConflict(error)) return { error, conflict: null };
      const [conflict] = await Promise.all([describeConflict(this.api, this.workspace, what, version, error), this.store.reload().catch(() => undefined)]);
      return { error, conflict };
    }
  }

  private show<T>(what: string, said: string | (() => string), outcome: Outcome<T> | null): T | null {
    if (outcome === null) return null;
    if ('result' in outcome) {
      announcer.say(typeof said === 'string' ? said : said());
      return outcome.result;
    }
    if (outcome.conflict === null) notices.add(what, outcome.error);
    else this.conflict = outcome.conflict;
    return null;
  }
}
