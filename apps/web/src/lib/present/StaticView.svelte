<script lang="ts">
  import { untrack } from 'svelte';
  import type { AgentUiState } from '../api/types';
  import { fit, requestSize } from '../canvas/imageSizing';
  import { direction, t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Icon from '../shell/Icon.svelte';
  import Picture from '../shell/Picture.svelte';
  import { slideName } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import { shownSlides, targetOf } from './staticSlides';

  // The pictures of the slides, one after the other, on the whole screen (FR-AGT-438). It is no slide show: it plays no animation, no transition and no media, and nothing goes
  // on by itself.
  let { workspace, state: deck, view, onclose }: { workspace: string; state: AgentUiState; view: DeckView; onclose: () => void } = $props();

  const { api } = getApp();
  const start = untrack(() => view.slide?.ref ?? '');
  let innerWidth = $state(window.innerWidth);
  let innerHeight = $state(window.innerHeight);
  /** Whether the browser has answered. What takes the screen lies above a dialog that was opened before it, so in Safari the page would cover the slides. */
  let isSettled = $state(false);

  const slides = $derived(shownSlides(deck.slides, start));
  const at = $derived(Math.max(0, slides.findIndex((slide) => slide.ref === view.slide?.ref)));
  const slide = $derived(slides[at]);
  const aspect = $derived(deck.workspace.slideSize.widthEmu / deck.workspace.slideSize.heightEmu);
  const shown = $derived(fit({ width: innerWidth, height: innerHeight }, aspect));
  const path = $derived(slide === undefined ? null : api.slideImagePath(workspace, slide, deck.workspace.etag, requestSize(shown, window.devicePixelRatio, aspect)));

  $effect(() => {
    // The whole screen when the browser allows it, and the whole window otherwise. A dialog cannot take the screen itself, so the page does.
    let isLeaving = false;
    const leave = () => void document.exitFullscreen().catch(() => undefined);
    const page = document.documentElement;
    const settle = () => {
      // The person was faster than the browser.
      if (!isLeaving) isSettled = true;
      else if (document.fullscreenElement !== null) leave();
    };
    if (typeof page.requestFullscreen === 'function') page.requestFullscreen().then(settle, settle);
    else settle();
    const change = () => {
      if (document.fullscreenElement === null && !isLeaving) onclose();
    };
    document.addEventListener('fullscreenchange', change);
    return () => {
      isLeaving = true;
      document.removeEventListener('fullscreenchange', change);
      if (document.fullscreenElement !== null) leave();
    };
  });

  function go(target: number): void {
    const next = slides[target];
    if (next !== undefined) view.go(next.ref);
  }

  function keys(event: KeyboardEvent): void {
    // A button does what it says.
    if (event.ctrlKey || event.metaKey || event.altKey || ((event.key === ' ' || event.key === 'Enter') && event.target instanceof HTMLButtonElement)) return;
    const target = targetOf(event.key, at, slides.length, direction === 'rtl');
    if (target === null) return;
    event.preventDefault();
    go(target);
  }
</script>

<!-- A click on the picture takes the focus from the buttons, so the keys are heard wherever it is. The dialog is modal: nothing else takes them. -->
<svelte:window bind:innerWidth bind:innerHeight onkeydown={keys} />

{#if isSettled}
  <Dialog title={t('present.title')} full {onclose}>
    <div class="view" data-testid="present">
      <!-- The keys do the same. -->
      <!-- svelte-ignore a11y_click_events_have_key_events, a11y_no_static_element_interactions -->
      <div class="slide" style:width="{shown.width}px" onclick={() => go(at + 1)}>
        {#if slide !== undefined}<Picture {path} {aspect} alt={slideName(slide)} />{/if}
      </div>
      <div class="bar">
        <button type="button" class="button icon" aria-label={t('canvas.previous')} disabled={at === 0} onclick={() => go(at - 1)}><Icon name="back" /></button>
        <span class="place">{t('canvas.place', { number: at + 1, count: slides.length })}</span>
        <button type="button" class="button icon" aria-label={t('canvas.next')} disabled={at >= slides.length - 1} onclick={() => go(at + 1)}><Icon name="next" /></button>
        <!-- svelte-ignore a11y_autofocus -->
        <button type="button" class="button icon" aria-label={t('present.end')} title={t('present.end')} autofocus onclick={onclose}><Icon name="close" /></button>
      </div>
      <!-- The live region of the page is behind the dialog, where nobody hears it. -->
      <p class="unseen" role="status">{slide === undefined ? '' : slideName(slide)}</p>
    </div>
  </Dialog>
{/if}

<style>
  .view {
    display: grid;
    place-content: center;
    inline-size: 100%;
    block-size: 100%;
    background: #000000;
  }

  .bar {
    position: fixed;
    inset-block-end: var(--space-3);
    inset-inline-end: var(--space-3);
    display: flex;
    align-items: center;
    gap: var(--space-1);
    padding: var(--space-1);
    border: 1px solid var(--line);
    border-radius: var(--radius);
    background: var(--surface);
  }

  .bar .button {
    transition: none;
  }

  .place {
    min-inline-size: 3.5rem;
    text-align: center;
    font-size: var(--size-small);
    font-variant-numeric: tabular-nums;
  }
</style>
