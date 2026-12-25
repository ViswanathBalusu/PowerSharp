import { render } from 'svelte/server';
import { describe, expect, it } from 'vitest';
import { ViewerSession } from './session.svelte';
import { DECK, outline, picture, ScriptedHost, settle } from './testing/scriptedHost';
import Viewer from './Viewer.svelte';

const HOSTILE = '"><img src=x onerror=alert(1)><script>alert(2)</script>';

async function page(answer?: (name: string) => unknown) {
  const host = new ScriptedHost();
  host.answer = (method, params) => {
    const name = method === 'resources/read' ? 'view' : (params['name'] as string);
    const own = answer?.(name);
    if (own !== undefined) return own;
    if (name === 'view') return { contents: [{ text: outline(2, () => HOSTILE) }] };
    if (name === 'render_slide') return picture((params['arguments'] as { slide: string }).slide);
    return { content: [], structuredContent: { findings: [{ ruleId: HOSTILE, severity: 'error', ref: 'slide:256/shape:2', message: HOSTILE }] } };
  };
  const session = new ViewerSession(host.port);
  await session.start();
  host.notify('ui/notifications/tool-result', { content: [], structuredContent: { deck: DECK } });
  await settle();
  session.wantThumbnails(['slide:256', 'slide:257']);
  session.showSlide('slide:256', 800);
  await settle();
  return { session, html: render(Viewer, { props: { session } }).body };
}

describe('the page', () => {
  it('has hostile titles and messages as text, and never as elements', async () => {
    const { html } = await page();
    expect(html).toContain('&lt;script>alert(2)&lt;/script>');
    expect(html).not.toMatch(/<script|<img src=x|<[^>]*\sonerror\s*=/i);
    const pictures = [...html.matchAll(/<img\b[^>]*?\ssrc="([^"]*)"/g)].map((match) => match[1]!);
    expect(pictures.length).toBeGreaterThan(0);
    for (const url of pictures) expect(url).toMatch(/^data:image\/png;base64,/);
    // What is left without the quoted values has no handler in it.
    expect(html.replace(/"[^"]*"/g, '""')).not.toMatch(/<[^>]+\son\w+=/);
  });

  it('shows the slide, its elements, the findings and the last change', async () => {
    const { html } = await page();
    expect(html).toContain('data-map="slide:256"');
    for (const text of ['1 of 2', 'Elements (2)', 'The last call changed nothing.']) expect(html).toContain(text);
  });

  it('shows what could not be read, and offers to try again', async () => {
    const refusal = { isError: true, content: [{ type: 'text', text: '{"error":{"code":"PSA0501"}}' }] };
    const { html } = await page((name) => (name === 'view' ? undefined : refusal));
    expect(html.match(/PSA0501/g)!.length).toBe(2);
    expect(html).toContain('The slide could not be drawn.');
    expect(html).toContain('Try again');
  });
});
