// What screen readers hear without a move of the focus. Announcements are polite, and a text that streams in is given in whole sentences with a pause between them, so that
// a long answer does not flood its reader (FR-AGT-420).

export interface Clock {
  set(callback: () => void, delay: number): unknown;
  clear(timer: unknown): void;
}

const browserClock: Clock = { set: (callback, delay) => setTimeout(callback, delay), clear: (timer) => clearTimeout(timer as ReturnType<typeof setTimeout>) };

export const PAUSE = 4_000;

export class Announcer {
  /** The text in the live region. */
  text = $state('');

  private pending = '';
  private timer: unknown = null;

  constructor(private readonly clock: Clock = browserClock) {}

  /** Says something soon, after what is waiting. */
  say(text: string): void {
    this.pending = this.pending === '' ? text : `${this.pending.trimEnd()} ${text}`;
    if (this.timer !== null) return;
    this.flush(true);
  }

  /** Adds a piece of a text that streams in. */
  stream(delta: string): void {
    this.pending += delta;
    if (this.timer === null) this.wait();
  }

  private wait(): void {
    this.timer = this.clock.set(() => {
      this.timer = null;
      this.flush(false);
    }, PAUSE);
  }

  private flush(isWhole: boolean): void {
    // Up to the end of the last sentence; what is left waits for its rest. A text without an end is said after one more pause.
    const end = isWhole || /[.!?:]$/.test(this.pending) ? this.pending.length : Math.max(0, ...[...this.pending.matchAll(/[.!?:]\s|\n/g)].map((mark) => mark.index + mark[0].length));
    const cut = end > 0 ? end : this.pending.length > 0 && this.hasWaited ? this.pending.length : 0;
    this.hasWaited = this.pending.length > 0 && cut === 0;
    if (cut > 0) {
      this.text = this.pending.slice(0, cut).trim();
      this.pending = this.pending.slice(cut);
    }
    if (cut > 0 || this.pending !== '') this.wait();
  }

  private hasWaited = false;
}

/** The announcer of the page. */
export const announcer = new Announcer();
