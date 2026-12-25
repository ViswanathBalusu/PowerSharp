<script lang="ts">
  import { tick } from 'svelte';
  import { saveFile } from '../lib/api/blobImage';
  import { toApiError, type ApiError } from '../lib/api/problem';
  import type { WorkspaceInfo } from '../lib/api/types';
  import { t } from '../lib/i18n/t';
  import { announcer } from '../lib/shell/announcer.svelte';
  import { getApp } from '../lib/shell/context';
  import Failure from '../lib/shell/Failure.svelte';
  import { notices } from '../lib/shell/noticeList.svelte';
  import { fileName, since } from '../lib/shell/words';
  import CreateWorkspace from '../lib/workspaces/CreateWorkspace.svelte';
  import DeleteWorkspace from '../lib/workspaces/DeleteWorkspace.svelte';
  import RenameWorkspace from '../lib/workspaces/RenameWorkspace.svelte';

  let { open }: { open: (id: string) => void } = $props();

  const { api } = getApp();
  let list = $state.raw<WorkspaceInfo[] | null>(null);
  let error = $state.raw<ApiError | null>(null);
  let dialog = $state.raw<{ name: 'create' } | { name: 'rename' | 'delete'; workspace: WorkspaceInfo } | null>(null);
  let downloading = $state.raw<string | null>(null);
  let newDeck = $state<HTMLButtonElement>();

  async function load(): Promise<void> {
    error = null;
    try {
      list = (await api.workspaces()).toSorted((a, b) => Date.parse(b.updatedAt) - Date.parse(a.updatedAt));
    } catch (thrown) {
      error = toApiError(thrown);
    }
  }

  void load();

  function done(words: string): void {
    dialog = null;
    announcer.say(words);
    void load();
  }

  // The button that opened the dialog goes with the deck, and a browser would start again somewhere else: the focus goes to a control that stays.
  async function deleted(): Promise<void> {
    done(t('decks.deleted'));
    await tick();
    newDeck?.focus();
  }

  async function download(workspace: WorkspaceInfo): Promise<void> {
    downloading = workspace.id;
    try {
      saveFile(await api.deck(workspace.id), fileName(workspace.title, 'pptx'));
    } catch (thrown) {
      notices.add(t('decks.downloadFailed', { title: workspace.title }), thrown);
    } finally {
      downloading = null;
    }
  }
</script>

<svelte:head><title>{t('page.title', { page: t('decks.title') })}</title></svelte:head>

<main>
  <header>
    <h1>{t('decks.title')}</h1>
    <button bind:this={newDeck} type="button" class="button main" onclick={() => (dialog = { name: 'create' })}>{t('decks.new')}</button>
  </header>

  {#if error !== null}
    <div class="problem" role="alert">
      <Failure what={t('decks.loadFailed')} {error} />
      <button type="button" class="button" onclick={load}>{t('action.tryAgain')}</button>
    </div>
  {/if}
  {#if list === null}
    {#if error === null}<p role="status">{t('state.loading')}</p>{/if}
  {:else if list.length === 0}
    <p class="empty">{t('decks.none')}</p>
  {:else}
    <ul>
      {#each list as workspace (workspace.id)}
        <li>
          <div class="deck">
            <a dir="auto" href="#/w/{encodeURIComponent(workspace.id)}">{workspace.title}</a>
            <p class="hint">
              {t('decks.about', { count: workspace.slideCount, since: since(workspace.updatedAt) })}
              {#if typeof workspace.errorCode === 'string'}<span class="problem">{t('decks.broken')} <span class="code">{workspace.errorCode}</span></span>{/if}
            </p>
          </div>
          <div class="row">
            <button type="button" class="button plain" aria-label={t('decks.renameOf', { title: workspace.title })} onclick={() => (dialog = { name: 'rename', workspace })}>{t('decks.rename')}</button>
            <button type="button" class="button plain" aria-label={t('action.downloadOf', { name: workspace.title })} disabled={downloading === workspace.id} onclick={() => download(workspace)}>{t('action.download')}</button>
            <button type="button" class="button plain" aria-label={t('decks.deleteOf', { title: workspace.title })} onclick={() => (dialog = { name: 'delete', workspace })}>{t('decks.delete')}</button>
          </div>
        </li>
      {/each}
    </ul>
  {/if}
</main>

{#if dialog?.name === 'create'}
  <CreateWorkspace oncreated={(workspace) => open(workspace.id)} onclose={() => (dialog = null)} />
{:else if dialog?.name === 'rename'}
  <RenameWorkspace workspace={dialog.workspace} onrenamed={() => done(t('decks.renamed'))} onclose={() => (dialog = null)} />
{:else if dialog?.name === 'delete'}
  <DeleteWorkspace workspace={dialog.workspace} ondeleted={deleted} onclose={() => (dialog = null)} />
{/if}

<style>
  main {
    display: grid;
    align-content: start;
    gap: var(--space-5);
    max-inline-size: 60rem;
    margin-inline: auto;
    padding: var(--space-6) var(--space-4) var(--space-7);
  }

  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-3);
  }

  .empty {
    max-inline-size: 34rem;
    color: var(--muted);
    font-size: var(--size-large);
  }

  li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-2) var(--space-4);
    padding-block: var(--space-4);
    border-block-start: 1px solid var(--line);
  }

  li:last-child {
    border-block-end: 1px solid var(--line);
  }

  .deck {
    flex: 1 1 14rem;
    min-inline-size: 0;
  }

  a {
    color: var(--text);
    font-family: var(--font-title);
    font-size: var(--size-title);
    font-weight: 600;
    line-height: 1.25;
    text-decoration: none;
    overflow-wrap: anywhere;
  }

  a:hover {
    color: var(--accent);
    text-decoration: underline;
    text-decoration-thickness: 1px;
  }

  li .row {
    margin-inline-start: calc(var(--space-3) * -1);
    gap: 0;
  }
</style>
