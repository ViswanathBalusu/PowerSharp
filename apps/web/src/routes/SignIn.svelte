<script lang="ts">
  import type { Session } from '../lib/auth/session.svelte';
  import Failure from '../lib/shell/Failure.svelte';

  let { session }: { session: Session } = $props();
</script>

<svelte:head><title>Sign in – PowerSharp</title></svelte:head>

<main>
  <h1>PowerSharp</h1>
  {#if session.state.name === 'starting'}
    <p role="status">Signing in…</p>
  {:else if session.state.name === 'failed'}
    <div role="alert"><Failure what="The app could not start" error={session.state.error} /></div>
    <div><button type="button" class="button main" onclick={() => session.start()}>Try again</button></div>
  {:else if session.state.name === 'signedOut'}
    {#if session.state.error !== null}<div role="alert"><Failure error={session.state.error} /></div>{/if}
    {#if session.state.canSignIn}
      <p>Sign in to see your decks.</p>
      <div><button type="button" class="button main" onclick={() => session.signIn()}>Sign in</button></div>
    {:else if session.state.isBearer}
      <p>This server wants a sign-in, and it does not say where. Ask the person who runs it.</p>
    {:else}
      <p>Open the address that the server printed when it started. It ends with a key for this browser tab, which is new after each start.</p>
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
