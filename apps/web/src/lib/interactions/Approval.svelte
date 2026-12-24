<script lang="ts">
  import type { AgentUiState, ApprovalPayload, Interaction } from '../api/types';
  import { around, capital, list, t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Picture from '../shell/Picture.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';

  let {
    workspace,
    interaction,
    payload,
    state: deck,
    view,
    disabled,
    onrespond,
  }: {
    workspace: string;
    interaction: Interaction;
    payload: ApprovalPayload;
    state: AgentUiState;
    view: DeckView;
    disabled: boolean;
    onrespond: (response: unknown) => void;
  } = $props();

  const { api } = getApp();
  const id = $props.id();
  let comment = $state('');
  let isDeclining = $state(false);
  let enlarged = $state.raw<{ path: string; alt: string } | null>(null);

  const aspect = $derived(deck.workspace.slideSize.widthEmu / deck.workspace.slideSize.heightEmu);
  const CHANGES = { created: 'approval.created', changed: 'approval.changed', deleted: 'approval.deleted' } as const;

  function nameOf(ref: string): string {
    const label = view.label(ref);
    if (label !== null) return capital(label);
    const index = payload.slides.find((slide) => slide.slide === ref)?.index;
    return typeof index === 'number' ? t('slide.Number', { number: index }) : capital(t('slide.some'));
  }

  function detailsOf(slide: ApprovalPayload['slides'][number]): string {
    const parts = [
      ...(slide.created > 0 ? [t('approval.elementsCreated', { count: slide.created })] : []),
      ...(slide.changed > 0 ? [t('approval.elementsChanged', { count: slide.changed })] : []),
      ...(slide.deleted > 0 ? [t('approval.elementsDeleted', { count: slide.deleted })] : []),
    ];
    return parts.length === 0 || slide.change !== 'changed' ? '' : ` ${t('approval.elements', { list: list(parts) })}`;
  }

  const answer = (approved: boolean) => ({ approved, ...(comment.trim() === '' ? {} : { comment: comment.trim() }) });
</script>

{#if payload.summary !== interaction.message}<p>{payload.summary}</p>{/if}
{#if payload.slides.length > 0}
  <ul class="changes">
    {#each payload.slides as slide (slide.slide)}
      {@const [before, after] = around(CHANGES[slide.change], 'slide')}
      <li>{before}<strong>{nameOf(slide.slide)}</strong>{after}{detailsOf(slide)}</li>
    {/each}
  </ul>
{/if}
{#if typeof payload.explanation === 'string' && payload.explanation !== ''}
  <figure class="said">
    <figcaption class="hint">{t('approval.why')}</figcaption>
    <blockquote dir="auto">{payload.explanation}</blockquote>
  </figure>
{/if}

{#each payload.previews ?? [] as preview (preview.slide)}
  <div class="previews" role="group" aria-label={t('approval.preview', { slide: nameOf(preview.slide) })}>
    {#each [['before', preview.before], ['after', preview.after]] as const as [when, number] (when)}
      <div>
        <span class="hint">{when === 'before' ? t('compare.Before') : t('compare.After')}</span>
        {#if typeof number === 'number'}
          {@const path = api.previewPath(workspace, interaction.id, number)}
          {@const alt = t(when === 'before' ? 'compare.beforeOf' : 'compare.afterOf', { slide: nameOf(preview.slide) })}
          <button type="button" class="preview" aria-label={t('action.enlarge', { what: alt })} onclick={() => (enlarged = { path, alt })}><Picture {path} alt="" {aspect} brief /></button>
        {:else}
          <span class="none" style:aspect-ratio={aspect}>{when === 'before' ? t('compare.notYet') : t('compare.gone')}</span>
        {/if}
      </div>
    {/each}
  </div>
{/each}
{#if (payload.moreSlidesWithoutPreview ?? 0) > 0}<p class="hint">{t('approval.more', { count: payload.moreSlidesWithoutPreview ?? 0 })}</p>{/if}
{#if deck.workspace.version !== payload.deckVersion}
  <p class="problem">{t('approval.stale')}</p>
{/if}

{#if isDeclining}
  <div class="field">
    <label for="{id}-comment">{t('approval.comment')} <span class="hint">{t('field.optional')}</span></label>
    <textarea id="{id}-comment" class="input" dir="auto" rows="2" maxlength="2000" bind:value={comment} {@attach (node) => node.focus()}></textarea>
  </div>
  <div class="row">
    <button type="button" class="button danger main" {disabled} onclick={() => onrespond(answer(false))}>{t('approval.decline')}</button>
    <button type="button" class="button plain" {disabled} onclick={() => (isDeclining = false)}>{t('action.back')}</button>
  </div>
{:else}
  <div class="row">
    <button type="button" class="button main" {disabled} onclick={() => onrespond({ approved: true })}>{t('approval.approve')}</button>
    <button type="button" class="button" {disabled} onclick={() => (isDeclining = true)}>{t('approval.declineMore')}</button>
  </div>
{/if}

{#if enlarged !== null}
  <Dialog title={enlarged.alt} wide onclose={() => (enlarged = null)}>
    <Picture path={enlarged.path} alt={enlarged.alt} {aspect} />
  </Dialog>
{/if}

<style>
  .changes {
    display: grid;
    gap: var(--space-1);
  }

  .said {
    display: grid;
    gap: var(--space-1);
  }

  blockquote {
    margin: 0;
    padding-inline-start: var(--space-3);
    border-inline-start: 2px solid var(--line);
    white-space: pre-wrap;
    overflow-wrap: anywhere;
  }

  .previews {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(8rem, 1fr));
    gap: var(--space-2);
  }

  .previews > div {
    display: grid;
    gap: var(--space-1);
  }

  .preview {
    padding: 0;
    border: 1px solid var(--edge);
    background: none;
    cursor: zoom-in;
  }

  .none {
    display: grid;
    place-items: center;
    border: 1px dashed var(--edge);
    color: var(--muted);
    font-size: var(--size-small);
  }
</style>
