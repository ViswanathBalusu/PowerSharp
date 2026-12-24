<script lang="ts">
  import type { ApiError } from '../api/problem';
  import { around } from '../i18n/t';

  // A failure in full: what happened, what to do and the code to look up.
  let { what = null, error }: { what?: string | null; error: ApiError } = $props();

  const [before, after] = around('failure.code', 'code');
</script>

<div class="failure">
  {#if what !== null}<strong>{what}</strong>{/if}
  <p>{error.message}</p>
  {#if error.hint !== null}<p class="hint">{error.hint}</p>{/if}
  <p class="hint">{before}<span class="code">{error.code}</span>{after}</p>
</div>

<style>
  .failure {
    display: grid;
    gap: var(--space-1);
    min-inline-size: 0;
    overflow-wrap: anywhere;
  }
</style>
