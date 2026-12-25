import { describe, expect, it } from 'vitest';
import { codeOf, findDeck, MOST_REQUESTS, pictureOf, readChange, readFindings, readMap, readOutline, ViewerData, windowOf, type DeckSource, type ViewerState } from './data';
import { HostError } from './protocol/bridge';
import type { Json, ToolResult } from './protocol/messages';
import { DECK, outline, picture, PNG, settle } from './testing/scriptedHost';

const result = (structuredContent: Json | null, content: Json[] = [], isError = false): ToolResult => ({ content, structuredContent, isError });

/** A server that answers when a test says so. */
class Source implements DeckSource {
  readonly calls: { name: string; args: Json; go: (answer?: unknown) => void; fail: (error: Error) => void }[] = [];
  running = 0;
  most = 0;

  callTool(name: string, args: Json): Promise<ToolResult> {
    return this.wait(name, args);
  }

  readResource(uri: string): Promise<string> {
    return this.wait('read', { uri });
  }

  /** Answers everything until nobody asks any more. */
  async drain(answer: (name: string, args: Json) => unknown): Promise<void> {
    for (;;) {
      const calls = this.calls.splice(0);
      if (calls.length === 0) return;
      for (const call of calls) call.go(answer(call.name, call.args));
      await settle();
    }
  }

  private wait<T>(name: string, args: Json): Promise<T> {
    this.most = Math.max(this.most, ++this.running);
    return new Promise<T>((resolve, reject) => {
      this.calls.push({ name, args, go: resolve as (answer?: unknown) => void, fail: reject });
    }).finally(() => this.running--);
  }
}

const lint = result({ findings: [{ ruleId: 'PSL0101', severity: 'warning', ref: 'slide:256/shape:2', message: 'Text overflows.' }], notes: [] });

function answers(count: number) {
  return (name: string, args: Json): unknown => (name === 'read' ? outline(count) : name === 'render_slide' ? picture(args['slide'] as string) : name === 'lint_presentation' ? lint : result({ decks: [{ deck: DECK }] }));
}

function open() {
  const source = new Source();
  const states: ViewerState[] = [];
  const data = new ViewerData(source, (state) => states.push(state));
  return { source, data, states };
}

describe('a result of a tool', () => {
  it('gives the deck, or a link in it does, or what the tool was asked', () => {
    const other = DECK.replace('0', 'f');
    expect(findDeck({ deck: other }, result({ deck: DECK }))).toBe(DECK);
    expect(findDeck({ deck: other }, result(null, [{ type: 'text' }, { type: 'resource_link', uri: `powersharp://decks/${DECK}/slides/256/image` }]))).toBe(DECK);
    expect(findDeck({ deck: other }, result({ deck: '../../etc' }))).toBe(other);
    expect(findDeck({}, result({ deck: 7 }))).toBeNull();
  });

  it('says what a batch changed, slide by slide', () => {
    const operations = [
      { status: 'applied', created: ['slide:300', 'slide:300/shape:2'], changed: ['slide:256/shape:2/text', 'layout:4'], deleted: ['slide:257/shape:9'] },
      { status: 'failed', created: ['slide:301'], changed: [], deleted: [] },
      { status: 'applied', created: null, changed: [7, 'slide:256'], deleted: 'slide:1' },
    ];
    expect(readChange({ isDryRun: false, operations })).toEqual({
      isDryRun: false,
      others: 2,
      slides: [
        { slide: 'slide:300', created: 2, changed: 0, deleted: 0 },
        { slide: 'slide:256', created: 0, changed: 2, deleted: 0 },
        { slide: 'slide:257', created: 0, changed: 0, deleted: 1 },
      ],
    });
  });

  it('says what an outline built, and that a tool which reads changed nothing', () => {
    expect(readChange({ isDryRun: true, slides: [{ item: 0, slides: [{ ref: 'slide:256' }, { ref: 'slide:257' }] }] })).toMatchObject({ isDryRun: true, slides: [{ slide: 'slide:256', created: 1 }, { slide: 'slide:257', created: 1 }] });
    expect(readChange({ findings: [] })).toBeNull();
    expect(readChange({ slides: [{ ref: 'slide:256' }] })).toBeNull();
  });

  it('has the code of a refusal', () => {
    expect(codeOf(result(null, [{ type: 'image' }, { type: 'text', text: 'no JSON' }, { type: 'text', text: '{"error":{"code":"PSA4010"}}' }], true))).toBe('PSA4010');
    expect(codeOf(result(null, [{ type: 'text', text: '{"error":{"code":"<b>"}}' }], true))).toBeNull();
  });
});

