<script lang="ts">
  import { t } from '../i18n/t';
  import InputForm from './InputForm.svelte';
  import { fieldsOf } from './schemaForm';

  // A question of a kind that the app has no component for (FR-AGT-435). The renderer of A2UI for its surface is not one of the packages that the npm policy allows (D-170), so
  // the plain text of the surface is shown. It comes with the stream: after a reload there is only the title and the message, which the card shows.
  let { text, responseSchema, disabled, onrespond }: { text: string; responseSchema: unknown; disabled: boolean; onrespond: (payload: unknown) => void } = $props();

  const fields = $derived(fieldsOf(responseSchema));
</script>

<p class="hint" data-testid="unknown-kind">{t('question.unknown')}</p>
{#if text !== ''}<p class="text" dir="auto" data-testid="surface-text">{text}</p>{/if}
{#if fields !== null}
  <InputForm {fields} {disabled} {onrespond} />
{:else}
  <p class="problem">{t('question.noForm')}</p>
{/if}

<style>
  .text {
    white-space: pre-wrap;
  }
</style>
