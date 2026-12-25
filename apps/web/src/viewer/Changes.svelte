<script lang="ts">
  import type { ViewerChange } from './data';
  import type { ViewerSession } from './session.svelte';

  // What the last call of a tool did, slide by slide.
  let { session, change }: { session: ViewerSession; change: ViewerChange | null } = $props();

  const t = $derived(session.words.t);
  const rows = $derived((change?.slides ?? []).map((item) => ({ ...item, slide: session.slides.find((slide) => slide.ref === item.slide), ref: item.slide })));
  const isNothing = $derived(change === null || (change.slides.length === 0 && change.others === 0));
</script>

<section aria-labelledby="change">
  <h2 id="change">{t('viewer.change')}</h2>
  {#if change?.isDryRun === true}<p class="hint">{t('viewer.tried')}</p>{/if}
  {#if isNothing}
    <p class="hint">{t('viewer.noChange')}</p>
  {:else}
    <ul>
      {#each rows as row (row.ref)}
        <li>
          {#if row.slide === undefined}
            <span class="code">{row.ref}</span>
          {:else}
            <button type="button" class="button plain" onclick={() => session.open(row.ref)}>{t('slide.Number', { number: row.slide.index })}</button>
          {/if}
          {#if row.created > 0}<span>{t('viewer.created', { count: row.created })}</span>{/if}
          {#if row.changed > 0}<span>{t('viewer.changed', { count: row.changed })}</span>{/if}
          {#if row.deleted > 0}<span>{t('viewer.deleted', { count: row.deleted })}</span>{/if}
        </li>
      {/each}
      {#if change !== null && change.others > 0}<li>{t('viewer.others', { count: change.others })}</li>{/if}
    </ul>
  {/if}
</section>

<style>
  h2 {
    font-family: var(--font);
    font-size: var(--size-body);
  }

  ul {
    max-block-size: 14rem;
    overflow-y: auto;
    font-size: var(--size-small);
  }

  li {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: var(--space-2);
  }
</style>
