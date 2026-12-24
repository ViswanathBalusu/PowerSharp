/** What a person writes over something of the deck. It knows when the deck changed below it, so that nobody writes over a change that they did not see (FR-AGT-433). */
export class Draft<T> {
  value = $state() as T;
  private base = $state('');

  constructor(private readonly now: () => T) {
    this.value = now();
    this.base = JSON.stringify(this.value);
  }

  /** Whether the deck has something else than what the person began with. */
  readonly isStale = $derived.by(() => JSON.stringify(this.now()) !== this.base);

  /** Begins anew with what the deck has. */
  take(): void {
    this.value = this.now();
    this.base = JSON.stringify(this.value);
  }
}
