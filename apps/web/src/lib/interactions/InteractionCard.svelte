<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState, Interaction, InteractionSummary, ResumeEntry } from '../api/types';
  import { getApp } from '../shell/context';
  import Failure from '../shell/Failure.svelte';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import Approval from './Approval.svelte';
  import Choice from './Choice.svelte';
  import ExpiryTimer from './ExpiryTimer.svelte';
  import InputForm from './InputForm.svelte';
  import OutlineReview from './OutlineReview.svelte';
  import { validate } from './schema';
  import { fieldsOf } from './schemaForm';

  let {
    workspace,
    summary,
    state: deck,
    view,
    isAnswered,
    isSending,
    onanswer,
    onchange,
  }: {
    workspace: string;
    summary: InteractionSummary;
    state: AgentUiState;
    view: DeckView;
    isAnswered: boolean;
    isSending: boolean;
    onanswer: (answer: ResumeEntry) => void;
    onchange: () => void;
  } = $props();

  const { api } = getApp();
  const id = $props.id();
  let card = $state<HTMLElement>();
  let interaction = $state.raw<Interaction | null>(null);
  let error = $state.raw<ApiError | null>(null);
  let problems = $state.raw<string[]>([]);
  let isExpired = $state(false);

  const disabled = $derived(isSending || isAnswered || isExpired);

  async function load(): Promise<void> {
    error = null;
    try {
      interaction = await api.interaction(workspace, summary.id);
      // The run waits, so the question comes into sight. The focus stays where it is.
      await tick();
      card?.scrollIntoView({ block: 'start' });
    } catch (thrown) {
      error = toApiError(thrown);
    }
  }

  untrack(() => void load());

  function respond(payload: unknown): void {
    if (interaction === null) return;
    // The server checks it again. An answer that does not fit is not worth a request (T41.10.10).
    problems = validate(payload, interaction.responseSchema);
    if (problems.length === 0) onanswer({ interruptId: interaction.id, status: 'resolved', payload });
  }
</script>

<section class="card" bind:this={card} aria-labelledby="{id}-title" data-testid="interaction">
  <header>
    <h3 id="{id}-title">{summary.title}</h3>
    <ExpiryTimer expiresAt={summary.expiresAt} onexpired={() => (isExpired = true)} />
  </header>

  {#if error !== null}
    <Failure what="The question could not be loaded" {error} />
    <div><button type="button" class="button" onclick={load}>Try again</button></div>
  {:else if interaction === null}
    <p class="hint">Loading the question…</p>
  {:else}
    {@const { payload } = interaction}
    {#if typeof interaction.message === 'string' && interaction.message !== ''}<p class="message">{interaction.message}</p>{/if}
    {#if payload.type === 'approval'}
      <Approval {workspace} {interaction} {payload} state={deck} {view} {disabled} onrespond={respond} />
    {:else if payload.type === 'outlineReview'}
      <OutlineReview outline={payload.outline} replacedSlides={payload.replacedSlides} explanation={payload.explanation ?? null} {disabled} onrespond={respond} />
    {:else if payload.type === 'choice'}
      <Choice options={payload.options} {disabled} onrespond={respond} />
    {:else}
      {@const fields = fieldsOf(interaction.responseSchema)}
      {#if fields !== null}
        <InputForm {fields} {disabled} onrespond={respond} />
      {:else}
        <p class="problem">This app has no form for the question. Cancel it, and answer in a message.</p>
      {/if}
    {/if}
    {#if problems.length > 0}
      <div class="problem" role="alert">
        <p>The answer does not have the form that the server wants, so it was not sent:</p>
        {#each problems.slice(0, 5) as problem (problem)}<p class="code">{problem}</p>{/each}
      </div>
    {/if}
  {/if}

  {#if isAnswered && !isSending}
    <p class="row">Kept until the other questions are answered. <button type="button" class="button plain" onclick={onchange}>Change</button></p>
  {:else}
    <div class="cancel">
      <button type="button" class="button plain" disabled={isSending} onclick={() => onanswer({ interruptId: summary.id, status: 'cancelled' })}>Cancel this request</button>
    </div>
  {/if}
</section>

<style>
  .card {
    scroll-margin-block: var(--space-4);
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: var(--space-3);
    padding: var(--space-4);
    border: 1px solid var(--accent);
    border-radius: calc(var(--radius) * 1.5);
    background: var(--bg);
    overflow-wrap: anywhere;
  }

  h3 {
    font-family: var(--font-title);
    font-size: var(--size-large);
    line-height: 1.25;
  }

  .message {
    white-space: pre-wrap;
  }

  .cancel {
    margin-inline-start: calc(var(--space-3) * -1);
  }
</style>
