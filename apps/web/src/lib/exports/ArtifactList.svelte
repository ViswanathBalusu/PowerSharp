<script lang="ts">
  import { saveFile } from '../api/blobImage';
  import { toApiError, type ApiError } from '../api/problem';
  import type { ArtifactSummary } from '../api/types';
  import { getApp } from '../shell/context';
  import Failure from '../shell/Failure.svelte';
  import Icon from '../shell/Icon.svelte';
  import { bytes } from '../shell/words';

  let { workspace, artifacts, version }: { workspace: string; artifacts: ArtifactSummary[]; version: number } = $props();

  const { api } = getApp();
  let loading = $state.raw<string | null>(null);
  let error = $state.raw<ApiError | null>(null);

  async function download(artifact: ArtifactSummary): Promise<void> {
    loading = artifact.id;
    error = null;
    try {
      saveFile(await api.artifact(workspace, artifact.id), artifact.name);
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      loading = null;
    }
  }
</script>

{#if artifacts.length > 0}
  <h3>Files</h3>
  <ul aria-label="Files of this deck">
    {#each artifacts.toReversed() as artifact (artifact.id)}
      <li>
        <span class="name">{artifact.name}</span>
        <span class="hint">{bytes(artifact.size)}{#if artifact.version !== undefined && artifact.version !== version}, from an earlier version{/if}</span>
        <button type="button" class="button" disabled={loading !== null} onclick={() => download(artifact)} aria-label="Download {artifact.name}"><Icon name="download" />{loading === artifact.id ? 'Loading…' : 'Download'}</button>
      </li>
    {/each}
  </ul>
{/if}
{#if error !== null}<div class="problem" role="alert"><Failure what="The file could not be downloaded" {error} /></div>{/if}

<style>
  ul {
    display: grid;
  }

  li {
    display: grid;
    grid-template-columns: minmax(0, 1fr) auto;
    align-items: center;
    padding-block: var(--space-2);
    border-block-start: 1px solid var(--line);
  }

  .name {
    overflow-wrap: anywhere;
  }

  .hint {
    grid-column: 1;
  }

  .button {
    grid-column: 2;
    grid-row: 1 / span 2;
  }
</style>
