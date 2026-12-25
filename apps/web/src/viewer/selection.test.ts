import { describe, expect, it, vi } from 'vitest';
import type { ModelContext } from './protocol/messages';
import { SelectionReporter, toModelContext } from './selection';
import { ViewerSession } from './session.svelte';
import { DECK, outline, picture, ScriptedHost, settle } from './testing/scriptedHost';

const at = (slide: string, ...elements: string[]) => ({ deck: DECK, slide, elements });

describe('the selection for the model', () => {
  it('has the refs and one line of text', () => {
    expect(toModelContext(at('slide:256', 'slide:256/shape:2'))).toEqual({
      content: [{ type: 'text', text: `The person selected these elements on slide:256 of ${DECK} in the deck viewer: slide:256/shape:2.` }],
      structuredContent: { deck: DECK, slide: 'slide:256', elements: ['slide:256/shape:2'] },
    });
    expect(toModelContext(at('slide:256')).content[0]!.text).toBe(`The person selected slide:256 of ${DECK} in the deck viewer.`);
    expect(toModelContext(null)).toEqual({ content: [], structuredContent: {} });
  });

  it('has an end', () => {
    const elements = toModelContext(at('slide:1', ...Array.from({ length: 500 }, (_, i) => `slide:1/shape:${i}`))).structuredContent['elements'];
    expect(elements).toHaveLength(100);
  });

  it('is sent one at a time, and only the newest of those that wait', async () => {
    const sent: ModelContext[] = [];
    let go = (): void => undefined;
    const reporter = new SelectionReporter((context) => {
      sent.push(context);
      return new Promise((resolve) => (go = resolve));
    });
    for (const slide of ['slide:1', 'slide:2', 'slide:3']) reporter.report(at(slide));
    expect(sent).toHaveLength(1);
    go();
    await settle();
    expect(sent.map((context) => context.structuredContent['slide'])).toEqual(['slide:1', 'slide:3']);
    go();
    await settle();
    reporter.report(at('slide:3'));
    expect(sent).toHaveLength(2);
  });

  it('is tried again with the next one when the host does not take it', async () => {
    const failed = vi.fn();
    const send = vi.fn().mockRejectedValueOnce(new Error('no')).mockResolvedValue(undefined);
    const reporter = new SelectionReporter(send, failed);
    reporter.report(at('slide:1'));
    await settle();
    expect(failed).toHaveBeenLastCalledWith(true);
    reporter.report(at('slide:2'));
    await settle();
    expect(failed).toHaveBeenLastCalledWith(false);
  });
});

describe('a session', () => {
  const contexts = (host: ScriptedHost) => host.sent.filter((message) => message['method'] === 'ui/update-model-context').map((message) => message['params']);

  async function open() {
    const host = new ScriptedHost();
    host.answer = (method, params) =>
      method === 'resources/read' ? { contents: [{ text: outline(4) }] } : params['name'] === 'render_slide' ? picture((params['arguments'] as { slide: string }).slide) : { structuredContent: { findings: [] }, content: [] };
    const session = new ViewerSession(host.port);
    await session.start();
    host.notify('ui/notifications/tool-result', { content: [], structuredContent: { deck: DECK, slide: 'slide:257' } });
    await settle();
    return { host, session };
  }

  it('tells nothing before a person selects something', async () => {
    const { host, session } = await open();
    expect(session.slide?.ref).toBe('slide:257');
    session.wantThumbnails(['slide:256', 'slide:257']);
    session.showSlide('slide:257', 800);
    await settle();
    expect(contexts(host)).toEqual([]);
    expect(session.hasSelection).toBe(false);
    // Taking nothing back is nothing either.
    session.clear();
    await settle();
    expect(contexts(host)).toEqual([]);
  });

  it('replaces what it told, and takes it back', async () => {
    const { host, session } = await open();
    session.select('slide:256');
    await settle();
    session.toggle('slide:256/shape:2');
    await settle();
    session.toggle('slide:256/shape:3');
    await settle();
    session.toggle('slide:256/shape:2');
    await settle();
    session.clear();
    await settle();
    expect(contexts(host).map((context) => (context as unknown as ModelContext).structuredContent)).toEqual([
      { deck: DECK, slide: 'slide:256', elements: [] },
      { deck: DECK, slide: 'slide:256', elements: ['slide:256/shape:2'] },
      { deck: DECK, slide: 'slide:256', elements: ['slide:256/shape:2', 'slide:256/shape:3'] },
      { deck: DECK, slide: 'slide:256', elements: ['slide:256/shape:3'] },
      {},
    ]);
    expect(contexts(host).at(-1)).toEqual({ content: [], structuredContent: {} });
    expect(session.slide?.ref).toBe('slide:256');
  });

  it('goes to what a finding names, and never sends a message of its own', async () => {
    const { host, session } = await open();
    session.open('slide:258/shape:9/text/para:0');
    session.open('slide:999');
    session.open('deck');
    session.step(1);
    session.step(1);
    await settle();
    expect(session.slide?.ref).toBe('slide:259');
    expect(contexts(host).map((context) => (context as unknown as ModelContext).structuredContent['elements'])).toEqual([['slide:258/shape:9'], []]);
    expect(host.methods).not.toContain('ui/message');
    expect(host.methods).not.toContain('ui/open-link');
  });
});
