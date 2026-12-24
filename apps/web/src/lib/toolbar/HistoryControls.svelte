<script lang="ts">
  import type { AgentUiState } from '../api/types';
  import { announcer } from '../shell/announcer.svelte';
  import { getApp } from '../shell/context';
  import Icon from '../shell/Icon.svelte';
  import { notices } from '../shell/noticeList.svelte';

  let { workspace, state: deck }: { workspace: string; state: AgentUiState } = $props();

  const { api } = getApp();
  let isSending = $state(false);

  const can = $derived({ undo: deck.workspace.canUndo && !isSending, redo: deck.workspace.canRedo && !isSending });

  async function go(direction: 'undo' | 'redo'): Promise<void> {
    if (!can[direction]) return;
    isSending = true;
    try {
      // The deck as this page shows it: when it has changed meanwhile, the server refuses (FR-AGT-408).
      await api.history(workspace, direction, deck.workspace.version);
      announcer.say(direction === 'undo' ? 'Undone.' : 'Done again.');
    } catch (error) {
      notices.add(direction === 'undo' ? 'The change was not undone' : 'The change was not made again', error);
    } finally {
      isSending = false;
    }
  }

  function keys(event: KeyboardEvent): void {
    if (!(event.ctrlKey || event.metaKey) || event.altKey || event.defaultPrevented) return;
    // Fields have an undo of their own.
    if (event.target instanceof Element && event.target.closest('input, textarea, select, dialog, [contenteditable]') !== null) return;
    const key = event.key.toLowerCase();
    if (key !== 'z' && key !== 'y') return;
    event.preventDefault();
    void go(key === 'y' || event.shiftKey ? 'redo' : 'undo');
  }
</script>

<svelte:window onkeydown={keys} />

<button type="button" class="button plain icon" disabled={!can.undo} onclick={() => go('undo')} aria-label="Undo" title="Undo"><Icon name="undo" /></button>
<button type="button" class="button plain icon" disabled={!can.redo} onclick={() => go('redo')} aria-label="Redo" title="Redo"><Icon name="redo" /></button>
