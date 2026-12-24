import { describe, expect, it, vi } from 'vitest';
import type { AgentUiState } from '../api/types';
import { stateOf } from '../testing/recordings';
import type { PatchOperation } from './patch';
import { StateStore } from './store.svelte';

const update = (seq: number, title: string): PatchOperation[] => [
  { op: 'replace', path: '/seq', value: seq },
  { op: 'replace', path: '/workspace/title', value: title },
];

function storeWith(load: () => Promise<AgentUiState> = () => Promise.reject(new Error('not expected'))) {
  const failed = vi.fn();
  const store = new StateStore(load, failed);
  store.snapshot(stateOf(5));
  return { store, failed };
}

describe('StateStore', () => {
  it('takes updates in their order', () => {
    const { store } = storeWith();
    store.patch(update(6, 'A'));
    store.patch(update(7, 'B'));
    expect(store.current?.seq).toBe(7);
    expect(store.current?.workspace.title).toBe('B');
  });

  it('takes an update once when two streams bring it', () => {
    const { store, failed } = storeWith();
    store.patch(update(6, 'A'));
    const first = store.current;
    store.patch(update(6, 'from the other stream'));
    store.snapshot(stateOf(6));
    store.snapshot(stateOf(4));
    expect(store.current).toBe(first);
    expect(failed).not.toHaveBeenCalled();
  });

  it('loads the state once after a gap', async () => {
    const load = vi.fn(() => Promise.resolve(stateOf(9)));
    const { store } = storeWith(load);
    store.patch(update(8, 'A'));
    store.patch(update(9, 'B'));
    await store.reload();
    expect(load).toHaveBeenCalledTimes(1);
    expect(store.current?.seq).toBe(9);
    store.patch(update(10, 'C'));
    expect(store.current?.workspace.title).toBe('C');
  });

  it('loads the state when a patch does not fit, and when there is none yet', async () => {
    const load = vi.fn(() => Promise.resolve(stateOf(9)));
    const { store } = storeWith(load);
    store.patch([{ op: 'replace', path: '/seq', value: 6 }, { op: 'remove', path: '/slides/7' }]);
    expect(store.current?.seq).toBe(5);
    await vi.waitFor(() => expect(store.current?.seq).toBe(9));

    const empty = new StateStore(load, () => {});
    empty.patch(update(3, 'A'));
    await vi.waitFor(() => expect(empty.current?.seq).toBe(9));
  });

  it('takes a reset with a smaller number when the deck was loaded anew', () => {
    const { store } = storeWith();
    const other = stateOf(2);
    other.workspace.etag = 'def-0';
    store.snapshot(other);
    expect(store.current?.seq).toBe(2);
  });

  it('says when the state cannot be loaded, and tries again with the next update', async () => {
    let isUp = false;
    const { store, failed } = storeWith(() => (isUp ? Promise.resolve(stateOf(12)) : Promise.reject(new Error('down'))));
    store.patch(update(9, 'A'));
    await vi.waitFor(() => expect(failed).toHaveBeenCalledTimes(1));
    isUp = true;
    store.patch(update(12, 'B'));
    await vi.waitFor(() => expect(store.current?.seq).toBe(12));
  });

  it('does not keep what the client itself sent', () => {
    const { store } = storeWith();
    store.snapshot({ ...stateOf(6), client: { selection: [] } } as AgentUiState);
    expect(store.current).not.toHaveProperty('client');
  });
});
