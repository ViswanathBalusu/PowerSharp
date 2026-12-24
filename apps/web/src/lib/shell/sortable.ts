// Moves an item of a list with a pointer (FR-AGT-430, FR-AGT-434). The list shows where the item would go and changes only when it is let go, so a drag can be called off with
// Escape. Every list that uses this has buttons or keys that do the same (FR-AGT-420).
import type { Attachment } from 'svelte/attachments';

export interface Box {
  left: number;
  top: number;
  right: number;
  bottom: number;
}

/** The place beside an item where a dragged one would go. */
export interface Drop {
  index: number;
  isAfter: boolean;
}

/** The nearest item to a pointer, and on which side of its middle the pointer is. */
export function dropAt(boxes: readonly Box[], x: number, y: number, isHorizontal: boolean, isRtl = false): Drop | null {
  let best: { index: number; distance: number } | null = null;
  boxes.forEach((box, index) => {
    const dx = Math.max(box.left - x, 0, x - box.right);
    const dy = Math.max(box.top - y, 0, y - box.bottom);
    const distance = Math.hypot(dx, dy);
    if (best === null || distance < best.distance) best = { index, distance };
  });
  const found = best as { index: number } | null;
  if (found === null) return null;
  const box = boxes[found.index]!;
  if (!isHorizontal) return { index: found.index, isAfter: y > (box.top + box.bottom) / 2 };
  return { index: found.index, isAfter: x > (box.left + box.right) / 2 !== isRtl };
}

/** Where an item is after a drop, counted from 0, or null when it stays where it is. */
export function indexAfter(from: number, { index, isAfter }: Drop): number | null {
  const gap = index + (isAfter ? 1 : 0);
  const to = gap > from ? gap - 1 : gap;
  return to === from ? null : to;
}

export interface SortableOptions {
  /** The elements of the items, in their order. */
  items: () => HTMLElement[];
  isHorizontal?: () => boolean;
  isRtl?: boolean;
  /** Whether fingers drag too. Where a finger scrolls the list, it does not. */
  takesTouch: boolean;
  /** The item is over a place, or null when the drag is over. */
  onpreview: (drop: Drop | null) => void;
  ondrop: (from: number, drop: Drop) => void;
}

/** This far a pointer goes before it is a drag and no click. */
const THRESHOLD = 5;
/** The list scrolls while the pointer is this near to its end. */
const EDGE = 36;

/** Makes the item that has this element movable. The element is the handle. */
export function sortable(item: () => HTMLElement | null, options: SortableOptions): Attachment<HTMLElement> {
  return (handle) => {
    let start: { x: number; y: number; id: number; from: number } | null = null;
    let last: Drop | null = null;
    let frame = 0;
    let pointer = { x: 0, y: 0 };

    const scrollerOf = (element: HTMLElement): HTMLElement | null => {
      for (let at = element.parentElement; at !== null; at = at.parentElement) if (/auto|scroll/.test(getComputedStyle(at).overflow)) return at;
      return null;
    };

    const scroll = (): void => {
      const scroller = scrollerOf(handle);
      if (scroller !== null) {
        const box = scroller.getBoundingClientRect();
        if (options.isHorizontal?.() === true) scroller.scrollLeft += pointer.x < box.left + EDGE ? -8 : pointer.x > box.right - EDGE ? 8 : 0;
        else scroller.scrollTop += pointer.y < box.top + EDGE ? -8 : pointer.y > box.bottom - EDGE ? 8 : 0;
      }
      track();
      frame = requestAnimationFrame(scroll);
    };

    const track = (): void => {
      const drop = dropAt(options.items().map((element) => element.getBoundingClientRect()), pointer.x, pointer.y, options.isHorizontal?.() === true, options.isRtl);
      if (drop?.index === last?.index && drop?.isAfter === last?.isAfter) return;
      last = drop;
      options.onpreview(drop);
    };

    const end = (isDrop: boolean): void => {
      const { from } = start ?? { from: -1 };
      const drop = last;
      const wasDragging = frame !== 0;
      cancelAnimationFrame(frame);
      frame = 0;
      start = null;
      last = null;
      window.removeEventListener('keydown', escape, { capture: true });
      window.removeEventListener('selectstart', keep, { capture: true });
      if (!wasDragging) return;
      options.onpreview(null);
      // A browser makes a click of the release, which would open what was dragged. The click comes at once, so the listener does not wait for another one.
      const stop = (event: MouseEvent) => {
        event.preventDefault();
        event.stopPropagation();
      };
      window.addEventListener('click', stop, { capture: true, once: true });
      setTimeout(() => window.removeEventListener('click', stop, { capture: true }));
      if (isDrop && drop !== null && indexAfter(from, drop) !== null) options.ondrop(from, drop);
    };

    const escape = (event: KeyboardEvent): void => {
      if (event.key !== 'Escape') return;
      event.preventDefault();
      event.stopPropagation();
      end(false);
    };

    // A drag marks no text.
    const keep = (event: Event): void => event.preventDefault();

    const down = (event: PointerEvent): void => {
      const element = item();
      if (event.button !== 0 || !event.isPrimary || element === null || (event.pointerType === 'touch' && !options.takesTouch)) return;
      start = { x: event.clientX, y: event.clientY, id: event.pointerId, from: options.items().indexOf(element) };
      // From the start: a quick pointer is off the handle before its first move is told.
      handle.setPointerCapture(event.pointerId);
      window.addEventListener('selectstart', keep, { capture: true });
    };
    const move = (event: PointerEvent): void => {
      if (start === null || event.pointerId !== start.id) return;
      pointer = { x: event.clientX, y: event.clientY };
      if (frame !== 0 || Math.hypot(pointer.x - start.x, pointer.y - start.y) < THRESHOLD) return;
      window.addEventListener('keydown', escape, { capture: true });
      frame = requestAnimationFrame(scroll);
      track();
    };
    const up = (event: PointerEvent): void => {
      if (start === null || event.pointerId !== start.id) return;
      pointer = { x: event.clientX, y: event.clientY };
      if (frame !== 0) track();
      end(true);
    };
    const cancel = (): void => end(false);

    handle.addEventListener('pointerdown', down);
    handle.addEventListener('pointermove', move);
    handle.addEventListener('pointerup', up);
    handle.addEventListener('pointercancel', cancel);
    return () => {
      end(false);
      handle.removeEventListener('pointerdown', down);
      handle.removeEventListener('pointermove', move);
      handle.removeEventListener('pointerup', up);
      handle.removeEventListener('pointercancel', cancel);
    };
  };
}
