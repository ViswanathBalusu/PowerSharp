import { describe, expect, it } from 'vitest';
import type { Outline } from '../api/types';
import responseSchema from '../schemas/outline-review-response.schema.json';
import { addSlide, bulletLists, bulletsToText, fromDraft, hasSubtitle, kindsFor, LEVELS, moveSlide, order, placeSlide, removeSlide, setKind, setText, slideCount, textToBullets, toDraft } from './outlineModel';
import { validate } from './schema';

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

  it('puts a dragged slide beside another one, in its section', () => {
    const draft = toDraft(outline);
    const [a, b, c, d] = order(draft) as [number, number, number, number];
    expect(placeSlide(draft, a, c, true)).toBe(true);
    expect(titles(draft)).toEqual(['B', 'CA', 'D']);
    // The end of one section and the beginning of the next are two places.
    expect(placeSlide(draft, a, d, false)).toBe(true);
    expect(titles(draft)).toEqual(['B', 'C', 'AD']);
    expect(placeSlide(draft, a, d, false)).toBe(false);
    expect(placeSlide(draft, a, a, true)).toBe(false);
    expect(placeSlide(draft, 99, a, true)).toBe(false);
    expect(placeSlide(draft, b, d, true)).toBe(true);
    expect(titles(draft)).toEqual(['', 'C', 'ADB']);
  });

  it('adds slides that have keys of their own', () => {
    const draft = toDraft(outline);
    const first = addSlide(draft, order(draft)[0]!);
    const second = addSlide(draft, 99);
    expect(new Set(order(draft)).size).toBe(6);
    expect(order(draft).indexOf(first)).toBe(1);
    expect(order(draft).at(-1)).toBe(second);
    expect(fromDraft(outline, draft).slides?.[1]).toEqual({ kind: 'bullets', bullets: [] });
  });

  it('leaves out texts that are empty', () => {
    const slide = { kind: 'title', title: 'A', subtitle: 'b' };
    setText(slide, 'subtitle', ' ');
    setText(slide, 'title', 'C');
    expect(slide).toEqual({ kind: 'title', title: 'C' });
    expect([hasSubtitle(slide), hasSubtitle({ kind: 'bullets' }), hasSubtitle({ kind: 'bullets', subtitle: 'x' })]).toEqual([true, false, true]);
  });

  it('offers only kinds that the slide has content for', () => {
    expect(kindsFor({ kind: 'bullets' })).toEqual(['title', 'section', 'bullets', 'twoColumn', 'comparison', 'quote', 'blank', 'closing']);
    expect(kindsFor({ kind: 'bullets', chart: { type: 'pie' }, table: null })).toContain('chart');
    // What the model said stays possible, even without the content.
    expect(kindsFor({ kind: 'table' })).toContain('table');
  });

  it('takes the points along when the kind changes', () => {
    const slide = structuredClone(outline.sections![0]!.slides![0]!);
    setKind(slide, 'twoColumn');
    expect(slide).toEqual({ kind: 'twoColumn', title: 'C', left: { bullets: [{ text: 'c1', items: [{ text: 'c2' }] }] }, right: { bullets: [] } });
    slide.left!.heading = 'L';
    setKind(slide, 'bullets');
    expect(slide).toEqual({ kind: 'bullets', title: 'C', bullets: [{ text: 'L', items: [{ text: 'c1', items: [{ text: 'c2' }] }] }] });
    const columns = structuredClone(outline.sections![1]!.slides![0]!);
    setKind(columns, 'bullets');
    // The body of a column has no place in a list.
    expect(columns.right).toEqual({ body: 'r' });
  });

  it('has no more levels than the builder', () => {
    const deep = textToBullets(Array.from({ length: 12 }, (_, i) => ' '.repeat(i) + i).join('\n'));
    let levels = 0;
    for (let at: { items?: typeof deep }[] | undefined = deep; at !== undefined && at.length > 0; at = at.at(-1)!.items) levels++;
    expect(levels).toBe(LEVELS);
  });

  it('keeps the form that the server takes after every edit', () => {
    const draft = toDraft(outline);
    const send = () => validate({ approved: true, editedArgs: { outline: fromDraft(outline, draft) } }, responseSchema);
    const key = addSlide(draft, order(draft)[0]!);
    const { slide } = draft[0]!.slides[1]!;
    for (const kind of [...kindsFor(slide), null]) {
      setKind(slide, kind);
      setText(slide, 'notes', 'Say hello');
      expect(send()).toEqual([]);
    }
    placeSlide(draft, key, order(draft).at(-1)!, true);
    removeSlide(draft, order(draft)[0]!);
    expect(send()).toEqual([]);
    slide['speed'] = 1;
    expect(send()).not.toEqual([]);
  });
});
