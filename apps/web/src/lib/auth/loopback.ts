// The token of the loopback mode (spec 41 section 6.10). The server prints an address with the token in its fragment, which a browser sends to nobody. The app reads it once
// and takes it out of the address bar and the history. It may stay in sessionStorage, for this tab only, so that a reload does not sign the person out.

const KEY = 'powersharp.loopback';

/** The part of a window that is used here. */
export interface LoopbackWindow {
  readonly location: { readonly hash: string; readonly pathname: string };
  readonly history: { replaceState(data: unknown, unused: string, url: string): void };
  readonly sessionStorage: Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;
}

/** Whether a fragment has a token. */
export function hasToken(hash: string): boolean {
  return hash.startsWith('#token=');
}

/** Takes the token out of the address, or the one that this tab has. Null when there is none. */
export function takeLoopbackToken(win: LoopbackWindow): string | null {
  if (!hasToken(win.location.hash)) return win.sessionStorage.getItem(KEY);
  const token = win.location.hash.slice('#token='.length);
  win.history.replaceState(null, '', win.location.pathname + '#/');
  if (!/^[A-Za-z0-9_-]{16,512}$/.test(token)) return win.sessionStorage.getItem(KEY);
  win.sessionStorage.setItem(KEY, token);
  return token;
}

export function forgetLoopbackToken(win: Pick<LoopbackWindow, 'sessionStorage'>): void {
  win.sessionStorage.removeItem(KEY);
}
