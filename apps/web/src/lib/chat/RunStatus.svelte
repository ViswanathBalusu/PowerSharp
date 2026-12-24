<script lang="ts">
  import type { RunInfo } from '../api/types';
  import Icon from '../shell/Icon.svelte';
  import { count, duration } from '../shell/words';

  let { run, isStreaming, isStopping, onstop }: { run: RunInfo | null; isStreaming: boolean; isStopping: boolean; onstop: () => void } = $props();

  const isRunning = $derived(isStreaming || run?.state === 'running');
  const words = $derived(
    isStopping
      ? 'Stopping'
      : isRunning
        ? 'The agent is working'
        : ({ running: 'The agent is working', waiting: 'Waits for your answer', completed: 'Done', failed: 'Failed', cancelled: 'Stopped' } as const)[run?.state ?? 'completed'],
  );
  const usage = $derived.by(() => {
    if (run === null) return [];
    const { toolCalls, inputTokens, outputTokens, durationMs } = run.usage;
    return [
      ...(durationMs === undefined || isRunning ? [] : [duration(durationMs)]),
      ...(toolCalls > 0 ? [count(toolCalls, 'step')] : []),
      ...(inputTokens + outputTokens > 0 ? [count(inputTokens + outputTokens, 'token')] : []),
    ];
  });
</script>

{#if run !== null || isRunning}
  <div class="status" class:working={isRunning} data-testid="run-status">
    <span class="words">{words}</span>
    {#each usage as part (part)}<span class="hint">{part}</span>{/each}
    {#if isRunning}
      <button type="button" class="button stop" onclick={onstop} disabled={isStopping}><Icon name="stop" />Stop</button>
    {/if}
  </div>
{/if}

<style>
  .status {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-1) var(--space-3);
    min-block-size: 1.75rem;
    font-size: var(--size-small);
  }

  .words {
    color: var(--muted);
  }

  .working .words {
    color: var(--accent);
    font-weight: 600;
  }

  .stop {
    margin-inline-start: auto;
  }
</style>
