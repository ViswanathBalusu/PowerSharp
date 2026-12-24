import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import { notices } from '../shell/noticeList.svelte';
import { stateOf } from '../testing/recordings';
import { DeckEditor } from './deckEditor.svelte';

const result = { versionBefore: 1, versionAfter: 2, operations: [] };
const stale = new ApiError('The deck has another version.', { status: 409, code: 'PSA3801' });

function setUp(apply: () => Promise<typeof result>) {
  const reload = vi.fn(() => Promise.resolve());
  const api = {
    apply: vi.fn(apply),
    history: vi.fn(() => Promise.resolve({ ...result, steps: 3 })),
    restore: vi.fn(() => Promise.resolve({ ...result, steps: 1 })),
    changes: vi.fn(() => Promise.resolve({ deckVersion: 2, total: 0, changes: [] })),
  };
  const state = stateOf(1);
  return { reload, api, editor: new DeckEditor('w', api, { current: { ...state, workspace: { ...state.workspace, version: 1 } }, reload }) };
}

describe('the changes of a person', () => {
  beforeEach(() => notices.clear());

  it('go out for the version that the person saw, and the state comes back', async () => {
    const { api, editor, reload } = setUp(() => Promise.resolve(result));
    const operations = [{ op: 'deleteSlide', slides: ['slide:256'] }];
    const sent = editor.change('Not deleted', 1, operations, 'Deleted.');
    expect(editor.isSending).toBe(true);
    expect(await sent).toBe(result);
    expect(api.apply).toHaveBeenCalledWith('w', 1, operations);
    expect(reload).toHaveBeenCalledTimes(1);
    expect(editor.isSending).toBe(false);
    expect(await editor.history('x', 'undo', 2, 3, 'Undone.')).toMatchObject({ steps: 3 });
    expect(api.history).toHaveBeenCalledWith('w', 'undo', 2, 3);
    await editor.restore('x', 4, 2, 'Restored.');
    expect(api.restore).toHaveBeenCalledWith('w', 4, 2);
  });

  it('are told as conflicts when the deck had changed, and the state of the server is loaded', async () => {
    const { editor, reload } = setUp(() => Promise.reject(stale));
    expect(await editor.change('Not deleted', 1, [], 'Deleted.')).toBeNull();
    expect(editor.conflict).toMatchObject({ what: 'Not deleted', error: stale, changes: [] });
    expect(reload).toHaveBeenCalledTimes(1);
    expect(notices.list).toEqual([]);
    // A form shows it by itself.
    const { editor: other } = setUp(() => Promise.reject(stale));
    expect(await other.attempt('Not saved', 1, [])).toMatchObject({ error: stale, conflict: { what: 'Not saved' } });
    expect(other.conflict).toBeNull();
  });

  it('are told as failures otherwise', async () => {
    const { editor, reload } = setUp(() => Promise.reject(new ApiError('The element is locked.', { status: 422, code: 'PSA0905' })));
    expect(await editor.change('Not moved', 1, [], 'Moved.')).toBeNull();
    expect(notices.list.map(({ what, error }) => [what, error.code])).toEqual([['Not moved', 'PSA0905']]);
    expect(editor.conflict).toBeNull();
    expect(reload).not.toHaveBeenCalled();
  });
});
