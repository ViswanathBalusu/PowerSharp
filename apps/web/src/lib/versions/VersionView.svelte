<script lang="ts">
  import { untrack } from 'svelte';
  import { isAbort, toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState, Baseline, Change, ChangeList, Ref, Snapshot } from '../api/types';
  import type { DeckEditor } from '../edits/deckEditor.svelte';
  import { list, t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import { getApp } from '../shell/context';
  import Dialog from '../shell/Dialog.svelte';
  import Failure from '../shell/Failure.svelte';
  import { notices } from '../shell/noticeList.svelte';
  import { moment, since } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import { changeName, originName, snapshotName } from './changeWords';
  import Compare from './Compare.svelte';

  // What happened to the deck, and the ways back (FR-AGT-432).
  let { workspace, state: deck, view, editor, isShown }: { workspace: string; state: AgentUiState; view: DeckView; editor: DeckEditor; isShown: boolean } = $props();

  const PART = 50;
  const { api } = getApp();
  let page = $state.raw<ChangeList | null>(null);
  let snapshots = $state.raw<Snapshot[]>([]);
  let error = $state.raw<ApiError | null>(null);
  let isLoading = $state(false);
  let name = $state('');
  let isMarking = $state(false);
  let restoring = $state.raw<Snapshot | null>(null);
  let comparing = $state.raw<{ title: string; baseline: Baseline; slides: Ref[]; start: Ref } | null>(null);
  let request: AbortController | null = null;

  const wanted = $derived(isShown ? `${deck.workspace.etag} ${deck.run?.id}` : null);

  $effect(() => {
    if (wanted !== null) untrack(() => void load(0));
    return () => request?.abort();
  });

  async function load(offset: number): Promise<void> {
    request?.abort();
    const mine = new AbortController();
    request = mine;
    isLoading = true;
    error = null;
    try {
      const [next, saved] = await Promise.all([api.changes(workspace, offset, PART, mine.signal), api.snapshots(workspace, mine.signal)]);
      if (mine.signal.aborted) return;
      const before = offset === 0 ? null : page;
      // The parts belong together only when nothing came between them.
      if (before !== null && before.deckVersion !== next.deckVersion) return await load(0);
      page = before === null ? next : { ...next, changes: [...before.changes, ...next.changes] };
      snapshots = saved.toReversed();
    } catch (thrown) {
      if (!isAbort(thrown) && !mine.signal.aborted) error = toApiError(thrown);
    } finally {
      if (request === mine) isLoading = false;
    }
  }

  async function mark(): Promise<void> {
    const text = name.trim();
    if (text === '' || isMarking) return;
    isMarking = true;
    try {
      await api.checkpoint(workspace, text, deck.workspace.version);
      name = '';
      announcer.say(t('snapshot.made', { name: text }));
      await load(0);
    } catch (thrown) {
      notices.add(t('snapshot.failed'), thrown);
    } finally {
      isMarking = false;
    }
  }

  async function restore(snapshot: Snapshot): Promise<void> {
    restoring = null;
    await editor.restore(t('snapshot.restoreFailed'), snapshot.number, deck.workspace.version, t('snapshot.restored', { name: snapshotName(snapshot) }));
  }

  async function undo(change: Change): Promise<void> {
    if (page === null || typeof change.undoSteps !== 'number') return;
    await editor.history(t('history.undoFailed'), 'undo', page.deckVersion, change.undoSteps, t('version.undone', { count: change.undoSteps }));
  }

  function compare(title: string, baseline: Baseline, slides: Ref[]): void {
    const current = view.slide?.ref ?? null;
    const start = current !== null && (slides.length === 0 || slides.includes(current)) ? current : (slides[0] ?? null);
    if (start !== null) comparing = { title, baseline, slides, start };
  }

  const placesOf = (change: Change): string => list(change.slides.map((ref) => view.label(ref)).filter((place) => place !== null));
</script>

<section>
  <h2 id="versions-title">{t('version.title')}</h2>
  <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
  <div class="list" role="region" aria-labelledby="versions-title" aria-busy={isLoading} tabindex="0">
    {#if error !== null}
      <div class="problem" role="alert"><Failure what={t('version.loadFailed')} {error} /><button type="button" class="button" onclick={() => load(0)}>{t('action.tryAgain')}</button></div>
    {/if}
    <form
      class="field"
      onsubmit={(event) => {
        event.preventDefault();
        void mark();
      }}
    >
      <label for="checkpoint-name">{t('snapshot.name')}</label>
      <div class="mark">
        <input id="checkpoint-name" class="input" dir="auto" maxlength="100" autocomplete="off" bind:value={name} />
        <button type="submit" class="button" disabled={isMarking || name.trim() === ''}>{t('snapshot.make')}</button>
      </div>
      <p class="hint">{t('snapshot.hint')}</p>
    </form>

    {#if snapshots.length > 0}
      <h3>{t('snapshot.title')}</h3>
      <ul data-testid="snapshots">
        {#each snapshots as snapshot (snapshot.number)}
          {@const called = snapshotName(snapshot)}
          <li>
            <span class="what" dir="auto">{called}</span>
            <span class="hint"><time datetime={snapshot.createdAt} title={moment(snapshot.createdAt)}>{since(snapshot.createdAt)}</time>, {t('count.slides', { count: snapshot.slideCount })}</span>
            <div class="row">
              <button type="button" class="button" disabled={deck.slides.length === 0} onclick={() => compare(called, { snapshot: snapshot.number }, [])}>{t('version.compare')}<span class="unseen">: {called}</span></button>
              <button type="button" class="button" disabled={editor.isSending} onclick={() => (restoring = snapshot)}>{t('snapshot.restore')}<span class="unseen">: {called}</span></button>
            </div>
          </li>
        {/each}
      </ul>
    {/if}

    <h3>{t('version.changes')}</h3>
    {#if page === null}
      <p class="hint" role="status">{isLoading ? t('state.loading') : ''}</p>
    {:else if page.total === 0}
      <p class="hint">{t('version.none')}</p>
    {:else}
      <ol data-testid="changes">
        {#each page.changes as change (change.sequence)}
          {@const called = changeName(change)}
          {@const places = placesOf(change)}
          <li class:undone={change.status === 'undone'}>
            <span class="what">{called}</span>
            <span class="hint">
              {originName(change)}, <time datetime={change.time} title={moment(change.time)}>{since(change.time)}</time>{places === '' ? '' : ` · ${places}`}{change.status === 'undone' ? ` · ${t('version.isUndone')}` : ''}
            </span>
            {#if change.status === 'present' && typeof change.undoSteps === 'number'}
              <div class="row">
                <button type="button" class="button" onclick={() => compare(called, { fromVersion: change.versionBefore }, change.slides)}>{t('version.compare')}<span class="unseen">: {called}</span></button>
                <button type="button" class="button" disabled={editor.isSending} onclick={() => undo(change)}>{change.undoSteps === 1 ? t('version.undoThis') : t('version.undoTo')}<span class="unseen">: {called}</span></button>
              </div>
            {/if}
          </li>
        {/each}
      </ol>
      {#if page.changes.length < page.total}
        <div><button type="button" class="button" disabled={isLoading} onclick={() => load(page!.changes.length)}>{t('list.more')}</button></div>
      {/if}
    {/if}
  </div>
</section>

{#if restoring !== null}
  {@const snapshot = restoring}
  <Dialog title={t('snapshot.ask', { name: snapshotName(snapshot) })} onclose={() => (restoring = null)}>
    <p>{t('snapshot.askWhat', { count: snapshot.slideCount })}</p>
    <div class="row">
      <button type="button" class="button main" onclick={() => restore(snapshot)}>{t('snapshot.yes')}</button>
      <button type="button" class="button" onclick={() => (restoring = null)}>{t('snapshot.no')}</button>
    </div>
  </Dialog>
{/if}

{#if comparing !== null}
  <Compare {workspace} state={deck} {...comparing} onclose={() => (comparing = null)} />
{/if}

<style>
  section {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    min-block-size: 0;
  }

  h2 {
    padding: var(--space-3) var(--space-4);
  }

  .list {
    display: grid;
    align-content: start;
    gap: var(--space-3);
    padding: 0 var(--space-4) var(--space-4);
    overflow-y: auto;
  }

  h3 {
    padding-block-start: var(--space-3);
    border-block-start: 1px solid var(--line);
  }

  .mark {
    display: flex;
    gap: var(--space-2);
  }

  .mark .input {
    min-inline-size: 0;
  }

  ul,
  ol {
    display: grid;
    gap: var(--space-4);
  }

  li {
    display: grid;
    gap: var(--space-1);
    min-inline-size: 0;
  }

  .what {
    font-weight: 500;
    overflow-wrap: anywhere;
  }

  .undone .what {
    text-decoration: line-through;
  }
</style>
