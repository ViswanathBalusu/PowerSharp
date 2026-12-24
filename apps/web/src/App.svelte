<script lang="ts">
  import { Session } from './lib/auth/session.svelte';
  import LiveRegion from './lib/shell/LiveRegion.svelte';
  import Notices from './lib/shell/Notices.svelte';
  import Signed from './routes/Signed.svelte';
  import SignIn from './routes/SignIn.svelte';

  const session = new Session(window);
  void session.start();
</script>

{#if session.state.name === 'signedIn'}
  <Signed api={session.api} config={session.state.config} />
{:else}
  <SignIn {session} />
{/if}
<Notices />
<LiveRegion />
