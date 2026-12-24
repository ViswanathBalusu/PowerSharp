<script lang="ts">
  import type { AgentUiState, ApprovalPayload, Interaction } from '../api/types';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Picture from '../shell/Picture.svelte';
  import { count } from '../shell/words';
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
  const words = { created: 'is new', changed: 'changes', deleted: 'goes away' } as const;

  function nameOf(ref: string): string {
    const label = view.label(ref);
    if (label !== null) return label[0]!.toUpperCase() + label.slice(1);
    const index = payload.slides.find((slide) => slide.slide === ref)?.index;
    return typeof index === 'number' ? `Slide ${index}` : 'A slide';
  }

  function detailsOf(slide: ApprovalPayload['slides'][number]): string {
    const parts = [
      ...(slide.created > 0 ? [`${slide.created} added`] : []),
      ...(slide.changed > 0 ? [`${slide.changed} changed`] : []),
      ...(slide.deleted > 0 ? [`${slide.deleted} deleted`] : []),
    ];
    return parts.length === 0 || slide.change !== 'changed' ? '' : ` (elements: ${parts.join(', ')})`;
  }

  const answer = (approved: boolean) => ({ approved, ...(comment.trim() === '' ? {} : { comment: comment.trim() }) });
</script>

{#if payload.summary !== interaction.message}<p>{payload.summary}</p>{/if}
{#if payload.slides.length > 0}
  <ul class="changes">
    {#each payload.slides as slide (slide.slide)}
      <li><strong>{nameOf(slide.slide)}</strong> {words[slide.change]}{detailsOf(slide)}</li>
    {/each}
  </ul>
{/if}
{#if typeof payload.explanation === 'string' && payload.explanation !== ''}
  <figure class="said">
    <figcaption class="hint">The agent says why:</figcaption>
    <blockquote>{payload.explanation}</blockquote>
  </figure>
{/if}

{#each payload.previews ?? [] as preview (preview.slide)}
  <div class="previews" role="group" aria-label="Preview of {nameOf(preview.slide)}">
    {#each [['Before', preview.before], ['After', preview.after]] as const as [when, number] (when)}
      <div>
        <span class="hint">{when}</span>
        {#if typeof number === 'number'}
          {@const path = api.previewPath(workspace, interaction.id, number)}
          {@const alt = `${nameOf(preview.slide)}, ${when.toLowerCase()}`}
          <button type="button" class="preview" aria-label="Enlarge: {alt}" onclick={() => (enlarged = { path, alt })}><Picture {path} alt="" {aspect} brief /></button>
        {:else}
          <span class="none" style:aspect-ratio={aspect}>{when === 'Before' ? 'Not there yet' : 'Gone'}</span>
        {/if}
      </div>
    {/each}
  </div>
{/each}
{#if (payload.moreSlidesWithoutPreview ?? 0) > 0}<p class="hint">{count(payload.moreSlidesWithoutPreview ?? 0, 'more slide')} without a preview.</p>{/if}
{#if deck.workspace.version !== payload.deckVersion}
  <p class="problem">The deck has changed since the agent asked. An approval will be refused, and the agent has to ask again.</p>
{/if}

{#if isDeclining}
  <div class="field">
    <label for="{id}-comment">What should be different? <span class="hint">(optional)</span></label>
    <textarea id="{id}-comment" class="input" rows="2" maxlength="2000" bind:value={comment} {@attach (node) => node.focus()}></textarea>
  </div>
  <div class="row">
    <button type="button" class="button danger main" {disabled} onclick={() => onrespond(answer(false))}>Decline</button>
    <button type="button" class="button plain" {disabled} onclick={() => (isDeclining = false)}>Back</button>
  </div>
{:else}
  <div class="row">
    <button type="button" class="button main" {disabled} onclick={() => onrespond({ approved: true })}>Approve</button>
    <button type="button" class="button" {disabled} onclick={() => (isDeclining = true)}>Decline…</button>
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
