<script lang="ts">
  import Icon from '../lib/shell/Icon.svelte';
  import Changes from './Changes.svelte';
  import Findings from './Findings.svelte';
  import { applyLook } from './hostContext';
  import type { ViewerSession } from './session.svelte';
  import ViewerCanvas from './ViewerCanvas.svelte';
  import ViewerStrip from './ViewerStrip.svelte';

  // The deck viewer of MCP Apps (spec 41 section 6.9). It shows a deck beside the result of a tool, and lets a person point at slides and elements. It never changes the deck.
  let { session, root }: { session: ViewerSession; root?: HTMLElement } = $props();

  const t = $derived(session.words.t);
  const { state: view, host } = $derived(session);
  const isFull = $derived(host.displayMode === 'fullscreen');
  const failure = $derived(view.outline.is === 'failed' ? view.outline : null);
  let main = $state<HTMLElement>();

  const status = $derived.by(() => {
    if (session.isAlone) return t('viewer.alone');
    switch (view.phase) {
      case 'waiting':
        return t('viewer.waiting');
      case 'cancelled':
        return t('viewer.cancelled');
      case 'refused':
        return t('viewer.refused');
      case 'open':
        if (view.outline.is !== 'ready') return view.outline.is === 'failed' ? t('viewer.readFailed') : t('viewer.loading');
        return session.slides.length === 0 ? t('canvas.empty') : '';
    }
  });

  $effect(() => {
    if (root === undefined) return;
    applyLook(root, host);
    root.lang = session.words.locale;
    root.dir = session.words.direction;
  });

  // Inline, the viewer has the height of what it shows, and the host makes room for it. On the full screen the host has given all that there is.
  $effect(() => {
    if (main === undefined || isFull) return;
    const element = main;
    const observer = new ResizeObserver(() => {
      const { width, height } = element.getBoundingClientRect();
      session.sizeChanged(width, height);
    });
    observer.observe(element);
    return () => observer.disconnect();
  });
</script>

<main
  bind:this={main}
  class:full={isFull}
  aria-label={t('viewer.name')}
  style:--top="{host.insets[0]}px"
  style:--right="{host.insets[1]}px"
  style:--bottom="{host.insets[2]}px"
  style:--left="{host.insets[3]}px"
>
  <h1 class="unseen">{t('viewer.name')}</h1>
  <p role="status" class:unseen={status === ''} class:problem={view.phase === 'refused' || failure !== null}>
    {status}
    {#if view.phase === 'refused' && view.code !== null}<span class="code">{view.code}</span>{/if}
    {#if failure?.code != null}<span class="code">{failure.code}</span>{/if}
  </p>
  {#if failure !== null}
    <button type="button" class="button" onclick={session.retry}>{t('action.tryAgain')}</button>
  {/if}
  {#if view.phase === 'open' && session.slide !== null}
    <div class="deck">
      <div class="slides">
        <ViewerCanvas {session} slide={session.slide}>
          {#if host.canGoFullscreen || isFull}
            <button type="button" class="button plain" onclick={() => session.setDisplayMode(isFull ? 'inline' : 'fullscreen')}><Icon name="fit" />{isFull ? t('viewer.inline') : t('viewer.fullscreen')}</button>
          {/if}
        </ViewerCanvas>
        <ViewerStrip {session} />
      </div>
      <div class="reports">
        <Changes {session} change={view.change} />
        <Findings {session} findings={view.findings} />
      </div>
    </div>
  {/if}
</main>

<style>
  main {
    display: grid;
    align-content: start;
    gap: var(--space-3);
    /* The parts of a screen that something covers are on a side of the device, whatever the direction of the text. */
    padding: max(var(--top), var(--space-3)) max(var(--right), var(--space-3)) max(var(--bottom), var(--space-3)) max(var(--left), var(--space-3));
    background: var(--bg);
  }

  main.full {
    min-block-size: 100dvb;
  }

  .deck,
  .slides,
  .reports {
    display: grid;
    align-content: start;
    gap: var(--space-3);
    min-inline-size: 0;
    grid-template-columns: minmax(0, 1fr);
  }

  @media (min-width: 64rem) {
    .full .deck {
      grid-template-columns: minmax(0, 1fr) 20rem;
    }
  }
</style>
