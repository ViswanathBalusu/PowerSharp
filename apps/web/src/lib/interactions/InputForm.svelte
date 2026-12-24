<script lang="ts">
  import { tick, untrack } from 'svelte';
  import { emptyValues, readForm, type FormField, type FormValues } from './schemaForm';

  let { fields, disabled, onrespond }: { fields: FormField[]; disabled: boolean; onrespond: (response: unknown) => void } = $props();

  const id = $props.id();
  let form = $state<HTMLFormElement>();
  let values = $state<FormValues>(untrack(() => emptyValues(fields)));
  let errors = $state.raw<Record<string, string>>({});

  async function send(): Promise<void> {
    const result = readForm(fields, values);
    errors = result.errors;
    if (Object.keys(errors).length === 0) {
      onrespond(result.payload);
      return;
    }
    await tick();
    form?.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }
</script>

<form
  novalidate
  bind:this={form}
  onsubmit={(event) => {
    event.preventDefault();
    void send();
  }}
>
  {#each fields as field, i (field.name)}
    {@const error = errors[field.name]}
    {@const attributes = {
      id: `${id}-${i}`,
      disabled,
      'aria-required': field.required,
      'aria-invalid': error !== undefined,
      'aria-describedby': error === undefined ? undefined : `${id}-${i}-error`,
    }}
    <div class="field">
      {#if field.type === 'boolean'}
        <label class="row"><input type="checkbox" id="{id}-{i}" {disabled} bind:checked={() => values[field.name] === true, (value) => (values[field.name] = value)} />{field.label}</label>
      {:else}
        <label for="{id}-{i}">{field.label} {#if !field.required}<span class="hint">(optional)</span>{/if}</label>
        {#if field.type === 'enum'}
          <select class="input" {...attributes} bind:value={values[field.name]}>
            <option value="">{field.required ? 'Choose one' : 'No answer'}</option>
            {#each field.values as value (value)}<option {value}>{value}</option>{/each}
          </select>
        {:else}
          <input
            class="input"
            type={field.inputType}
            inputmode={field.type === 'integer' ? 'numeric' : field.type === 'number' ? 'decimal' : undefined}
            {...attributes}
            bind:value={() => String(values[field.name] ?? ''), (value) => (values[field.name] = value)}
          />
        {/if}
      {/if}
      {#if error !== undefined}<p class="problem" id="{id}-{i}-error">{error}</p>{/if}
    </div>
  {/each}
  <div><button type="submit" class="button main" {disabled}>Answer</button></div>
</form>

<style>
  form {
    display: grid;
    gap: var(--space-3);
  }
</style>
