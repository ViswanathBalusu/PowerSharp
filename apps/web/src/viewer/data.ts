import type { Counts, HitMap, HitMapEntry, Ref, Severity } from '../lib/api/types';
import { isObject, objectsOf, textOf, type Json, type ToolResult } from './protocol/messages';
import type { ReadOnlyTool } from './protocol/toolAllowList';

/** What the viewer asks of the server of the deck. Each request goes through the host. */
export interface DeckSource {
  callTool(name: ReadOnlyTool, args: Json): Promise<ToolResult>;
  readResource(uri: string): Promise<string>;
}

export interface ViewerSlide {
  ref: Ref;
  /** The place in the deck; the first slide has 1. */
  index: number;
  title: string;
  hidden: boolean;
}

/** One finding of the check, without the operations that would correct it: the viewer changes nothing. */
export interface ViewerFinding {
  ruleId: string;
  severity: Severity;
  ref: Ref;
  message: string;
}

/** What the last call of a tool did to the slides. */
export interface ViewerChange {
  isDryRun: boolean;
  slides: { slide: Ref; created: number; changed: number; deleted: number }[];
  /** Changes that belong to no slide, such as those of the theme. */
  others: number;
}

export type Loaded<T> = { is: 'loading' } | { is: 'failed'; code: string | null } | { is: 'ready'; value: T };

export interface SlidePicture {
  url: string;
  map: HitMap;
}

export interface ViewerState {
  /** Whether the tool still runs, was cancelled, failed or has a deck. */
  phase: 'waiting' | 'cancelled' | 'refused' | 'open';
  /** The code of the refusal of the tool. */
  code: string | null;
  deck: string | null;
  outline: Loaded<{ version: number; aspect: number; slides: ViewerSlide[] }>;
  findings: Loaded<{ items: ViewerFinding[]; counts: Counts; isIncomplete: boolean }>;
  /** What the last call changed, or null when its tool only read. */
  change: ViewerChange | null;
  /** The slide that the last call was about. */
  subject: Ref | null;
  thumbnails: ReadonlyMap<Ref, Loaded<string>>;
  picture: { slide: Ref; content: Loaded<SlidePicture> } | null;
}

/** The most requests at a time (spec 41 section 6.9). */
export const MOST_REQUESTS = 4;
/** The most small pictures that are kept. A deck can have more slides than a page should hold pictures. */
const MOST_THUMBNAILS = 80;
const THUMBNAIL_EDGE = 256;
const DEFAULT_ASPECT = 16 / 9;

const SLIDE = /^slide:\d+/;
const PICTURE = /^image\/(png|jpeg)$/;
const BASE64 = /^[A-Za-z0-9+/]+={0,2}$/;
const HANDLE = /^deck-[0-9a-f]{32}$/;
const CODE = /^PS[AL]?\d{4}$/;

/** A refusal, with the code of the tool when it gave one. */
class Refusal extends Error {
  constructor(readonly code: string | null) {
    super('refused');
  }
}

const slideOf = (ref: unknown): Ref | null => (typeof ref === 'string' ? (SLIDE.exec(ref)?.[0] ?? null) : null);
const numberOf = (value: unknown): number | null => (typeof value === 'number' && Number.isFinite(value) ? value : null);
const listOf = (value: unknown): unknown[] => (Array.isArray(value) ? value : []);
const handleOf = (value: unknown): string | null => (typeof value === 'string' && HANDLE.test(value) ? value : null);

/** The code of a failure, which a tool gives as JSON in its text. */
export function codeOf(result: ToolResult): string | null {
  for (const part of result.content) {
    try {
      const text: unknown = JSON.parse(textOf(part['text']) ?? 'null');
      const code = isObject(text) && isObject(text['error']) ? textOf(text['error']['code']) : null;
      if (code !== null && CODE.test(code)) return code;
    } catch {
      // It is not JSON, and so it has no code.
    }
  }
  return null;
}

