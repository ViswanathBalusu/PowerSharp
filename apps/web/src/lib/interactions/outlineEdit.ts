import type { Outline, OutlineBullet, OutlineSlide } from '../api/types';

// Edits an outline before it is built. A slide keeps everything that the review does not show, such as its chart, its notes and its picture (FR-AGT-138).

/** A slide of the review. The key stays with it while it moves. */
export interface DraftSlide {
  key: number;
  slide: OutlineSlide;
}

/** The slides that belong together: a section, or those before the first section. */
export interface DraftGroup {
  /** The name of the section, or null for the slides outside of sections. */
  name: string | null;
  slides: DraftSlide[];
}

export type Draft = DraftGroup[];

export function toDraft(outline: Outline): Draft {
  let key = 0;
  const copy = structuredClone(outline);
  const group = (name: string | null, slides: OutlineSlide[] = []): DraftGroup => ({ name, slides: slides.map((slide) => ({ key: key++, slide })) });
  const groups = (copy.sections ?? []).map((section) => group(section.name, section.slides));
  return copy.slides !== undefined || groups.length === 0 ? [group(null, copy.slides), ...groups] : groups;
}

/** The outline with the slides of a draft. Members that it did not have stay away. */
export function fromDraft(outline: Outline, draft: Draft): Outline {
  const { slides: _slides, sections: _sections, ...rest } = outline;
  const loose = draft.find((group) => group.name === null);
  const sections = draft.flatMap((group) => (group.name === null ? [] : [{ name: group.name, slides: group.slides.map((item) => item.slide) }]));
  return structuredClone({
    ...rest,
    ...(loose === undefined ? {} : { slides: loose.slides.map((item) => item.slide) }),
    ...(outline.sections === undefined ? {} : { sections }),
  });
}

export const slideCount = (draft: Draft): number => draft.reduce((sum, group) => sum + group.slides.length, 0);

/** Moves a slide one place, over the border of a section too. Returns whether it moved. */
export function moveSlide(draft: Draft, key: number, direction: 1 | -1): boolean {
  const at = draft.findIndex((group) => group.slides.some((item) => item.key === key));
  const group = draft[at];
  if (group === undefined) return false;
  const index = group.slides.findIndex((item) => item.key === key);
  const target = index + direction;
  if (target >= 0 && target < group.slides.length) {
    const [item] = group.slides.splice(index, 1);
    group.slides.splice(target, 0, item!);
    return true;
  }
  const neighbour = draft[at + direction];
  if (neighbour === undefined) return false;
  const [item] = group.slides.splice(index, 1);
  neighbour.slides.splice(direction > 0 ? 0 : neighbour.slides.length, 0, item!);
  return true;
}

export function removeSlide(draft: Draft, key: number): void {
  for (const group of draft) group.slides = group.slides.filter((item) => item.key !== key);
}

/** The lists of bullets that a slide has, with the heading of each column. */
export function bulletLists(slide: OutlineSlide): { heading: string | null; owner: { bullets?: OutlineBullet[] } }[] {
  const lists = [];
  if (slide.bullets !== undefined || slide.kind === 'bullets') lists.push({ heading: null, owner: slide });
  for (const column of [slide.left, slide.right]) if (column?.bullets !== undefined) lists.push({ heading: column.heading ?? null, owner: column });
  return lists;
}

const KINDS: Record<string, string> = {
  title: 'Title',
  section: 'Section',
  bullets: 'Bullets',
  twoColumn: 'Two columns',
  comparison: 'Comparison',
  picture: 'Picture',
  chart: 'Chart',
  table: 'Table',
  quote: 'Quote',
  blank: 'Blank',
  closing: 'Closing',
};

export const kindName = (slide: OutlineSlide): string => KINDS[slide.kind ?? ''] ?? 'Slide';

/** The bullets as lines of text, with two spaces for each level below. */
export function bulletsToText(bullets: readonly OutlineBullet[] = [], level = 0): string {
  return bullets
    .flatMap((bullet) => ['  '.repeat(level) + bullet.text.replace(/\s*\n\s*/g, ' '), ...((bullet.items?.length ?? 0) > 0 ? [bulletsToText(bullet.items, level + 1)] : [])])
    .join('\n');
}

/** The bullets in lines of text: a line that is further in than the one before is below it. Empty lines and marks such as "- " are dropped. */
export function textToBullets(text: string): OutlineBullet[] {
  const roots: OutlineBullet[] = [];
  const open: { indent: number; items: OutlineBullet[]; last: OutlineBullet | null }[] = [{ indent: 0, items: roots, last: null }];
  for (const line of text.split('\n')) {
    const words = line.trim().replace(/^[-*•]\s+/, '');
    if (words === '') continue;
    const indent = /^\s*/.exec(line)![0].replaceAll('\t', '  ').length;
    while (open.length > 1 && indent < open.at(-1)!.indent) open.pop();
    const level = open.at(-1)!;
    const bullet: OutlineBullet = { text: words };
    if (level.last !== null && indent > level.indent) {
      const items = (level.last.items ??= []);
      items.push(bullet);
      open.push({ indent, items, last: bullet });
    } else {
      level.items.push(bullet);
      level.last = bullet;
    }
  }
  return roots;
}
