import { isObject, METHODS, PROTOCOL_VERSION, textOf, toToolResult, type DisplayMode, type Json, type ModelContext, type ToolResult } from './messages';
import { isAllowed, type ReadOnlyTool } from './toolAllowList';

/** The way to the host: the window that has the viewer in a frame. Tests put a scripted host in its place. */
export interface Port {
  /** Sends a message. The origin is '*' only for the first one, which says nothing about a deck. */
  post(message: Json, origin: string): void;
  /** Gives each message, and whether it comes from the window of the host. */
  listen(take: (data: unknown, origin: string, isHost: boolean) => void): () => void;
}

export const windowPort = (view: Window): Port => ({
  post: (message, origin) => view.parent.postMessage(message, origin),
  listen: (take) => {
    const hear = (event: MessageEvent) => take(event.data, event.origin, event.source === view.parent && view.parent !== view);
    view.addEventListener('message', hear);
    return () => view.removeEventListener('message', hear);
  },
});

export interface HostEvents {
  context(context: Json): void;
  input(args: Json): void;
  result(result: ToolResult): void;
  cancelled(): void;
  /** The host takes the viewer away. What it holds is to be let go of before the host gets its answer. */
  teardown(): void;
}

/** The host refused a request, or cannot do it. */
export class HostError extends Error {
  override name = 'HostError';
}

/** What a request may wait for its answer. A host that lost it would leave the viewer waiting for good. */
const PATIENCE = 120_000;

const METHOD_NOT_FOUND = -32601;

/**
 * The view side of MCP Apps (FR-AGT-331). It sends `ui/initialize`, then `ui/notifications/initialized`, and nothing else before the tool has a result or was cancelled. It has no way to send
 * `ui/message` or to open a link, and it calls only tools that read.
 */
export class Bridge {
  private readonly waiting = new Map<number, { resolve: (result: unknown) => void; reject: (error: Error) => void; timer: ReturnType<typeof setTimeout> }>();
  private readonly stop: () => void;
  private origin: string | null = null;
  private last = 0;
  private isOpen = false;
  private isDone = false;
  private size: { width: number; height: number } | null = null;

  constructor(
    private readonly port: Port,
    private readonly events: HostEvents,
    private readonly version: string,
  ) {
    this.stop = port.listen((data, origin, isHost) => this.take(data, origin, isHost));
  }

  /** Says hello, and gives the host context to the viewer. */
  async start(): Promise<void> {
    const result = await this.send(METHODS.initialize, {
      protocolVersion: PROTOCOL_VERSION,
      appInfo: { name: 'powersharp-deck-viewer', version: this.version },
      appCapabilities: { availableDisplayModes: ['inline', 'fullscreen'] satisfies DisplayMode[] },
    });
    if (isObject(result) && isObject(result['hostContext'])) this.events.context(result['hostContext']);
    this.post({ method: METHODS.initialized });
  }

  async callTool(name: ReadOnlyTool, args: Json): Promise<ToolResult> {
    if (!isAllowed(name)) throw new HostError(`The viewer does not call ${String(name)}.`);
    return toToolResult(await this.request(METHODS.callTool, { name, arguments: args }));
  }

  /** The text of a resource. */
  async readResource(uri: string): Promise<string> {
    const result = await this.request(METHODS.readResource, { uri });
    const [first] = isObject(result) && Array.isArray(result['contents']) ? (result['contents'] as unknown[]) : [];
    const text = isObject(first) ? textOf(first['text']) : null;
    if (text === null) throw new HostError('The resource has no text.');
    return text;
  }

  /** Asks for another display mode, and gives the one that the host chose. */
  async requestDisplayMode(mode: DisplayMode): Promise<string | null> {
    const result = await this.request(METHODS.requestDisplayMode, { mode });
    return isObject(result) ? textOf(result['mode']) : null;
  }

  async updateModelContext(context: ModelContext): Promise<void> {
    await this.request(METHODS.updateModelContext, { ...context });
  }

  /** Tells the host how much room the viewer takes. A size from before the first result is told with it. */
  sizeChanged(width: number, height: number): void {
    const size = { width: Math.ceil(width), height: Math.ceil(height) };
    if (this.size?.width === size.width && this.size.height === size.height) return;
    this.size = size;
    if (this.isOpen && !this.isDone) this.post({ method: METHODS.sizeChanged, params: size });
  }

  private request(method: string, params: Json): Promise<unknown> {
    return this.isOpen ? this.send(method, params) : Promise.reject(new HostError('The tool has no result yet.'));
  }

  private send(method: string, params: Json): Promise<unknown> {
    if (this.isDone) return Promise.reject(new HostError('The viewer is closed.'));
    const id = ++this.last;
    return new Promise((resolve, reject) => {
      const timer = setTimeout(() => this.settle(id)?.reject(new HostError('The host did not answer.')), PATIENCE);
      this.waiting.set(id, { resolve, reject, timer });
      this.post({ id, method, params });
    });
  }

  private settle(id: unknown) {
    const request = this.waiting.get(id as number);
    if (request === undefined) return null;
    this.waiting.delete(id as number);
    clearTimeout(request.timer);
    return request;
  }

  private post(message: Json): void {
    // A frame without an origin of its own cannot be named as a target. The window is still that of the host.
    this.port.post({ jsonrpc: '2.0', ...message }, this.origin === null || this.origin === 'null' ? '*' : this.origin);
  }

  private take(data: unknown, origin: string, isHost: boolean): void {
    if (this.isDone || !isHost || !isObject(data) || data['jsonrpc'] !== '2.0' || (this.origin !== null && origin !== this.origin)) return;
    const method = textOf(data['method']);
    if (method !== null) {
      // The host speaks only after the viewer has said hello, and from then on from one origin.
      if (this.origin !== null) this.hear(method, isObject(data['params']) ? data['params'] : {}, data['id']);
      return;
    }
    const request = this.settle(data['id']);
    if (request === null) return;
    this.origin ??= origin;
    const { error } = data;
    if (error === undefined) request.resolve(data['result']);
    else request.reject(new HostError((isObject(error) ? textOf(error['message']) : null) ?? 'The host refused.'));
  }

  private hear(method: string, params: Json, id: unknown): void {
    const isRequest = typeof id === 'number' || typeof id === 'string';
    switch (method) {
      case METHODS.toolInput:
        this.events.input(isObject(params['arguments']) ? params['arguments'] : {});
        break;
      case METHODS.toolResult:
        this.open();
        this.events.result(toToolResult(params));
        break;
      case METHODS.toolCancelled:
        this.open();
        this.events.cancelled();
        break;
      case METHODS.hostContextChanged:
        this.events.context(params);
        break;
      case METHODS.teardown:
        this.close();
        if (isRequest) this.post({ id, result: {} });
        this.isDone = true;
        return;
      case METHODS.ping:
        break;
      default:
        // An unknown notification may come from a later version of the protocol. An unknown request gets its answer.
        if (isRequest) this.post({ id, error: { code: METHOD_NOT_FOUND, message: 'Method not found' } });
        return;
    }
    if (isRequest) this.post({ id, result: {} });
  }

  private open(): void {
    if (this.isOpen) return;
    this.isOpen = true;
    if (this.size !== null) this.post({ method: METHODS.sizeChanged, params: this.size });
  }

  private close(): void {
    this.events.teardown();
    this.stop();
    for (const id of [...this.waiting.keys()]) this.settle(id)?.reject(new HostError('The viewer is closed.'));
  }
}
