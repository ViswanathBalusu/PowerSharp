import { SvelteMap } from 'svelte/reactivity';
import type { AgentUiState, ClientState, Ref, SlideSummary } from '../api/types';
import { t } from '../i18n/t';

const slideOf = (ref: Ref): Ref => ref.split('/')[0]!;

/** What the person looks at and points at. It belongs to the page and never to the deck, and it goes to the agent with each request (FR-AGT-411). */
export class DeckView {
  selection = $state.raw<Ref[]>([]);
  zoom = $state(1);
  /** Whether the agent is told the slide. The person can take it out of the message. */
  tellsSlide = $state(true);
  /** Whether the page goes along with the agent (FR-AGT-406). */
  follows = $state(true);

  /** The small pictures that the page has, by slide. One of them is shown at once when its slide is opened, until the large one is there (NFR-AGT-008). */
  readonly thumbnails = new SvelteMap<Ref, string>();

  private wanted = $state.raw<{ ref: Ref; index: number } | null>(null);

  constructor(private readonly state: () => AgentUiState | null) {}

  /** The slide on the canvas. When it is deleted, the one that took its place. */
  readonly slide = $derived.by((): SlideSummary | null => {
    const slides = this.state()?.slides ?? [];
    const { wanted } = this;
    return slides.find((slide) => slide.ref === wanted?.ref) ?? slides[Math.min(wanted?.index ?? 0, slides.length - 1)] ?? null;
  });

  /** The person goes to a slide. */
  go(ref: Ref): void {
    this.follows = false;
    this.show(ref);
  }

  /** The page follows the agent to a slide. */
  follow(ref: Ref): void {
    if (this.follows) this.show(ref);
  }

  private show(ref: Ref): void {
    const slides = this.state()?.slides ?? [];
    const index = slides.findIndex((slide) => slide.ref === ref);
    if (index < 0) return;
    if (ref !== this.slide?.ref) this.selection = [];
    this.wanted = { ref, index };
    this.tellsSlide = true;
  }

  /** Notes the address of the small picture of a slide, or that it is gone. */
  keepThumbnail(ref: Ref, url: string | null): void {
    if (url === null) this.thumbnails.delete(ref);
    else this.thumbnails.set(ref, url);
  }

  /** Goes on or back by some slides. */
  step(by: number): void {
    const slides = this.state()?.slides ?? [];
    const target = slides[slides.findIndex((slide) => slide.ref === this.slide?.ref) + by];
    if (target !== undefined) this.go(target.ref);
  }

  select(refs: Ref[]): void {
    this.selection = refs;
    if (refs.length > 0) this.tellsSlide = true;
  }

  toggle(ref: Ref): void {
    this.select(this.selection.includes(ref) ? this.selection.filter((item) => item !== ref) : [...this.selection, ref]);
  }

  /** Forgets selected elements that the slide no longer has. */
  keep(refs: ReadonlySet<Ref>): void {
    if (this.selection.some((ref) => !refs.has(ref))) this.selection = this.selection.filter((ref) => refs.has(ref));
  }

  /** Goes to what a ref names: a slide, or an element on it. */
  open(ref: Ref): void {
    this.go(slideOf(ref));
    const element = /^slide:\d+\/shape:\d+(?:\/shape:\d+)*/.exec(ref)?.[0];
    if (element !== undefined && this.slide?.ref === slideOf(ref)) this.select([element]);
  }

  /** What a ref is called, or null when its slide is not in the deck. */
  label = (ref: Ref): string | null => {
    const slide = this.state()?.slides.find((item) => item.ref === slideOf(ref));
    if (slide === undefined) return null;
    return t(ref.includes('/') ? 'slide.element' : 'slide.number', { number: slide.index });
  };

  toClient(): ClientState {
    return { currentSlide: this.tellsSlide ? (this.slide?.ref ?? null) : null, selection: this.selection.slice(0, 100), view: { zoom: this.zoom } };
  }
}
