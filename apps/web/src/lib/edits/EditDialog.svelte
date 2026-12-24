<script lang="ts" module>
  /** Makes a field the one that has the focus when the dialog opens. The browser looks for the mark at that moment, which comes after the field is there. */
  export const first = (field: HTMLElement): void => void (field.autofocus = true);
</script>

<script lang="ts">
  import type { Snippet } from 'svelte';
  import { t } from '../i18n/t';
  import ConflictNotice from '../shell/ConflictNotice.svelte';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import type { Failed } from './deckEditor.svelte';

  // The frame of the forms that change something of the deck. What the person wrote stays in the form when the server refuses it.
  let {
    title,
    isGone = false,
    isStale,
    now,
    failure,
    isSending,
    failedWhat,
    onsave,
    ontake,
    onclose,
    children,
  }: {
    title: string;
    /** Whether the element is no longer in the deck. */
    isGone?: boolean;
    isStale: boolean;
    /** What the deck has now, in words. */
    now: string;
    failure: Failed | null;
    isSending: boolean;
    failedWhat: string;
    onsave: () => void;
    ontake: () => void;
    onclose: () => void;
    children: Snippet;
  } = $props();
</script>

<Dialog {title} {onclose}>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      onsave();
    }}
  >
    {@render children()}
    <div role="alert">
      {#if isGone}
        <p class="problem">{t('edit.gone')}</p>
      {:else if isStale}
        <div class="stale" data-testid="stale">
          <p>{t('edit.stale')}</p>
          <pre dir="auto">{now === '' ? t('edit.nothing') : now}</pre>
          <div><button type="button" class="button" onclick={ontake}>{t('edit.take')}</button></div>
        </div>
      {/if}
    </div>
    {#if failure !== null}
      {#if failure.conflict !== null}
        <ConflictNotice conflict={failure.conflict} />
      {:else}
        <div class="problem" role="alert"><Failure what={failedWhat} error={failure.error} /></div>
      {/if}
    {/if}
    <div class="row">
      <button type="submit" class="button main" disabled={isSending || isGone}>{isSending ? t('edit.saving') : isStale ? t('edit.replace') : t('edit.save')}</button>
      <button type="button" class="button plain" onclick={onclose}>{t('action.cancel')}</button>
    </div>
  </form>
</Dialog>

<style>
  .stale {
    display: grid;
    gap: var(--space-2);
    padding: var(--space-3);
    border: 1px solid var(--edge);
    border-radius: var(--radius);
    background: var(--sunken);
  }

  pre {
    max-block-size: 8rem;
    margin: 0;
    overflow: auto;
    font: inherit;
    white-space: pre-wrap;
    overflow-wrap: anywhere;
  }
</style>
