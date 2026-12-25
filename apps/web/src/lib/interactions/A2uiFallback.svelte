<script lang="ts">
  import { t } from '../i18n/t';
  import InputForm from './InputForm.svelte';
  import { fieldsOf } from './schemaForm';

  // A question of a kind that the app has no component for (FR-AGT-435). Its title and message are above, which is what the server gives as its plain text. The renderer of A2UI for its
  // surface is not one of the packages that the npm policy allows, so there is nothing to load.
  let { responseSchema, disabled, onrespond }: { responseSchema: unknown; disabled: boolean; onrespond: (payload: unknown) => void } = $props();

  const fields = $derived(fieldsOf(responseSchema));
</script>

<p class="hint" data-testid="unknown-kind">{t('question.unknown')}</p>
{#if fields !== null}
  <InputForm {fields} {disabled} {onrespond} />
{:else}
  <p class="problem">{t('question.noForm')}</p>
{/if}
