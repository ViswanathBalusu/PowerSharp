<script lang="ts">
  import type { AgentUiState, SlideSummary } from '../api/types';
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import AltTextAndNotes from './AltTextAndNotes.svelte';
  import type { DeckEditor } from './deckEditor.svelte';
  import { deleteElements, hasText } from './operations';
  import Place from './Place.svelte';
  import type { SlideReader } from './slideContents.svelte';
  import TextEdit from './TextEdit.svelte';

  // The edits of what is selected, and of the notes of the slide. Whoever cannot drag or see the handles finds all of them here (FR-AGT-420).
  let {
    state: deck,
    slide,
    view,
    reader,
    editor,
    open = $bindable(),
  }: { state: AgentUiState; slide: SlideSummary; view: DeckView; reader: SlideReader; editor: DeckEditor; open: 'text' | 'altText' | 'place' | 'notes' | null } = $props();

  // The dialog stays with what it was opened for.
  let subject = $state.raw('');
  const selected = $derived(view.selection.length === 1 ? reader.shape(view.selection[0]!) : null);
  const edited = $derived(subject === '' ? null : reader.shape(subject));
  const isReady = $derived(reader.current !== null && !editor.isSending);

  $effect(() => {
    if (open !== null && subject === '') subject = open === 'notes' ? slide.ref : (view.selection[0] ?? '');
  });

  function close(): void {
    open = null;
    subject = '';
  }

  let isRemoving = false;

  export async function remove(): Promise<void> {
    if (reader.current === null || isRemoving || view.selection.length === 0) return;
    isRemoving = true;
    const count = view.selection.length;
    await editor.change(t('edit.deleteFailed'), reader.version, deleteElements(view.selection), t('edit.deleted', { count }));
    isRemoving = false;
  }
</script>

<div class="row tools" role="group" aria-label={t('edit.tools')}>
  {#if view.selection.length > 0}
    {#if selected !== null}
      {#if hasText(selected)}<button type="button" class="button plain" disabled={!isReady} onclick={() => (open = 'text')}>{t('edit.text')}</button>{/if}
      <button type="button" class="button plain" disabled={!isReady} onclick={() => (open = 'altText')}>{t('edit.altText')}</button>
      {#if selected.bounds !== undefined && /^slide:\d+\/shape:\d+$/.test(selected.ref)}<button type="button" class="button plain" disabled={!isReady} onclick={() => (open = 'place')}>{t('edit.place')}</button>{/if}
    {/if}
    <button type="button" class="button plain icon" aria-label={t('edit.delete', { count: view.selection.length })} title={t('edit.delete', { count: view.selection.length })} disabled={!isReady} onclick={remove}><Icon name="trash" /></button>
  {/if}
  <button type="button" class="button plain" onclick={() => (open = 'notes')}>{t('edit.notes')}</button>
</div>

{#if open !== null && subject !== '' && reader.current !== null}
  {#if open === 'text'}
    <TextEdit shape={edited} version={reader.version} {editor} onclose={close} />
  {:else if open === 'altText'}
    <AltTextAndNotes target={{ kind: 'altText', shape: edited }} version={reader.version} {editor} onclose={close} />
  {:else if open === 'place'}
    <Place shape={edited} version={reader.version} {editor} onclose={close} />
  {:else if deck.slides.some((item) => item.ref === subject)}
    <AltTextAndNotes target={{ kind: 'notes', slide: subject, notes: reader.notes }} version={reader.version} {editor} onclose={close} />
  {/if}
{/if}

<style>
  .tools {
    gap: 0;
  }
</style>
