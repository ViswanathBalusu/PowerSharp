<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { requestSize } from '../canvas/imageSizing';
  import type { AgentUiState, Ref } from '../api/types';
  import type { DeckEditor } from '../edits/deckEditor.svelte';
  import SlideActions from '../edits/SlideActions.svelte';
  import { direction, t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Picture from '../shell/Picture.svelte';
  import { indexAfter, sortable, type Drop } from '../shell/sortable';
  import type { DeckView } from '../workspaces/deckView.svelte';

  let { workspace, state: deck, view, editor }: { workspace: string; state: AgentUiState; view: DeckView; editor: DeckEditor } = $props();

  const { api } = getApp();
  let list = $state<HTMLOListElement>();
  let actions = $state<SlideActions>();
  let over = $state.raw<Drop | null>(null);

  const aspect = $derived(deck.workspace.slideSize.widthEmu / deck.workspace.slideSize.heightEmu);
  const size = $derived(requestSize({ width: 176, height: 176 / aspect }, window.devicePixelRatio, aspect));
  const current = $derived(view.slide?.ref);

  $effect(() => {
    if (current === undefined) return;
    untrack(() => {
      const button = list?.querySelector<HTMLElement>('[aria-current="true"]')?.closest('li');
      if (list === undefined || button === null || button === undefined) return;
      // Only the strip moves, and not the page.
      const outer = list.getBoundingClientRect();
      const inner = button.getBoundingClientRect();
      if (inner.top < outer.top || inner.bottom > outer.bottom) list.scrollTop += inner.top - outer.top - (outer.height - inner.height) / 2;
      if (inner.left < outer.left || inner.right > outer.right) list.scrollLeft += inner.left - outer.left - (outer.width - inner.width) / 2;
    });
  });

  // Where the strip runs from right to left, the next slide is on the left.
  const onward = direction === 'rtl' ? -1 : 1;

  const items = (): HTMLElement[] => [...(list?.querySelectorAll<HTMLElement>('li') ?? [])];

  /** A list that is put in another order loses the focus. */
  async function focus(ref: Ref | undefined): Promise<void> {
    await tick();
    const item = items()[deck.slides.findIndex((slide) => slide.ref === ref)];
    item?.querySelector('button')?.focus();
  }

  async function move(at: number, to: (from: number) => number): Promise<void> {
    const ref = deck.slides[at]?.ref;
    if (ref === undefined) return;
    view.go(ref);
    if ((await actions?.place(ref, to)) === true) await focus(ref);
  }

  function drop(from: number, place: Drop): void {
    const to = indexAfter(from, place);
    if (to !== null) void move(from, () => to);
  }

  function keys(event: KeyboardEvent): void {
    const { slides } = deck;
    const buttons = [...(list?.querySelectorAll('button') ?? [])];
    const at = buttons.indexOf(event.target as HTMLButtonElement);
    const step = { ArrowDown: 1, ArrowUp: -1, ArrowRight: onward, ArrowLeft: -onward }[event.key];
    if (at >= 0 && event.altKey && step !== undefined) {
      // As in most programs: the arrow keys go through the slides, and with the Alt key they take the slide along.
      event.preventDefault();
      // A key that is held down does not run ahead of the deck.
      if (!event.repeat || !editor.isSending) void move(at, (from) => from + step);
      return;
    }
    if (at >= 0 && event.key === 'Delete') {
      event.preventDefault();
      if (!event.repeat) void actions?.remove().then(() => focus(view.slide?.ref));
      return;
    }
    const target = { ArrowDown: at + 1, ArrowUp: at - 1, ArrowRight: at + onward, ArrowLeft: at - onward, Home: 0, End: slides.length - 1 }[event.key];
    const slide = target === undefined ? undefined : slides[target];
    if (target === undefined || at < 0) return;
    event.preventDefault();
    if (slide === undefined) return;
    view.go(slide.ref);
    buttons[target]?.focus();
  }
</script>

<nav aria-label={t('strip.name')}>
  <SlideActions bind:this={actions} state={deck} {view} {editor} />
  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <ol bind:this={list} onkeydown={keys}>
    {#each deck.slides as slide, i (slide.ref)}
      {@const isCurrent = slide.ref === current}
      <li class:before={over?.index === i && !over.isAfter} class:after={over?.index === i && over.isAfter}>
        <!-- One stop for the Tab key, and the arrow keys from there. -->
        <button type="button" aria-current={isCurrent ? 'true' : undefined} tabindex={isCurrent ? 0 : -1} class:hidden={slide.hidden} onclick={() => view.go(slide.ref)}
          {@attach sortable(() => items()[i] ?? null, {
            items,
            isHorizontal: () => getComputedStyle(list!).gridAutoFlow === 'column',
            isRtl: direction === 'rtl',
            takesTouch: false,
            onpreview: (next) => (over = next),
            ondrop: drop,
          })}>
          <span class="number">{slide.index}</span>
          <span class="picture"><Picture path={api.slideImagePath(workspace, slide, deck.workspace.etag, size)} alt="" {aspect} lazy brief onshown={(url) => view.keepThumbnail(slide.ref, url)} /></span>
          <span class="title">
            <bdi>{slide.title === undefined || slide.title === '' ? t('strip.noTitle') : slide.title}</bdi>
            {#if slide.hidden}<span class="note">{t('strip.hidden')}</span>{/if}
            {#if slide.lint.error + slide.lint.warning > 0}<span class="note">{t('count.findings', { count: slide.lint.error + slide.lint.warning })}</span>{/if}
          </span>
        </button>
      </li>
    {/each}
  </ol>
</nav>

<style>
  nav {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    min-block-size: 0;
    min-inline-size: 0;
  }

  ol {
    display: grid;
    align-content: start;
    gap: var(--space-2);
    block-size: 100%;
    padding: var(--space-4) var(--space-3);
    overflow-y: auto;
    overscroll-behavior: contain;
  }

  li {
    position: relative;
    min-inline-size: 0;
  }

  /* Where a slide that is dragged would go. */
  li.before::before,
  li.after::before {
    content: '';
    position: absolute;
    z-index: 1;
    inset-inline: 0;
    block-size: 3px;
    background: var(--accent);
  }

  li.before::before {
    inset-block-start: -6px;
  }

  li.after::before {
    inset-block-end: -6px;
  }

  button {
    display: grid;
    grid-template-columns: 1.4rem minmax(0, 1fr);
    gap: var(--space-1) var(--space-1);
    inline-size: 100%;
    padding: var(--space-1);
    border: 0;
    border-radius: var(--radius);
    background: transparent;
    text-align: start;
    cursor: pointer;
  }

  button:hover {
    background: var(--sunken);
  }

  [aria-current] {
    background: var(--accent-soft);
  }

  .number {
    font-size: var(--size-small);
    font-variant-numeric: tabular-nums;
    color: var(--muted);
  }

  [aria-current] .number {
    color: var(--accent);
    font-weight: 700;
  }

  .picture {
    box-shadow: 0 0 0 1px var(--line);
  }

  [aria-current] .picture {
    box-shadow: 0 0 0 2px var(--accent);
  }

  .hidden .picture {
    opacity: 0.45;
  }

  .title {
    grid-column: 2;
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
    font-size: var(--size-small);
  }

  .note {
    display: block;
    color: var(--muted);
  }

  @media (max-width: 71.99rem) {
    ol {
      grid-auto-flow: column;
      grid-auto-columns: 9rem;
      justify-content: start;
      block-size: auto;
      padding: var(--space-2) var(--space-3);
      overflow-x: auto;
      overflow-y: hidden;
    }

    li.before::before,
    li.after::before {
      inset-block: 0;
      inset-inline: auto;
      inline-size: 3px;
      block-size: auto;
    }

    li.before::before {
      inset-inline-start: -6px;
    }

    li.after::before {
      inset-inline-end: -6px;
    }
  }
</style>
