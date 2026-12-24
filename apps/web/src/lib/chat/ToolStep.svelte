<script lang="ts">
  import { around, t } from '../i18n/t';
  import Icon from '../shell/Icon.svelte';
  import { details, errorOf, statusOf, summarize, type ToolCall } from './toolSummaries';

  let { call, slideName }: { call: ToolCall; slideName: (ref: string) => string } = $props();

  const [before, after] = around('tool.name', 'name');
  const status = $derived(statusOf(call));
  const error = $derived(status === 'failed' ? errorOf(call) : null);
</script>

<details class={status}>
  <summary>
    <span class="mark" aria-hidden="true">
      {#if status === 'done'}<Icon name="check" />{:else if status === 'declined' || status === 'ended'}<Icon name="close" />{:else if status === 'failed'}<Icon name="alert" />{:else}<span class="dot"></span>{/if}
    </span>
    <span>{summarize(call, slideName)}{#if status === 'running'}…{/if}</span>
  </summary>
  <div class="more">
    <p class="hint">{before}<span class="code">{call.name}</span>{after}</p>
    {#if call.args !== ''}
      <h3>{t('tool.request')}</h3>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <pre tabindex="0" dir="ltr">{details(call.args)}</pre>
    {/if}
    {#if call.result !== null}
      <h3>{t('tool.result')}</h3>
      <!-- svelte-ignore a11y_no_noninteractive_tabindex -->
      <pre tabindex="0" dir="ltr">{details(call.result)}</pre>
    {/if}
  </div>
</details>
{#if error !== null}
  <p class="error">{error.message} {#if error.hint !== null}{error.hint} {/if}<span class="code">{error.code}</span></p>
{/if}

<style>
  details {
    font-size: var(--size-small);
    color: var(--muted);
    min-inline-size: 0;
  }

  summary {
    display: flex;
    align-items: center;
    gap: var(--space-2);
    min-block-size: 1.75rem;
    cursor: pointer;
    list-style: none;
  }

  summary::-webkit-details-marker {
    display: none;
  }

  summary:hover {
    color: var(--text);
    text-decoration: underline;
    text-underline-offset: 0.2em;
  }

  .mark {
    display: grid;
    place-items: center;
    flex: none;
    inline-size: 1.25rem;
    color: var(--accent);
  }

  .failed .mark {
    color: var(--danger);
  }

  .mark :global(svg) {
    inline-size: 1rem;
    block-size: 1rem;
  }

  .dot {
    inline-size: 0.5rem;
    block-size: 0.5rem;
    border-radius: 50%;
    background: var(--accent);
    animation: breathe 1.4s ease-in-out infinite;
  }

  @keyframes breathe {
    50% {
      opacity: 0.25;
    }
  }

  .more {
    display: grid;
    gap: var(--space-1);
    padding-block: var(--space-2);
    padding-inline-start: 1.75rem;
  }

  h3 {
    font-size: var(--size-small);
  }

  pre {
    margin: 0;
    max-block-size: 16rem;
    padding: var(--space-2);
    border-radius: var(--radius);
    background: var(--sunken);
    color: var(--text);
    font-family: var(--font-code);
    font-size: 0.75rem;
    white-space: pre-wrap;
    overflow: auto;
    overflow-wrap: anywhere;
  }

  .error {
    padding-inline-start: 1.75rem;
    color: var(--danger);
    font-size: var(--size-small);
    overflow-wrap: anywhere;
  }
</style>
