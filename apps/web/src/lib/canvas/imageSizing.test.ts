import { describe, expect, it } from 'vitest';
import { fit, nextZoom, requestSize } from './imageSizing';

const WIDE = 16 / 9;

describe('requestSize', () => {
  it.each([
    [{ width: 640, height: 360 }, 1, { width: 640, height: 360 }],
    [{ width: 641, height: 361 }, 1, { width: 704, height: 396 }],
    [{ width: 640, height: 360 }, 2, { width: 1280, height: 720 }],
    [{ width: 333.33, height: 187.5 }, 1.5, { width: 512, height: 288 }],
    [{ width: 1, height: 1 }, 1, { width: 64, height: 36 }],
    [{ width: 9000, height: 5000 }, 3, { width: 4096, height: 2304 }],
  ])('%j at %d is %j', (displayed, ratio, expected) => {
    expect(requestSize(displayed, ratio, WIDE)).toEqual(expected);
  });

  it('rounds the long edge of an upright slide', () => {
    expect(requestSize({ width: 300, height: 400 }, 1, 0.75)).toEqual({ width: 336, height: 448 });
  });

  it('gives few sizes while a window is dragged', () => {
    const sizes = new Set(Array.from({ length: 300 }, (_, i) => requestSize({ width: 600 + i, height: 338 }, 1, WIDE).width));
    expect(sizes.size).toBeLessThanOrEqual(6);
  });
});

describe('fit and zoom', () => {
  it('fits a slide into a box', () => {
    expect(fit({ width: 1600, height: 450 }, WIDE)).toEqual({ width: 800, height: 450 });
    expect(fit({ width: 320, height: 900 }, WIDE)).toEqual({ width: 320, height: 180 });
  });

  it('steps through the zooms and stops at the ends', () => {
    expect(nextZoom(1, 1)).toBe(1.5);
    expect(nextZoom(1, -1)).toBe(0.75);
    expect(nextZoom(4, 1)).toBe(4);
    expect(nextZoom(0.5, -1)).toBe(0.5);
  });
});
