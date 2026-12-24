<script lang="ts">
  import type { RunInfo } from '../api/types';
  import { t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import { duration } from '../shell/words';

  let { run, isStreaming, isStopping, onstop }: { run: RunInfo | null; isStreaming: boolean; isStopping: boolean; onstop: () => void } = $props();

  const STATES = { running: 'run.running', waiting: 'run.waiting', completed: 'run.completed', failed: 'run.failed', cancelled: 'run.cancelled' } as const;
  const isRunning = $derived(isStreaming || run?.state === 'running');
  const words = $derived(
    isStopping
      ? t('run.stopping')
      : isRunning
        ? t('run.running')
        : t(STATES[run?.state ?? 'completed']),
  );
  const usage = $derived.by(() => {
    if (run === null) return [];
    const { toolCalls, inputTokens, outputTokens, durationMs } = run.usage;
    return [
      ...(durationMs === undefined || isRunning ? [] : [duration(durationMs)]),
      ...(toolCalls > 0 ? [t('count.steps', { count: toolCalls })] : []),
      ...(inputTokens + outputTokens > 0 ? [t('count.tokens', { count: inputTokens + outputTokens })] : []),
    ];
  });
</script>

{#if run !== null || isRunning}
  <div class="status" class:working={isRunning} data-testid="run-status">
    <span class="words">{words}</span>
    {#each usage as part (part)}<span class="hint">{part}</span>{/each}
    {#if isRunning}
      <button type="button" class="button stop" onclick={onstop} disabled={isStopping}><Icon name="stop" />{t('run.stop')}</button>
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
