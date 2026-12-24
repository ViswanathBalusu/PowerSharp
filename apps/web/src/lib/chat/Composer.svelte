<script lang="ts">
  import { untrack } from 'svelte';
  import Attach from '../files/Attach.svelte';
  import Icon from '../shell/Icon.svelte';
  import { count } from '../shell/words';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatSession } from './chatSession.svelte';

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
  const blocked = $derived(isAsked ? 'Answer the question above first' : null);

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
  {#if (view.slide !== null && view.tellsSlide) || view.selection.length > 0 || chat.attachments.length > 0}
    <ul class="chips" aria-label="Goes with your message">
      {#if view.slide !== null && view.tellsSlide}
        <li class="chip">
          Slide {view.slide.index}
          <button type="button" aria-label="Do not mention slide {view.slide.index}" onclick={() => (view.tellsSlide = false)}><Icon name="close" /></button>
        </li>
      {/if}
      {#if view.selection.length > 0}
        <li class="chip">
          {count(view.selection.length, 'selected element')}
          <button type="button" aria-label="Do not mention the selection" onclick={() => view.select([])}><Icon name="close" /></button>
        </li>
      {/if}
      {#each chat.attachments as file (file.id)}
        <li class="chip">
          <span class="name">{file.name}</span>
          <button type="button" aria-label="Remove {file.name}" onclick={() => (chat.attachments = chat.attachments.filter((item) => item !== file))}><Icon name="close" /></button>
        </li>
      {/each}
    </ul>
  {/if}
  <label class="unseen" for="message">Message to the agent</label>
  <textarea
    id="message"
    bind:this={field}
    bind:value={chat.draft}
    rows="2"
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
    <span class="hint" role="status">{isWaiting ? 'Goes out when the agent is done' : ''}</span>
    <button type="submit" class="button main send" disabled={isAsked || !hasText}><Icon name="send" />Send</button>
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

  .chips {
    display: flex;
    flex-wrap: wrap;
    gap: var(--space-1);
  }

  .chip {
    display: inline-flex;
    align-items: center;
    max-inline-size: 100%;
    padding-inline-start: var(--space-2);
    border-radius: var(--radius);
    background: var(--accent-soft);
    font-size: var(--size-small);
  }

  .name {
    overflow: hidden;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .chip button {
    display: grid;
    place-items: center;
    flex: none;
    inline-size: 1.75rem;
    block-size: 1.75rem;
    padding: 0;
    border: 0;
    border-radius: var(--radius);
    background: transparent;
    cursor: pointer;
  }

  .chip :global(svg) {
    inline-size: 0.875rem;
    block-size: 0.875rem;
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
