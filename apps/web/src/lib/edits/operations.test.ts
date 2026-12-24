import { describe, expect, it } from 'vitest';
import type { Operation, ShapeNode } from '../api/types';
import { validate } from '../interactions/schema';
import { setFrame } from './geometry';
import { addSlide, deleteElements, deleteSlide, duplicateSlide, editAltText, editNotes, editText, hideSlide, LINE_BREAK, moveSlide, NEW_SLIDES, spliceOf, toField } from './operations';

// The schemas that the library exports. An operation that the app makes and the library does not know fails here.
const schemas = import.meta.glob<{ default: unknown }>('../../../../../schemas/agent/operations/*.schema.json', { eager: true });

function check(operations: Operation[]): Operation[] {
  for (const operation of operations) {
    const schema = schemas[`../../../../../schemas/agent/operations/${operation.op}.schema.json`];
    expect(schema, operation.op).toBeDefined();
    expect(validate(operation, schema!.default), JSON.stringify(operation)).toEqual([]);
  }
  return operations;
}

const REF = 'slide:256/shape:2';
const shape = (...texts: string[]): ShapeNode => ({ ref: REF, kind: 'autoShape', text: { paragraphs: texts.map((text, i) => ({ ref: `${REF}/text/para:${i}`, text })) } });
const operationsOf = (node: ShapeNode, text: string): Operation[] => {
  const edit = editText(node, text);
  if (!('operations' in edit)) throw new Error('Refused.');
  return check(edit.operations);
};

/** Does to a plain text what the two operations do to the text of an element. */
function play(texts: string[], operations: Operation[]): string {
  const paragraphs = [...texts];
  for (const { op, target, text } of operations as (Operation & { target: string; text?: string })[]) {
    const [, para, from, to] = /\/text(?:\/para:(\d+))?@(\d+)\.\.(\d+)$/.exec(target)!;
    const whole = para === undefined ? paragraphs.join('\n') : paragraphs[Number(para)]!;
    expect(op).toBe(text === undefined ? 'deleteText' : 'insertText');
    const changed = whole.slice(0, Number(from)) + (text ?? '') + whole.slice(Number(to));
    if (para === undefined) paragraphs.splice(0, paragraphs.length, ...changed.split('\n'));
    else paragraphs[Number(para)] = changed;
  }
  return paragraphs.join('\n');
}

