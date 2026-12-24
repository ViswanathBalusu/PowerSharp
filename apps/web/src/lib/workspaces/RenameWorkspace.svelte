<script lang="ts">
  import { untrack } from 'svelte';
  import { toApiError, type ApiError } from '../api/problem';
  import type { WorkspaceInfo } from '../api/types';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';

  let { workspace, onrenamed, onclose }: { workspace: WorkspaceInfo; onrenamed: () => void; onclose: () => void } = $props();

  const { api } = getApp();
  let title = $state(untrack(() => workspace.title));
  let isSending = $state(false);
  let error = $state.raw<ApiError | null>(null);

  async function rename(): Promise<void> {
    isSending = true;
    error = null;
    try {
      await api.renameWorkspace(workspace.id, title.trim());
      onrenamed();
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      isSending = false;
    }
  }
</script>

<Dialog title="Rename" {onclose}>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      void rename();
    }}
  >
    <div class="field">
      <label for="rename-title">Name</label>
      <input id="rename-title" class="input" maxlength="200" bind:value={title} />
    </div>
    {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
    <div class="row">
      <button type="submit" class="button main" disabled={isSending || title.trim() === ''}>Rename</button>
      <button type="button" class="button plain" onclick={onclose}>Cancel</button>
    </div>
  </form>
</Dialog>
