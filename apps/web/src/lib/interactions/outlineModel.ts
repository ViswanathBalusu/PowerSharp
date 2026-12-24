import type { Outline, OutlineBullet, OutlineColumn, OutlineSlide } from '../api/types';
import type { MessageKey } from '../i18n/t';

// Edits an outline before it is built (FR-AGT-138, FR-AGT-434). A slide keeps everything that the review does not show, such as its chart and its picture.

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

/** Puts a slide before or after another one, in the section of that one. Returns whether anything moved. */
export function placeSlide(draft: Draft, key: number, target: number, isAfter: boolean): boolean {
  const from = draft.find((group) => group.slides.some((item) => item.key === key));
  const to = draft.find((group) => group.slides.some((item) => item.key === target));
  if (from === undefined || to === undefined || key === target) return false;
  const before = order(draft).join();
  const [item] = from.slides.splice(from.slides.findIndex((slide) => slide.key === key), 1);
  to.slides.splice(to.slides.findIndex((slide) => slide.key === target) + (isAfter ? 1 : 0), 0, item!);
  return from !== to || order(draft).join() !== before;
}

/** The keys of all slides, from the first to the last. */
export const order = (draft: Draft): number[] => draft.flatMap((group) => group.slides.map((item) => item.key));

/** Adds a slide with room for points after another one, and returns its key. */
export function addSlide(draft: Draft, after: number): number {
  const key = Math.max(-1, ...order(draft)) + 1;
  const group = draft.find((candidate) => candidate.slides.some((item) => item.key === after)) ?? draft.at(-1);
  if (group === undefined) return -1;
  const at = group.slides.findIndex((item) => item.key === after);
  group.slides.splice(at < 0 ? group.slides.length : at + 1, 0, { key, slide: { kind: 'bullets', bullets: [] } });
  return key;
}

/** Sets a text of a slide or a column. An empty one is left out, so the builder does not make an empty title of it. */
export function setText(owner: Record<string, unknown>, member: string, text: string): void {
  if (text.trim() === '') delete owner[member];
  else owner[member] = text;
}

export function removeSlide(draft: Draft, key: number): void {
  for (const group of draft) group.slides = group.slides.filter((item) => item.key !== key);
}

/** The lists of bullets that a slide has, with the heading of each column. */
export function bulletLists(slide: OutlineSlide): { heading: string | null; owner: OutlineSlide | OutlineColumn }[] {
  const lists: ReturnType<typeof bulletLists> = [];
  if (slide.bullets !== undefined || slide.kind === 'bullets') lists.push({ heading: null, owner: slide });
  for (const column of columnsOf(slide)) if (column.bullets !== undefined) lists.push({ heading: column.heading ?? null, owner: column });
  return lists;
}

export const columnsOf = (slide: OutlineSlide): OutlineColumn[] => [slide.left, slide.right].filter((column) => column !== null && column !== undefined);

/** The kinds of slides (spec 38 section 9), in the order in which they are offered. */
export const KINDS = {
  title: 'kind.title',
  section: 'kind.section',
  bullets: 'kind.bullets',
  twoColumn: 'kind.twoColumn',
  comparison: 'kind.comparison',
  picture: 'kind.picture',
  chart: 'kind.chart',
  table: 'kind.table',
  quote: 'kind.quote',
  blank: 'kind.blank',
  closing: 'kind.closing',
} as const satisfies Record<string, MessageKey>;

export type Kind = keyof typeof KINDS;

const isKind = (name: string): name is Kind => Object.hasOwn(KINDS, name);

/** The kind of a slide, or null when the builder judges it from the content. */
export const kindOf = (slide: OutlineSlide): Kind | null => (typeof slide.kind === 'string' && isKind(slide.kind) ? slide.kind : null);

/** The kinds that a slide can become. A picture, a chart or a table needs its content, and this review has no way to make one. */
export function kindsFor(slide: OutlineSlide): Kind[] {
  const needs: Partial<Record<Kind, unknown>> = { picture: slide['image'], chart: slide['chart'], table: slide['table'] };
  return (Object.keys(KINDS) as Kind[]).filter((kind) => kind === slide.kind || !Object.hasOwn(needs, kind) || (needs[kind] !== null && needs[kind] !== undefined));
}

/** Changes the kind. Points go along into columns and back, and nothing that the slide has is dropped. */
export function setKind(slide: OutlineSlide, kind: Kind | null): void {
  if (kind === 'twoColumn' || kind === 'comparison') {
    if (columnsOf(slide).length === 0) {
      slide.left = { bullets: slide.bullets ?? [] };
      slide.right = { bullets: [] };
      delete slide.bullets;
    }
  } else if (kind === 'bullets') {
    const columns = columnsOf(slide);
    // A column with a picture or a body has no place in a list, so such a slide keeps its columns.
    if (columns.length > 0 && columns.every((column) => empty(column['image']) && empty(column['body']))) {
      const points = columns.flatMap(({ heading, bullets = [] }) => (empty(heading) ? bullets : [{ text: heading!, ...(bullets.length === 0 ? {} : { items: bullets }) }]));
      slide.bullets = [...(slide.bullets ?? []), ...points];
      delete slide.left;
      delete slide.right;
    }
  }
  slide.kind = kind;
}

const empty = (value: unknown): boolean => value === undefined || value === null || value === '';

/** Whether a slide shows a line below its title. */
export const hasSubtitle = (slide: OutlineSlide): boolean => slide.kind === 'title' || slide.kind === 'section' || !empty(slide['subtitle']);

/** The bullets as lines of text, with two spaces for each level below. */
export function bulletsToText(bullets: readonly OutlineBullet[] = [], level = 0): string {
  return bullets
    .flatMap((bullet) => ['  '.repeat(level) + bullet.text.replace(/\s*\n\s*/g, ' '), ...((bullet.items?.length ?? 0) > 0 ? [bulletsToText(bullet.items, level + 1)] : [])])
    .join('\n');
}

/** The builder has nine levels, and puts what is deeper on the last one. */
export const LEVELS = 9;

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
    if (level.last !== null && indent > level.indent && open.length < LEVELS) {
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
