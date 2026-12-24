<script lang="ts">
  import { t } from '../i18n/t';
  import type { Conflict } from '../state/conflicts';
  import { changeName, originName } from '../versions/changeWords';
  import Icon from './Icon.svelte';
  import { since } from './words';

  // A change that did not happen, because the deck was changed meanwhile, and what that was (FR-AGT-433).
  let { conflict, onclose = null }: { conflict: Conflict; onclose?: (() => void) | null } = $props();
</script>

<div class="conflict" role="alert" data-testid="conflict">
  <div class="text">
    <strong>{conflict.what}</strong>
    <p>{t('conflict.why')}</p>
    {#if conflict.changes === null}
      <p>{t('conflict.unknown')}</p>
    {:else if conflict.changes.length === 0}
      <p>{t('conflict.history')}</p>
    {:else}
      <ul>
        {#each conflict.changes as change (change.sequence)}
          <li>{t('conflict.change', { who: originName(change), what: changeName(change), when: since(change.time) })}</li>
        {/each}
        {#if conflict.more > 0}<li>{t('conflict.more', { count: conflict.more })}</li>{/if}
      </ul>
    {/if}
    <p>{t('conflict.next')} <span class="code">{conflict.error.code}</span></p>
  </div>
  {#if onclose !== null}<button type="button" class="button plain icon" aria-label={t('action.dismiss', { what: conflict.what })} onclick={onclose}><Icon name="close" /></button>{/if}
</div>

<style>
  .conflict {
    display: flex;
    justify-content: space-between;
    gap: var(--space-3);
    padding: var(--space-3) var(--space-4);
    border: 1px solid var(--danger);
    background: var(--danger-soft);
  }

  .text {
    display: grid;
    gap: var(--space-1);
    min-inline-size: 0;
    overflow-wrap: anywhere;
  }

  ul {
    padding-inline-start: var(--space-4);
    list-style: disc;
  }
</style>
