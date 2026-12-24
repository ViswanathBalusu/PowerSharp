import { describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import type { Change, ChangeList } from '../api/types';
import { changesSince, describeConflict, isConflict } from './conflicts';

const change = (sequence: number): Change => ({
  sequence,
  time: '2026-12-24T10:00:00Z',
  origin: { kind: 'user', channel: 'web' },
  versionBefore: sequence,
  versionAfter: sequence + 1,
  kinds: ['text'],
  summary: 'Changed text.',
  slides: [],
  status: 'present',
});
const listOf = (count: number): ChangeList => ({ deckVersion: count + 1, total: count, changes: Array.from({ length: count }, (_, i) => change(count - i)) });
const stale = new ApiError('The deck has another version.', { status: 409, code: 'PSA3801' });

describe('a change that was refused', () => {
  it('is a conflict only when the deck has another version', () => {
    expect(isConflict(stale)).toBe(true);
    expect(isConflict(new ApiError('A run is active.', { status: 409, code: 'PSA4102' }))).toBe(false);
    expect(isConflict(new TypeError('x'))).toBe(false);
  });

  it('is told with what happened since', async () => {
    const changes = vi.fn(() => Promise.resolve(listOf(9)));
    expect(changesSince(listOf(9).changes, 8).map((item) => item.sequence)).toEqual([9, 8]);
    const conflict = await describeConflict({ changes }, 'w', 'Not moved', 8, stale);
    expect(conflict).toMatchObject({ what: 'Not moved', error: stale, more: 0 });
    expect(conflict.changes!.map((item) => item.sequence)).toEqual([9, 8]);
    expect(await describeConflict({ changes }, 'w', 'x', 2, stale)).toMatchObject({ more: 3, changes: { length: 5 } });
    // An undo adds nothing to the list.
    expect((await describeConflict({ changes }, 'w', 'x', 12, stale)).changes).toEqual([]);
  });

  it('is told also when the list cannot be loaded', async () => {
    const conflict = await describeConflict({ changes: () => Promise.reject(new TypeError('offline')) }, 'w', 'Not moved', 8, stale);
    expect(conflict).toEqual({ what: 'Not moved', error: stale, changes: null, more: 0 });
  });
});
