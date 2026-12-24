import { describe, expect, it, vi } from 'vitest';
import { TokenStore, type TokenSet } from './tokenStore';

const tokens = (accessToken: string, expiresAt: number | null = null): TokenSet => ({ accessToken, refreshToken: 'r1', expiresAt });

describe('TokenStore', () => {
  it('writes nothing to a storage of the browser', async () => {
    const storage = { setItem: vi.fn(), getItem: vi.fn(), removeItem: vi.fn() };
    vi.stubGlobal('localStorage', storage);
    vi.stubGlobal('sessionStorage', storage);
    const store = new TokenStore((token) => Promise.resolve(tokens(token + '-new')), () => {}, () => 1000);
    store.set(tokens('a', 500));
    expect(await store.get()).toBe('r1-new');
    store.clear();
    expect(await store.get()).toBeNull();
    for (const method of Object.values(storage)) expect(method).not.toHaveBeenCalled();
    vi.unstubAllGlobals();
  });

  it('gets another token shortly before the end, once for all that wait', async () => {
    let now = 0;
    const refresh = vi.fn(() => Promise.resolve({ ...tokens('b', 7_200_000), refreshToken: null }));
    const store = new TokenStore(refresh, () => {}, () => now);
    store.set(tokens('a', 3_600_000));
    expect(await store.get()).toBe('a');
    now = 3_590_000;
    expect(await Promise.all([store.get(), store.get(), store.get()])).toEqual(['b', 'b', 'b']);
    expect(refresh).toHaveBeenCalledTimes(1);
    now = 7_190_000;
    await store.get();
    expect(refresh).toHaveBeenLastCalledWith('r1');
  });

  it('uses the token to its end when there is no other, and says then that the person is signed out', async () => {
    let now = 990;
    const ended = vi.fn();
    const store = new TokenStore(() => Promise.reject(new Error('down')), ended, () => now);
    store.set(tokens('a', 1000));
    expect(await store.get()).toBe('a');
    now = 1000;
    expect(await store.get()).toBeNull();
    expect(ended).toHaveBeenCalledTimes(1);
  });

  it('forgets a token that the server refused, and only that one', () => {
    const ended = vi.fn();
    const store = new TokenStore(null, ended);
    store.set(tokens('new'));
    store.rejected('old');
    expect(ended).not.toHaveBeenCalled();
    store.rejected('new');
    store.rejected('new');
    expect(ended).toHaveBeenCalledTimes(1);
  });
});
