import type { Ref, SlideSummary } from '../api/types';

/** The slides of the full-screen view: without the hidden ones, apart from the slide where the person began. */
export const shownSlides = (slides: readonly SlideSummary[], start: Ref): SlideSummary[] => slides.filter((slide) => !slide.hidden || slide.ref === start);

/**
 * The slide that a key leads to, or null when the key is for something else. A number past an end stays at the end, so nothing goes on by itself.
 * @param isRtl Where the text runs from right to left, the next slide is on the left.
 */
export function targetOf(key: string, at: number, count: number, isRtl: boolean): number | null {
  const by: Record<string, number> = { ArrowRight: isRtl ? -1 : 1, ArrowLeft: isRtl ? 1 : -1, ArrowDown: 1, ArrowUp: -1, PageDown: 1, PageUp: -1, ' ': 1, Enter: 1, Backspace: -1, Home: -count, End: count };
  const step = by[key];
  return step === undefined ? null : Math.min(count - 1, Math.max(0, at + step));
}
