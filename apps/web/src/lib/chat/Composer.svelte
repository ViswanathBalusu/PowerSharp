<script lang="ts">
  import { untrack } from 'svelte';
  import Attach from '../files/Attach.svelte';
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatSession } from './chatSession.svelte';
  import GoesWith from './GoesWith.svelte';

  let {
    workspace,
    chat,
    view,
    isWorking,
    isAsked,
    invitation,
  }: {
    workspace: string;
    chat: ChatSession;
    view: DeckView;
    /** The agent works on the deck, for this page or for another. */
    isWorking: boolean;
    /** What the empty field says. */
    invitation: string;
    /** A question of the agent is open. */
    isAsked: boolean;
  } = $props();

  let attach = $state<Attach>();
  let field = $state<HTMLTextAreaElement>();
  /** Something was sent while the agent was working. It goes out when the agent is done. */
  let isWaiting = $state(false);
  const hasText = $derived(chat.draft.trim() !== '' || chat.attachments.length > 0);
  const isFree = $derived(chat.isLoaded && !chat.isStreaming && !isWorking && !isAsked);
  const blocked = $derived(isAsked ? t('composer.blocked') : null);

  $effect(() => {
    if (!isWaiting) return;
    if (isAsked || !hasText) isWaiting = false;
    else if (isFree) untrack(send);
  });

  export function add(files: Iterable<File>): void {
    void attach?.add(files);
  }

  function send(): void {
    if (isAsked || !hasText) return;
    isWaiting = !isFree;
    if (isWaiting) return;
    view.follows = true;
    void chat.send();
    field?.focus();
  }
</script>

<form
  onsubmit={(event) => {
    event.preventDefault();
    send();
  }}
>
  <GoesWith {chat} {view} />
  <label class="unseen" for="message">{t('composer.label')}</label>
  <textarea
    id="message"
    bind:this={field}
    bind:value={chat.draft}
    rows="2"
    dir="auto"
    placeholder={blocked ?? invitation}
    aria-describedby={blocked === null ? undefined : 'message-blocked'}
    onkeydown={(event) => {
      if (event.key === 'Enter' && !event.shiftKey && !event.isComposing) {
        event.preventDefault();
        send();
      }
    }}
    onpaste={(event) => {
      const files = [...(event.clipboardData?.files ?? [])];
      if (files.length > 0) {
        event.preventDefault();
        add(files);
      }
    }}></textarea>
  {#if blocked !== null}<span id="message-blocked" class="unseen">{blocked}</span>{/if}
  <div class="bar">
    <Attach
      bind:this={attach}
      {workspace}
      disabled={false}
      onattached={(file) => {
        chat.names.set(file.id, file.name);
        chat.attachments = [...chat.attachments, file];
      }}
    />
    <span class="hint" role="status">{isWaiting ? t('composer.queued') : ''}</span>
    <button type="submit" class="button main send" disabled={isAsked || !hasText}><Icon name="send" />{t('composer.send')}</button>
  </div>
</form>

<style>
  form {
    display: grid;
    gap: var(--space-2);
    padding: var(--space-2);
    border: 1px solid var(--edge);
    border-radius: calc(var(--radius) * 1.5);
    background: var(--surface);
  }

  form:has(textarea:focus-visible) {
    border-color: var(--accent);
    box-shadow: 0 0 0 1px var(--accent);
  }

  textarea:focus-visible {
    outline: none;
  }

  textarea {
    field-sizing: content;
    inline-size: 100%;
    min-block-size: 3.25rem;
    max-block-size: 12rem;
    padding: var(--space-1) var(--space-2);
    border: 0;
    border-radius: var(--radius);
    background: transparent;
    resize: none;
  }

  textarea::placeholder {
    color: var(--muted);
    opacity: 1;
  }

  .bar {
    display: flex;
    align-items: center;
    gap: var(--space-2);
  }

  .send {
    margin-inline-start: auto;
  }
</style>
