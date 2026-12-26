<script lang="ts">
  import { untrack } from 'svelte';
  import { SvelteMap } from 'svelte/reactivity';
  import type { AgentUiState, ResumeEntry } from '../api/types';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import InteractionCard from './InteractionCard.svelte';

  // The open questions of the run. One request answers all of them, so an answer waits here until the others are there too.
  let {
    workspace,
    state: deck,
    view,
    texts,
    isSending,
    onanswer,
  }: { workspace: string; state: AgentUiState; view: DeckView; /** The plain text of the surfaces of the questions. */ texts: ReadonlyMap<string, string>; isSending: boolean; onanswer: (answers: ResumeEntry[]) => Promise<boolean> } = $props();

  const answers = new SvelteMap<string, ResumeEntry>();
  const ids = $derived(deck.interactions.map((interaction) => interaction.id));

  $effect(() => {
    const open = ids;
    untrack(() => {
      for (const id of answers.keys()) if (!open.includes(id)) answers.delete(id);
    });
  });

  async function answer(entry: ResumeEntry): Promise<void> {
    answers.set(entry.interruptId, entry);
    const all = ids.map((id) => answers.get(id)).filter((item) => item !== undefined);
    if (all.length < ids.length) return;
    // When the server refuses them, they can be changed and sent again.
    if (!(await onanswer(all))) answers.clear();
  }
</script>

{#each deck.interactions as interaction (interaction.id)}
  <InteractionCard
    {workspace}
    summary={interaction}
    state={deck}
    {view}
    surfaceText={texts.get(interaction.id) ?? ''}
    isAnswered={answers.has(interaction.id)}
    {isSending}
    onanswer={answer}
    onchange={() => answers.delete(interaction.id)}
  />
{/each}
