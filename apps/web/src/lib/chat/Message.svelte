<script lang="ts">
  import Markdown from '../markdown/Markdown.svelte';
  import Failure from '../shell/Failure.svelte';
  import Icon from '../shell/Icon.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import type { ChatItem } from './chatSession.svelte';
  import ToolStep from './ToolStep.svelte';

  let { item, view, order, names }: { item: ChatItem; view: DeckView; order: string; names: ReadonlyMap<string, string> } = $props();
</script>

{#if item.kind === 'user'}
  <div class="user">
    <span class="unseen">You said:</span>
    {#if item.text !== ''}<p>{item.text}</p>{/if}
    {#each item.uploads as file (file)}
      <p class="file"><Icon name="attach" />{names.get(file) ?? 'A file'}</p>
    {/each}
  </div>
{:else if item.kind === 'text'}
  <div class="agent">
    <span class="unseen">The agent said:</span>
    <Markdown source={item.text} {order} refLabel={view.label} onRef={(ref) => view.open(ref)} />
  </div>
{:else if item.kind === 'tool'}
  <div class="tool"><ToolStep call={item.call} slideName={(ref) => view.label(ref) ?? 'a slide'} /></div>
{:else if item.kind === 'answer'}
  <div class="answer">
    <p class="hint">{item.title}</p>
    <p>{item.answer}</p>
  </div>
{:else}
  <div class="failure" role="alert"><Failure error={item.error} /></div>
{/if}

<style>
  .user {
    justify-self: end;
    display: grid;
    gap: var(--space-1);
    max-inline-size: 88%;
    padding: var(--space-2) var(--space-3);
    border-radius: calc(var(--radius) * 1.5);
    background: var(--accent-soft);
  }

  .user p {
    white-space: pre-wrap;
    overflow-wrap: anywhere;
  }

  .file {
    display: flex;
    align-items: center;
    gap: var(--space-1);
    font-size: var(--size-small);
  }

  .agent,
  .tool {
    min-inline-size: 0;
  }

  .answer {
    padding-inline-start: var(--space-3);
    border-inline-start: 2px solid var(--accent);
    overflow-wrap: anywhere;
  }

  .failure {
    padding: var(--space-3) var(--space-4);
    border: 1px solid var(--danger);
    border-radius: var(--radius);
    background: var(--danger-soft);
  }
</style>
