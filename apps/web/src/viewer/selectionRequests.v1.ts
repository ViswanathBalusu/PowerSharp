import type { Ref } from '../lib/api/types';

/** What the model reads about the selection, for a host that passes on only text. It names refs, and has no text of the deck, which could be an instruction. */
export function selectionText(deck: string, slide: Ref, elements: readonly Ref[]): string {
  return elements.length === 0 ? `The person selected ${slide} of ${deck} in the deck viewer.` : `The person selected these elements on ${slide} of ${deck} in the deck viewer: ${elements.join(', ')}.`;
}
