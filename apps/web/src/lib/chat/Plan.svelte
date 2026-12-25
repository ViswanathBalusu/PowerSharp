<script lang="ts">
  import type { AgentUiState } from '../api/types';
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';

  // The words of a step are those of the agent. They are shown as plain text and lead to nothing.
  let { plan }: { plan: NonNullable<AgentUiState['plan']> } = $props();

  const STATES = { pending: 'plan.pending', active: 'plan.active', done: 'plan.finished' } as const;
  const done = $derived(plan.steps.filter((step) => step.status === 'done').length);
</script>

<details class="plan" open data-testid="plan">
  <summary>{t('plan.title')} <span class="hint">{t('plan.done', { done, count: plan.steps.length })}</span></summary>
  <ol>
    {#each plan.steps as step, index (index)}
      <li class={step.status} aria-current={step.status === 'active' ? 'step' : undefined}>
        <span class="mark" aria-hidden="true">{#if step.status === 'done'}<Icon name="check" />{/if}</span>
        <span class="text" dir="auto">{step.text}</span>
        <span class="hint">{t(STATES[step.status])}</span>
      </li>
    {/each}
  </ol>
</details>

<style>
  .plan {
    font-size: var(--size-small);
  }

  summary {
    cursor: pointer;
  }

  ol {
    display: grid;
    gap: var(--space-1);
    max-block-size: 12rem;
    margin: var(--space-2) 0 0;
    padding: 0;
    overflow-y: auto;
    list-style: none;
  }

  li {
    display: grid;
    grid-template-columns: 1.25rem minmax(0, 1fr) auto;
    align-items: start;
    gap: var(--space-2);
  }

  .mark {
    display: grid;
    place-items: center;
    block-size: 1.25rem;
    color: var(--accent);
  }

  li:not(.done) .mark::before {
    inline-size: 0.6rem;
    block-size: 0.6rem;
    border: 1.5px solid currentcolor;
    border-radius: 50%;
    content: '';
  }

  .active .mark::before {
    background: currentcolor;
  }

  .text {
    overflow-wrap: anywhere;
  }

  .active .text {
    font-weight: 600;
  }
</style>
