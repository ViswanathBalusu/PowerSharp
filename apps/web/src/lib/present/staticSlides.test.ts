import { describe, expect, it } from 'vitest';
import { stateOf } from '../testing/recordings';
import { shownSlides, targetOf } from './staticSlides';

describe('the full-screen view', () => {
  it('leaves hidden slides out, unless it begins with one', () => {
    const slides = stateOf(1).slides.map((slide, i) => ({ ...slide, hidden: i > 0 }));
    expect(shownSlides(slides, 'slide:256').map((slide) => slide.index)).toEqual([1]);
    expect(shownSlides(slides, 'slide:257').map((slide) => slide.index)).toEqual([1, 2]);
  });

  it('goes on and back with the keys, and stays at the ends', () => {
    const go = (key: string, at = 1, isRtl = false) => targetOf(key, at, 4, isRtl);
    expect(['ArrowRight', 'ArrowDown', 'PageDown', ' ', 'Enter'].map((key) => go(key))).toEqual([2, 2, 2, 2, 2]);
    expect(['ArrowLeft', 'ArrowUp', 'PageUp', 'Backspace'].map((key) => go(key))).toEqual([0, 0, 0, 0]);
    expect([go('Home', 3), go('End'), go('ArrowRight', 3), go('ArrowLeft', 0)]).toEqual([0, 3, 3, 0]);
    expect([go('ArrowRight', 1, true), go('ArrowLeft', 1, true), go('PageDown', 1, true)]).toEqual([0, 2, 2]);
    expect([go('Tab'), go('a'), go('Escape')]).toEqual([null, null, null]);
  });
});
