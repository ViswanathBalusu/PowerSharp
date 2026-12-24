// What to tell a person whose change was refused, because the deck was changed meanwhile: in another tab, on another device or by the agent (FR-AGT-433).
import type { ApiClient } from '../api/client';
import { ApiError } from '../api/problem';
import type { Change } from '../api/types';

/** The code for a change that was made for another version of the deck. */
const STALE = 'PSA3801';
/** So many changes are named; of more there is the number. */
const MOST = 5;

export interface Conflict {
  /** What did not happen, such as "The slide was not moved". */
  what: string;
  error: ApiError;
  /** What happened to the deck meanwhile, the newest first, or null when that could not be loaded. */
  changes: Change[] | null;
  more: number;
}

export const isConflict = (error: unknown): error is ApiError => error instanceof ApiError && error.code === STALE;

/** The changes after a version. An undo is no change of its own, so the list can be empty. */
export const changesSince = (changes: readonly Change[], version: number): Change[] => changes.filter((change) => change.versionAfter > version);

/** Finds out what changed since the version that the refused change was made for. */
export async function describeConflict(api: Pick<ApiClient, 'changes'>, workspace: string, what: string, version: number, error: ApiError): Promise<Conflict> {
  try {
    const { changes } = await api.changes(workspace, 0, 50);
    const since = changesSince(changes, version);
    return { what, error, changes: since.slice(0, MOST), more: Math.max(0, since.length - MOST) };
  } catch {
    // The refusal has to be shown even so.
    return { what, error, changes: null, more: 0 };
  }
}
