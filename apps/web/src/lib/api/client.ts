import { ApiError, isAbort, readProblem, toApiError } from './problem';
import type {
  AgentUiState,
  ArtifactSummary,
  Config,
  HitMap,
  Interaction,
  TemplateInfo,
  ThreadInfo,
  ThreadMessage,
  UploadInfo,
  WorkspaceInfo,
} from './types';

/** Where the client gets its token. It never keeps one itself. */
export interface TokenSource {
  /** The token for the next request, or null when nobody is signed in. */
  get(): Promise<string | null>;
  /** The server did not take the token. */
  rejected(token: string): void;
}

export type FetchFunction = (input: string, init?: RequestInit) => Promise<Response>;

/** Lets a few requests run at a time. Browsers open six connections to a server of HTTP/1.1, and two of them are event streams. */
export class RequestQueue {
  private running = 0;
  private readonly waiting: (() => void)[] = [];

  constructor(private readonly most: number) {}

  async run<T>(work: () => Promise<T>, signal?: AbortSignal): Promise<T> {
    while (this.running >= this.most) await new Promise<void>((resolve) => this.waiting.push(resolve));
    this.running++;
    try {
      signal?.throwIfAborted();
      return await work();
    } finally {
      this.running--;
      this.waiting.shift()?.();
    }
  }
}

