// Moving and resizing (FR-AGT-430). All of it happens in EMU on the slide, so it does not depend on the zoom or on the size of the window.
import type { Operation, Ref } from '../api/types';

export const CENTIMETRE = 360_000;
/** No side gets smaller than a point. */
export const LEAST = 12_700;
/** One press of an arrow key. */
export const STEP = CENTIMETRE / 5;

/** The place and size of an element before it is turned. */
export interface Frame {
  x: number;
  y: number;
  cx: number;
  cy: number;
}

/** A handle by the sides it moves: -1 is left or top, 1 is right or bottom, 0 is neither. */
export interface Handle {
  h: -1 | 0 | 1;
  v: -1 | 0 | 1;
}

export const HANDLES: readonly Handle[] = [
  { h: -1, v: -1 },
  { h: 0, v: -1 },
  { h: 1, v: -1 },
  { h: 1, v: 0 },
  { h: 1, v: 1 },
  { h: 0, v: 1 },
  { h: -1, v: 1 },
  { h: -1, v: 0 },
];

export const move = (frame: Frame, dx: number, dy: number): Frame => ({ ...frame, x: Math.round(frame.x + dx), y: Math.round(frame.y + dy) });

/**
 * Pulls at a handle. The side or corner across from it stays where it is, also for an element that is turned.
 * @param dx The way of the pointer on the slide, and `dy` too.
 * @param rotation The turn of the element in degrees, clockwise.
 */
export function resize(frame: Frame, handle: Handle, dx: number, dy: number, rotation = 0, keepsShape = false): Frame {
  const angle = (rotation * Math.PI) / 180;
  const [cos, sin] = [Math.cos(angle), Math.sin(angle)];
  // The way of the pointer along the sides of the element.
  let cx = Math.max(LEAST, frame.cx + handle.h * (dx * cos + dy * sin));
  let cy = Math.max(LEAST, frame.cy + handle.v * (dy * cos - dx * sin));
  if (keepsShape && handle.h !== 0 && handle.v !== 0 && frame.cx > 0 && frame.cy > 0) {
    // Only the part of the way along the diagonal counts.
    const along = ((cx - frame.cx) * frame.cx + (cy - frame.cy) * frame.cy) / (frame.cx ** 2 + frame.cy ** 2);
    const scale = Math.max(1 + along, LEAST / Math.min(frame.cx, frame.cy));
    cx = frame.cx * scale;
    cy = frame.cy * scale;
  }
  const [w, h] = [(handle.h * (cx - frame.cx)) / 2, (handle.v * (cy - frame.cy)) / 2];
  const x = frame.x + frame.cx / 2 + w * cos - h * sin - cx / 2;
  const y = frame.y + frame.cy / 2 + w * sin + h * cos - cy / 2;
  return { x: Math.round(x), y: Math.round(y), cx: Math.round(cx), cy: Math.round(cy) };
}

/** The way that a key moves something, or null for another key. */
export function stepOf(key: string, isLarge: boolean): { dx: number; dy: number } | null {
  const step = isLarge ? STEP * 5 : STEP;
  switch (key) {
    case 'ArrowLeft':
      return { dx: -step, dy: 0 };
    case 'ArrowRight':
      return { dx: step, dy: 0 };
    case 'ArrowUp':
      return { dx: 0, dy: -step };
    case 'ArrowDown':
      return { dx: 0, dy: step };
    default:
      return null;
  }
}

export const isSameFrame = (a: Frame, b: Frame): boolean => a.x === b.x && a.y === b.y && a.cx === b.cx && a.cy === b.cy;

/** The operation that gives an element its place, with only what is different. */
export function setFrame(target: Ref, before: Frame, after: Frame): Operation[] {
  if (isSameFrame(before, after)) return [];
  return [
    {
      op: 'setBounds',
      target,
      ...(before.x === after.x && before.cx === after.cx ? {} : { x: after.x }),
      ...(before.y === after.y && before.cy === after.cy ? {} : { y: after.y }),
      ...(before.cx === after.cx ? {} : { width: after.cx }),
      ...(before.cy === after.cy ? {} : { height: after.cy }),
    },
  ];
}

/** A length in centimetres with two places, as a number for a field. */
export const toCentimetres = (emu: number): number => Math.round((emu / CENTIMETRE) * 100) / 100;

/** The length that a person typed. A length that was not touched keeps what the field rounded off. */
export const fromCentimetres = (centimetres: number, before: number): number => (centimetres === toCentimetres(before) ? before : Math.round(centimetres * CENTIMETRE));
