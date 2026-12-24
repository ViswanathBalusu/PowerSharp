import { describe, expect, it } from 'vitest';
import { forgetLoopbackToken, takeLoopbackToken } from './loopback';

const TOKEN = 'A1b2C3d4E5f6G7h8I9j0-_klmnopqrstuvwxyzABCDE';

function fakeWindow(hash: string) {
  const stored = new Map<string, string>();
  // The entries of the history, as a browser would show them.
  const entries = ['/' + hash];
  return {
    stored,
    entries,
    location: { hash, pathname: '/' },
    history: {
      replaceState(_data: unknown, _unused: string, url: string) {
        entries[entries.length - 1] = url;
      },
    },
    sessionStorage: {
      getItem: (key: string) => stored.get(key) ?? null,
      setItem: (key: string, value: string) => void stored.set(key, value),
      removeItem: (key: string) => void stored.delete(key),
    },
  };
}

describe('takeLoopbackToken', () => {
  it('takes the token out of the address and the history', () => {
    const win = fakeWindow('#token=' + TOKEN);
    expect(takeLoopbackToken(win)).toBe(TOKEN);
    expect(win.entries).toEqual(['/#/']);
  });

  it('keeps it for the tab, and forgets it', () => {
    const win = fakeWindow('#token=' + TOKEN);
    takeLoopbackToken(win);
    win.location.hash = '#/w/1';
    expect(takeLoopbackToken(win)).toBe(TOKEN);
    expect(win.entries).toEqual(['/#/']);
    forgetLoopbackToken(win);
    expect(takeLoopbackToken(win)).toBeNull();
    expect(win.stored.size).toBe(0);
  });

  it.each(['#token=', '#token=short', '#token=' + 'a'.repeat(600), '#token=<script>alert(1)</script>'])('does not take %s, and removes it', (hash) => {
    const win = fakeWindow(hash);
    expect(takeLoopbackToken(win)).toBeNull();
    expect(win.entries).toEqual(['/#/']);
    expect(win.stored.size).toBe(0);
  });
});
