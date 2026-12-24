<script lang="ts">
  import { untrack } from 'svelte';
  import { requestSize } from '../canvas/imageSizing';
  import type { AgentUiState } from '../api/types';
  import { getApp } from '../shell/context';
  import Picture from '../shell/Picture.svelte';
  import { count } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';

  let { workspace, state: deck, view }: { workspace: string; state: AgentUiState; view: DeckView } = $props();

  const { api } = getApp();
  let list = $state<HTMLOListElement>();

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

  function keys(event: KeyboardEvent): void {
    const { slides } = deck;
    const buttons = [...(list?.querySelectorAll('button') ?? [])];
    const at = buttons.indexOf(event.target as HTMLButtonElement);
    const target = { ArrowDown: at + 1, ArrowRight: at + 1, ArrowUp: at - 1, ArrowLeft: at - 1, Home: 0, End: slides.length - 1 }[event.key];
    const slide = target === undefined ? undefined : slides[target];
    if (target === undefined || at < 0) return;
    event.preventDefault();
    if (slide === undefined) return;
    view.go(slide.ref);
    buttons[target]?.focus();
  }
</script>

<nav aria-label="Slides">
  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <ol bind:this={list} onkeydown={keys}>
    {#each deck.slides as slide (slide.ref)}
      {@const isCurrent = slide.ref === current}
      <li>
        <!-- One stop for the Tab key, and the arrow keys from there. -->
        <button type="button" aria-current={isCurrent ? 'true' : undefined} tabindex={isCurrent ? 0 : -1} class:hidden={slide.hidden} onclick={() => view.go(slide.ref)}>
          <span class="number">{slide.index}</span>
          <span class="picture"><Picture path={api.slideImagePath(workspace, slide, deck.workspace.etag, size)} alt="" {aspect} lazy brief /></span>
          <span class="title">
            {slide.title === undefined || slide.title === '' ? 'No title' : slide.title}
            {#if slide.hidden}<span class="note">Hidden</span>{/if}
            {#if slide.lint.error + slide.lint.warning > 0}<span class="note">{count(slide.lint.error + slide.lint.warning, 'finding')}</span>{/if}
          </span>
        </button>
      </li>
    {/each}
  </ol>
</nav>

<style>
  nav {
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
  }
</style>
