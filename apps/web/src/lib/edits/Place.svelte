<script lang="ts">
  import type { ShapeNode } from '../api/types';
  import { t } from '../i18n/t';
  import { announcer } from '../shell/announcer.svelte';
  import type { DeckEditor, Failed } from './deckEditor.svelte';
  import { Draft } from './draft.svelte';
  import EditDialog, { first } from './EditDialog.svelte';
  import { fromCentimetres, setFrame, toCentimetres, type Frame } from './geometry';

  // The place and size of an element in numbers. It does what the handles do, exactly and without dragging.
  let { shape, version, editor, onclose }: { shape: ShapeNode | null; version: number; editor: DeckEditor; onclose: () => void } = $props();

  const id = $props.id();
  let last: Frame = { x: 0, y: 0, cx: 0, cy: 0 };
  const frame = $derived.by(() => (shape?.bounds === undefined ? last : (last = shape.bounds)));
  const inCentimetres = $derived({ x: toCentimetres(frame.x), y: toCentimetres(frame.y), cx: toCentimetres(frame.cx), cy: toCentimetres(frame.cy) });
  const draft = new Draft<Record<keyof Frame, number | null>>(() => inCentimetres);
  const now = $derived(t('place.now', { x: inCentimetres.x, y: inCentimetres.y, width: inCentimetres.cx, height: inCentimetres.cy }));
  let failure = $state.raw<Failed | null>(null);

  const FIELDS = [
    ['x', t('place.x'), -1000],
    ['y', t('place.y'), -1000],
    ['cx', t('place.width'), 0.04],
    ['cy', t('place.height'), 0.04],
  ] as const;

  async function save(): Promise<void> {
    if (shape === null || editor.isSending) return;
    const of = (name: keyof Frame) => fromCentimetres(draft.value[name] ?? inCentimetres[name], frame[name]);
    const operations = setFrame(shape.ref, frame, { x: of('x'), y: of('y'), cx: of('cx'), cy: of('cy') });
    if (operations.length === 0) return onclose();
    const outcome = await editor.attempt(t('place.failed'), version, operations);
    failure = 'result' in outcome ? null : outcome;
    if ('result' in outcome) {
      announcer.say(t('place.done'));
      onclose();
    }
  }
</script>

<EditDialog title={t('place.title')} isGone={shape === null} isStale={draft.isStale} {now} {failure} isSending={editor.isSending} failedWhat={t('place.failed')} onsave={save} ontake={() => draft.take()} {onclose}>
  <div class="fields">
    {#each FIELDS as [name, label, least], i (name)}
      <div class="field">
        <label for="{id}-{name}">{label}</label>
        <input id="{id}-{name}" class="input" type="number" step="0.01" min={least} max="1000" required bind:value={() => draft.value[name], (value) => (draft.value = { ...draft.value, [name]: value })} {@attach i === 0 && first} />
      </div>
    {/each}
  </div>
</EditDialog>

<style>
  .fields {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(9rem, 1fr));
    gap: var(--space-3);
  }
</style>
