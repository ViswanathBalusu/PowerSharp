<script lang="ts">
  import type { Snippet } from 'svelte';
  import type { HitMap, Ref } from '../lib/api/types';
  import { entriesAt, HitCycle, nameEntries, toImagePoint, type Point } from '../lib/canvas/hitTest';
  import { fit, requestSize } from '../lib/canvas/imageSizing';
  import SelectionOverlay from '../lib/canvas/SelectionOverlay.svelte';
  import Icon from '../lib/shell/Icon.svelte';
  import type { ViewerSlide } from './data';
  import type { ViewerSession } from './session.svelte';

  let { session, slide, children }: { session: ViewerSession; slide: ViewerSlide; children?: Snippet } = $props();

  /** What the bar, the strip and the reports take of the room beside the slide. */
  const BESIDE = 260;
  const LEAST = 160;
  const INLINE = 480;
  /** The most pixels to ask for. The server has a limit of its own. */
  const MOST = 2048;

  const t = $derived(session.words.t);
  let room = $state(0);
  let hovered = $state.raw<Ref | null>(null);
  let windowHeight = $state(0);
  const cycle = new HitCycle();

  const height = $derived.by(() => {
    const { host } = session;
    const given = host.displayMode === 'fullscreen' ? windowHeight || INLINE : Math.min(host.height ?? host.maxHeight ?? Infinity, INLINE + BESIDE);
    return Math.max(LEAST, given - BESIDE);
  });
  // The same size as the style of the slide has. The style does not wait for it: a size that follows from another one within a frame is what browsers warn about.
  const shown = $derived(fit({ width: room, height }, session.aspect));
  const name = $derived(slide.title === '' ? t('slide.Number', { number: slide.index }) : t('slide.titled', { number: slide.index, title: slide.title }));
  const picture = $derived(session.state.picture?.slide === slide.ref ? session.state.picture.content : null);
  // Until the large picture is there, the small one of the strip stands in for it.
  const thumbnail = $derived(session.state.thumbnails.get(slide.ref));
  const url = $derived(picture?.is === 'ready' ? picture.value.url : thumbnail?.is === 'ready' ? thumbnail.value : null);
  const map = $derived<HitMap | null>(picture?.is === 'ready' ? picture.value.map : null);
  const names = $derived(nameEntries(map?.entries ?? [], t));
  const isSelected = $derived(session.hasSelection);

  $effect(() => {
    if (room === 0) return;
    const { width, height } = requestSize(shown, window.devicePixelRatio, session.aspect);
    session.showSlide(slide.ref, Math.min(MOST, Math.max(width, height)));
  });

  $effect(() => {
    void slide.ref;
    cycle.reset();
    hovered = null;
  });

  function pointOf(event: MouseEvent): Point {
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    return { x: event.clientX - box.left, y: event.clientY - box.top };
  }

  function press(event: MouseEvent): void {
    if (map === null || event.detail === 2) return;
    const hit = cycle.pick(map.entries, pointOf(event), shown, map);
    if (hit === null) {
      if (isSelected) session.clear();
    } else if (event.shiftKey || event.ctrlKey || event.metaKey) session.toggle(hit.ref);
    else session.select(slide.ref, [hit.ref]);
  }

  function point(event: PointerEvent): void {
    if (map === null || event.pointerType === 'touch') return;
    hovered = entriesAt(map.entries, toImagePoint(pointOf(event), shown, map))[0]?.ref ?? null;
  }

  function keys(event: KeyboardEvent): void {
    const step = { PageDown: 1, PageUp: -1 }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      session.step(step);
    } else if (event.key === 'Escape' && isSelected) session.clear();
  }
</script>

<svelte:window bind:innerHeight={windowHeight} />

