<script lang="ts">
  import type { Snippet } from 'svelte';

  // The frame of a deck. Wide windows have the strip, the slide and the conversation side by side, middle ones the strip below the slide, and phones all of it below each
  // other (FR-AGT-422). At 200% zoom a desktop window is a middle one, and at 400% a phone.
  let { header, banner, strip, canvas, chat }: { header: Snippet; banner: Snippet; strip: Snippet; canvas: Snippet; chat: Snippet } = $props();
</script>

<div class="shell">
  <header>{@render header()}</header>
  <div class="banner">{@render banner()}</div>
  <main>
    <div class="strip">{@render strip()}</div>
    <div class="canvas">{@render canvas()}</div>
    <div class="chat">{@render chat()}</div>
  </main>
</div>

<style>
  .shell {
    display: grid;
    grid-template-rows: auto auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    block-size: 100dvb;
  }

  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-2) var(--space-3);
    padding: var(--space-2) var(--space-4);
    border-block-end: 1px solid var(--line);
    background: var(--surface);
  }

  main {
    display: grid;
    grid-template-columns: 13rem minmax(0, 1fr) clamp(22rem, 30vi, 34rem);
    grid-template-rows: minmax(0, 1fr);
    grid-template-areas: 'strip canvas chat';
    min-block-size: 0;
  }

  main > div {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: minmax(0, 1fr);
    min-block-size: 0;
    min-inline-size: 0;
  }

  .strip {
    grid-area: strip;
    border-inline-end: 1px solid var(--line);
  }

  .canvas {
    grid-area: canvas;
  }

  .chat {
    grid-area: chat;
    border-inline-start: 1px solid var(--line);
  }

  @media (max-width: 71.99rem) {
    main {
      grid-template-columns: minmax(0, 1fr) clamp(20rem, 40vi, 28rem);
      grid-template-rows: minmax(0, 1fr) auto;
      grid-template-areas:
        'canvas chat'
        'strip chat';
    }

    .strip {
      border-inline-end: 0;
      border-block-start: 1px solid var(--line);
    }
  }

  @media (max-width: 47.99rem) {
    .shell {
      block-size: auto;
      min-block-size: 100dvb;
    }

    header {
      padding-inline: var(--space-3);
    }

    /* The page scrolls here, and what happened has to be seen from every place. */
    .banner {
      position: sticky;
      z-index: 1;
      inset-block-start: 0;
    }

    main {
      grid-template-columns: minmax(0, 1fr);
      grid-template-rows: auto auto minmax(20rem, 1fr);
      grid-template-areas: 'canvas' 'strip' 'chat';
    }

    .chat {
      border-inline-start: 0;
      border-block-start: 1px solid var(--line);
    }
  }
</style>
