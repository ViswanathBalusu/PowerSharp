import { describe, expect, it } from 'vitest';
import { bytes, duration, fileName, percent, since, slideName } from './words';

describe('words', () => {
  it('names slides', () => expect([slideName({ index: 2 }), slideName({ index: 1200, title: 'Plan' })]).toEqual(['Slide 2', 'Slide 1,200: Plan']));

  it('writes shares', () => expect([percent(0.5), percent(4)]).toEqual(['50%', '400%']));

  it('says how long ago something was', () => {
    const now = Date.parse('2026-12-24T12:00:00Z');
    const times = ['2026-12-24T12:00:30Z', '2026-12-24T11:59:30Z', '2026-12-24T11:59:00Z', '2026-12-24T09:30:00Z', '2026-12-23T11:00:00Z', '2026-12-01T12:00:00Z'];
    expect(times.map((time) => since(time, now))).toEqual(['just now', 'just now', '1 minute ago', '2 hours ago', 'yesterday', 'Dec 1, 2026']);
  });

  it('says sizes and durations', () => {
    expect([bytes(12), bytes(45_300), bytes(2_340_000)]).toEqual(['12 bytes', '45 kB', '2.3 MB']);
    expect([duration(4_900), duration(60_000), duration(125_000)]).toEqual(['5 s', '1 min', '2 min 5 s']);
  });

  it('makes names of files', () => {
    expect(fileName('Q3: plan / "final"?', 'pptx')).toBe('Q3 plan final.pptx');
    expect(fileName('../..', '.pdf')).toBe('Deck.pdf');
    expect(fileName('a\u202egpj', 'pdf')).toBe('a gpj.pdf');
    expect(fileName('x'.repeat(300), 'pdf')).toHaveLength(84);
  });
});
