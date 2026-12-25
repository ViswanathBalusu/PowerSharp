import { readFileSync } from 'node:fs';
import { expect, test as base, type FrameLocator, type Page } from '@playwright/test';

// A host of MCP Apps 2026-01-26 (T41.12.07): a page that shows the viewer in a sandboxed frame without an origin, under the default policy of the specification, and that speaks the messages of a
// host. It answers what the script of a test says, and keeps everything that the viewer sends. Nothing here reaches a network.

export const VIEWER = readFileSync(new URL('../../../../../src/PowerSharp.Mcp/Apps/deck-viewer.html', import.meta.url), 'utf8');
export const DECK = 'deck-0123456789abcdef0123456789abcdef';

const HOST = 'https://host.example';
const SANDBOX = 'https://sandbox.example';
/** The policy that a host has to use for a resource without a `csp` of its own. */
const DEFAULT_POLICY = "default-src 'none'; script-src 'self' 'unsafe-inline'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; media-src 'self' data:; connect-src 'none'";

export type Json = Record<string, unknown>;

export interface Message {
  id?: number | string;
  method?: string;
  params?: Json;
  result?: Json;
  error?: Json;
}

/** The script of the host page. It passes messages on, and leaves all answers to the test. */
const RELAY = `
  const frame = document.querySelector('iframe');
  window.say = (message) => frame.contentWindow.postMessage({ jsonrpc: '2.0', ...message }, '*');
  addEventListener('message', async (event) => {
    if (event.source !== frame.contentWindow) return;
    const answer = await window.hear(event.data, event.origin);
    if (answer !== null) window.say(answer);
  });
  frame.src = '${SANDBOX}/viewer';
`;

/** A slide as a picture: blocks of colour, so that a person who looks at a failure sees something. */
const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';

export class Host {
  /** What the viewer sent, in its order. */
  readonly sent: Message[] = [];
  /** What must not happen: a request to anywhere, a violation of the policy, an error of the script. */
  readonly faults: string[] = [];
  context: Json = { theme: 'light', locale: 'en', displayMode: 'inline', availableDisplayModes: ['inline', 'fullscreen'], containerDimensions: { maxHeight: 700 } };
  slides = Array.from({ length: 12 }, (_, i) => ({ ref: `slide:${256 + i}`, index: i, number: i + 1, title: `Topic ${i + 1}`, hidden: i === 3 }));
  findings: Json[] = [
    { ruleId: 'PSL0101', severity: 'warning', ref: 'slide:257/shape:2', message: 'The text is larger than its box.' },
    { ruleId: 'PSL0701', severity: 'info', ref: 'deck', message: '8 of the layouts are not used.' },
  ];
  /** Answers instead of the host, for a test that wants another answer. Undefined leaves it to the host. */
  override: (method: string, params: Json) => Json | undefined = () => undefined;

  readonly frame: FrameLocator;

  constructor(readonly page: Page) {
    this.frame = page.frameLocator('iframe');
  }

  async open(): Promise<void> {
    const { page } = this;
    await page.exposeFunction('hear', (message: Message, origin: string) => this.hear(message, origin));
    page.on('pageerror', (error) => this.faults.push(String(error)));
    page.on('console', (message) => {
      if (message.type() === 'error' || /content.security.policy|refused to/i.test(message.text())) this.faults.push(message.text());
    });
    await page.route('**', (route) => {
      const url = route.request().url();
      if (url === `${HOST}/`) return route.fulfill({ contentType: 'text/html', body: `<!doctype html><html lang="en"><title>Host</title><main><h1>Host</h1><iframe title="Deck" sandbox="allow-scripts" style="width:100%;height:690px;border:0"></iframe></main><script>${RELAY}</script></html>` });
      if (url === `${SANDBOX}/viewer`) return route.fulfill({ contentType: 'text/html', headers: { 'content-security-policy': DEFAULT_POLICY }, body: VIEWER });
      if (!/favicon\.ico$/.test(url)) this.faults.push(`A request went to ${url}.`);
      return route.abort();
    });
    await page.goto(`${HOST}/`);
    await this.received('ui/notifications/initialized');
  }