/** The handle of the deck: from the result, from a link in it, or from what the tool was asked. */
export function findDeck(input: Json, result: ToolResult): string | null {
  const linked = result.content.map((part) => /^powersharp:\/\/decks\/([^/]+)\//.exec(textOf(part['uri']) ?? '')?.[1]);
  return [result.structuredContent?.['deck'], ...linked, input['deck']].map(handleOf).find((handle) => handle !== null) ?? null;
}

/** What a call changed. The result of apply_operations names the refs, and that of build_from_outline the new slides. */
export function readChange(result: Json): ViewerChange | null {
  const slides = new Map<Ref, ViewerChange['slides'][number]>();
  let others = 0;
  const count = (refs: unknown, kind: 'created' | 'changed' | 'deleted') => {
    for (const ref of listOf(refs)) {
      const slide = slideOf(ref);
      if (slide === null) {
        others++;
        continue;
      }
      const entry = slides.get(slide) ?? { slide, created: 0, changed: 0, deleted: 0 };
      entry[kind]++;
      slides.set(slide, entry);
    }
  };
  const isBatch = Array.isArray(result['operations']);
  if (!isBatch && !(Array.isArray(result['slides']) && 'isDryRun' in result)) return null;
  for (const operation of objectsOf(result['operations'])) {
    if (operation['status'] !== 'applied') continue;
    count(operation['created'], 'created');
    count(operation['changed'], 'changed');
    count(operation['deleted'], 'deleted');
  }
  if (!isBatch) for (const item of objectsOf(result['slides'])) count(objectsOf(item['slides']).map((slide) => slide['ref']), 'created');
  return { isDryRun: result['isDryRun'] === true, slides: [...slides.values()], others };
}

export function readOutline(text: string): { version: number; aspect: number; slides: ViewerSlide[] } {
  const view: unknown = JSON.parse(text);
  const deck = isObject(view) && isObject(view['deck']) ? view['deck'] : null;
  if (deck === null) throw new Refusal(null);
  const size = isObject(deck['slideSize']) ? deck['slideSize'] : {};
  const aspect = (numberOf(size['widthEmu']) ?? 0) / (numberOf(size['heightEmu']) ?? 0);
  const slides = objectsOf(deck['slides']).flatMap((slide) => {
    const ref = slideOf(slide['ref']);
    return ref === null ? [] : [{ ref, title: textOf(slide['title']) ?? '', hidden: slide['hidden'] === true }];
  });
  return {
    version: numberOf((view as Json)['version']) ?? 0,
    aspect: aspect >= 0.05 && aspect <= 20 ? aspect : DEFAULT_ASPECT,
    slides: slides.map((slide, i) => ({ ...slide, index: i + 1 })),
  };
}

const isSeverity = (value: unknown): value is Severity => value === 'error' || value === 'warning' || value === 'info';

export function readFindings(result: Json) {
  const items = objectsOf(result['findings']).flatMap((finding): ViewerFinding[] => {
    const { ruleId, severity, ref, message } = finding;
    return typeof ruleId === 'string' && isSeverity(severity) && typeof ref === 'string' && typeof message === 'string' ? [{ ruleId, severity, ref, message }] : [];
  });
  const counts: Counts = { error: 0, warning: 0, info: 0 };
  for (const item of items) counts[item.severity]++;
  return { items, counts, isIncomplete: result['truncated'] === true || objectsOf(result['notes']).some((note) => note['kind'] === 'findingsTruncated') };
}

/** The picture of a result as a data: address, which is the only kind that the default policy of MCP Apps shows. Nothing but a raster image in base64 becomes one. */
export function pictureOf(result: ToolResult): string | null {
  const image = result.content.find((part) => part['type'] === 'image');
  const type = textOf(image?.['mimeType']) ?? '';
  const data = textOf(image?.['data']) ?? '';
  return PICTURE.test(type) && BASE64.test(data) ? `data:${type};base64,${data}` : null;
}

export function readMap(slide: Ref, result: Json): HitMap {
  const entries = objectsOf(result['entries']).flatMap((entry): HitMapEntry[] => {
    const box = isObject(entry['bounds']) ? entry['bounds'] : {};
    const [x, y, width, height] = ['x', 'y', 'width', 'height'].map((name) => numberOf(box[name]));
    const { ref, kind } = entry;
    if (typeof ref !== 'string' || slideOf(ref) !== slide || typeof kind !== 'string' || x == null || y == null || width == null || height == null) return [];
    return [{ ref, kind, bounds: { x, y, width, height } }];
  });
  const version = numberOf(result['version']) ?? 0;
  return { slide, rev: version, deckVersion: version, width: numberOf(result['width']) ?? 1, height: numberOf(result['height']) ?? 1, scale: numberOf(result['scale']) ?? 1, scope: 'topLevel', entries };
}

/** Lets a few requests run at a time. What nobody waits for any more is not sent. */
class Queue {
  private running = 0;
  private waiting: { isWanted: () => boolean; run: () => Promise<void> }[] = [];

  constructor(private readonly most: number) {}

  /** @param isUrgent Whether it goes before what waits already. */
  add(run: () => Promise<void>, isWanted: () => boolean = () => true, isUrgent = false): void {
    if (isUrgent) this.waiting.unshift({ isWanted, run });
    else this.waiting.push({ isWanted, run });
    this.next();
  }

  clear(): void {
    this.waiting = [];
  }

  private next(): void {
    while (this.running < this.most) {
      const job = this.waiting.shift();
      if (job === undefined) return;
      if (!job.isWanted()) continue;
      this.running++;
      void job.run().finally(() => {
        this.running--;
        this.next();
      });
    }
  }
}

const NOTHING: ViewerState = {
  phase: 'waiting',
  code: null,
  deck: null,
  outline: { is: 'loading' },
  findings: { is: 'loading' },
  change: null,
  subject: null,
  thumbnails: new Map(),
  picture: null,
};

/**
 * What the viewer knows of the deck (FR-AGT-332). It comes from the result of the tool, and the rest from the server: the slides with `resources/read`, the pictures with `render_slide` and the
 * findings with `lint_presentation`. Nothing that comes is trusted: each member is looked at, and what does not have its form is left out.
 */
export class ViewerData {
  private input: Json = {};
  private queue = new Queue(MOST_REQUESTS);
  /** Goes up with each result, so that an answer for an earlier one is dropped. */
  private round = 0;
  private wanted: ReadonlySet<Ref> = new Set();
  private asked: { slide: Ref; edge: number } | null = null;

  state: ViewerState = NOTHING;

  constructor(
    private readonly source: DeckSource,
    private readonly changed: (state: ViewerState) => void,
  ) {}

  takeInput(args: Json): void {
    this.input = args;
  }

  cancel(): void {
    this.reset({ phase: 'cancelled' });
  }

  /** Forgets everything, with all pictures. */
  dispose(): void {
    this.reset({});
  }

  takeResult(result: ToolResult): void {
    const content = result.structuredContent ?? {};
    const change = readChange(content);
    if (result.isError) {
      this.reset({ phase: 'refused', code: codeOf(result), change });
      return;
    }
    const subject = slideOf(content['slide']) ?? slideOf(this.input['slide']) ?? change?.slides.find((slide) => slide.deleted === 0)?.slide ?? null;
    this.reset({ phase: 'open', deck: findDeck(this.input, result), change, subject });
    this.load(content);
  }

  /** Asks again for what could not be read. */
  retry(): void {
    const { outline, findings, thumbnails, picture } = this.state;
    if (outline.is === 'failed') this.loadOutline();
    if (findings.is === 'failed') this.loadFindings();
    if ([...thumbnails.values()].some((item) => item.is === 'failed')) {
      this.set({ thumbnails: new Map([...thumbnails].filter(([, item]) => item.is !== 'failed')) });
      this.loadThumbnails();
    }
    if (picture?.content.is === 'failed') {
      const { asked } = this;
      this.asked = null;
      if (asked !== null) this.showSlide(asked.slide, asked.edge);
    }
  }

  /** Says which slides are in sight. Only their pictures are asked for. */
  wantThumbnails(refs: Iterable<Ref>): void {
    this.wanted = new Set(refs);
    this.loadThumbnails();
  }

  /** Shows a slide in a size. The picture that is there stays until the one of the new size has come. */
  showSlide(slide: Ref, edge: number): void {
    if (this.asked?.slide === slide && this.asked.edge === edge) return;
    this.asked = { slide, edge };
    const { asked } = this;
    if (this.state.picture?.slide !== slide) this.set({ picture: { slide, content: { is: 'loading' } } });
    this.ask(
      async () => {
        const result = await this.call('render_slide', { slide, marks: false, maxLongEdge: edge });
        const url = pictureOf(result);
        if (url === null) throw new Refusal(null);
        return { url, map: readMap(slide, result.structuredContent ?? {}) };
      },
      (content) => this.set({ picture: { slide, content } }),
      () => this.asked === asked,
      true,
    );
  }

  private load(content: Json): void {
    // Without a handle anywhere, the tool took the only open deck, and so does the viewer.
    if (this.state.deck === null) {
      this.ask(
        async () => {
          const decks = objectsOf((await this.call('list_open_presentations', {})).structuredContent?.['decks']);
          const handle = decks.length === 1 ? handleOf(decks[0]!['deck']) : null;
          if (handle === null) throw new Refusal(null);
          return handle;
        },
        (deck) => {
          if (deck.is === 'ready') {
            this.set({ deck: deck.value });
            this.load(content);
          } else if (deck.is === 'failed') this.set({ outline: deck, findings: deck });
        },
      );
      return;
    }
    this.loadOutline();
    if (Array.isArray(content['findings'])) this.set({ findings: { is: 'ready', value: readFindings(content) } });
    else this.loadFindings();
  }

  private loadOutline(): void {
    const { deck } = this.state;
    if (deck === null) {
      this.load({});
      return;
    }
    this.set({ outline: { is: 'loading' } });
    this.ask(
      async () => readOutline(await this.source.readResource(`powersharp://decks/${deck}/view?detail=outline`)),
      (outline) => this.set({ outline }),
      () => true,
      true,
    );
  }

  private loadFindings(): void {
    if (this.state.deck === null) return;
    this.set({ findings: { is: 'loading' } });
    this.ask(
      async () => readFindings((await this.call('lint_presentation', {})).structuredContent ?? {}),
      (findings) => this.set({ findings }),
    );
  }

  private loadThumbnails(): void {
    if (this.state.deck === null) return;
    for (const slide of this.wanted) {
      if (this.state.thumbnails.has(slide)) continue;
      this.keepThumbnail(slide, { is: 'loading' });
      this.ask(
        async () => {
          const url = pictureOf(await this.call('render_slide', { slide, marks: false, maxLongEdge: THUMBNAIL_EDGE }));
          if (url === null) throw new Refusal(null);
          return url;
        },
        (picture) => this.keepThumbnail(slide, picture),
        () => {
          if (this.wanted.has(slide)) return true;
          // It is out of sight before its turn came. The next time that it is in sight, it is asked for again.
          const thumbnails = new Map(this.state.thumbnails);
          thumbnails.delete(slide);
          this.set({ thumbnails });
          return false;
        },
      );
    }
  }

  private keepThumbnail(slide: Ref, picture: Loaded<string>): void {
    const thumbnails = new Map(this.state.thumbnails);
    thumbnails.delete(slide);
    thumbnails.set(slide, picture);
    for (const old of thumbnails.keys()) {
      if (thumbnails.size <= MOST_THUMBNAILS) break;
      if (!this.wanted.has(old)) thumbnails.delete(old);
    }
    this.set({ thumbnails });
  }

  private async call(name: ReadOnlyTool, args: Json): Promise<ToolResult> {
    const result = await this.source.callTool(name, this.state.deck === null ? args : { deck: this.state.deck, ...args });
    if (result.isError) throw new Refusal(codeOf(result));
    return result;
  }

  private ask<T>(work: () => Promise<T>, done: (result: Loaded<T>) => void, isWanted: () => boolean = () => true, isUrgent = false): void {
    const { round } = this;
    const isCurrent = () => round === this.round;
    this.queue.add(
      async () => {
        let result: Loaded<T>;
        try {
          result = { is: 'ready', value: await work() };
        } catch (error) {
          result = { is: 'failed', code: error instanceof Refusal ? error.code : null };
        }
        if (isCurrent()) done(result);
      },
      () => isCurrent() && isWanted(),
      isUrgent,
    );
  }

  private reset(state: Partial<ViewerState>): void {
    this.round++;
    this.queue.clear();
    this.asked = null;
    this.state = NOTHING;
    this.set(state);
  }

  private set(state: Partial<ViewerState>): void {
    this.state = { ...this.state, ...state };
    this.changed(this.state);
  }
}

/** The part of a long strip that is built: the slides in sight and a few beside them, and the one that has the Tab key, so that the keyboard always finds the strip. */
export function windowOf(scroll: number, room: number, extent: number, count: number, current: number, beside = 2): number[] {
  if (count === 0) return [];
  const first = Math.min(count - 1, Math.max(0, Math.floor(Math.abs(scroll) / extent) - beside));
  const last = Math.min(count - 1, Math.floor((Math.abs(scroll) + Math.max(0, room)) / extent) + beside);
  const items = Array.from({ length: Math.max(0, last - first + 1) }, (_, i) => first + i);
  if (current >= 0 && current < count && !items.includes(current)) items.push(current);
  return items.sort((a, b) => a - b);
}
