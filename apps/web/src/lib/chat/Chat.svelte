<script lang="ts">
  import { tick, untrack } from 'svelte';
  import type { AgentUiState } from '../api/types';
  import CommandMenu from '../commands/CommandMenu.svelte';
  import { t } from '../i18n/t';
  import InteractionPanel from '../interactions/InteractionPanel.svelte';
  import { keepFocusInSight } from '../shell/focusInSight';
  import { getApp } from '../shell/context';
  import { notices } from '../shell/noticeList.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatSession } from './chatSession.svelte';
  import Composer from './Composer.svelte';
  import Message from './Message.svelte';
  import ModelNotice from './ModelNotice.svelte';
  import Plan from './Plan.svelte';
  import RunStatus from './RunStatus.svelte';

  let { workspace, state: deck, chat, view, onopen }: { workspace: string; state: AgentUiState; chat: ChatSession; view: DeckView; /** Goes to another deck. */ onopen: (workspace: string) => void } = $props();

  const { config } = getApp();

  let composer = $state<Composer>();
  let log = $state<HTMLElement>();
  let end = $state<HTMLElement>();
  let drags = $state(0);
  let isAtEnd = true;

  const isWaiting = $derived(deck.interactions.length > 0);
  const isWorking = $derived(chat.isStreaming || deck.run?.state === 'running');
  const order = $derived(deck.slides.map((slide) => slide.ref).join());

  // The end stays in sight while the person is there, and nowhere else does the page move by itself.
  $effect(() => {
    if (end === undefined) return;
    const observer = new IntersectionObserver((entries) => (isAtEnd = entries.at(-1)?.isIntersecting ?? isAtEnd), { rootMargin: '0px 0px 120px 0px' });
    observer.observe(end);
    return () => observer.disconnect();
  });

  $effect(() => {
    const last = chat.items.at(-1);
    void [chat.items.length, deck.interactions.length, last?.kind === 'text' ? last.text.length : 0];
    const isOwn = last?.kind === 'user' && chat.isStreaming;
    untrack(() => {
      if (!isAtEnd && !isOwn) return;
      void tick().then(() => {
        end?.scrollIntoView({ block: 'nearest' });
        // A long answer does not push the control with the focus out at the top.
        keepFocusInSight(log);
      });
    });
  });

  const hasFiles = (event: DragEvent) => event.dataTransfer?.types.includes('Files') === true;
</script>

<section
  aria-labelledby="chat-title"
  class:drop={drags > 0}
  ondragenter={(event) => {
    if (hasFiles(event)) drags++;
  }}
  ondragleave={(event) => {
    if (hasFiles(event)) drags = Math.max(0, drags - 1);
  }}
  ondragover={(event) => {
    if (hasFiles(event)) event.preventDefault();
  }}
  ondrop={(event) => {
    drags = 0;
    if (!hasFiles(event)) return;
    event.preventDefault();
    composer?.add([...(event.dataTransfer?.files ?? [])]);
  }}
>
  <header>
    <h2 id="chat-title">{t('chat.title')}</h2>
    <div class="row">
      <CommandMenu {workspace} state={deck} {chat} {view} isFree={chat.isLoaded && !isWorking && !isWaiting} {onopen} />
      <button type="button" class="button plain" disabled={chat.items.length === 0 || isWorking || isWaiting} onclick={() => chat.startNew()}>{t('chat.startNew')}</button>
    </div>
  </header>

  <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
  <div class="log" role="region" aria-label={t('chat.messages')} tabindex="0" bind:this={log}>
    {#if chat.isLoaded && chat.items.length === 0}
      <p class="empty">
        {deck.slides.length === 0
          ? t('chat.emptyDeck')
          : t('chat.emptyChat')}
      </p>
    {/if}
    {#each chat.items as item (item.kind + item.id)}
      <Message {item} {view} {order} names={chat.names} />
    {/each}
    {#if isWaiting}
      <InteractionPanel {workspace} state={deck} {view} texts={chat.questionTexts} isSending={chat.isStreaming} onanswer={(answers) => chat.resume(answers)} />
    {/if}
    <div class="end" bind:this={end}></div>
  </div>

  <footer>
    {#if deck.plan !== null}<Plan plan={deck.plan} />{/if}
    <RunStatus
      run={deck.run}
      isStreaming={chat.isStreaming}
      isStopping={chat.isStopping}
      onstop={() => chat.stop().catch((error: unknown) => notices.add(t('chat.stopFailed'), error))}
    />
    <Composer bind:this={composer} {workspace} {chat} {view} {isWorking} isAsked={isWaiting} invitation={deck.slides.length === 0 ? t('chat.askTopic') : t('chat.askChange')} />
    <ModelNotice model={config.model} />
  </footer>
</section>

<style>
  section {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr) auto;
    grid-template-columns: minmax(0, 1fr);
    min-block-size: 0;
    min-inline-size: 0;
    background: var(--surface);
  }

  .drop {
    outline: 2px dashed var(--accent);
    outline-offset: -4px;
  }

  header {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    justify-content: space-between;
    gap: var(--space-3);
    padding: var(--space-3) var(--space-4) 0;
  }

  h2 {
    font-size: var(--size-large);
  }

  .log {
    display: grid;
    align-content: start;
    gap: var(--space-4);
    padding: var(--space-4);
    overflow-y: auto;
    overscroll-behavior: contain;
  }

  .log:focus-visible {
    outline-offset: -3px;
  }

  .log :global(.tool + .tool) {
    margin-block-start: calc(var(--space-3) * -1);
  }

  .empty {
    max-inline-size: 34rem;
    color: var(--muted);
  }

  .end {
    block-size: 1px;
    margin-block-start: calc(var(--space-4) * -1);
    scroll-margin-block-end: var(--space-4);
  }

  footer {
    display: grid;
    gap: var(--space-2);
    padding: var(--space-2) var(--space-4) var(--space-4);
    background: var(--surface);
  }

  @media (max-width: 47.99rem) {
    .log {
      overflow-y: visible;
    }

    .end {
      scroll-margin-block-end: 14rem;
    }

    footer {
      position: sticky;
      inset-block-end: 0;
      border-block-start: 1px solid var(--line);
      padding-block-end: max(var(--space-3), env(safe-area-inset-bottom));
    }
  }
</style>
