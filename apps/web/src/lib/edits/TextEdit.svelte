<script lang="ts">
  import { untrack } from 'svelte';
  import type { ShapeNode } from '../api/types';
  import { t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import type { DeckEditor, Failed } from './deckEditor.svelte';
  import { Draft } from './draft.svelte';
  import EditDialog, { first } from './EditDialog.svelte';
  import { editText, LINE_BREAK, toField } from './operations';

  // Edits the text of an element. Only the pieces that differ go to the server, so formatting that was not touched stays.
  let { shape, version, editor, onclose }: { shape: ShapeNode | null; version: number; editor: DeckEditor; onclose: () => void } = $props();

  const id = $props.id();
  // An element that goes away leaves its last text.
  let last = untrack(() => (shape === null ? '' : toField(shape)));
  const now = $derived.by(() => (shape === null ? last : (last = toField(shape))));
  const draft = new Draft(() => now);
  let failure = $state.raw<Failed | null>(null);
  let isRefused = $state(false);
  let isSaving = $state(false);

  async function save(): Promise<void> {
    if (shape === null || isSaving) return;
    const edit = editText(shape, draft.value);
    isRefused = 'isRefused' in edit;
    if ('isRefused' in edit) return;
    if (edit.operations.length === 0) return onclose();
    isSaving = true;
    const [seen, value] = [now, draft.value];
    const outcome = await editor.attempt(t('text.failed'), version, {
      version: () => version,
      operations: () => {
        // The changes before this one can have changed the same text. Then the person looks at it first.
        if (shape === null || now !== seen) return null;
        const again = editText(shape, value);
        return 'isRefused' in again ? null : again.operations;
      },
    });
    isSaving = false;
    if (outcome === null) return;
    failure = 'result' in outcome ? null : outcome;
    if ('result' in outcome) {
      announcer.say(t('text.done'));
      onclose();
    }
  }
</script>

<EditDialog title={t('text.title')} isGone={shape === null} isStale={draft.isStale} {now} {failure} isSending={isSaving} failedWhat={t('text.failed')} onsave={save} ontake={() => draft.take()} {onclose}>
  <div class="field">
    <label for="{id}-text">{t('text.label')}</label>
    <textarea id="{id}-text" class="input" dir="auto" rows="6" aria-describedby="{id}-hint" aria-invalid={isRefused || undefined} bind:value={draft.value} {@attach first}></textarea>
    <p class="hint" id="{id}-hint">{t('text.hint')} {now.includes(LINE_BREAK) ? t('text.breaks', { mark: LINE_BREAK }) : ''}</p>
    {#if isRefused}<p class="problem" role="alert">{t('text.token')}</p>{/if}
  </div>
</EditDialog>
