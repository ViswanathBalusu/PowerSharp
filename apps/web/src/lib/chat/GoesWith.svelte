<script lang="ts">
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatSession } from './chatSession.svelte';

  // What the agent is told besides the words of a message, as chips that the person can take away (FR-AGT-411).
  let { chat, view, files = true }: { chat: Pick<ChatSession, 'attachments'>; view: DeckView; /** Whether the attached files go too. */ files?: boolean } = $props();
</script>

{#if (view.slide !== null && view.tellsSlide) || view.selection.length > 0 || (files && chat.attachments.length > 0)}
  <ul class="chips" aria-label={t('composer.goesWith')}>
    {#if view.slide !== null && view.tellsSlide}
      <li class="chip">
        {t('slide.Number', { number: view.slide.index })}
        <button type="button" aria-label={t('composer.dropSlide', { number: view.slide.index })} onclick={() => (view.tellsSlide = false)}><Icon name="close" /></button>
      </li>
    {/if}
    {#if view.selection.length > 0}
      <li class="chip">
        {t('composer.selected', { count: view.selection.length })}
        <button type="button" aria-label={t('composer.dropSelection')} onclick={() => view.select([])}><Icon name="close" /></button>
      </li>
    {/if}
    {#each files ? chat.attachments : [] as file (file.id)}
      <li class="chip">
        <span class="name" dir="auto">{file.name}</span>
        <button type="button" aria-label={t('composer.dropFile', { name: file.name })} onclick={() => (chat.attachments = chat.attachments.filter((item) => item !== file))}><Icon name="close" /></button>
      </li>
    {/each}
  </ul>
{/if}

<style>
  .chips {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-1);
  }

  .chip {
    display: inline-flex;
    align-items: center;
    max-inline-size: 100%;
    padding-inline-start: var(--space-2);
    border-radius: var(--radius);
    background: var(--accent-soft);
    font-size: var(--size-small);
  }

  .name {
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .chip button {
    display: grid;
    place-items: center;
    flex: none;
    inline-size: 1.75rem;
    block-size: 1.75rem;
    padding: 0;
    border: 0;
    border-radius: var(--radius);
    background: transparent;
    cursor: pointer;
  }

  .chip :global(svg) {
    inline-size: 0.875rem;
    block-size: 0.875rem;
  }
</style>
