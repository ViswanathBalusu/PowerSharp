import { describe, expect, it } from 'vitest';
import type { AgentUiState } from '../api/types';
import { stateOf } from '../testing/recordings';
import { DeckView } from './deckView.svelte';

const slides = (...ids: number[]) => ids.map((id, i) => ({ ref: `slide:${id}`, index: i + 1, hidden: false, rev: 1, lint: { error: 0, warning: 0, info: 0 } }));

function setUp(...ids: number[]) {
  const box: { state: AgentUiState | null } = { state: stateOf(1, { slides: slides(...ids) }) };
  return { box, view: new DeckView(() => box.state), set: (...next: number[]) => (box.state = stateOf(2, { slides: slides(...next) })) };
}

describe('DeckView', () => {
  it('begins with the first slide and goes on to others', () => {
    const { view } = setUp(256, 257, 258);
    expect(view.slide?.ref).toBe('slide:256');
    view.step(1);
    view.step(1);
    view.step(1);
    expect(view.slide?.ref).toBe('slide:258');
    view.go('slide:999');
    expect(view.slide?.ref).toBe('slide:258');
  });

  it('stays with its slide when others move, and near its place when it is deleted', () => {
    const { view, set } = setUp(256, 257, 258);
    view.go('slide:257');
    set(257, 256, 258);
    expect(view.slide).toMatchObject({ ref: 'slide:257', index: 1 });
    view.go('slide:258');
    set(257, 256);
    expect(view.slide?.ref).toBe('slide:256');
    set();
    expect(view.slide).toBeNull();
  });

  it('follows the agent until the person goes somewhere', () => {
    const { view } = setUp(256, 257, 258);
    view.follow('slide:258');
    expect(view.slide?.ref).toBe('slide:258');
    view.go('slide:256');
    view.follow('slide:257');
    expect(view.slide?.ref).toBe('slide:256');
    view.follows = true;
    view.follow('slide:257');
    expect(view.slide?.ref).toBe('slide:257');
  });

  it('tells the agent what the person points at', () => {
    const { view } = setUp(256, 257);
    view.toggle('slide:256/shape:2');
    view.toggle('slide:256/shape:3');
    expect(view.toClient()).toEqual({ currentSlide: 'slide:256', selection: ['slide:256/shape:2', 'slide:256/shape:3'], view: { zoom: 1 } });
    view.keep(new Set(['slide:256/shape:3']));
    view.tellsSlide = false;
    expect(view.toClient()).toMatchObject({ currentSlide: null, selection: ['slide:256/shape:3'] });
    view.go('slide:257');
    expect(view.toClient()).toMatchObject({ currentSlide: 'slide:257', selection: [] });
  });

  it('opens and names what a ref says', () => {
    const { view } = setUp(256, 257);
    view.open('slide:257/shape:4/text/para:1');
    expect([view.slide?.ref, view.selection]).toEqual(['slide:257', ['slide:257/shape:4']]);
    expect([view.label('slide:257'), view.label('slide:257/shape:4'), view.label('slide:9')]).toEqual(['slide 2', 'slide 2, element', null]);
  });
});
