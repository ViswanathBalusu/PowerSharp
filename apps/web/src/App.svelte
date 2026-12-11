<script lang="ts">
  import { browserHost, createRouter, type RouteDefinition } from './lib/router';

  type RouteName = 'home' | 'workspace';

  const definitions: readonly RouteDefinition<RouteName>[] = [
    { name: 'home', pattern: '/' },
    { name: 'workspace', pattern: '/w/:workspaceId' },
  ];

  const router = createRouter(definitions, browserHost(window));
  let route = $state(router.current());

  $effect(() => router.subscribe((match) => (route = match)));
</script>

<main>
  <h1>PowerSharp</h1>
  {#if route === null}
    <p>This page does not exist.</p>
    <p><a href="#/">Back to start</a></p>
  {:else if route.name === 'home'}
    <p>Workspaces will be listed here.</p>
  {:else}
    <p>Workspace {route.params['workspaceId']}</p>
    <p><a href="#/">All workspaces</a></p>
  {/if}
</main>

<style>
  main {
    max-inline-size: 60rem;
    margin-inline: auto;
    padding: var(--ps-space);
  }

  a {
    color: var(--ps-accent);
  }
</style>
