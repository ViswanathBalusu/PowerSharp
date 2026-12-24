// The batches that the quick edits send (FR-AGT-430). Each is made of operations of the document model, so the app can do nothing to a deck that an agent could not do as well.
import type { Operation, ParagraphNode, Ref, ShapeNode } from '../api/types';

/** Stands for a line break inside of a paragraph, because a field for text knows only the ends of paragraphs. */
export const LINE_BREAK = '\u23CE';

const textOf = (paragraph: ParagraphNode): string => paragraph.text ?? '';
const paragraphsOf = (shape: ShapeNode): ParagraphNode[] => shape.text?.paragraphs ?? [];

/** Whether an element has a text of its own that a person can edit. */
export const hasText = (shape: ShapeNode): boolean => paragraphsOf(shape).length > 0;

/** The text of an element for a field: a line for each paragraph. */
export const toField = (shape: ShapeNode): string => paragraphsOf(shape).map(textOf).join('\n').replaceAll('\v', LINE_BREAK);

interface Splice {
  start: number;
  /** Where the replaced text ended. */
  end: number;
  text: string;
}

const isInPair = (text: string, at: number): boolean => at > 0 && at < text.length && /[\uD800-\uDBFF]/.test(text[at - 1]!) && /[\uDC00-\uDFFF]/.test(text[at]!);

/** The one piece in which two texts differ, or null when they are the same. */
export function spliceOf(before: string, after: string): Splice | null {
  if (before === after) return null;
  const most = Math.min(before.length, after.length);
  let start = 0;
  while (start < most && before[start] === after[start]) start++;
  let tail = 0;
  while (tail < most - start && before[before.length - 1 - tail] === after[after.length - 1 - tail]) tail++;
  // A character of two units stays whole.
  if (isInPair(before, start) || isInPair(after, start)) start--;
  if (isInPair(before, before.length - tail) || isInPair(after, after.length - tail)) tail--;
  return { start, end: before.length - tail, text: after.slice(start, after.length - tail) };
}

// The new text goes behind the old one and takes its formatting, and then the old one goes. What lies around it keeps its own.
function replace(target: Ref, splice: Splice): Operation[] {
  const operations: Operation[] = [];
  if (splice.text !== '') operations.push({ op: 'insertText', target: `${target}@${splice.end}..${splice.end}`, text: splice.text });
  if (splice.end > splice.start) operations.push({ op: 'deleteText', target: `${target}@${splice.start}..${splice.end}` });
  return operations;
}

/** Whether a change cuts through a field or an equation, which are one piece each. Taking one out as a whole is fine. */
const cuts = (splice: Splice, tokens: readonly { range: [number, number] }[]): boolean =>
  tokens.some(({ range: [from, to] }) => (splice.start > from && splice.start < to) || (splice.end > from && splice.end < to));

const tokensOf = (paragraph: ParagraphNode) => [...(paragraph.fields ?? []), ...(paragraph.math ?? [])];

export type TextEdit = { operations: Operation[] } | { isRefused: 'token' };

/** What makes the text of an element the one of the field, with as little of the old text touched as possible, so that its formatting stays. */
export function editText(shape: ShapeNode, field: string): TextEdit {
  const paragraphs = paragraphsOf(shape);
  const hasBreaks = paragraphs.some((paragraph) => textOf(paragraph).includes('\v'));
  const text = field.replace(/\r\n?/g, '\n');
  const after = hasBreaks ? text.replaceAll(LINE_BREAK, '\v') : text;
  const lines = after.split('\n');
  if (lines.length === paragraphs.length) {
    const operations: Operation[] = [];
    for (const [i, paragraph] of paragraphs.entries()) {
      const splice = spliceOf(textOf(paragraph), lines[i]!);
      if (splice === null) continue;
      if (cuts(splice, tokensOf(paragraph))) return { isRefused: 'token' };
      operations.push(...replace(paragraph.ref, splice));
    }
    return { operations };
  }

  const splice = spliceOf(paragraphs.map(textOf).join('\n'), after);
  if (splice === null) return { operations: [] };
  let offset = 0;
  const tokens: { range: [number, number] }[] = [];
  for (const paragraph of paragraphs) {
    const start = offset;
    tokens.push(...tokensOf(paragraph).map(({ range: [from, to] }) => ({ range: [from + start, to + start] as [number, number] })));
    offset += textOf(paragraph).length + 1;
  }
  return cuts(splice, tokens) ? { isRefused: 'token' } : { operations: replace(`${shape.ref}/text`, splice) };
}

/** Deletes elements. One inside of a group that goes away goes with it. */
export function deleteElements(refs: readonly Ref[]): Operation[] {
  const targets = refs.filter((ref) => !refs.some((other) => ref.startsWith(`${other}/`)));
  return targets.length === 0 ? [] : [{ op: 'deleteElement', targets }];
}

export interface AltText {
  altText: string;
  isDecorative: boolean;
}

export const altTextOf = (shape: ShapeNode): AltText => ({ altText: shape.altText ?? '', isDecorative: shape.decorative === true });

export function editAltText(shape: ShapeNode, { altText, isDecorative }: AltText): Operation[] {
  const before = altTextOf(shape);
  const text = altText.trim();
  // An element that only decorates has no text, and the operation that says so takes it away.
  if (isDecorative) return before.isDecorative ? [] : [{ op: 'setDecorative', target: shape.ref, decorative: true }];
  return [
    ...(before.isDecorative ? [{ op: 'setDecorative', target: shape.ref, decorative: false }] : []),
    ...(text === before.altText ? [] : [{ op: 'setAltText', target: shape.ref, altText: text === '' ? null : text }]),
  ];
}

export function editNotes(slide: Ref, before: string, after: string): Operation[] {
  const text = after.replace(/\r\n?/g, '\n').trimEnd();
  if (text === before.trimEnd()) return [];
  return text === '' ? [{ op: 'deleteNotes', slide }] : [{ op: 'setNotes', slide, text }];
}

/** Moves a slide to a place, counted from 0. */
export const moveSlide = (slide: Ref, position: number): Operation[] => [{ op: 'moveSlide', slides: [slide], position }];
export const duplicateSlide = (slide: Ref): Operation[] => [{ op: 'duplicateSlide', slide }];
export const deleteSlide = (slide: Ref): Operation[] => [{ op: 'deleteSlide', slides: [slide] }];
export const hideSlide = (slide: Ref, hidden: boolean): Operation[] => [{ op: 'setSlideHidden', slides: [slide], hidden }];

/** The kinds of slides that a person can add. Every design has a layout for them. */
export const NEW_SLIDES = ['bullets', 'title', 'section', 'twoColumn', 'blank'] as const;
export type NewSlide = (typeof NEW_SLIDES)[number];

/** @param position The place of the new slide, counted from 0. */
export const addSlide = (kind: NewSlide, position: number): Operation[] => [{ op: 'addSlide', layout: { hint: kind }, position }];
