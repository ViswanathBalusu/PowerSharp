<script lang="ts">
  import { untrack } from 'svelte';
  import { isAbort, toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState, Finding, LintPage, Ref, Severity } from '../api/types';
  import type { DeckEditor } from '../edits/deckEditor.svelte';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Failure from '../shell/Failure.svelte';
  import { slideName } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import { groupFindings, join, SEVERITIES } from './findings';

  // What the check of the deck found (FR-AGT-431). The titles come from the server; the messages can quote the deck and are shown as plain text.
  let {
    workspace,
    state: deck,
    view,
    editor,
    isShown,
    canAsk,
    onask,
  }: { workspace: string; state: AgentUiState; view: DeckView; editor: DeckEditor; isShown: boolean; /** Whether the agent can take a message now. */ canAsk: boolean; onask: (finding: Finding) => void } = $props();

  const PART = 50;
  const { api } = getApp();
  let severity = $state<Severity | ''>('');
  let page = $state.raw<LintPage | null>(null);
  let error = $state.raw<ApiError | null>(null);
  let isLoading = $state(false);
  let request: AbortController | null = null;

  const groups = $derived(groupFindings(page?.findings ?? [], deck.slides));
  // Each change of the deck can change what is found.
  const wanted = $derived(isShown ? `${deck.workspace.etag} ${severity}` : null);

  $effect(() => {
    if (wanted !== null) untrack(() => void load(null));
    return () => request?.abort();
  });

  async function load(first: LintPage | null): Promise<void> {
    request?.abort();
    const mine = new AbortController();
    request = mine;
    isLoading = true;
    error = null;
    try {
      const next = await api.lint(workspace, { ...(severity === '' ? {} : { severity }), offset: first?.findings.length ?? 0, limit: PART }, mine.signal);
      if (mine.signal.aborted) return;
      const joined = first === null ? next : join(first, next);
      if (joined === null) return await load(null);
      page = joined;
    } catch (thrown) {
      if (!isAbort(thrown) && !mine.signal.aborted) error = toApiError(thrown);
    } finally {
      if (request === mine) isLoading = false;
    }
  }

  const placeOf = (slide: Ref | null): string => {
    const found = deck.slides.find((item) => item.ref === slide);
    return found === undefined ? t('lint.deck') : slideName(found);
  };

  async function fix(finding: Finding): Promise<void> {
    if (page === null || editor.isSending) return;
    const wanted = JSON.stringify(finding.suggestedOps);
    // The findings are read again after each change, and one that is gone needs nothing.
    const operations = () => page?.findings.find((item) => JSON.stringify(item.suggestedOps) === wanted)?.suggestedOps ?? null;
    await editor.change(t('lint.fixFailed'), page.deckVersion, { version: () => page?.deckVersion ?? 0, operations }, t('lint.fixed'));
  }

  const NAMES = { error: 'severity.error', warning: 'severity.warning', info: 'severity.info' } as const;
</script>

<section>
  <header>
    <h2 id="lint-title">{t('lint.title')}</h2>
    <label class="row">
      {t('lint.show')}
      <select class="input" bind:value={severity}>
        <option value="">{t('lint.all')}</option>
        {#each SEVERITIES as item (item)}<option value={item}>{t(NAMES[item])}</option>{/each}
      </select>
    </label>
  </header>

  <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
  <div class="list" role="region" aria-labelledby="lint-title" aria-busy={isLoading} tabindex="0">
    <p class="hint" role="status">
      {#if page === null}{isLoading ? t('state.loading') : ''}{:else}{t('count.findings', { count: page.total })}{page.isIncomplete ? ` ${t('lint.incomplete')}` : ''}{/if}
    </p>
    {#if error !== null}
      <div class="problem" role="alert"><Failure what={t('lint.loadFailed')} {error} /><button type="button" class="button" onclick={() => load(null)}>{t('action.tryAgain')}</button></div>
    {/if}
    {#each groups as group (group.severity)}
      <h3 class={group.severity}>{t(NAMES[group.severity])} <span class="hint">({page?.counts[group.severity]})</span></h3>
      {#each group.slides as { slide, findings } (slide)}
        <h4><bdi>{placeOf(slide)}</bdi></h4>
        <ul data-testid="findings">
          {#each findings as finding, i (`${finding.ruleId} ${finding.ref} ${i}`)}
            <li>
              <strong><bdi>{finding.title}</bdi></strong> <span class="code">{finding.ruleId}</span>
              <p class="message" dir="auto">{finding.message}</p>
              <div class="row">
                {#if slide !== null}<button type="button" class="button" onclick={() => view.open(finding.ref)}>{t('lint.go')}<span class="unseen">: <bdi>{finding.title}</bdi></span></button>{/if}
                {#if finding.suggestedOps.length > 0}<button type="button" class="button" disabled={editor.isSending} onclick={() => fix(finding)}>{t('lint.fix')}<span class="unseen">: <bdi>{finding.title}</bdi></span></button>{/if}
                <button type="button" class="button" disabled={!canAsk} onclick={() => onask(finding)}>{t('lint.ask')}<span class="unseen">: <bdi>{finding.title}</bdi></span></button>
              </div>
            </li>
          {/each}
        </ul>
      {/each}
    {/each}
    {#if page !== null && page.findings.length < page.total}
      <div><button type="button" class="button" disabled={isLoading} onclick={() => load(page)}>{t('list.more')}</button></div>
    {/if}
  </div>
</section>

<style>
  section {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    min-block-size: 0;
  }

  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-2);
    padding: var(--space-3) var(--space-4);
  }

  header label {
    font-size: var(--size-small);
    font-weight: 400;
  }

  header .input {
    inline-size: auto;
  }

  .list {
    display: grid;
    align-content: start;
    gap: var(--space-3);
    padding: 0 var(--space-4) var(--space-4);
    overflow-y: auto;
  }

  h3 {
    padding-block-start: var(--space-2);
    border-block-start: 1px solid var(--line);
  }

  h3.error {
    color: var(--danger);
  }

  h4 {
    margin: 0;
    font-weight: 600;
    color: var(--muted);
    overflow-wrap: anywhere;
  }

  ul {
    display: grid;
    gap: var(--space-4);
  }

  li {
    display: grid;
    gap: var(--space-1);
    min-inline-size: 0;
  }

  .message {
    overflow-wrap: anywhere;
    white-space: pre-line;
  }
</style>
