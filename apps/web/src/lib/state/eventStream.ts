import { ApiError, isAbort, toApiError } from '../api/problem';
import type { AgentUiState } from '../api/types';
import type { PatchOperation } from './patch';
import { readEvents } from './sse';

export type ConnectionState =
  | { name: 'connecting' }
  | { name: 'live' }
  /** The connection is gone; the next attempt is at `retryAt` (milliseconds since 1970). */
  | { name: 'lost'; error: ApiError; retryAt: number }
  /** There is nothing to come back to: the workspace is gone or the person is signed out. */
  | { name: 'ended'; error: ApiError };

export interface WorkspaceEvents {
  snapshot(state: AgentUiState): void;
  patch(patch: PatchOperation[]): void;
  connection(state: ConnectionState): void;
}

export interface Timers {
  now(): number;
  random(): number;
  set(callback: () => void, delay: number): unknown;
  clear(timer: unknown): void;
}

const browserTimers: Timers = {
  now: () => Date.now(),
  random: () => Math.random(),
  set: (callback, delay) => setTimeout(callback, delay),
  clear: (timer) => clearTimeout(timer as ReturnType<typeof setTimeout>),
};

const FIRST_DELAY = 500;
const LAST_DELAY = 30_000;
/** The server says something every 15 seconds. Three times nothing is a dead connection that nobody closed. */
const SILENCE = 45_000;

/**
 * Follows the changes and the state of a workspace (FR-AGT-363, FR-AGT-415). After a lost connection it comes back with the number of the last event, and the server sends
 * what was missed, or the whole state when it no longer has it.
 */
export class EventStream {
  private last: number | null = null;
  private failures = 0;
  private stopped = false;
  private request: AbortController | null = null;
  private wake: (() => void) | null = null;

  constructor(
    private readonly open: (after: number | null, signal: AbortSignal) => Promise<Response>,
    private readonly events: WorkspaceEvents,
    private readonly timers: Timers = browserTimers,
  ) {}

  /** Runs until `stop`. */
  async run(): Promise<void> {
    while (!this.stopped) {
      let error: unknown;
      if (this.failures === 0) this.events.connection({ name: 'connecting' });
      try {
        await this.follow();
        error = new ApiError('The server ended the connection.');
      } catch (thrown) {
        error = thrown;
      }
      if (this.stopped) return;
      const failure = isAbort(error) ? new ApiError('The connection to the server is lost.') : toApiError(error);
      if (failure.status === 401 || failure.status === 404) {
        this.events.connection({ name: 'ended', error: failure });
        return;
      }
      const delay = Math.max(this.nextDelay(), (failure.retryAfter ?? 0) * 1000);
      this.events.connection({ name: 'lost', error: failure, retryAt: this.timers.now() + delay });
      await this.sleep(delay);
    }
  }

  /** Tries again at once, for example when the computer is online again. */
  retry(): void {
    this.wake?.();
  }

  stop(): void {
    this.stopped = true;
    this.request?.abort();
    this.wake?.();
  }

  private async follow(): Promise<void> {
    const request = new AbortController();
    this.request = request;
    let watch = this.timers.set(() => request.abort(), SILENCE);
    const heard = () => {
      this.timers.clear(watch);
      watch = this.timers.set(() => request.abort(), SILENCE);
    };
    try {
      const response = await this.open(this.last, request.signal);
      if (response.body === null) throw new ApiError('The server sent no events.');
      let isLive = false;
      const live = () => {
        heard();
        if (isLive) return;
        isLive = true;
        this.failures = 0;
        this.events.connection({ name: 'live' });
      };
      for await (const event of readEvents(response.body, live)) {
        this.take(event.data);
        const id = Number(event.id);
        if (event.id !== null && Number.isSafeInteger(id)) this.last = id;
      }
    } finally {
      this.timers.clear(watch);
      this.request = null;
    }
  }

  private take(data: string): void {
    const event = JSON.parse(data) as { state?: AgentUiState; patch?: PatchOperation[] };
    if (event.state !== undefined) this.events.snapshot(event.state);
    else if (event.patch !== undefined) this.events.patch(event.patch);
  }

  private nextDelay(): number {
    const delay = Math.min(LAST_DELAY, FIRST_DELAY * 2 ** this.failures++);
    return delay / 2 + (delay / 2) * this.timers.random();
  }

  private async sleep(delay: number): Promise<void> {
    await new Promise<void>((resolve) => {
      const timer = this.timers.set(resolve, delay);
      this.wake = () => {
        this.timers.clear(timer);
        resolve();
      };
    });
    this.wake = null;
  }
}
