import type { Port } from '../protocol/bridge';
import type { Json } from '../protocol/messages';

export const ORIGIN = 'https://host.example';
export const DECK = 'deck-0123456789abcdef0123456789abcdef';

/** A host of MCP Apps for the unit tests: it answers what a test tells it to, and keeps everything that the viewer sends. */
export class ScriptedHost {
  readonly sent: Json[] = [];
  readonly origins: string[] = [];
  /** Answers a request. What it throws is the error of the host. */
  answer: (method: string, params: Json) => unknown = () => ({});
  isListening = true;
  private take: ((data: unknown, origin: string, isHost: boolean) => void) | null = null;

  constructor(private readonly context: Json = {}) {}

  readonly port: Port = {
    post: (message, origin) => {
      this.sent.push(message);
      this.origins.push(origin);
      if (message['method'] !== undefined && message['id'] !== undefined) void this.reply(message);
    },
    listen: (take) => {
      this.take = take;
      return () => {
        this.take = null;
        this.isListening = false;
      };
    },
  };

  /** Sends a message to the viewer. */
  say(message: unknown, origin = ORIGIN, isHost = true): void {
    this.take?.(message, origin, isHost);
  }

  notify(method: string, params: Json = {}): void {
    this.say({ jsonrpc: '2.0', method, params });
  }

  /** The methods that the viewer used, in their order, and 'answer' for its answers. */
  get methods(): string[] {
    return this.sent.map((message) => (message['method'] as string | undefined) ?? 'answer');
  }

  private async reply(message: Json): Promise<void> {
    try {
      const params = (message['params'] ?? {}) as Json;
      const result: unknown = message['method'] === 'ui/initialize' ? { protocolVersion: '2026-01-26', hostInfo: { name: 'test', version: '1' }, hostCapabilities: {}, hostContext: this.context } : await this.answer(message['method'] as string, params);
      this.say({ jsonrpc: '2.0', id: message['id'], result });
    } catch (error) {
      this.say({ jsonrpc: '2.0', id: message['id'], error: { code: -32000, message: String(error) } });
    }
  }
}

/** Lets everything run that waits for nothing but its turn. */
export const settle = (): Promise<void> => new Promise((resolve) => setTimeout(resolve, 0));

export const outline = (count: number, title: (i: number) => string = (i) => `Slide ${i + 1}`): string =>
  JSON.stringify({
    detail: 'outline',
    version: 7,
    deck: { slideSize: { widthEmu: 12192000, heightEmu: 6858000 }, slides: Array.from({ length: count }, (_, i) => ({ ref: `slide:${256 + i}`, index: i, number: i + 1, title: title(i), hidden: i === 3 })) },
  });

/** One pixel. */
export const PNG = 'iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==';

export const picture = (slide: string) => ({
  content: [
    { type: 'image', data: PNG, mimeType: 'image/png' },
    { type: 'text', text: '{}' },
  ],
  structuredContent: {
    slide,
    version: 7,
    width: 200,
    height: 112,
    scale: 0.2,
    entries: [
      { mark: 1, ref: `${slide}/shape:2`, kind: 'textBox', bounds: { x: 10, y: 10, width: 100, height: 20 } },
      { mark: 2, ref: `${slide}/shape:3`, kind: 'picture', bounds: { x: 10, y: 40, width: 100, height: 50 } },
    ],
  },
});
