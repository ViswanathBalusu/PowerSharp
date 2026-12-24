<script lang="ts">
  import { toApiError, type ApiError } from '../api/problem';
  import type { WorkspaceInfo } from '../api/types';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { count } from '../shell/words';

  let { workspace, ondeleted, onclose }: { workspace: WorkspaceInfo; ondeleted: () => void; onclose: () => void } = $props();

  const { api } = getApp();
  let isSending = $state(false);
  let error = $state.raw<ApiError | null>(null);

  async function remove(): Promise<void> {
    isSending = true;
    error = null;
    try {
      await api.deleteWorkspace(workspace.id);
      ondeleted();
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      isSending = false;
    }
  }
</script>

<Dialog title="Delete “{workspace.title}”?" {onclose}>
  <p>The deck with its {count(workspace.slideCount, 'slide')}, its conversations and its files go away for good. Nobody can bring them back.</p>
  {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
  <div class="row">
    <button type="button" class="button danger main" disabled={isSending} onclick={remove}>Delete the deck</button>
    <button type="button" class="button" onclick={onclose}>Keep it</button>
  </div>
</Dialog>
