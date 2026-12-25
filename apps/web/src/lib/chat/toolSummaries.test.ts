import { describe, expect, it } from 'vitest';
import { recordings } from '../testing/recordings';
import { details, errorOf, statusOf, summarize, type ToolCall } from './toolSummaries';

const call = (name: string, result: unknown = null, args: unknown = {}, isError = false): ToolCall => ({
  id: 'a',
  name,
  args: JSON.stringify(args),
  result: result === null ? null : JSON.stringify(result),
  isError,
});
const name = (ref: string) => 'slide ' + (Number(ref.slice(6)) - 255);
const say = (item: ToolCall) => summarize(item, name);

describe('summarize', () => {
  it('counts what changed', () => {
    const operations = [
      { created: ['slide:260', 'slide:260/shape:2'], changed: [], deleted: [] },
      { created: [], changed: ['slide:257/shape:2', 'slide:257/shape:3', 'slide:257/shape:2'], deleted: ['slide:256'] },
    ];
    expect(say(call('apply_operations', { status: 'applied', operations, errors: [] }))).toBe('Added 1 slide, added 1 element on slide 5, changed 2 elements on slide 2, deleted 1 slide');
    expect(say(call('apply_operations', { status: 'applied', operations: [], errors: [] }))).toBe('Changed the deck');
  });

  it('has words for a call that runs, one that is done and one that failed', () => {
    expect(say(call('describe_slide'))).toBe('Reading a slide');
    expect(say(call('describe_slide', {}, { slide: 'slide:258' }))).toBe('Read slide 3');
    expect(say(call('apply_operations', { errors: [{ code: 'PSA3803', message: 'Gone.' }] }))).toBe('Changing the deck did not work');
    expect(say(call('apply_operations', { status: 'declined', message: 'x' }, {}, true))).toBe('Changing the deck: you did not want this');
    expect(say(call('describe_slide', { status: 'notExecuted', note: 'x' }, {}, true))).toBe('Reading a slide: the run ended first');
    expect(say(call('some_new_tool'))).toBe('Using some new tool');
    expect(say(call('some_new_tool', {}))).toBe('Used some new tool');
  });

  it('has words for the features that use the model', () => {
    expect(say(call('translate_presentation'))).toBe('Translating the deck');
    expect(say(call('generate_alt_text', {}))).toBe('Described the pictures');
    expect(say(call('generate_presentation', { status: 'declined', message: 'x' }, {}, true))).toBe('Writing the presentation: you did not want this');
    for (const tool of ['generate_notes', 'summarize_presentation', 'review_presentation', 'ask_presentation']) expect(say(call(tool, {}))).not.toMatch(/^Used/);
  });

  it('copes with every recorded call', () => {
    for (const segments of recordings.values()) {
      const calls = new Map<string, ToolCall>();
      for (const event of segments.flat()) {
        const id = event['toolCallId'] as string;
        if (event.type === 'TOOL_CALL_START') calls.set(id, { id, name: event['toolCallName'] as string, args: '', result: null, isError: false });
        const item = calls.get(id);
        if (event.type === 'TOOL_CALL_ARGS') item!.args += event['delta'] as string;
        if (event.type === 'TOOL_CALL_RESULT') item!.result = event['content'] as string;
      }
      for (const item of calls.values()) expect(say(item)).toMatch(/^[A-Z][^{}]+$/);
    }
  });
});

describe('errorOf', () => {
  it('has the code and the hint', () => {
    expect(errorOf(call('undo', { error: { code: 'PSA3801', message: 'Stale.', hint: 'Read again.' } }))).toEqual({ code: 'PSA3801', message: 'Stale.', hint: 'Read again.' });
    expect(errorOf(call('undo', 'text', {}, true))?.code).toBe('TOOL');
    expect(errorOf(call('undo', { errors: [] }))).toBeNull();
    expect(statusOf(call('undo', { errors: [] }))).toBe('done');
  });
});

describe('details', () => {
  it('indents, and cuts what is long', () => {
    expect(details('{"a":1}')).toBe('{\n  "a": 1\n}');
    expect(details('{"a":')).toBe('{"a":');
    expect(details('x'.repeat(10_000)).length).toBeLessThan(8_100);
  });
});
