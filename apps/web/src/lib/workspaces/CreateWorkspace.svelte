<script lang="ts">
  import { ApiError, toApiError } from '../api/problem';
  import type { TemplateInfo, WorkspaceInfo } from '../api/types';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { bytes } from '../shell/words';

  let { oncreated, onclose }: { oncreated: (workspace: WorkspaceInfo) => void; onclose: () => void } = $props();

  const { api, config } = getApp();
  let start = $state<'empty' | 'template' | 'upload'>('empty');
  let title = $state('');
  let templates = $state.raw<TemplateInfo[]>([]);
  let template = $state('');
  let file = $state.raw<File | null>(null);
  let isSending = $state(false);
  let error = $state.raw<ApiError | null>(null);

  api.templates().then(
    (list) => {
      templates = list;
      template = list[0]?.id ?? '';
    },
    (thrown: unknown) => (error = toApiError(thrown)),
  );

  async function create(): Promise<void> {
    if (start === 'upload' && file === null) {
      error = new ApiError('Choose a file first.', { code: 'NO-FILE' });
      return;
    }
    isSending = true;
    error = null;
    try {
      const name = title.trim() === '' ? {} : { title: title.trim() };
      if (start === 'upload' && file !== null) {
        const most = config.limits.deckUploadBytes;
        if (file.size > most) throw new ApiError(`The file has ${bytes(file.size)}, and ${bytes(most)} are allowed.`, { code: 'TOO-LARGE' });
        const workspace = await api.createWorkspaceFrom(file);
        oncreated(title.trim() === '' ? workspace : await api.renameWorkspace(workspace.id, title.trim()));
      } else oncreated(await api.createWorkspace(start === 'template' ? { ...name, templateId: template } : name));
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      isSending = false;
    }
  }
</script>

<Dialog title="New deck" {onclose}>
  <form
    class="stack"
    onsubmit={(event) => {
      event.preventDefault();
      void create();
    }}
  >
    <div class="field">
      <label for="new-title">Name <span class="hint">(optional)</span></label>
      <input id="new-title" class="input" maxlength="200" bind:value={title} />
    </div>
    <fieldset class="stack">
      <legend class="unseen">Start with</legend>
      <label class="row"><input type="radio" value="empty" bind:group={start} />An empty deck</label>
      {#if templates.length > 0}
        <label class="row"><input type="radio" value="template" bind:group={start} />A template</label>
        {#if start === 'template'}
          <div class="field inner">
            <label for="new-template">Template</label>
            <select id="new-template" class="input" bind:value={template}>
              {#each templates as item (item.id)}<option value={item.id}>{item.name}</option>{/each}
            </select>
          </div>
        {/if}
      {/if}
      <label class="row"><input type="radio" value="upload" bind:group={start} />A deck of mine</label>
      {#if start === 'upload'}
        <div class="field inner">
          <label for="new-file">File <span class="hint">(PowerPoint or OpenDocument, up to {bytes(config.limits.deckUploadBytes)})</span></label>
          <input id="new-file" type="file" class="input" onchange={(event) => (file = event.currentTarget.files?.[0] ?? null)} />
        </div>
      {/if}
    </fieldset>
    {#if error !== null}<div class="problem" role="alert"><Failure {error} /></div>{/if}
    <div class="row">
      <button type="submit" class="button main" disabled={isSending}>{isSending ? 'Creating…' : 'Create'}</button>
      <button type="button" class="button plain" onclick={onclose}>Cancel</button>
    </div>
  </form>
</Dialog>

<style>
  .inner {
    padding-inline-start: calc(1.15rem + var(--space-2));
  }
</style>
