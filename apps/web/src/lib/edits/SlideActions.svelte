<script lang="ts">
  import type { AgentUiState, Operation, Ref } from '../api/types';
  import { t } from '../i18n/t';
  import Dialog from '../shell/Dialog.svelte';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { DeckEditor } from './deckEditor.svelte';
  import { addSlide, deleteSlide, duplicateSlide, hideSlide, moveSlide, NEW_SLIDES, type NewSlide } from './operations';

  // What can be done with the slide that is shown: adding one after it, copying, hiding, moving and deleting it. An undo takes each of them back, so nothing asks first.
  let { state: deck, view, editor }: { state: AgentUiState; view: DeckView; editor: DeckEditor } = $props();

  let isAdding = $state(false);
  const slide = $derived(view.slide);
  const version = $derived(deck.workspace.version);
  const KINDS = { bullets: 'kind.bullets', title: 'kind.title', section: 'kind.section', twoColumn: 'kind.twoColumn', blank: 'kind.blank' } as const;

  async function change(what: string, operations: Operation[], said: string): Promise<Ref[] | null> {
    if (editor.isSending) return null;
    const result = await editor.change(what, version, operations, said);
    return result === null ? null : result.operations.flatMap((item) => item.created).filter((ref) => /^slide:\d+$/.test(ref));
  }

  async function create(operations: Operation[]): Promise<void> {
    const [created] = (await change(t('slides.addFailed'), operations, t('slides.added'))) ?? [];
    if (created !== undefined) view.go(created);
  }

  async function add(kind: NewSlide): Promise<void> {
    isAdding = false;
    await create(addSlide(kind, slide?.index ?? 0));
  }

  /** Moves a slide to a place counted from 0. */
  export async function place(ref: Ref, position: number): Promise<boolean> {
    if (position < 0 || position >= deck.slides.length) return false;
    return (await change(t('slides.moveFailed'), moveSlide(ref, position), t('slides.moved', { number: position + 1, count: deck.slides.length }))) !== null;
  }

  export async function remove(): Promise<void> {
    if (slide !== null) await change(t('slides.deleteFailed'), deleteSlide(slide.ref), t('slides.deleted', { number: slide.index }));
  }
</script>

<div class="actions" role="group" aria-label={t('slides.actions')}>
  <button type="button" class="button plain icon" aria-label={t('slides.add')} title={t('slides.add')} disabled={editor.isSending} onclick={() => (isAdding = true)}><Icon name="plus" /></button>
  {#if slide !== null}
    <button type="button" class="button plain icon" aria-label={t('slides.duplicate')} title={t('slides.duplicate')} disabled={editor.isSending} onclick={() => create(duplicateSlide(slide.ref))}><Icon name="copy" /></button>
    <button
      type="button"
      class="button plain icon"
      aria-label={slide.hidden ? t('slides.show') : t('slides.hide')}
      title={slide.hidden ? t('slides.show') : t('slides.hide')}
      disabled={editor.isSending}
      onclick={() => change(t('slides.hideFailed'), hideSlide(slide.ref, !slide.hidden), slide.hidden ? t('slides.shown') : t('slides.hidden'))}><Icon name={slide.hidden ? 'eye' : 'eyeOff'} /></button
    >
    <button type="button" class="button plain icon" aria-label={t('slides.up')} title={t('slides.up')} disabled={editor.isSending || slide.index === 1} onclick={() => place(slide.ref, slide.index - 2)}><Icon name="up" /></button>
    <button type="button" class="button plain icon" aria-label={t('slides.down')} title={t('slides.down')} disabled={editor.isSending || slide.index === deck.slides.length} onclick={() => place(slide.ref, slide.index)}
      ><Icon name="down" /></button
    >
    <button type="button" class="button plain icon" aria-label={t('slides.delete')} title={t('slides.delete')} disabled={editor.isSending} onclick={remove}><Icon name="trash" /></button>
  {/if}
</div>

{#if isAdding}
  <Dialog title={t('slides.addTitle')} onclose={() => (isAdding = false)}>
    <ul>
      {#each NEW_SLIDES as kind (kind)}
        <li><button type="button" class="button" onclick={() => add(kind)}>{t(KINDS[kind])}</button></li>
      {/each}
    </ul>
  </Dialog>
{/if}

<style>
  .actions {
    display: flex;
    flex-wrap: wrap;
    padding: var(--space-2) var(--space-2) 0;
  }

  .actions .button {
    min-inline-size: 1.75rem;
    min-block-size: 1.75rem;
  }

  ul {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-2);
  }
</style>
