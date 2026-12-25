<script lang="ts">
  import type { Config } from '../api/types';
  import { t } from '../i18n/t';

  // Says which model gets the content of the conversation (FR-AGT-513). The name is the one that the operator of the server gave it, shown as plain text.
  let { model }: { model: Config['model'] } = $props();
</script>

{#if model}
  <p class="hint" dir="auto" data-testid="model-notice">{t('chat.model', { model: model.displayName })}</p>
{/if}

<style>
  p {
    margin: 0;
    overflow-wrap: anywhere;
    font-size: var(--size-small);
  }
</style>
