import { describe, expect, it, vi } from 'vitest';
import type { SlideContents } from '../api/types';
import { findShape, SlideReader } from './slideContents.svelte';

const shapes = [
  { ref: 'slide:1/shape:2', kind: 'autoShape' },
  { ref: 'slide:1/shape:20', kind: 'group', children: [{ ref: 'slide:1/shape:20/shape:3', kind: 'picture' }] },
];
const contentsOf = (version: number): SlideContents => ({ version, deck: { slides: [{ ref: 'slide:1', notes: 'Hello', shapes }] } });

describe('the contents of a slide', () => {
  it('finds elements, also in groups', () => {
    expect(findShape(shapes, 'slide:1/shape:20/shape:3')?.kind).toBe('picture');
    expect(findShape(shapes, 'slide:1/shape:20')?.kind).toBe('group');
    expect(findShape(shapes, 'slide:1/shape:2')?.kind).toBe('autoShape');
    expect(findShape(shapes, 'slide:1/shape:9')).toBeNull();
    expect(findShape(shapes, 'slide:1/shape:2/shape:3')).toBeNull();
  });

  it('keeps what it has of a slide until there is news, and takes only the last answer', async () => {
    const answers: ((contents: SlideContents) => void)[] = [];
    const failed = vi.fn();
    const reader = new SlideReader('w', { contents: () => new Promise((resolve) => answers.push(resolve)) }, failed);
    reader.read('slide:1');
    expect([reader.version, reader.notes, reader.shape('slide:1/shape:2')]).toEqual([0, '', null]);
    reader.read('slide:1');
    answers[1]!(contentsOf(5));
    answers[0]!(contentsOf(4));
    await vi.waitFor(() => expect(reader.version).toBe(5));
    expect(reader.notes).toBe('Hello');
    reader.read('slide:1');
    expect(reader.version).toBe(5);
    reader.read('slide:2');
    expect(reader.current).toBeNull();
    answers[2]!(contentsOf(6));
    await Promise.resolve();
    expect(reader.current).toBeNull();
    expect(failed).not.toHaveBeenCalled();
  });
});
