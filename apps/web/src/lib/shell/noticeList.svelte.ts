import { isAbort, toApiError, type ApiError } from '../api/problem';

export interface Notice {
  id: number;
  /** What did not work, such as "The deck could not be renamed". */
  what: string;
  error: ApiError;
}

/** Failures that belong to no other place on the page. They stay until the person closes them, so nothing fails in silence (FR-AGT-415). */
class Notices {
  list = $state.raw<Notice[]>([]);
  private next = 1;

  add(what: string, thrown: unknown): void {
    if (isAbort(thrown)) return;
    const error = toApiError(thrown);
    // The page for signing in says it already.
    if (error.status === 401) return;
    // The same failure again, such as that of each picture of a deck, is one notice.
    const others = this.list.filter((notice) => notice.what !== what || notice.error.code !== error.code);
    this.list = [...others, { id: this.next++, what, error }].slice(-4);
  }

  remove(id: number): void {
    this.list = this.list.filter((notice) => notice.id !== id);
  }

  clear(): void {
    this.list = [];
  }
}

export const notices = new Notices();
