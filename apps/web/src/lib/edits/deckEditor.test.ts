import { beforeEach, describe, expect, it, vi } from 'vitest';
import { ApiError } from '../api/problem';
import { notices } from '../shell/noticeList.svelte';
import type { Operation } from '../api/types';
import { stateOf } from '../testing/recordings';
import { DeckEditor } from './deckEditor.svelte';

const result = { versionBefore: 1, versionAfter: 2, operations: [] };
const stale = new ApiError('The deck has another version.', { status: 409, code: 'PSA3801' });

function setUp(apply: () => Promise<typeof result>) {
  const reload = vi.fn(() => Promise.resolve());
  const api = {
    apply: vi.fn((_workspace: string, _version: number, _operations: readonly Operation[]) => apply()),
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

  it('follow each other, each with the version that the one before returned', async () => {
    let deck = 1;
    const answers: (() => void)[] = [];
    const { api, editor } = setUp(() => new Promise((resolve) => answers.push(() => resolve({ ...result, versionBefore: deck, versionAfter: ++deck }))));
    const move = [{ op: 'setBounds' }];
    const first = editor.change('Not moved', 1, move, 'Moved.');
    // The page has not heard of the first change when the person makes the others.
    let seen = 1;
    const second = editor.attempt('Not saved', 1, { version: () => seen, operations: () => [{ op: 'setText', from: seen }] });
    const third = editor.change('Not deleted', 1, [{ op: 'deleteShape' }], 'Deleted.');
    const off = editor.attempt('x', 1, { version: () => seen, operations: () => null });
    await vi.waitFor(() => expect(answers).toHaveLength(1));
    expect(api.apply).toHaveBeenCalledTimes(1);
    answers[0]!();
    await first;
    // The second one is worked out from the deck that has the first one in it.
    await new Promise((resolve) => setTimeout(resolve, 60));
    expect(api.apply).toHaveBeenCalledTimes(1);
    seen = 2;
    await vi.waitFor(() => expect(answers).toHaveLength(2));
    expect(api.apply).toHaveBeenLastCalledWith('w', 2, [{ op: 'setText', from: 2 }]);
    answers[1]!();
    expect(await second).toMatchObject({ result: { versionAfter: 3 } });
    await vi.waitFor(() => expect(answers).toHaveLength(3));
    expect(api.apply).toHaveBeenLastCalledWith('w', 3, [{ op: 'deleteShape' }]);
    answers[2]!();
    await third;
    expect(editor.isSending).toBe(true);
    seen = 4;
    expect(await off).toBeNull();
    expect(editor.isSending).toBe(false);
    expect(api.apply).toHaveBeenCalledTimes(3);
  });

  it('never go on over a change of somebody else, nor an undo over a change of the person', async () => {
    let deck = 1;
    const { api, editor } = setUp(() => Promise.resolve({ ...result, versionBefore: deck, versionAfter: ++deck }));
    await editor.change('x', 1, [], 'x');
    // Version 3 is not from this page.
    deck = 3;
    await editor.change('x', 3, [], 'x');
    await editor.change('x', 1, [], 'x');
    await editor.attempt('x', 1, { version: () => 4, operations: () => [] });
    expect(api.apply.mock.calls.map(([, version]) => version)).toEqual([1, 3, 2, 2]);
    await editor.history('x', 'undo', 1, 2, 'x');
    expect(api.history).toHaveBeenLastCalledWith('w', 'undo', 1, 2);
  });

  it('are told as failures otherwise', async () => {
    const { editor, reload } = setUp(() => Promise.reject(new ApiError('The element is locked.', { status: 422, code: 'PSA0905' })));
    expect(await editor.change('Not moved', 1, [], 'Moved.')).toBeNull();
    expect(notices.list.map(({ what, error }) => [what, error.code])).toEqual([['Not moved', 'PSA0905']]);
    expect(editor.conflict).toBeNull();
    expect(reload).not.toHaveBeenCalled();
  });
});