describe('what comes from the server', () => {
  it('is read member by member', () => {
    expect(readOutline(outline(2))).toEqual({ version: 7, aspect: 16 / 9, slides: [{ ref: 'slide:256', index: 1, title: 'Slide 1', hidden: false }, { ref: 'slide:257', index: 2, title: 'Slide 2', hidden: false }] });
    expect(readOutline('{"deck":{"slideSize":{"widthEmu":0,"heightEmu":0},"slides":[{"ref":"javascript:1"},{"ref":"slide:1","title":{"a":1},"hidden":"yes"},4]}}')).toEqual({ version: 0, aspect: 16 / 9, slides: [{ ref: 'slide:1', index: 1, title: '', hidden: false }] });
    expect(() => readOutline('{"deck":[]}')).toThrow();
  });

  it('becomes a picture only when it is a raster image in base64', () => {
    const image = (mimeType: unknown, data: unknown) => pictureOf(result(null, [{ type: 'image', mimeType, data }]));
    expect(image('image/png', PNG)).toBe(`data:image/png;base64,${PNG}`);
    expect(image('image/jpeg', '/9j/4A==')).toBe('data:image/jpeg;base64,/9j/4A==');
    for (const [type, data] of [['image/svg+xml', PNG], ['text/html', PNG], ['image/png', '"><script>'], ['image/png', ''], ['image/png', null], [null, PNG], ['image/png\n', PNG]]) expect(image(type, data)).toBeNull();
    expect(pictureOf(result(null, [{ type: 'resource', uri: 'https://example.com/a.png' }]))).toBeNull();
  });

  it('has only elements of the slide on the map', () => {
    const map = readMap('slide:256', { width: 200, height: 100, version: 3, scale: 0.5, entries: [...(picture('slide:256').structuredContent.entries as Json[]), { ref: 'slide:2/shape:1', kind: 'x', bounds: { x: 1, y: 1, width: 1, height: 1 } }, { ref: 'slide:256/shape:4', kind: 'x', bounds: { x: 'a' } }, 5] });
    expect(map.entries.map((entry) => entry.ref)).toEqual(['slide:256/shape:2', 'slide:256/shape:3']);
    expect(map).toMatchObject({ width: 200, height: 100, deckVersion: 3 });
  });

  it('has the findings that have their form', () => {
    const { items, counts, isIncomplete } = readFindings({ findings: [...(lint.structuredContent!['findings'] as Json[]), { ruleId: 'X', severity: 'fatal', ref: 'deck', message: 'm' }, null], notes: [{ kind: 'findingsTruncated' }] });
    expect(items).toHaveLength(1);
    expect(counts).toEqual({ error: 0, warning: 1, info: 0 });
    expect(isIncomplete).toBe(true);
  });
});

