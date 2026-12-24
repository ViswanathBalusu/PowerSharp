<script lang="ts">
  import { untrack } from 'svelte';
  import { isAbort } from '../api/problem';
  import type { AgentUiState, HitMap, Ref } from '../api/types';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import Picture from '../shell/Picture.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import ElementList from './ElementList.svelte';
  import { entriesAt, HitCycle, toImagePoint, type Point } from './hitTest';
  import { fit, nextZoom, requestSize, ZOOM_STEPS } from './imageSizing';
  import SelectionOverlay from './SelectionOverlay.svelte';

  let { workspace, state: deck, view }: { workspace: string; state: AgentUiState; view: DeckView } = $props();

  const { api } = getApp();
  let boxWidth = $state(0);
  let boxHeight = $state(0);
  let pixelRatio = $state(window.devicePixelRatio);
  let map = $state.raw<HitMap | null>(null);
  let scope = $state<'topLevel' | 'all'>('topLevel');
  let hovered = $state.raw<Ref | null>(null);
  const cycle = new HitCycle();

  const slide = $derived(view.slide);
  const aspect = $derived(deck.workspace.slideSize.widthEmu / deck.workspace.slideSize.heightEmu);
  const shown = $derived.by(() => {
    const size = fit({ width: boxWidth, height: boxHeight }, aspect);
    return { width: size.width * view.zoom, height: size.height * view.zoom };
  });
  const asked = $derived(requestSize(shown, pixelRatio, aspect));
  const path = $derived(slide === null || boxWidth === 0 ? null : api.slideImagePath(workspace, slide, deck.workspace.etag, asked));
  // The regions do not depend on the size of the picture, so one size serves for each zoom.
  const mapKey = $derived(slide === null ? null : `${slide.ref} ${slide.rev} ${deck.workspace.etag.split('-')[0]} ${scope}`);

  $effect(() => {
    // The ratio changes when a window goes to another screen or the browser zooms.
    const query = window.matchMedia(`(resolution: ${pixelRatio}dppx)`);
    const change = () => (pixelRatio = window.devicePixelRatio);
    query.addEventListener('change', change);
    return () => query.removeEventListener('change', change);
  });

  $effect(() => {
    if (mapKey === null) {
      map = null;
      return;
    }
    const request = new AbortController();
    untrack(() => {
      const ref = slide!.ref;
      if (map?.slide !== ref) {
        map = null;
        hovered = null;
      }
      cycle.reset();
      api.hitMap(workspace, ref, requestSize({ width: 1280, height: 1280 / aspect }, 1, aspect), scope, request.signal).then(
        (next) => {
          if (request.signal.aborted) return;
          map = next;
          view.keep(new Set(next.entries.map((entry) => entry.ref)));
        },
        (error: unknown) => {
          if (!isAbort(error)) notices.add('The elements of the slide could not be read', error);
        },
      );
    });
    return () => request.abort();
  });

  function pointOf(event: MouseEvent): Point {
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    return { x: event.clientX - box.left, y: event.clientY - box.top };
  }

  function press(event: MouseEvent): void {
    if (map === null) return;
    const hit = cycle.pick(map.entries, pointOf(event), shown, map);
    if (event.shiftKey || event.ctrlKey || event.metaKey) {
      if (hit !== null) view.toggle(hit.ref);
    } else view.select(hit === null ? [] : [hit.ref]);
  }

  function point(event: PointerEvent): void {
    if (map === null || event.pointerType === 'touch') return;
    hovered = entriesAt(map.entries, toImagePoint(pointOf(event), shown, map))[0]?.ref ?? null;
  }

  function keys(event: KeyboardEvent): void {
    const step = { PageDown: 1, PageUp: -1 }[event.key];
    if (step !== undefined) {
      event.preventDefault();
      view.step(step);
    } else if (event.key === 'Escape' && view.selection.length > 0) view.select([]);
  }
</script>

