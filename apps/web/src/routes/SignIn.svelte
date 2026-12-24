<script lang="ts">
  import type { Session } from '../lib/auth/session.svelte';
  import { t } from '../lib/i18n/t';
  import Failure from '../lib/shell/Failure.svelte';

  let { session }: { session: Session } = $props();
</script>

<svelte:head><title>{t('page.title', { page: t('signIn.title') })}</title></svelte:head>

<main>
  <h1>{t('app.name')}</h1>
  {#if session.state.name === 'starting'}
    <p role="status">{t('signIn.starting')}</p>
  {:else if session.state.name === 'failed'}
    <div role="alert"><Failure what={t('signIn.failed')} error={session.state.error} /></div>
    <div><button type="button" class="button main" onclick={() => session.start()}>{t('action.tryAgain')}</button></div>
  {:else if session.state.name === 'signedOut'}
    {#if session.state.error !== null}<div role="alert"><Failure error={session.state.error} /></div>{/if}
    {#if session.state.canSignIn}
      <p>{t('signIn.why')}</p>
      <div><button type="button" class="button main" onclick={() => session.signIn()}>{t('signIn.title')}</button></div>
    {:else if session.state.isBearer}
      <p>{t('signIn.unknown')}</p>
    {:else}
      <p>{t('signIn.loopback')}</p>
    {/if}
  {/if}
</main>

<style>
  main {
    display: grid;
    align-content: center;
    gap: var(--space-4);
    max-inline-size: 30rem;
    min-block-size: 100dvb;
    margin-inline: auto;
    padding: var(--space-4);
  }
</style>