<!-- Keys that a control inside does not use. -->
<!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
<section aria-label={t('canvas.name')} onkeydown={keys}>
  <div class="stage" bind:clientWidth={room}>
    <!-- The list of elements below does the same for the keyboard. -->
    <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
    <div
      class="slide"
      data-testid="canvas"
      data-map={map === null ? 'loading' : map.slide}
      style:inline-size="min(100%, {height * session.aspect}px)"
      style:aspect-ratio={session.aspect}
      onclick={press}
      onpointermove={point}
      onpointerleave={() => (hovered = null)}
    >
      {#if url !== null}<img src={url} alt={name} draggable="false" />{/if}
      {#if map !== null}<SelectionOverlay {map} selection={session.elements} {hovered} />{/if}
      {#if picture?.is === 'failed'}
        <p class="failed problem">
          {t('viewer.pictureFailed')}
          {#if picture.code !== null}<span class="code">{picture.code}</span>{/if}
          <button type="button" class="button" onclick={session.retry}>{t('action.tryAgain')}</button>
        </p>
      {/if}
    </div>
  </div>
  <div class="bar">
    <div class="row">
      <button type="button" class="button plain icon" aria-label={t('canvas.previous')} disabled={slide.index === 1} onclick={() => session.step(-1)}><Icon name="back" /></button>
      <span class="place">{t('canvas.place', { number: slide.index, count: session.slides.length })}</span>
      <button type="button" class="button plain icon" aria-label={t('canvas.next')} disabled={slide.index === session.slides.length} onclick={() => session.step(1)}><Icon name="next" /></button>
    </div>
    <h2><bdi>{name}</bdi></h2>
    {@render children?.()}
  </div>
  <details>
    <summary>{t('elements.title', { count: map?.entries.length ?? 0 })}</summary>
    {#if map === null || map.entries.length === 0}
      <p class="hint">{t('elements.none')}</p>
    {:else}
      <ul aria-label={t('elements.list')}>
        {#each map.entries as entry (entry.ref)}
          <li>
            <button
              type="button"
              class="button"
              aria-pressed={session.elements.includes(entry.ref)}
              onclick={() => session.toggle(entry.ref)}
              onfocus={() => (hovered = entry.ref)}
              onblur={() => (hovered = null)}>{names.get(entry.ref)}</button
            >
          </li>
        {/each}
      </ul>
    {/if}
  </details>
  <div class="bar">
    <p class="hint" role="status" data-testid="selection" class:unseen={!isSelected}>
      {#if session.isSelectionLost}{t('viewer.selectionLost')}{:else if isSelected}{session.elements.length === 0
          ? t('viewer.selectedSlide', { slide: name })
          : t('viewer.selected', { slide: name, count: session.elements.length })}{/if}
    </p>
    {#if isSelected}<button type="button" class="button" onclick={() => session.clear()}>{t('viewer.clear')}</button>{/if}
  </div>
</section>

<style>
  section {
    display: grid;
    gap: var(--space-2);
    min-inline-size: 0;
    grid-template-columns: minmax(0, 1fr);
  }

  .stage {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    justify-items: center;
    min-inline-size: 0;
    overflow: hidden;
    padding: 1px;
  }

  .slide {
    position: relative;
    background: var(--sunken);
    box-shadow: 0 0 0 1px var(--line);
    touch-action: manipulation;
  }

  img {
    inline-size: 100%;
    block-size: 100%;
    object-fit: contain;
    user-select: none;
  }

  .failed {
    position: absolute;
    inset: 0;
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    align-content: center;
    justify-content: center;
    gap: var(--space-2);
    background: var(--danger-soft);
  }

  .bar {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-2);
  }

  .bar .row {
    flex-wrap: nowrap;
    gap: 0;
  }

  h2 {
    flex: 1 1 8rem;
    min-inline-size: 0;
    overflow: hidden;
    font-family: var(--font);
    font-size: var(--size-body);
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .place {
    min-inline-size: 3.5rem;
    text-align: center;
    font-size: var(--size-small);
    font-variant-numeric: tabular-nums;
    white-space: nowrap;
  }

  details {
    font-size: var(--size-small);
  }

  summary {
    min-block-size: 1.75rem;
    inline-size: fit-content;
    color: var(--muted);
    cursor: pointer;
  }

  ul {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-1);
    max-block-size: 9rem;
    padding: 3px;
    overflow-y: auto;
  }

  li .button {
    min-block-size: 1.75rem;
  }

  [aria-pressed='true'] {
    border: 2px solid var(--text);
    background: var(--accent-soft);
    font-weight: 700;
  }
</style>