<!-- Keys that a control inside does not use. -->
<!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
<section aria-label="Slide" onkeydown={keys}>
  <div class="stage" bind:clientWidth={boxWidth} bind:clientHeight={boxHeight} class:zoomed={view.zoom > 1}>
    {#if slide === null}
      <p class="empty">No slides yet</p>
    {:else}
      <!-- The list of elements below does the same for the keyboard. -->
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <div
        class="slide"
        data-testid="canvas"
        data-map={map === null ? 'loading' : `${map.slide} ${map.rev} ${map.scope}`}
        style:width="{shown.width}px"
        onclick={press}
        ondblclick={() => {
          const group = map?.entries.find((entry) => view.selection.includes(entry.ref) && entry.kind === 'group');
          if (group !== undefined) scope = 'all';
        }}
        onpointermove={point}
        onpointerleave={() => (hovered = null)}
      >
        <Picture {path} {aspect} alt="Slide {slide.index}{slide.title === undefined || slide.title === '' ? '' : `: ${slide.title}`}" />
        {#if map !== null}<SelectionOverlay {map} selection={view.selection} {hovered} />{/if}
      </div>
    {/if}
  </div>
  {#if slide !== null}
    <div class="bar">
      <div class="row">
        <button type="button" class="button plain icon" aria-label="Previous slide" disabled={slide.index === 1} onclick={() => view.step(-1)}><Icon name="back" /></button>
        <span class="place">{slide.index} of {deck.slides.length}</span>
        <button type="button" class="button plain icon" aria-label="Next slide" disabled={slide.index === deck.slides.length} onclick={() => view.step(1)}><Icon name="next" /></button>
      </div>
      <div class="row">
        <button type="button" class="button plain icon" aria-label="Zoom out" disabled={view.zoom <= ZOOM_STEPS[0]} onclick={() => (view.zoom = nextZoom(view.zoom, -1))}><Icon name="minus" /></button>
        <span class="place" data-testid="zoom">{Math.round(view.zoom * 100)}%</span>
        <button type="button" class="button plain icon" aria-label="Zoom in" disabled={view.zoom >= ZOOM_STEPS.at(-1)!} onclick={() => (view.zoom = nextZoom(view.zoom, 1))}><Icon name="plus" /></button>
        <button type="button" class="button plain icon" aria-label="Fit the slide" title="Fit the slide" disabled={view.zoom === 1} onclick={() => (view.zoom = 1)}><Icon name="fit" /></button>
      </div>
    </div>
    <ElementList entries={map?.entries ?? []} {view} bind:scope onpoint={(ref) => (hovered = ref)} />
  {/if}
</section>

<style>
  section {
    display: grid;
    grid-template-rows: minmax(0, 1fr) auto auto;
    gap: var(--space-2);
    min-inline-size: 0;
    min-block-size: 0;
    padding: var(--space-4);
  }

  .stage {
    display: grid;
    place-content: safe center;
    min-inline-size: 0;
    min-block-size: 0;
    overflow: hidden;
  }

  .stage.zoomed {
    overflow: auto;
  }

  .slide {
    position: relative;
    box-shadow: 0 0 0 1px var(--line);
    touch-action: manipulation;
  }

  .empty {
    color: var(--muted);
    font-family: var(--font-title);
    font-size: var(--size-title);
  }

  .bar {
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    gap: var(--space-2);
  }

  .bar .row {
    flex-wrap: nowrap;
    gap: 0;
  }

  .place {
    min-inline-size: 3.5rem;
    text-align: center;
    font-size: var(--size-small);
    font-variant-numeric: tabular-nums;
    white-space: nowrap;
  }

  @media (max-width: 47.99rem) {
    section {
      padding: var(--space-3) var(--space-3) var(--space-2);
      grid-template-rows: auto auto auto;
    }

    .stage {
      block-size: min(56vi, 60dvb);
    }
  }
</style>
