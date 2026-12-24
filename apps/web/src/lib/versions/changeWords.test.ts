import { describe, expect, it } from 'vitest';
import { changeName, originName, snapshotName } from './changeWords';

describe('the words for changes', () => {
  it('say what was done', () => {
    expect(changeName({ kinds: ['text'] })).toBe('Changed text');
    expect(changeName({ kinds: ['slidesAdded', 'text', 'other'] })).toBe('Added slides, changed text, changed the deck');
    expect(changeName({ kinds: ['brandNew', 'other'] })).toBe('Changed the deck');
    expect(changeName({ kinds: [] })).toBe('Changed the deck');
    expect(changeName({ kinds: ['restored'], snapshot: 4 })).toBe('Restored snapshot 4');
  });

  it('say who did it, and what a snapshot is called', () => {
    expect(originName({ origin: { kind: 'agent', channel: 'agUi' } })).toBe('The agent');
    expect(snapshotName({ name: 'Before the board', number: 2 })).toBe('Before the board');
    expect(snapshotName({ name: null, number: 2 })).toBe('Snapshot 2, before the agent worked');
  });
});