describe('the text of an element', () => {
  it('touches only what is different', () => {
    expect(operationsOf(shape('Revenue grew 12%', 'Costs fell'), 'Revenue grew 15%\nCosts fell')).toEqual([
      { op: 'insertText', target: `${REF}/text/para:0@15..15`, text: '5' },
      { op: 'deleteText', target: `${REF}/text/para:0@14..15` },
    ]);
    expect(operationsOf(shape('One'), 'One')).toEqual([]);
    expect(operationsOf(shape(''), 'New')).toEqual([{ op: 'insertText', target: `${REF}/text/para:0@0..0`, text: 'New' }]);
    expect(operationsOf(shape('Old'), '')).toEqual([{ op: 'deleteText', target: `${REF}/text/para:0@0..3` }]);
  });

  it.each([
    [['a', 'b', 'c'], 'a\nc'],
    [['a', 'b', 'c'], 'x\nb\nz'],
    [['a'], 'a\nb\nc'],
    [['a', 'b'], ''],
    [['a', 'a', 'a'], 'a\na\na\na'],
    [['one two', 'three'], 'one\ntwo\nthree'],
    [['one', 'two'], 'one two'],
    [['\u{1F600}'], '\u{1F601}'],
    [['x\u{1F600}', 'b'], 'x\u{1F601}\u{1F600}\nb\nc'],
    [['', ''], '\n\n'],
  ])('makes %j into %j', (before, after) => expect(play(before, operationsOf(shape(...before), after))).toBe(after));

  it('keeps line breaks inside of a paragraph, and takes the ends of lines of every system', () => {
    const node = shape('Two\vlines', 'End');
    expect(toField(node)).toBe(`Two${LINE_BREAK}lines\nEnd`);
    expect(operationsOf(node, toField(node))).toEqual([]);
    expect(play(['Two\vlines', 'End'], operationsOf(node, `Two${LINE_BREAK}long lines\r\nEnd`))).toBe('Two\vlong lines\nEnd');
    expect(play(['A'], operationsOf(shape('A'), `A${LINE_BREAK}`))).toBe(`A${LINE_BREAK}`);
  });

  it('leaves fields and equations whole', () => {
    const node = shape('See $x^2$ now', 'Page 3');
    node.text!.paragraphs![0]!.math = [{ range: [4, 9] }];
    node.text!.paragraphs![1]!.fields = [{ range: [5, 6] }];
    expect(editText(node, 'See $x^3$ now\nPage 3')).toEqual({ isRefused: 'token' });
    expect(editText(node, 'See $x^3$ now\nPage 3\nMore')).toEqual({ isRefused: 'token' });
    expect(operationsOf(node, 'Look at $x^2$ now\nPage 3')).toHaveLength(2);
    expect(operationsOf(node, 'See now\nPage 3')).toHaveLength(1);
    expect(operationsOf(node, 'See $x^2$ now\nPage 3\nMore')).toHaveLength(1);
    expect(operationsOf(node, 'See $x^2$ now\nPage 3 of 9')).toEqual([{ op: 'insertText', target: `${REF}/text/para:1@6..6`, text: ' of 9' }]);
  });

  it('finds the one piece that is different', () => {
    expect(spliceOf('abc', 'abc')).toBeNull();
    expect(spliceOf('aaa', 'aa')).toEqual({ start: 2, end: 3, text: '' });
    expect(spliceOf('abcd', 'aXd')).toEqual({ start: 1, end: 3, text: 'X' });
  });
});

describe('the other quick edits', () => {
  it('each make a batch that the schemas take', () => {
    expect(check(deleteElements([REF, `${REF}/shape:7`, 'slide:256/shape:20']))).toEqual([{ op: 'deleteElement', targets: [REF, 'slide:256/shape:20'] }]);
    expect(deleteElements([])).toEqual([]);
    check(moveSlide('slide:256', 0));
    check(duplicateSlide('slide:256'));
    check(deleteSlide('slide:256'));
    check(hideSlide('slide:256', true));
    for (const kind of NEW_SLIDES) check(addSlide(kind, 3));
    check(setFrame(REF, { x: 0, y: 0, cx: 10, cy: 10 }, { x: -5, y: 7, cx: 12_700, cy: 90_000 }));
  });

  it('say what a picture shows, or that it only decorates', () => {
    const picture: ShapeNode = { ref: REF, kind: 'picture', altText: 'A cat' };
    expect(check(editAltText(picture, { altText: ' A dog ', isDecorative: false }))).toEqual([{ op: 'setAltText', target: REF, altText: 'A dog' }]);
    expect(check(editAltText(picture, { altText: '', isDecorative: false }))).toEqual([{ op: 'setAltText', target: REF, altText: null }]);
    expect(check(editAltText(picture, { altText: 'A cat', isDecorative: true }))).toEqual([{ op: 'setDecorative', target: REF, decorative: true }]);
    expect(editAltText(picture, { altText: 'A cat', isDecorative: false })).toEqual([]);
    expect(check(editAltText({ ref: REF, kind: 'picture', decorative: true }, { altText: 'A cat', isDecorative: false })).map(({ op }) => op)).toEqual(['setDecorative', 'setAltText']);
  });

  it('write, change and delete notes', () => {
    expect(check(editNotes('slide:256', '', 'Hello\r\nall '))).toEqual([{ op: 'setNotes', slide: 'slide:256', text: 'Hello\nall' }]);
    expect(check(editNotes('slide:256', 'Hello', ' \n'))).toHaveLength(1);
    expect(editNotes('slide:256', 'Hello\n', 'Hello')).toEqual([]);
  });
});
