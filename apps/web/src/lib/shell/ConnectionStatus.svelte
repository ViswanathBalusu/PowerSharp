<script lang="ts">
  import { t } from '../i18n/t';
  import type { ConnectionState } from '../state/eventStream';

  let { connection, onretry }: { connection: ConnectionState; onretry: () => void } = $props();

  let now = $state(Date.now());
  const seconds = $derived(connection.name === 'lost' ? Math.max(0, Math.ceil((connection.retryAt - now) / 1000)) : 0);

  $effect(() => {
    if (connection.name !== 'lost') return;
    now = Date.now();
    const timer = setInterval(() => (now = Date.now()), 1000);
    return () => clearInterval(timer);
  });
</script>

<div role="status">
  {#if connection.name === 'lost'}
    <div class="lost" data-testid="connection-lost">
      <p>{t('connection.lost')} {connection.error.message} <span class="code">{connection.error.code}</span></p>
      <button type="button" class="button" onclick={onretry}>{t('action.tryAgain')}<span aria-hidden="true">{seconds > 0 ? ` ${t('connection.wait', { seconds })}` : ''}</span></button>
    </div>
  {:else if connection.name === 'ended'}
    <div class="lost">
      <p>{connection.error.message} <span class="code">{connection.error.code}</span></p>
      <a class="button" href="#/">{t('decks.all')}</a>
    </div>
  {/if}
</div>

<style>
  .lost {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-2);
    padding: var(--space-2) var(--space-4);
    background: var(--danger-soft);
    border-block-end: 1px solid var(--danger);
  }
</style>
