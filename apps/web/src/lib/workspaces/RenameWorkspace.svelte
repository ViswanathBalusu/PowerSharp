<script lang="ts">
  import { untrack } from 'svelte';
  import { toApiError, type ApiError } from '../api/problem';
  import type { WorkspaceInfo } from '../api/types';
  import { t } from '../i18n/t';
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

<Dialog title={t('decks.rename')} {onclose}>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      void rename();
    }}
  >
    <div class="field">
      <label for="rename-title">{t('decks.name')}</label>
      <input id="rename-title" class="input" dir="auto" maxlength="200" bind:value={title} />
    </div>
    {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
    <div class="row">
      <button type="submit" class="button main" disabled={isSending || title.trim() === ''}>{t('decks.rename')}</button>
      <button type="button" class="button plain" onclick={onclose}>{t('action.cancel')}</button>
    </div>
  </form>
</Dialog>