/** The name goes into a header, because addresses end up in logs. */
function disposition(name: string): string {
  const encoded = encodeURIComponent(name).replace(/['()*]/g, (c) => '%' + c.charCodeAt(0).toString(16).toUpperCase());
  return `attachment; filename*=UTF-8''${encoded}`;
}

const segment = encodeURIComponent;

/** The number in the ref of a slide, which its addresses use. */
export function slideId(ref: string): string {
  return /^slide:(\d+)/.exec(ref)?.[1] ?? '0';
}

/**
 * The REST API of the agent server (spec 41 section 5.6). Every request has the token in its Authorization header; no address ever has one, nor a title or text of a deck
 * (FR-AGT-414).
 */
export class ApiClient {
  private readonly images = new RequestQueue(3);

  constructor(
    private readonly tokens: TokenSource,
    private readonly fetch: FetchFunction = (input, init) => globalThis.fetch(input, init),
  ) {}

  /** Sends a request with the token. Throws an ApiError when the answer is not a success. */
  async send(path: string, init: RequestInit = {}): Promise<Response> {
    const token = await this.tokens.get();
    const headers = new Headers(init.headers);
    if (token !== null) headers.set('Authorization', `Bearer ${token}`);
    let response: Response;
    try {
      response = await this.fetch(path, { ...init, headers, credentials: 'omit', redirect: 'error', referrerPolicy: 'no-referrer' });
    } catch (error) {
      throw isAbort(error) ? error : toApiError(error);
    }
    if (response.ok) return response;
    if (response.status === 401 && token !== null) this.tokens.rejected(token);
    throw await readProblem(response);
  }

  private async json<T>(path: string, init?: RequestInit): Promise<T> {
    const response = await this.send(path, init);
    return (await response.json()) as T;
  }

  private post<T>(path: string, body?: unknown, signal?: AbortSignal): Promise<T> {
    return this.json<T>(path, {
      method: 'POST',
      ...(body === undefined ? {} : { body: JSON.stringify(body), headers: { 'Content-Type': 'application/json' } }),
      ...(signal === undefined ? {} : { signal }),
    });
  }

  private postFile<T>(path: string, file: File): Promise<T> {
    return this.json<T>(path, {
      method: 'POST',
      body: file,
      headers: { 'Content-Type': 'application/octet-stream', 'Content-Disposition': disposition(file.name) },
    });
  }

  config = (): Promise<Config> => this.json('/api/v1/config');

  templates = async (): Promise<TemplateInfo[]> => (await this.json<{ templates: TemplateInfo[] }>('/api/v1/templates')).templates;

  workspaces = async (): Promise<WorkspaceInfo[]> => (await this.json<{ workspaces: WorkspaceInfo[] }>('/api/v1/workspaces')).workspaces;

  createWorkspace = (request: { title?: string; templateId?: string }): Promise<WorkspaceInfo> => this.post('/api/v1/workspaces', request);

  createWorkspaceFrom = (file: File): Promise<WorkspaceInfo> => this.postFile('/api/v1/workspaces', file);

  renameWorkspace = (id: string, title: string): Promise<WorkspaceInfo> =>
    this.json(this.at(id), { method: 'PATCH', body: JSON.stringify({ title }), headers: { 'Content-Type': 'application/json' } });

  deleteWorkspace = async (id: string): Promise<void> => {
    await this.send(this.at(id), { method: 'DELETE' });
  };

  state = (id: string): Promise<AgentUiState> => this.json(this.at(id, 'state'));

  events = (id: string, after: number | null, signal: AbortSignal): Promise<Response> =>
    this.send(this.at(id, 'events'), {
      headers: { Accept: 'text/event-stream', ...(after === null ? {} : { 'Last-Event-ID': String(after) }) },
      cache: 'no-store',
      signal,
    });

  threads = async (id: string): Promise<ThreadInfo[]> => (await this.json<{ threads: ThreadInfo[] }>(this.at(id, 'threads'))).threads;

  createThread = (id: string): Promise<ThreadInfo> => this.post(this.at(id, 'threads'));

  thread = (id: string, thread: string): Promise<{ thread: ThreadInfo; messages: ThreadMessage[] }> => this.json(this.at(id, 'threads', thread));

  cancelRun = async (run: string): Promise<void> => {
    await this.send(`/api/v1/runs/${segment(run)}/cancel`, { method: 'POST' });
  };

  interaction = (id: string, interaction: string): Promise<Interaction> => this.json(this.at(id, 'interactions', interaction));

  /** Undoes or redoes one step, unless the deck has another version by now. */
  history = (id: string, direction: 'undo' | 'redo', version: number): Promise<{ versionBefore: number; versionAfter: number; steps: number }> =>
    this.post(this.at(id, direction), { ifMatchVersion: version });

  upload = (id: string, file: File): Promise<UploadInfo> => this.postFile(this.at(id, 'files'), file);

  exportDeck = async (id: string, format: string, target: string): Promise<ArtifactSummary> =>
    (await this.post<{ artifact: ArtifactSummary }>(this.at(id, 'exports'), { format, output: { target } })).artifact;

  hitMap = (id: string, slide: string, size: Size, scope: 'topLevel' | 'all', signal: AbortSignal): Promise<HitMap> =>
    this.json(`${this.at(id, 'slides', slideId(slide), 'hitmap')}?width=${size.width}&height=${size.height}&scope=${scope}`, { signal });

  /** A picture as bytes, with the token in the header. */
  picture = (path: string, signal: AbortSignal): Promise<Blob> =>
    this.images.run(async () => (await this.send(path, { signal })).blob(), signal);

  /**
   * The address of a picture of a slide. The rev and the loaded deck are in it, so the picture behind an address never changes (spec 41 section 6.7).
   */
  slideImagePath(id: string, slide: { ref: string; rev: number }, etag: string, size: Size): string {
    const hyphen = etag.lastIndexOf('-');
    const deck = hyphen < 0 ? etag : etag.slice(0, hyphen);
    return `${this.at(id, 'slides', slideId(slide.ref), 'image')}?width=${size.width}&height=${size.height}&rev=${slide.rev}&deck=${segment(deck)}`;
  }

  previewPath = (id: string, interaction: string, number: number): string => this.at(id, 'interactions', interaction, 'previews', String(number));

  deck = async (id: string): Promise<Blob> => (await this.send(this.at(id, 'deck'))).blob();

  artifact = async (id: string, artifact: string): Promise<Blob> => (await this.send(this.at(id, 'artifacts', artifact))).blob();

  private at(id: string, ...rest: string[]): string {
    return '/api/v1/workspaces/' + [id, ...rest].map(segment).join('/');
  }
}

export interface Size {
  width: number;
  height: number;
}

export { ApiError };
