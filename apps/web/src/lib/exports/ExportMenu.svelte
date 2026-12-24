<script lang="ts">
  import { saveFile } from '../api/blobImage';
  import { toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState } from '../api/types';
  import { t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import { fileName } from '../shell/words';
  import ArtifactList from './ArtifactList.svelte';
  import { formatName, targetOf } from './formats';

  let { workspace, state: deck }: { workspace: string; state: AgentUiState } = $props();

  const { api, config } = getApp();
  const formats = config.exportFormats.formats.filter((format) => format.available);

  let isOpen = $state(false);
  let chosen = $state(formats[0]?.format ?? '');
  let isExporting = $state(false);
  let isDownloading = $state(false);
  let error = $state.raw<ApiError | null>(null);

  const isEmpty = $derived(deck.slides.length === 0);

  async function download(): Promise<void> {
    isDownloading = true;
    try {
      saveFile(await api.deck(workspace), fileName(deck.workspace.title, 'pptx'));
    } catch (thrown) {
      notices.add(t('export.downloadFailed'), thrown);
    } finally {
      isDownloading = false;
    }
  }

  async function start(): Promise<void> {
    const format = formats.find((item) => item.format === chosen);
    if (format === undefined) return;
    isExporting = true;
    error = null;
    try {
      const artifact = await api.exportDeck(workspace, format.format, targetOf(deck.workspace.title, format));
      announcer.say(t('export.ready', { name: artifact.name }));
    } catch (thrown) {
      error = toApiError(thrown);
    } finally {
      isExporting = false;
    }
  }
</script>

<button type="button" class="button" data-testid="open-export" onclick={() => (isOpen = true)}>{t('export.title')}</button>
<button type="button" class="button main" disabled={isDownloading} onclick={download}>{isDownloading ? t('state.loading') : t('action.download')}<span class="unseen">{t('export.theDeck')}</span></button>

{#if isOpen}
  <Dialog title={t('export.title')} onclose={() => (isOpen = false)}>
    <form
      class="stack"
      onsubmit={(event) => {
        event.preventDefault();
        void start();
      }}
    >
      <div class="field">
        <label for="export-format">{t('export.format')}</label>
        <select id="export-format" class="input" bind:value={chosen}>
          {#each formats as format (format.format)}<option value={format.format}>{formatName(format)}</option>{/each}
        </select>
      </div>
      <div class="row">
        <button type="submit" class="button main" disabled={isExporting || isEmpty}>{isExporting ? t('export.running') : t('export.title')}</button>
        {#if isEmpty}<span class="hint">{t('export.empty')}</span>{/if}
      </div>
      {#if error !== null}<div class="problem" role="alert"><Failure what={t('export.failed')} {error} /></div>{/if}
    </form>
    <ArtifactList {workspace} artifacts={deck.artifacts} version={deck.workspace.version} />
  </Dialog>
{/if}
