<script lang="ts">
  import { untrack } from 'svelte';
  import type { Size } from '../api/client';
  import type { ShapeNode } from '../api/types';
  import { t } from '../i18n/t';
  import type { DeckEditor } from './deckEditor.svelte';
  import { HANDLES, isSameFrame, move, resize, setFrame, stepOf, toCentimetres, type Frame, type Handle } from './geometry';

  // Moves and resizes one element, with a pointer or with the arrow keys (FR-AGT-430). While that happens, only the frame moves; the slide is always the picture of the server.
  let {
    shape,
    name,
    slide,
    shown,
    version,
    editor,
    onopen,
  }: { shape: ShapeNode & { bounds: Frame }; name: string; /** The size of the slide in EMU. */ slide: Size; /** Its size on the screen. */ shown: Size; version: number; editor: DeckEditor; onopen: () => void } = $props();

  /** This far a pointer goes before it is a drag and no click. */
  const THRESHOLD = 4;
  /** So long after the last arrow key the change goes out, so that a row of presses is one change. */
  const PAUSE = 600;

  const frame = $derived<Frame>({ x: shape.bounds.x, y: shape.bounds.y, cx: shape.bounds.cx, cy: shape.bounds.cy });
  const turn = $derived(shape.rotation ?? 0);
  let draft = $state.raw<Frame | null>(null);
  /** The version of the deck that has the change that was sent. */
  let awaited = $state<number | null>(null);
  let drag: { id: number; x: number; y: number; handle: Handle | null; from: Frame; isMoving: boolean } | null = null;
  let timer: ReturnType<typeof setTimeout> | undefined;

  const box = $derived(draft ?? frame);
  const isPicture = $derived(['picture', 'video'].includes(shape.kind));

  /** What was sent, until the deck that is shown has it. */
  let sent: Frame | null = null;
  // The preview ends when the server's own answer is here. What was done meanwhile goes out next.
  $effect(() => {
    if (awaited === null || version < awaited) return;
    untrack(() => {
      const done = sent;
      awaited = sent = null;
      if (drag !== null || draft === null) return;
      if (done !== null && isSameFrame(draft, done)) draft = null;
      else wait();
    });
  });

  $effect(() => () => clearTimeout(timer));

  function wait(): void {
    clearTimeout(timer);
    timer = setTimeout(() => void commit(), PAUSE);
  }

  async function commit(): Promise<void> {
    clearTimeout(timer);
    const target = draft;
    if (target === null || drag !== null || sent !== null) return;
    if (editor.isSending) return wait();
    const operations = setFrame(shape.ref, frame, target);
    if (operations.length === 0) {
      draft = null;
      return;
    }
    sent = target;
    const said = t('place.now', { x: toCentimetres(target.x), y: toCentimetres(target.y), width: toCentimetres(target.cx), height: toCentimetres(target.cy) });
    const result = await editor.change(t('place.failed'), version, operations, said);
    if (result === null) draft = drag = sent = null;
    else awaited = result.versionAfter;
  }

  function keys(event: KeyboardEvent, handle: Handle | null): void {
    if (event.key === 'Escape' && draft !== null) {
      event.preventDefault();
      event.stopPropagation();
      cancel();
      return;
    }
    if (event.key === 'Enter') {
      // The numbers say what the arrow keys only show.
      event.preventDefault();
      onopen();
      return;
    }
    const step = event.ctrlKey || event.metaKey || event.altKey ? null : stepOf(event.key, event.shiftKey);
    if (step === null || drag !== null) return;
    event.preventDefault();
    event.stopPropagation();
    if (handle === null) draft = move(box, step.dx, step.dy);
    else {
      // Left and right change the width of the element, also when it is turned.
      const [cos, sin] = [Math.cos((turn * Math.PI) / 180), Math.sin((turn * Math.PI) / 180)];
      draft = resize(box, handle, step.dx * cos - step.dy * sin, step.dx * sin + step.dy * cos, turn, isPicture);
    }
    wait();
  }

  function cancel(): void {
    clearTimeout(timer);
    drag = null;
    draft = sent;
  }

  function down(event: PointerEvent, handle: Handle | null): void {
    if (event.button !== 0 || !event.isPrimary) return;
    clearTimeout(timer);
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    drag = { id: event.pointerId, x: event.clientX, y: event.clientY, handle, from: box, isMoving: false };
  }

  function follow(event: PointerEvent): void {
    if (drag === null || event.pointerId !== drag.id) return;
    const [x, y] = [event.clientX - drag.x, event.clientY - drag.y];
    drag.isMoving ||= Math.hypot(x, y) >= THRESHOLD;
    if (!drag.isMoving) return;
    const [dx, dy] = [(x * slide.width) / shown.width, (y * slide.height) / shown.height];
    draft = drag.handle === null ? move(drag.from, dx, dy) : resize(drag.from, drag.handle, dx, dy, turn, event.shiftKey !== isPicture);
  }

  function up(event: PointerEvent): void {
    if (drag === null || event.pointerId !== drag.id) return;
    follow(event);
    const { isMoving } = drag;
    drag = null;
    if (!isMoving) return void commit();
    // The click that a browser makes of the release would select what lies below.
    const stop = (click: MouseEvent) => {
      click.preventDefault();
      click.stopPropagation();
    };
    window.addEventListener('click', stop, { capture: true, once: true });
    setTimeout(() => window.removeEventListener('click', stop, { capture: true }));
    void commit();
  }
