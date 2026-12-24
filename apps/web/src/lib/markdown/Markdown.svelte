<script lang="ts">
  import { untrack } from 'svelte';
  import { renderMarkdown } from './render';

  let {
    source,
    order,
    refLabel,
    onRef,
  }: {
    source: string;
    /** Changes when the names of the slides do. */
    order: string;
    refLabel: (ref: string) => string | null;
    onRef: (ref: string) => void;
  } = $props();

  let host = $state<HTMLElement>();
  let frame = 0;
  let shownOrder = '';

  function show(): void {
    frame = 0;
    if (host === undefined) return;
    const next = [...renderMarkdown(source, { document, refLabel, onRef }).childNodes];
    // While a text streams in, the blocks that are finished stay as they are, with the focus and the marked text in them.
    const before = [...host.childNodes];
    const same = shownOrder === order ? next.findIndex((node, i) => before[i]?.isEqualNode(node) !== true) : 0;
    const kept = same < 0 ? next.length : same;
    before.slice(kept).forEach((node) => node.remove());
    // eslint-disable-next-line svelte/no-dom-manipulating -- Svelte puts nothing into this element.
    host.append(...next.slice(kept));
    shownOrder = order;
  }

  $effect(() => {
    void source;
    void order;
    // The first time at once, so that the page does not jump; then at most once for each picture on the screen.
    untrack(() => {
      if (host?.childNodes.length === 0) show();
      else if (frame === 0) frame = requestAnimationFrame(show);
    });
  });

  $effect(() => () => cancelAnimationFrame(frame));
</script>

<div class="markdown" bind:this={host}></div>

<style>
  .markdown {
    display: grid;
    gap: var(--space-3);
    min-inline-size: 0;
    overflow-wrap: anywhere;
  }

  .markdown :global(:is(ul, ol)) {
    display: grid;
    gap: var(--space-1);
    padding-inline-start: 1.4em;
    list-style: disc;
  }

  .markdown :global(ol) {
    list-style: decimal;
  }

  .markdown :global(li::marker) {
    color: var(--muted);
  }

  .markdown :global(:is(h3, h4, h5, h6)) {
    margin: 0;
    font-size: var(--size-body);
    font-weight: 650;
  }

  .markdown :global(h3) {
    font-size: var(--size-large);
  }

  .markdown :global(blockquote) {
    margin: 0;
    padding-inline-start: var(--space-3);
    border-inline-start: 2px solid var(--line);
    color: var(--muted);
  }

  .markdown :global(code) {
    padding: 0.1em 0.3em;
    border-radius: 3px;
    background: var(--sunken);
    font-family: var(--font-code);
    font-size: 0.9em;
  }

  .markdown :global(pre) {
    margin: 0;
    padding: var(--space-3);
    border-radius: var(--radius);
    background: var(--sunken);
    overflow-x: auto;
  }

  .markdown :global(pre code) {
    padding: 0;
    overflow-wrap: normal;
  }

  .markdown :global(hr) {
    inline-size: 100%;
    margin: 0;
    border: 0;
    border-block-start: 1px solid var(--line);
  }

  .markdown :global(.table) {
    overflow-x: auto;
  }

  .markdown :global(table) {
    border-collapse: collapse;
  }

  .markdown :global(:is(th, td)) {
    padding: var(--space-1) var(--space-3) var(--space-1) 0;
    border-block-end: 1px solid var(--line);
    text-align: start;
    vertical-align: top;
  }

  .markdown :global(.ref) {
    padding: 0.05em 0.4em;
    border: 1px solid var(--edge);
    border-radius: 4px;
    background: var(--surface);
    color: var(--accent);
    font-weight: 500;
    cursor: pointer;
  }

  .markdown :global(.ref:hover) {
    background: var(--accent-soft);
  }
</style>
