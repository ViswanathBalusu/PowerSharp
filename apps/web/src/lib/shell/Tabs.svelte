<script lang="ts" generics="T extends string">
  import type { Snippet } from 'svelte';
  import { direction } from '../i18n/t';

  // Panels of which one is shown. All of them stay, so nothing that a person wrote or scrolled to is lost.
  let { label, tabs, current = $bindable(), panel }: { label: string; tabs: { id: T; name: string; /** What waits behind the tab, in words. */ note?: string | null }[]; current: T; panel: Snippet<[T]> } = $props();

  const id = $props.id();
  let list = $state<HTMLElement>();
  const onward = direction === 'rtl' ? -1 : 1;

  function keys(event: KeyboardEvent): void {
    const at = tabs.findIndex((tab) => tab.id === current);
    const step = { ArrowRight: onward, ArrowLeft: -onward }[event.key];
    const target = event.key === 'Home' ? 0 : event.key === 'End' ? tabs.length - 1 : step === undefined ? null : (at + step + tabs.length) % tabs.length;
    if (target === null) return;
    event.preventDefault();
    current = tabs[target]!.id;
    list?.querySelectorAll<HTMLElement>('[role=tab]')[target]?.focus();
  }
</script>

<div class="tabs">
  <div class="list" role="tablist" aria-label={label} tabindex="-1" bind:this={list} onkeydown={keys}>
    {#each tabs as tab (tab.id)}
      <button type="button" role="tab" id="{id}-{tab.id}" aria-controls="{id}-{tab.id}-panel" aria-selected={tab.id === current} tabindex={tab.id === current ? 0 : -1} onclick={() => (current = tab.id)}>
        {tab.name}{#if typeof tab.note === 'string'}<span class="note">{tab.note}</span>{/if}
      </button>
    {/each}
  </div>
  {#each tabs as tab (tab.id)}
    <div class="panel" role="tabpanel" id="{id}-{tab.id}-panel" aria-labelledby="{id}-{tab.id}" hidden={tab.id !== current}>{@render panel(tab.id)}</div>
  {/each}
</div>

<style>
  .tabs {
    display: grid;
    grid-template-rows: auto minmax(0, 1fr);
    grid-template-columns: minmax(0, 1fr);
    min-block-size: 0;
    background: var(--surface);
  }

  .list {
    display: flex;
    flex-wrap: wrap;
    gap: 0 var(--space-1);
    padding-inline: var(--space-3);
    border-block-end: 1px solid var(--line);
  }

  [role='tab'] {
    min-block-size: var(--target);
    padding: var(--space-1) var(--space-2);
    border: 0;
    border-block-end: 3px solid transparent;
    background: transparent;
    font-weight: 500;
    color: var(--muted);
    cursor: pointer;
  }

  [role='tab']:hover {
    background: var(--accent-soft);
  }

  [aria-selected='true'] {
    border-block-end-color: var(--accent);
    color: var(--text);
  }

  .note {
    margin-inline-start: var(--space-1);
    padding: 0 var(--space-2);
    border-radius: 1rem;
    background: var(--accent-soft);
    font-size: var(--size-small);
    color: var(--text);
  }

  .panel {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    grid-template-rows: minmax(0, 1fr);
    min-block-size: 0;
  }

  .panel[hidden] {
    display: none;
  }
</style>