</script>

<!-- Before everything else that takes the key, wherever the focus is. -->
<svelte:window
  onkeydowncapture={(event) => {
    if (event.key !== 'Escape' || drag === null) return;
    event.preventDefault();
    event.stopPropagation();
    cancel();
  }}
/>

{#snippet grip(handle: Handle | null, label: string | null)}
  <button
    type="button"
    class={handle === null ? 'move' : 'handle'}
    data-testid={handle === null ? 'move' : `resize ${handle.h} ${handle.v}`}
    style:left={handle === null ? undefined : `${(handle.h + 1) * 50}%`}
    style:top={handle === null ? undefined : `${(handle.v + 1) * 50}%`}
    style:cursor={handle === null ? 'move' : handle.h === 0 ? 'ns-resize' : handle.v === 0 ? 'ew-resize' : handle.h === handle.v ? 'nwse-resize' : 'nesw-resize'}
    aria-label={label}
    aria-hidden={label === null || undefined}
    tabindex={label === null ? -1 : 0}
    onpointerdown={(event) => down(event, handle)}
    onpointermove={follow}
    onpointerup={up}
    onpointercancel={cancel}
    onkeydown={(event) => keys(event, handle)}
    onblur={() => void commit()}
  ></button>
{/snippet}

<div
  class="frame"
  class:moving={draft !== null}
  data-testid="handles"
  style:left="{(box.x / slide.width) * 100}%"
  style:top="{(box.y / slide.height) * 100}%"
  style:width="{(box.cx / slide.width) * 100}%"
  style:height="{(box.cy / slide.height) * 100}%"
  style:rotate="{turn}deg"
>
  {@render grip(null, t('place.move', { name }))}
  {#each HANDLES as handle (`${handle.h} ${handle.v}`)}
    {@render grip(handle, handle.h === 1 && handle.v === 1 ? t('place.resize', { name }) : null)}
  {/each}
</div>

<style>
  /* A place on a slide has no direction of writing. */
  .frame {
    position: absolute;
    pointer-events: none;
  }

  .moving {
    outline: 2px dashed #ffffff;
    box-shadow: 0 0 0 2px #101412;
  }

  button {
    position: absolute;
    padding: 0;
    border: 0;
    background: transparent;
    pointer-events: auto;
    touch-action: none;
  }

  .move {
    inset: 0;
    inline-size: 100%;
    block-size: 100%;
  }

  .handle {
    inline-size: 24px;
    block-size: 24px;
    translate: -50% -50%;
  }

  .handle::after {
    content: '';
    position: absolute;
    inset: 7px;
    border: 2px solid #101412;
    background: #ffffff;
  }

  button:focus-visible {
    outline: 3px solid var(--accent);
    outline-offset: 3px;
  }
</style>
