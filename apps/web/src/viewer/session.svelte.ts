import type { Ref } from '../lib/api/types';
import { Messages } from '../lib/i18n/t';
import { ViewerData, type ViewerState } from './data';
import { merge, readContext } from './hostContext';
import { Bridge, windowPort, type Port } from './protocol/bridge';
import type { DisplayMode, Json } from './protocol/messages';
import { SelectionReporter } from './selection';
import { VIEWER_VERSION } from './version';

/** Everything that the page shows, and everything that a person can do with it. */
export class ViewerSession {
  private context = $state.raw<Json>({});
  private readonly bridge: Bridge;
  private readonly data: ViewerData;
  private readonly reporter: SelectionReporter;

  state = $state.raw<ViewerState>()!;
  /** The host refused, or never answered. */
  isAlone = $state(false);
  isSelectionLost = $state(false);
  /** The slide on the canvas, which a person or the result of the tool chose. */
  private wanted = $state.raw<Ref | null>(null);
  elements = $state.raw<Ref[]>([]);
  /** A person has pointed at the slide or at elements on it, and the model was told. */
  hasSelection = $state(false);

  readonly host = $derived(readContext(this.context));
  readonly words = $derived(new Messages(this.host.locale === null ? (globalThis.navigator?.languages ?? ['en']) : [this.host.locale]));
  readonly slides = $derived(this.state.outline.is === 'ready' ? this.state.outline.value.slides : []);
  readonly aspect = $derived(this.state.outline.is === 'ready' ? this.state.outline.value.aspect : 16 / 9);
  readonly slide = $derived(this.slides.find((slide) => slide.ref === this.wanted) ?? this.slides.find((slide) => slide.ref === this.state.subject) ?? this.slides[0] ?? null);

  constructor(port: Port = windowPort(window)) {
    this.bridge = new Bridge(
      port,
      {
        context: (change) => (this.context = merge(this.context, change)),
        input: (args) => this.data.takeInput(args),
        result: (result) => {
          this.clear();
          this.wanted = null;
          this.data.takeResult(result);
        },
        cancelled: () => this.data.cancel(),
        teardown: () => this.data.dispose(),
      },
      VIEWER_VERSION,
    );
    this.data = new ViewerData(this.bridge, (state) => (this.state = state));
    this.state = this.data.state;
    this.reporter = new SelectionReporter(
      (context) => this.bridge.updateModelContext(context),
      (hasFailed) => (this.isSelectionLost = hasFailed),
    );
  }

  async start(): Promise<void> {
    try {
      await this.bridge.start();
    } catch {
      this.isAlone = true;
    }
  }

  /** A person goes to a slide, which selects it. */
  select(slide: Ref, elements: Ref[] = []): void {
    this.wanted = slide;
    this.elements = elements;
    const { deck } = this.state;
    if (deck === null) return;
    this.hasSelection = true;
    this.reporter.report({ deck, slide, elements });
  }

  toggle(element: Ref): void {
    if (this.slide === null) return;
    this.select(this.slide.ref, this.elements.includes(element) ? this.elements.filter((ref) => ref !== element) : [...this.elements, element]);
  }

  /** A person takes the selection back. The slide stays on the canvas. */
  clear(): void {
    this.wanted = this.slide?.ref ?? null;
    this.elements = [];
    this.hasSelection = false;
    this.reporter.report(null);
  }

  /** A person goes to what a ref names: a slide, or an element on it. */
  open(ref: Ref): void {
    const slide = /^slide:\d+/.exec(ref)?.[0];
    if (slide === undefined || !this.slides.some((item) => item.ref === slide)) return;
    const element = /^slide:\d+\/shape:\d+/.exec(ref)?.[0];
    this.select(slide, element === undefined ? [] : [element]);
  }

  step(by: number): void {
    const target = this.slides[this.slides.findIndex((slide) => slide.ref === this.slide?.ref) + by];
    if (target !== undefined) this.select(target.ref);
  }

  retry = (): void => this.data.retry();
  wantThumbnails = (refs: Iterable<Ref>): void => this.data.wantThumbnails(refs);
  showSlide = (slide: Ref, edge: number): void => this.data.showSlide(slide, edge);
  sizeChanged = (width: number, height: number): void => this.bridge.sizeChanged(width, height);

  /** Asks the host for the other display mode. The host says with its context which one it is then. */
  async setDisplayMode(mode: DisplayMode): Promise<void> {
    try {
      const actual = await this.bridge.requestDisplayMode(mode);
      if (actual !== null) this.context = merge(this.context, { displayMode: actual });
    } catch {
      // The host stays as it is, which a person sees.
    }
  }
}
