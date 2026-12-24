import { describe, expect, it } from 'vitest';
import { dropAt, indexAfter } from './sortable';

const column = [0, 1, 2].map((i) => ({ left: 0, right: 100, top: i * 50, bottom: i * 50 + 40 }));
const row = [0, 1, 2].map((i) => ({ left: i * 50, right: i * 50 + 40, top: 0, bottom: 100 }));

describe('a drag', () => {
  it('goes to the side of the nearest item', () => {
    expect(dropAt(column, 50, 5, false)).toEqual({ index: 0, isAfter: false });
    expect(dropAt(column, 50, 85, false)).toEqual({ index: 1, isAfter: true });
    expect(dropAt(column, 500, -900, false)).toEqual({ index: 0, isAfter: false });
    expect(dropAt(column, 50, 900, false)).toEqual({ index: 2, isAfter: true });
    expect(dropAt([], 0, 0, false)).toBeNull();
  });

  it('follows the direction of a row', () => {
    expect(dropAt(row, 85, 50, true)).toEqual({ index: 1, isAfter: true });
    expect(dropAt(row, 85, 50, true, true)).toEqual({ index: 1, isAfter: false });
  });

  it('ends at a place that counts without the item itself', () => {
    expect(indexAfter(0, { index: 2, isAfter: true })).toBe(2);
    expect(indexAfter(2, { index: 0, isAfter: false })).toBe(0);
    expect(indexAfter(0, { index: 1, isAfter: false })).toBeNull();
    expect(indexAfter(1, { index: 1, isAfter: true })).toBeNull();
    expect(indexAfter(1, { index: 0, isAfter: true })).toBeNull();
  });
});
