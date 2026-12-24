<script lang="ts">
  import type { HitMapEntry, Ref } from '../api/types';
  import { t } from '../i18n/t';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import { nameEntries } from './hitTest';

  // The way to the elements of a slide without a pointer (FR-AGT-405).
  let { entries, view, scope = $bindable(), onpoint }: { entries: HitMapEntry[]; view: DeckView; scope: 'topLevel' | 'all'; onpoint: (ref: Ref | null) => void } = $props();

  const names = $derived(nameEntries(entries));
</script>

<details>
  <summary>{t('elements.title', { count: entries.length })}</summary>
  {#if entries.length === 0}
    <p class="hint">{t('elements.none')}</p>
  {:else}
    <ul aria-label={t('elements.list')}>
      {#each entries as entry (entry.ref)}
        <li>
          <button
            type="button"
            class="button"
            aria-pressed={view.selection.includes(entry.ref)}
            onclick={() => view.toggle(entry.ref)}
            onfocus={() => onpoint(entry.ref)}
            onblur={() => onpoint(null)}
            onpointerenter={() => onpoint(entry.ref)}
            onpointerleave={() => onpoint(null)}>{names.get(entry.ref)}</button
          >
        </li>
      {/each}
    </ul>
  {/if}
  <label class="row"><input type="checkbox" bind:checked={() => scope === 'all', (value) => (scope = value ? 'all' : 'topLevel')} />{t('elements.inside')}</label>
</details>

<style>
  details {
    display: grid;
    font-size: var(--size-small);
  }

  summary {
    min-block-size: 1.75rem;
    inline-size: fit-content;
    color: var(--muted);
    cursor: pointer;
  }

  ul {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-1);
    max-block-size: 9rem;
    padding: 3px;
    overflow-y: auto;
  }

  .button {
    min-block-size: 1.75rem;
  }

  [aria-pressed='true'] {
    border-color: var(--accent);
    background: var(--accent);
    color: var(--on-accent);
  }

  [aria-pressed='true']:hover:not(:disabled) {
    background: var(--accent-strong);
  }

  label {
    margin-block-start: var(--space-2);
    font-weight: 400;
  }
</style>
