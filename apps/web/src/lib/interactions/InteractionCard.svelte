<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { toApiError, type ApiError } from '../api/problem';
  import type { AgentUiState, Interaction, InteractionSummary, ResumeEntry } from '../api/types';
  import { t } from '../i18n/t';
  import { getApp } from '../shell/context';
  import Failure from '../shell/Failure.svelte';
  import { keepFocusInSight } from '../shell/focusInSight';
  import type { DeckView } from '../workspaces/deckView.svelte';
  import A2uiFallback from './A2uiFallback.svelte';
  import Approval from './Approval.svelte';
  import Choice from './Choice.svelte';
  import ExpiryTimer from './ExpiryTimer.svelte';
  import InputForm from './InputForm.svelte';
  import OutlineReview from './OutlineReview.svelte';
  import { withoutHeading } from './a2uiActions';
  import { validate } from './schema';
  import { fieldsOf } from './schemaForm';

  let {
    workspace,
    summary,
    state: deck,
    view,
    surfaceText,
    isAnswered,
    isSending,
    onanswer,
    onchange,
  }: {
    workspace: string;
    summary: InteractionSummary;
    state: AgentUiState;
    view: DeckView;
    /** The plain text of the question's surface, when it has come. */
    surfaceText: string;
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
      // The run waits, so the question comes into sight. The focus stays where it is, and in sight too when it is on a button below.
      await tick();
      card?.scrollIntoView({ block: 'start' });
      keepFocusInSight(card);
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
    <h3 id="{id}-title" dir="auto">{summary.title}</h3>
    <ExpiryTimer expiresAt={summary.expiresAt} onexpired={() => (isExpired = true)} />
  </header>

  {#if error !== null}
    <Failure what={t('question.loadFailed')} {error} />
    <div><button type="button" class="button" onclick={load}>{t('action.tryAgain')}</button></div>
  {:else if interaction === null}
    <p class="hint">{t('question.loading')}</p>
  {:else}
    {@const { payload } = interaction}
    {#if typeof interaction.message === 'string' && interaction.message !== ''}<p class="message" dir="auto">{interaction.message}</p>{/if}
    {#if payload.type === 'approval'}
      <Approval {workspace} {interaction} {payload} state={deck} {view} {disabled} onrespond={respond} />
    {:else if payload.type === 'outlineReview'}
      <OutlineReview outline={payload.outline} replacedSlides={payload.replacedSlides} explanation={payload.explanation ?? null} {disabled} onrespond={respond} />
    {:else if payload.type === 'choice'}
      <Choice options={payload.options} {disabled} onrespond={respond} />
    {:else if payload.type !== 'input'}
      <A2uiFallback text={withoutHeading(surfaceText, interaction.title, interaction.message ?? null)} responseSchema={interaction.responseSchema} {disabled} onrespond={respond} />
    {:else}
      {@const fields = fieldsOf(interaction.responseSchema)}
      {#if fields !== null}
        <InputForm {fields} {disabled} onrespond={respond} />
      {:else}
        <p class="problem">{t('question.noForm')}</p>
      {/if}
    {/if}
    {#if problems.length > 0}
      <div class="problem" role="alert">
        <p>{t('question.invalid')}</p>
        {#each problems.slice(0, 5) as problem (problem)}<p class="code">{problem}</p>{/each}
      </div>
    {/if}
  {/if}

  {#if isAnswered && !isSending}
    <p class="row">{t('question.kept')} <button type="button" class="button plain" onclick={onchange}>{t('question.change')}</button></p>
  {:else}
    <div class="cancel">
      <button type="button" class="button plain" disabled={isSending} onclick={() => onanswer({ interruptId: summary.id, status: 'cancelled' })}>{t('question.cancel')}</button>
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