describe('the data of the viewer', () => {
  it('waits for the tool, and says when it was cancelled or refused', () => {
    const { source, data } = open();
    expect(data.state.phase).toBe('waiting');
    data.cancel();
    expect(data.state.phase).toBe('cancelled');
    data.takeResult(result(null, [{ type: 'text', text: '{"error":{"code":"PSA4010"}}' }], true));
    expect(data.state).toMatchObject({ phase: 'refused', code: 'PSA4010' });
    expect(source.calls).toEqual([]);
  });

  it('reads the slides and the findings of the deck of the result', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    expect(source.calls.map(({ name, args }) => [name, args])).toEqual([
      ['read', { uri: `powersharp://decks/${DECK}/view?detail=outline` }],
      ['lint_presentation', { deck: DECK }],
    ]);
    await source.drain(answers(3));
    expect(data.state.outline).toMatchObject({ is: 'ready', value: { slides: { length: 3 } } });
    expect(data.state.findings).toMatchObject({ is: 'ready', value: { counts: { warning: 1 } } });
  });

  it('takes the findings of the result itself, and the slide that it is about', async () => {
    const { source, data } = open();
    data.takeInput({ deck: DECK, slide: 'slide:257' });
    data.takeResult(lint);
    expect(source.calls.map((call) => call.name)).toEqual(['read']);
    expect(data.state).toMatchObject({ deck: DECK, subject: 'slide:257', findings: { is: 'ready' } });
    data.takeInput({ deck: DECK });
    data.takeResult(result({ isDryRun: false, operations: [{ status: 'applied', created: [], changed: ['slide:258/shape:2'], deleted: ['slide:256'] }] }));
    expect(data.state.subject).toBe('slide:258');
  });

  it('asks which deck is open when nothing names it, and fails when that is not one', async () => {
    const { source, data } = open();
    data.takeResult(result({ findings: [] }));
    expect(source.calls.map((call) => call.name)).toEqual(['list_open_presentations']);
    await source.drain(answers(2));
    expect(data.state).toMatchObject({ deck: DECK, outline: { is: 'ready' } });
    data.takeResult(result({ status: 'applied', operations: [] }));
    await source.drain(() => result({ decks: [{ deck: DECK }, { deck: DECK }] }));
    expect(data.state).toMatchObject({ outline: { is: 'failed' }, findings: { is: 'failed' } });
    data.retry();
    await source.drain(answers(2));
    expect(data.state).toMatchObject({ outline: { is: 'ready' }, findings: { is: 'ready' } });
  });

  it('has at most four requests on the way for a deck of 500 slides', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    await source.drain(answers(500));
    data.wantThumbnails(Array.from({ length: 500 }, (_, i) => `slide:${256 + i}`));
    data.showSlide('slide:256', 800);
    expect(source.calls).toHaveLength(MOST_REQUESTS);
    await source.drain(answers(500));
    expect(source.most).toBe(MOST_REQUESTS);
    expect(data.state.thumbnails.get('slide:755')).toMatchObject({ is: 'ready' });
  });

  it('does not ask for what is out of sight before its turn, and lets go of old pictures', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    await source.drain(answers(500));
    data.wantThumbnails(Array.from({ length: 50 }, (_, i) => `slide:${256 + i}`));
    data.wantThumbnails(['slide:700']);
    let asked = 0;
    await source.drain((name, args) => {
      asked++;
      return answers(500)(name, args);
    });
    expect(asked).toBe(MOST_REQUESTS + 1);
    expect([...data.state.thumbnails.keys()]).toEqual(['slide:256', 'slide:257', 'slide:258', 'slide:259', 'slide:700']);
    for (let at = 0; at < 500; at += 10) {
      data.wantThumbnails(Array.from({ length: 10 }, (_, i) => `slide:${256 + at + i}`));
      await source.drain(answers(500));
    }
    expect(data.state.thumbnails.size).toBe(80);
  });

  it('shows a request that failed, and tries it again', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    for (const call of source.calls.splice(0)) call.fail(new HostError('no'));
    await settle();
    expect(data.state).toMatchObject({ phase: 'open', outline: { is: 'failed', code: null }, findings: { is: 'failed', code: null } });
    data.retry();
    await source.drain(answers(2));
    expect(data.state.outline.is).toBe('ready');

    data.wantThumbnails(['slide:256']);
    data.showSlide('slide:256', 800);
    await source.drain(() => result(null, [{ type: 'text', text: '{"error":{"code":"PSA0501"}}' }], true));
    expect(data.state.picture).toEqual({ slide: 'slide:256', content: { is: 'failed', code: 'PSA0501' } });
    expect(data.state.thumbnails.get('slide:256')).toEqual({ is: 'failed', code: 'PSA0501' });
    data.retry();
    await source.drain(answers(2));
    expect(data.state.picture?.content.is).toBe('ready');
    expect(data.state.thumbnails.get('slide:256')?.is).toBe('ready');
  });

  it('keeps the picture that is there until the one of a new size has come, and drops a late one', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    await source.drain(answers(3));
    data.showSlide('slide:256', 400);
    await source.drain(answers(3));
    data.showSlide('slide:256', 800);
    data.showSlide('slide:256', 800);
    expect(source.calls.map((call) => call.args['maxLongEdge'])).toEqual([800]);
    expect(data.state.picture?.content.is).toBe('ready');
    const [late] = source.calls.splice(0);
    data.takeResult(result({ deck: DECK }));
    late!.go(picture('slide:256'));
    await settle();
    expect(data.state.picture).toBeNull();
  });

  it('keeps nothing after its end', async () => {
    const { source, data } = open();
    data.takeResult(result({ deck: DECK }));
    await source.drain(answers(3));
    data.wantThumbnails(['slide:256']);
    data.dispose();
    await source.drain(answers(3));
    expect(data.state).toMatchObject({ deck: null, picture: null, thumbnails: { size: 0 } });
  });
});

describe('the part of the strip that is built', () => {
  it('is what is in sight, some beside it and the current slide', () => {
    expect(windowOf(0, 300, 100, 500, 0)).toEqual([0, 1, 2, 3, 4, 5]);
    expect(windowOf(-1000, 300, 100, 500, 250)).toEqual([8, 9, 10, 11, 12, 13, 14, 15, 250]);
    expect(windowOf(49_900, 300, 100, 500, 3)).toEqual([3, 497, 498, 499]);
    expect(windowOf(0, 300, 100, 2, 1)).toEqual([0, 1]);
    expect(windowOf(0, 300, 100, 0, -1)).toEqual([]);
  });
});
