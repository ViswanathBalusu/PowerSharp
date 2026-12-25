<script lang="ts">
  import { groupFindings } from '../lib/lint/findings';
  import type { ViewerState } from './data';
  import type { ViewerSession } from './session.svelte';

  // What the check of the deck found. A message can have text of the deck in it, so all of it is text and never markup.
  let { session, findings }: { session: ViewerSession; findings: ViewerState['findings'] } = $props();

  const MOST = 100;

  const t = $derived(session.words.t);
  const items = $derived(findings.is === 'ready' ? findings.value.items : []);
  const groups = $derived(groupFindings(items.slice(0, MOST), session.slides));
  const TITLES = { error: 'severity.error', warning: 'severity.warning', info: 'severity.info' } as const;

  function numberOf(ref: string | null): number | null {
    return session.slides.find((slide) => slide.ref === ref)?.index ?? null;
  }
</script>

<section aria-labelledby="findings">
  <h2 id="findings">{t('lint.title')}</h2>
  {#if findings.is === 'loading'}
    <p class="hint">{t('viewer.checking')}</p>
  {:else if findings.is === 'failed'}
    <p class="problem">{t('lint.loadFailed')} {#if findings.code !== null}<span class="code">{findings.code}</span>{/if}</p>
    <button type="button" class="button" onclick={session.retry}>{t('action.tryAgain')}</button>
  {:else if items.length === 0}
    <p class="hint">{t('viewer.noFindings')}</p>
  {:else}
    <div class="list">
      {#each groups as group (group.severity)}
        <h3>{t(TITLES[group.severity])}</h3>
        <ul>
          {#each group.slides as part (part.slide)}
            {#each part.findings as finding, i (i)}
              {@const number = numberOf(part.slide)}
              <li>
                {#if number === null}<span>{t('lint.deck')}</span>{:else}<button type="button" class="button plain" onclick={() => session.open(finding.ref)}>{t('slide.Number', { number })}</button>{/if}
                <span class="message"><bdi>{finding.message}</bdi> <span class="code">{finding.ruleId}</span></span>
              </li>
            {/each}
          {/each}
        </ul>
      {/each}
    </div>
    {#if items.length > MOST}<p class="hint">{t('viewer.moreFindings', { count: items.length - MOST })}</p>{/if}
    {#if findings.value.isIncomplete}<p class="hint">{t('lint.incomplete')}</p>{/if}
  {/if}
</section>

<style>
  h2 {
    font-family: var(--font);
    font-size: var(--size-body);
  }

  h3 {
    font-size: var(--size-small);
    color: var(--muted);
  }

  .list {
    max-block-size: 20rem;
    overflow-y: auto;
    font-size: var(--size-small);
  }

  li {
    display: grid;
    grid-template-columns: 5.5rem minmax(0, 1fr);
    align-items: baseline;
    gap: var(--space-2);
  }

  .button {
    justify-content: start;
    padding-inline: 0;
  }

  .message {
    overflow-wrap: anywhere;
  }
</style>
