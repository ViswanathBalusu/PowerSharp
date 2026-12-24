import type { Size } from '../api/client';

/** Pictures come in steps of this many pixels, so that few distinct sizes exist and caches hit (spec 41 section 6.7). */
const STEP = 64;
/** More pixels than this on the long edge help nobody; the server has a limit of its own. */
const MOST = 4096;

/** The pixels to ask for: the displayed size times the pixel ratio, rounded up on the long edge, in the shape of the slide. */
export function requestSize(displayed: Size, pixelRatio: number, aspect: number): Size {
  const long = Math.max(displayed.width, displayed.height) * pixelRatio;
  const edge = Math.min(MOST, Math.max(STEP, Math.ceil(long / STEP - 1e-6) * STEP));
  return aspect >= 1 ? { width: edge, height: Math.max(1, Math.round(edge / aspect)) } : { width: Math.max(1, Math.round(edge * aspect)), height: edge };
}

/** The largest size in the shape of the slide that fits a box. */
export function fit(box: Size, aspect: number): Size {
  const width = Math.max(1, Math.min(box.width, box.height * aspect));
  return { width, height: width / aspect };
}

export const ZOOM_STEPS = [0.5, 0.75, 1, 1.5, 2, 3, 4] as const;

export function nextZoom(zoom: number, direction: 1 | -1): number {
  return direction > 0 ? (ZOOM_STEPS.find((step) => step > zoom) ?? zoom) : (ZOOM_STEPS.findLast((step) => step < zoom) ?? zoom);
}
