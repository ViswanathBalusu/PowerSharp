<script lang="ts">
  import { untrack } from 'svelte';
  import { toApiError, type ApiError } from '../lib/api/problem';
  import Canvas from '../lib/canvas/Canvas.svelte';
  import Chat from '../lib/chat/Chat.svelte';
  import { ChatSession } from '../lib/chat/chatSession.svelte';
  import ExportMenu from '../lib/exports/ExportMenu.svelte';
  import ConnectionStatus from '../lib/shell/ConnectionStatus.svelte';
  import { getApp } from '../lib/shell/context';
  import Failure from '../lib/shell/Failure.svelte';
  import Icon from '../lib/shell/Icon.svelte';
  import { notices } from '../lib/shell/noticeList.svelte';
  import Shell from '../lib/shell/Shell.svelte';
  import { EventStream, type ConnectionState } from '../lib/state/eventStream';
  import { StateStore } from '../lib/state/store.svelte';
  import SlideStrip from '../lib/strip/SlideStrip.svelte';
  import HistoryControls from '../lib/toolbar/HistoryControls.svelte';
  import { createTransport } from '../lib/transport/createTransport';
  import { DeckView } from '../lib/workspaces/deckView.svelte';

  // One deck. The page makes a new component for another deck, so the ID stays.
  let { id: given }: { id: string } = $props();
  const id = untrack(() => given);
  const { api } = getApp();

  const store = new StateStore(
    () => api.state(id),
    (error) => notices.add('The state of the deck could not be loaded', error),
  );
  const view = new DeckView(() => store.current);
  const session = new ChatSession(id, api, store, () => createTransport((path, init) => api.send(path, init)), () => view.toClient());

  let connection = $state.raw<ConnectionState>({ name: 'connecting' });
  let error = $state.raw<ApiError | null>(null);
  const deck = $derived(store.current);

  async function open(): Promise<void> {
    error = null;
    try {
      await store.reload();
      await session.open();
    } catch (thrown) {
      error = toApiError(thrown);
    }
  }

  let stream: EventStream | null = null;
  $effect(() => {
    void open();
    const events = new EventStream((after, signal) => api.events(id, after, signal), {
      snapshot: (state) => store.snapshot(state),
      patch: (patch) => store.patch(patch),
      connection: (state) => (connection = state),
    });
    stream = events;
    void events.run();
    const retry = () => events.retry();
    window.addEventListener('online', retry);
    return () => {
      window.removeEventListener('online', retry);
      events.stop();
      // A run goes on when the person looks at another page: only a closed stream would end it.
    };
  });

  // The page goes along with the agent.
  const focus = $derived(deck?.run?.state === 'running' && deck.focus !== null ? deck.focus.slide : null);
  $effect(() => {
    const target = focus;
    if (target !== null) untrack(() => view.follow(target));
  });

  // A run that this page did not start, or did not see to its end, changes the conversation too.
  const ended = $derived(deck?.run === null || deck?.run === undefined || deck.run.state === 'running' ? null : `${deck.run.id} ${deck.run.state}`);
  $effect(() => {
    if (ended === null) return;
    untrack(() => {
      if (session.isLoaded && !session.isStreaming && session.thread === deck?.run?.threadId) session.reload().catch((thrown: unknown) => notices.add('The conversation could not be loaded', thrown));
    });
  });
</script>

<svelte:head><title>{deck === null ? 'PowerSharp' : `${deck.workspace.title} – PowerSharp`}</title></svelte:head>

{#if deck === null}
  <main class="start">
    <a class="button plain" href="#/"><Icon name="back" />All decks</a>
    {#if error !== null}
      <h1>This deck cannot be opened</h1>
      <Failure {error} />
      <div><button type="button" class="button main" onclick={open}>Try again</button></div>
    {:else}
      <p role="status">Opening the deck…</p>
    {/if}
  </main>
{:else}
  <Shell>
    {#snippet header()}
      <a class="button plain icon" href="#/" aria-label="All decks" title="All decks"><Icon name="back" /></a>
      <h1>{deck.workspace.title}</h1>
      <span class="hint saved" class:problem={deck.workspace.error !== null}>
        {#if deck.workspace.error !== null}Not saved <span class="code">{deck.workspace.error}</span>{:else}{deck.workspace.saved ? 'Saved' : 'Saving…'}{/if}
      </span>
      <div class="tools">
        <HistoryControls workspace={id} state={deck} />
        <ExportMenu workspace={id} state={deck} />
      </div>
    {/snippet}
    {#snippet banner()}
      <ConnectionStatus {connection} onretry={() => stream?.retry()} />
      {#if error !== null}<div class="problem open" role="alert"><Failure what="The conversation could not be loaded" {error} /><button type="button" class="button" onclick={open}>Try again</button></div>{/if}
    {/snippet}
    {#snippet strip()}<SlideStrip workspace={id} state={deck} {view} />{/snippet}
    {#snippet canvas()}<Canvas workspace={id} state={deck} {view} />{/snippet}
    {#snippet chat()}<Chat workspace={id} state={deck} chat={session} {view} />{/snippet}
  </Shell>
{/if}

<style>
  .start {
    display: grid;
    justify-items: start;
    gap: var(--space-4);
    max-inline-size: 44rem;
    margin-inline: auto;
    padding: var(--space-6) var(--space-4);
  }

  h1 {
    min-inline-size: 0;
    font-size: var(--size-large);
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .start h1 {
    font-size: var(--size-page);
    white-space: normal;
  }

  .tools {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-1) var(--space-2);
    margin-inline-start: auto;
  }

  @media (max-width: 47.99rem) {
    /* A long name keeps its line, beside the way back. */
    h1 {
      flex: 1 1 6rem;
    }
  }

  .open {
    display: flex;
    justify-content: space-between;
    gap: var(--space-3);
    padding: var(--space-2) var(--space-4);
  }
</style>
