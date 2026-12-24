import { describe, expect, it } from 'vitest';
import type { Outline } from '../api/types';
import { bulletLists, bulletsToText, fromDraft, moveSlide, removeSlide, slideCount, textToBullets, toDraft } from './outlineEdit';

const outline: Outline = {
  title: 'Plan',
  theme: 'dark',
  slides: [
    { kind: 'title', title: 'A', notes: 'Say hello' },
    { kind: 'chart', title: 'B', chart: { type: 'pie' } },
  ],
  sections: [
    { name: 'One', slides: [{ kind: 'bullets', title: 'C', bullets: [{ text: 'c1', items: [{ text: 'c2' }] }] }] },
    { name: 'Two', slides: [{ kind: 'twoColumn', title: 'D', left: { heading: 'L', bullets: [{ text: 'l' }] }, right: { body: 'r' } }] },
  ],
};
const titles = (draft: ReturnType<typeof toDraft>) => draft.map((group) => group.slides.map((item) => item.slide.title).join(''));

describe('an outline', () => {
  it('comes back as it was when nothing is edited', () => {
    expect(fromDraft(outline, toDraft(outline))).toEqual(outline);
    expect(fromDraft({}, toDraft({}))).toEqual({ slides: [] });
    const onlySections = { sections: outline.sections };
    expect(fromDraft(onlySections, toDraft(onlySections))).toEqual(onlySections);
  });

  it('keeps what the review does not show, and the original', () => {
    const draft = toDraft(outline);
    draft[0]!.slides[1]!.slide.title = 'Changed';
    const edited = fromDraft(outline, draft);
    expect(edited.slides?.[1]).toEqual({ kind: 'chart', title: 'Changed', chart: { type: 'pie' } });
    expect(outline.slides?.[1]?.title).toBe('B');
  });

  it('moves slides within a group and over its border', () => {
    const draft = toDraft(outline);
    const b = draft[0]!.slides[1]!.key;
    expect(moveSlide(draft, b, 1)).toBe(true);
    expect(titles(draft)).toEqual(['A', 'BC', 'D']);
    moveSlide(draft, b, 1);
    moveSlide(draft, b, 1);
    moveSlide(draft, b, 1);
    expect(titles(draft)).toEqual(['A', 'C', 'DB']);
    expect(moveSlide(draft, b, 1)).toBe(false);
    moveSlide(draft, b, -1);
    expect(titles(draft)).toEqual(['A', 'C', 'BD']);
    expect(moveSlide(draft, draft[0]!.slides[0]!.key, -1)).toBe(false);
    expect(moveSlide(draft, 99, 1)).toBe(false);
  });

  it('removes slides', () => {
    const draft = toDraft(outline);
    removeSlide(draft, draft[1]!.slides[0]!.key);
    expect(titles(draft)).toEqual(['AB', '', 'D']);
    expect(slideCount(draft)).toBe(3);
  });

  it('finds the bullets of a slide', () => {
    const lists = [...outline.slides!, ...outline.sections!.flatMap((section) => section.slides!)].map((slide) => bulletLists(slide).map((list) => list.heading));
    expect(lists).toEqual([[], [], [null], ['L']]);
  });

  it('writes bullets as lines and reads them again', () => {
    const bullets = [{ text: 'a', items: [{ text: 'b', items: [{ text: 'c' }] }, { text: 'd' }] }, { text: 'e' }];
    expect(bulletsToText(bullets)).toBe('a\n  b\n    c\n  d\ne');
    expect(textToBullets(bulletsToText(bullets))).toEqual(bullets);
    expect(textToBullets('  - a\n\n\t\tb\n   c\n* d')).toEqual([{ text: 'a', items: [{ text: 'b' }, { text: 'c' }] }, { text: 'd' }]);
    expect(textToBullets(' \n')).toEqual([]);
  });
});
