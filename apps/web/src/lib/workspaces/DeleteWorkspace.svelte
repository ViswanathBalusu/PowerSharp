<script lang="ts">
  import { toApiError, type ApiError } from '../api/problem';
  import type { WorkspaceInfo } from '../api/types';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';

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

<Dialog title={t('delete.title', { title: workspace.title })} {onclose}>
  <p>{t('delete.what', { count: workspace.slideCount })}</p>
  {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
  <div class="row">
    <button type="button" class="button danger main" disabled={isSending} onclick={remove}>{t('delete.yes')}</button>
    <button type="button" class="button" onclick={onclose}>{t('delete.no')}</button>
  </div>
</Dialog>
