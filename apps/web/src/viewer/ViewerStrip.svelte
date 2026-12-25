<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { windowOf } from './data';
  import type { ViewerSession } from './session.svelte';

  // The slides in a row. Only those in sight are built and only their pictures are asked for, so a deck of 500 slides costs no more than one of ten.
  let { session }: { session: ViewerSession } = $props();

  /** The width of one slide with the space after it, in rem, so that it grows with the text. */
  const EXTENT = 9;

  const t = $derived(session.words.t);
  let list = $state<HTMLOListElement>();
  let scroll = $state(0);
  let room = $state(0);
  let em = $state(16);

  const slides = $derived(session.slides);
  const extent = $derived(EXTENT * em);
  const current = $derived(slides.findIndex((slide) => slide.ref === session.slide?.ref));
  const built = $derived(windowOf(scroll, room, extent, slides.length, current).map((i) => slides[i]!));

  $effect(() => {
    void room;
    em = parseFloat(getComputedStyle(document.documentElement).fontSize) || 16;
  });

  $effect(() => session.wantThumbnails(built.map((slide) => slide.ref)));

  // Brings the slide of the canvas into sight. Only the strip moves.
  $effect(() => {
    const at = current * extent;
    if (current < 0 || list === undefined || room === 0) return;
    untrack(() => {
      const start = Math.abs(list!.scrollLeft);
      if (at >= start && at + extent <= start + room) return;
      const next = Math.max(0, at - (room - extent) / 2);
      list!.scrollLeft = session.words.direction === 'rtl' ? -next : next;
    });
  });

  async function keys(event: KeyboardEvent): Promise<void> {
    const onward = session.words.direction === 'rtl' ? -1 : 1;
    const target = { ArrowRight: current + onward, ArrowLeft: current - onward, Home: 0, End: slides.length - 1 }[event.key];
    if (target === undefined) return;
    event.preventDefault();
    const slide = slides[target];
    if (slide === undefined) return;
    session.select(slide.ref);
    await tick();
    list?.querySelector<HTMLElement>('[aria-current="true"]')?.focus({ preventScroll: true });
  }
</script>

<nav aria-label={t('strip.name')}>
  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <ol bind:this={list} bind:clientWidth={room} onscroll={() => (scroll = list?.scrollLeft ?? 0)} onkeydown={keys}>
    <li class="length" aria-hidden="true" role="presentation" style:inline-size="{slides.length * EXTENT}rem"></li>
    {#each built as slide (slide.ref)}
      {@const isCurrent = slide.ref === session.slide?.ref}
      {@const picture = session.state.thumbnails.get(slide.ref)}
      <li class="item" aria-setsize={slides.length} aria-posinset={slide.index} style:inset-inline-start="{(slide.index - 1) * EXTENT}rem">
        <!-- One stop for the Tab key, and the arrow keys from there. -->
        <button type="button" aria-current={isCurrent ? 'true' : undefined} tabindex={isCurrent ? 0 : -1} class:hidden={slide.hidden} onclick={() => session.select(slide.ref)}>
          <span class="picture" style:aspect-ratio={session.aspect}>
            {#if picture?.is === 'ready'}<img src={picture.value} alt="" draggable="false" />{:else if picture?.is === 'failed'}<span class="none">{t('picture.none')}</span>{/if}
          </span>
          <span class="title">{slide.index} <bdi>{slide.title === '' ? t('strip.noTitle') : slide.title}</bdi></span>
          {#if slide.hidden}<span class="note">{t('strip.hidden')}</span>{/if}
        </button>
      </li>
    {/each}
  </ol>
</nav>

<style>
  nav {
    min-inline-size: 0;
  }

  ol {
    position: relative;
    block-size: 9.5rem;
    overflow-x: auto;
    overflow-y: hidden;
    overscroll-behavior-inline: contain;
  }

  .length {
    block-size: 1px;
  }

  .item {
    position: absolute;
    inset-block-start: 0;
    inline-size: 9rem;
    padding: 4px;
  }

  button {
    display: grid;
    gap: 2px;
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

  .picture {
    display: grid;
    place-items: center;
    justify-self: center;
    max-inline-size: 100%;
    block-size: 4.5rem;
    background: var(--sunken);
    box-shadow: 0 0 0 1px var(--edge);
    overflow: hidden;
  }

  [aria-current] .picture {
    box-shadow: 0 0 0 3px var(--accent);
  }

  .hidden .picture {
    opacity: 0.45;
  }

  .none,
  .title,
  .note {
    font-size: var(--size-small);
  }

  .title {
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  [aria-current] .title {
    font-weight: 700;
  }

  .note {
    color: var(--muted);
  }
</style>