  /** The tool has its input and its result. */
  async finish(structuredContent: Json = { deck: DECK, slide: 'slide:257' }, input: Json = { deck: DECK }): Promise<void> {
    await this.notify('ui/notifications/tool-input', { arguments: input });
    await this.notify('ui/notifications/tool-result', { content: [{ type: 'text', text: '{}' }], structuredContent });
  }

  say = (message: Message): Promise<void> => this.page.evaluate((value) => (window as unknown as { say(message: unknown): void }).say(value), message as Json);
  notify = (method: string, params: Json): Promise<void> => this.say({ method, params });

  methods = (): string[] => this.sent.map((message) => message.method ?? 'answer');
  of = (method: string): Json[] => this.sent.filter((message) => message.method === method).map((message) => message.params ?? {});
  received = (method: string, times = 1): Promise<void> => expect.poll(() => this.of(method).length, { message: method }).toBeGreaterThanOrEqual(times);

  private hear(message: Message, origin: string): Json | null {
    if (origin !== 'null') this.faults.push(`The frame has the origin ${origin}.`);
    this.sent.push(message);
    if (message.method === undefined || message.id === undefined) return null;
    return { id: message.id, result: this.override(message.method, message.params ?? {}) ?? this.answer(message.method, message.params ?? {}) };
  }

  private answer(method: string, params: Json): Json {
    switch (method) {
      case 'ui/initialize':
        return { protocolVersion: '2026-01-26', hostInfo: { name: 'harness', version: '1.0.0' }, hostCapabilities: { serverTools: {}, serverResources: {}, updateModelContext: { text: {}, structuredContent: {} } }, hostContext: this.context };
      case 'resources/read':
        return { contents: [{ uri: params['uri'], mimeType: 'application/json', text: JSON.stringify({ detail: 'outline', version: 5, deck: { slideSize: { widthEmu: 12_192_000, heightEmu: 6_858_000 }, slides: this.slides } }) }] };
      case 'ui/request-display-mode':
        return { mode: params['mode'] };
      case 'tools/call':
        return this.call(params['name'] as string, params['arguments'] as Json);
      default:
        return {};
    }
  }

  private call(name: string, args: Json): Json {
    if (name === 'lint_presentation') return { content: [], structuredContent: { layout: 'available', findings: this.findings, notes: [], version: 5 } };
    if (name !== 'render_slide') return { isError: true, content: [{ type: 'text', text: '{"error":{"code":"PSA4010"}}' }] };
    const slide = args['slide'] as string;
    const width = args['maxLongEdge'] as number;
    const height = Math.round((width * 9) / 16);
    const box = (left: number, top: number, right: number, bottom: number) => ({ x: left * width, y: top * height, width: (right - left) * width, height: (bottom - top) * height });
    return {
      content: [{ type: 'image', data: PNG, mimeType: 'image/png' }],
      structuredContent: {
        slide,
        version: 5,
        width,
        height,
        scale: width / 960,
        mediaType: 'image/png',
        entries: [
          { mark: 1, ref: `${slide}/shape:2`, kind: 'textBox', bounds: box(0.05, 0.05, 0.95, 0.25) },
          { mark: 2, ref: `${slide}/shape:3`, kind: 'picture', bounds: box(0.05, 0.4, 0.45, 0.9) },
          { mark: 3, ref: `${slide}/shape:4`, kind: 'table', bounds: box(0.55, 0.4, 0.95, 0.9) },
        ],
      },
    };
  }
}

export const test = base.extend<{ host: Host }>({
  host: async ({ page }, use) => {
    const host = new Host(page);
    await use(host);
    expect(host.faults, 'requests, violations of the policy and errors').toEqual([]);
  },
});

export { expect };
