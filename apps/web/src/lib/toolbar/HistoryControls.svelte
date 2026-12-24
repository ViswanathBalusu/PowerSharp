<script lang="ts">
  import type { AgentUiState } from '../api/types';
  import { t } from '../i18n/t';
  import type { DeckEditor } from '../edits/deckEditor.svelte';
  import Icon from '../shell/Icon.svelte';

  let { state: deck, editor }: { state: AgentUiState; editor: DeckEditor } = $props();

  const can = $derived({ undo: deck.workspace.canUndo && !editor.isSending, redo: deck.workspace.canRedo && !editor.isSending });

  async function go(direction: 'undo' | 'redo'): Promise<void> {
    if (!can[direction]) return;
    // The deck as this page shows it: when it has changed meanwhile, the server refuses (FR-AGT-408).
    const { version } = deck.workspace;
    await (direction === 'undo' ? editor.history(t('history.undoFailed'), direction, version, 1, t('history.undone')) : editor.history(t('history.redoFailed'), direction, version, 1, t('history.redone')));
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

<button type="button" class="button plain icon" disabled={!can.undo} onclick={() => go('undo')} aria-label={t('history.undo')} title={t('history.undo')}><Icon name="undo" /></button>
<button type="button" class="button plain icon" disabled={!can.redo} onclick={() => go('redo')} aria-label={t('history.redo')} title={t('history.redo')}><Icon name="redo" /></button>
