<script lang="ts" module>
  // The control that was used last: it opened the dialog. Safari does not give the focus to a button that is clicked, so the focus does not say it.
  let pressed: HTMLElement | null = null;
  // A key that opens a dialog without a click, such as Enter on a handle, has the focus on the control. The click that a browser makes of a key comes after it.
  document.addEventListener('keydown', () => (pressed = null), { capture: true });
  document.addEventListener('click', (event) => (pressed = event.target instanceof Element ? event.target.closest<HTMLElement>('button, a') : null), { capture: true });
</script>

<script lang="ts">
  import type { Snippet } from 'svelte';
  import { t } from '../i18n/t';
  import Icon from './Icon.svelte';

  // The shared dialog. The browser keeps the focus inside of a modal dialog, closes it with Escape and gives the focus back to where it was.
  let {
    title,
    onclose,
    wide = false,
    full = false,
    children,
  }: { title: string; onclose: () => void; wide?: boolean; /** Covers the window, and has no heading and no button for closing of its own. */ full?: boolean; children: Snippet } = $props();

  const id = $props.id();
  let dialog = $state<HTMLDialogElement>();

  $effect(() => {
    const element = dialog;
    if (element === undefined) return;
    const before = pressed ?? document.activeElement;
    element.showModal();
    return () => {
      element.close();
      // The element that opened the dialog may have been drawn anew meanwhile.
      if (before instanceof HTMLElement && before.isConnected) before.focus();
    };
  });
</script>

<dialog
  bind:this={dialog}
  class:wide
  class:full
  aria-labelledby={full ? undefined : `${id}-title`}
  aria-label={full ? title : undefined}
  oncancel={(event) => {
    event.preventDefault();
    onclose();
  }}
  onclick={(event) => {
    if (event.target === dialog) onclose();
  }}
>
  {#if full}
    {@render children()}
  {:else}
    <div class="content">
      <div class="head">
        <h2 id="{id}-title" dir="auto">{title}</h2>
        <button type="button" class="button plain icon" onclick={onclose} aria-label={t('action.close')}><Icon name="close" /></button>
      </div>
      {@render children()}
    </div>
  {/if}
</dialog>

<style>
  dialog {
    inline-size: min(30rem, calc(100vi - var(--space-5)));
    max-block-size: calc(100dvb - var(--space-5));
    padding: 0;
    border: 1px solid var(--line);
    border-radius: calc(var(--radius) * 1.5);
    background: var(--surface);
    color: var(--text);
    overflow: auto;
    overscroll-behavior: contain;
  }

  dialog.wide {
    inline-size: min(72rem, calc(100vi - var(--space-5)));
  }

  dialog.full {
    inline-size: 100vi;
    block-size: 100dvb;
    max-inline-size: none;
    max-block-size: none;
    border: 0;
    border-radius: 0;
    overflow: hidden;
  }

  dialog::backdrop {
    background: var(--veil);
  }

  .content {
    display: grid;
    gap: var(--space-4);
    padding: var(--space-5);
  }

  .head {
    display: flex;
    align-items: start;
    justify-content: space-between;
    gap: var(--space-3);
  }

  .head .button {
    margin-block-start: calc(var(--space-1) * -1);
    margin-inline-end: calc(var(--space-2) * -1);
  }

  h2 {
    overflow-wrap: anywhere;
  }
</style>
