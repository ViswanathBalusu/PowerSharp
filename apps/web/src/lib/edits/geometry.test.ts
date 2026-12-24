import { describe, expect, it } from 'vitest';
import { CENTIMETRE, fromCentimetres, HANDLES, LEAST, move, resize, setFrame, stepOf, toCentimetres, type Frame } from './geometry';

const frame: Frame = { x: 1_000_000, y: 2_000_000, cx: 4_000_000, cy: 1_000_000 };

/** The place on the slide of a point of an element, given by its sides, after its turn. */
function corner({ x, y, cx, cy }: Frame, h: number, v: number, degrees: number): [number, number] {
  const angle = (degrees * Math.PI) / 180;
  const [w, u] = [(h * cx) / 2, (v * cy) / 2];
  return [x + cx / 2 + w * Math.cos(angle) - u * Math.sin(angle), y + cy / 2 + w * Math.sin(angle) + u * Math.cos(angle)];
}

describe('moving and resizing', () => {
  it('moves without a change of the size', () => expect(move(frame, 10.4, -20)).toEqual({ ...frame, x: 1_000_010, y: 1_999_980 }));

  it.each(HANDLES.flatMap((handle) => [0, 30, 90, 200].map((turn) => ({ ...handle, turn }))))('keeps the far side at $h,$v, turned by $turn', ({ h, v, turn }) => {
    const next = resize(frame, { h, v }, 300_000, 200_000, turn);
    const [before, after] = [corner(frame, -h, -v, turn), corner(next, -h, -v, turn)];
    expect(Math.abs(after[0] - before[0])).toBeLessThan(2);
    expect(Math.abs(after[1] - before[1])).toBeLessThan(2);
    if (h === 0) expect(next.cx).toBe(frame.cx);
    if (v === 0) expect(next.cy).toBe(frame.cy);
  });

  it('follows the pointer at a corner', () => {
    expect(resize(frame, { h: 1, v: 1 }, 500, 700)).toEqual({ ...frame, cx: 4_000_500, cy: 1_000_700 });
    expect(resize(frame, { h: -1, v: -1 }, 500, 700)).toEqual({ x: 1_000_500, y: 2_000_700, cx: 3_999_500, cy: 999_300 });
  });

  it('never turns an element inside out', () => {
    const small = resize(frame, { h: -1, v: 1 }, 9_000_000, -9_000_000);
    expect(small).toEqual({ x: 1_000_000 + 4_000_000 - LEAST, y: 2_000_000, cx: LEAST, cy: LEAST });
  });

  it('keeps the proportions when asked to', () => {
    expect(resize(frame, { h: 1, v: 1 }, 2_000_000, 500_000, 0, true)).toEqual({ ...frame, cx: 6_000_000, cy: 1_500_000 });
    for (const way of [-500_000, 500_000]) {
      const next = resize(frame, { h: 1, v: 1 }, way, 0, 0, true);
      expect(next.cx / next.cy).toBeCloseTo(4, 4);
      expect(Math.sign(next.cx - frame.cx)).toBe(Math.sign(way));
    }
    const least = resize(frame, { h: 1, v: 1 }, -9_000_000, -9_000_000, 0, true);
    expect(least.cx / least.cy).toBeCloseTo(4, 2);
    expect(least.cy).toBe(LEAST);
    expect(resize(frame, { h: 1, v: 0 }, 1_000_000, 0, 0, true).cy).toBe(frame.cy);
  });

  it('knows the arrow keys', () => {
    expect(stepOf('ArrowLeft', false)).toEqual({ dx: -72_000, dy: 0 });
    expect(stepOf('ArrowDown', true)).toEqual({ dx: 0, dy: 360_000 });
    expect(stepOf('Enter', false)).toBeNull();
  });

  it('sends only what is different, and a place with a size that was changed', () => {
    expect(setFrame('slide:1/shape:2', frame, frame)).toEqual([]);
    expect(setFrame('slide:1/shape:2', frame, { ...frame, x: 5 })).toEqual([{ op: 'setBounds', target: 'slide:1/shape:2', x: 5 }]);
    expect(setFrame('slide:1/shape:2', frame, { ...frame, cx: 5 })).toEqual([{ op: 'setBounds', target: 'slide:1/shape:2', x: frame.x, width: 5 }]);
  });

  it('gives back a length that nobody touched', () => {
    expect(toCentimetres(1_234_567)).toBe(3.43);
    expect(fromCentimetres(3.43, 1_234_567)).toBe(1_234_567);
    expect(fromCentimetres(3.5, 1_234_567)).toBe(3.5 * CENTIMETRE);
  });
});
