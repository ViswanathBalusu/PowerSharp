import { describe, expect, it } from 'vitest';
import type { HitMapEntry } from '../api/types';
import { entriesAt, HitCycle, nameEntries, toImagePoint } from './hitTest';

const entry = (ref: string, x: number, y: number, width: number, height: number, kind = 'autoShape'): HitMapEntry => ({ ref, kind, bounds: { x, y, width, height } });

// From back to front, as the server sends them.
const entries = [entry('back', 0, 0, 960, 540, 'picture'), entry('group', 100, 100, 400, 300, 'group'), entry('member', 150, 150, 100, 100), entry('front', 200, 200, 300, 100)];
const size = { width: 960, height: 540 };
const refs = (x: number, y: number) => entriesAt(entries, { x, y }).map((hit) => hit.ref);

describe('entriesAt', () => {
  it('gives the topmost entry first', () => {
    expect(refs(210, 210)).toEqual(['front', 'member', 'group', 'back']);
    expect(refs(10, 10)).toEqual(['back']);
    expect(refs(2000, 10)).toEqual([]);
  });

  it('has the left and upper edge in an entry and the others outside', () => {
    expect(refs(200, 200)[0]).toBe('front');
    expect(refs(499, 299)[0]).toBe('front');
    expect(refs(500, 200)).toEqual(['back']);
    expect(refs(499, 300)).toEqual(['group', 'back']);
  });
});

describe('toImagePoint', () => {
  it('goes from the pixels of the screen to those of the picture', () => {
    expect(toImagePoint({ x: 100, y: 50 }, { width: 480, height: 270 }, size)).toEqual({ x: 200, y: 100 });
    // The last pixel on the screen is still in the picture.
    const { x } = toImagePoint({ x: 332.9, y: 0 }, { width: 333, height: 187 }, { width: 1024, height: 576 });
    expect(x).toBeLessThan(1024);
  });
});

describe('HitCycle', () => {
  it('goes down with each click at one point and starts again at the top', () => {
    const cycle = new HitCycle();
    const click = (x = 210, y = 210) => cycle.pick(entries, { x, y }, size, size)?.ref;
    expect([click(), click(212, 211), click(), click(), click()]).toEqual(['front', 'member', 'group', 'back', 'front']);
  });

  it('starts at the top at another point, and after a click on nothing', () => {
    const cycle = new HitCycle();
    const click = (x: number, y: number) => cycle.pick(entries, { x, y }, size, size)?.ref;
    click(210, 210);
    expect(click(220, 220)).toBe('front');
    expect(cycle.pick(entries, { x: 5000, y: 5000 }, size, size)).toBeNull();
    expect(click(220, 220)).toBe('front');
  });

  it('keeps its place when the picture gets another size', () => {
    const cycle = new HitCycle();
    const large = entries.map(({ ref, kind, bounds: b }) => entry(ref, b.x * 2, b.y * 2, b.width * 2, b.height * 2, kind));
    expect(cycle.pick(entries, { x: 105, y: 105 }, { width: 480, height: 270 }, size)?.ref).toBe('front');
    expect(cycle.pick(large, { x: 105, y: 105 }, { width: 480, height: 270 }, { width: 1920, height: 1080 })?.ref).toBe('member');
  });
});

describe('nameEntries', () => {
  it('numbers only what is there more than once', () => {
    expect([...nameEntries([...entries, entry('odd', 0, 0, 1, 1, 'hologram')]).values()].sort()).toEqual(['Element', 'Group', 'Picture', 'Shape 1', 'Shape 2']);
  });
});
