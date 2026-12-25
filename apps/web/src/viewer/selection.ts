import type { Ref } from '../lib/api/types';
import type { ModelContext } from './protocol/messages';
import { selectionText } from './selectionRequests.v1';

/** What a person points at: a slide, and elements on it. */
export interface Selection {
  deck: string;
  slide: Ref;
  elements: readonly Ref[];
}

/** The most elements that are told. Nobody points at more one by one. */
const MOST_ELEMENTS = 100;

/** The selection as the model gets it: the refs, and one line of text. */
export function toModelContext(selection: Selection | null): ModelContext {
  if (selection === null) return { content: [], structuredContent: {} };
  const { deck, slide } = selection;
  const elements = selection.elements.slice(0, MOST_ELEMENTS);
  return { content: [{ type: 'text', text: selectionText(deck, slide, elements) }], structuredContent: { deck, slide, elements } };
}

const keyOf = (selection: Selection | null): string => JSON.stringify(toModelContext(selection).structuredContent);

/**
 * Tells the model what a person has selected (FR-AGT-333). Nothing is told before the first selection of a person; each message takes the place of the last one, and an empty one takes the
 * selection back. One message is on the way at a time, and of those that wait only the newest is sent.
 */
export class SelectionReporter {
  private told = keyOf(null);
  private next: Selection | null = null;
  private isSending = false;

  constructor(
    private readonly send: (context: ModelContext) => Promise<void>,
    private readonly failed: (hasFailed: boolean) => void = () => undefined,
  ) {}

  /** A person selected something, or nothing any more. */
  report(selection: Selection | null): void {
    this.next = selection;
    if (!this.isSending) void this.run();
  }

  private async run(): Promise<void> {
    this.isSending = true;
    while (keyOf(this.next) !== this.told) {
      const { next } = this;
      this.told = keyOf(next);
      try {
        await this.send(toModelContext(next));
        this.failed(false);
      } catch {
        // The host does not take it. The next selection is another try.
        this.failed(true);
      }
    }
    this.isSending = false;
  }
}
