<script lang="ts">
  let { options, disabled, onrespond }: { options: { id: string; label: string }[]; disabled: boolean; onrespond: (response: unknown) => void } = $props();
</script>

<ul>
  {#each options as option (option.id)}
    <li><button type="button" class="button" {disabled} onclick={() => onrespond({ choice: option.id })}>{option.label}</button></li>
  {/each}
</ul>

<style>
  ul {
    display: grid;
    gap: var(--space-2);
  }

  .button {
    inline-size: 100%;
    justify-content: start;
    text-align: start;
    overflow-wrap: anywhere;
  }
</style>
