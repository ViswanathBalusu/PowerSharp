import type { TokenSource } from '../api/client';

/** Tokens of an OpenID Connect provider. They live in memory and nowhere else (FR-AGT-413). */
export interface TokenSet {
  accessToken: string;
  refreshToken: string | null;
  /** When the access token ends, in milliseconds since 1970, or null when the provider does not say. */
  expiresAt: number | null;
}

/** Gets another access token, or null when the person has to sign in again. */
export type Refresh = (refreshToken: string) => Promise<TokenSet | null>;

const EARLY = 60_000;

/** Holds the token of the person who is signed in, in memory only. */
export class TokenStore implements TokenSource {
  private tokens: TokenSet | null = null;
  private refreshing: Promise<TokenSet | null> | null = null;

  constructor(
    private readonly refresh: Refresh | null,
    private readonly ended: () => void,
    private readonly now: () => number = Date.now,
  ) {}

  set(tokens: TokenSet): void {
    this.tokens = tokens;
  }

  clear(): void {
    this.tokens = null;
  }

  async get(): Promise<string | null> {
    const tokens = this.tokens;
    if (tokens === null) return null;
    if (tokens.expiresAt === null || this.now() < tokens.expiresAt - EARLY) return tokens.accessToken;
    if (this.refresh !== null && tokens.refreshToken !== null) {
      const refresh = this.refresh;
      const refreshToken = tokens.refreshToken;
      // One request for all that wait: a provider takes a refresh token once.
      this.refreshing ??= refresh(refreshToken)
        .catch(() => null)
        .finally(() => (this.refreshing = null));
      const next = await this.refreshing;
      if (next !== null) {
        this.tokens = { ...next, refreshToken: next.refreshToken ?? refreshToken };
        return this.tokens.accessToken;
      }
    }
    if (this.now() < tokens.expiresAt) return tokens.accessToken;
    this.end();
    return null;
  }

  rejected(token: string): void {
    // An answer to an old token says nothing about the one that took its place.
    if (this.tokens?.accessToken === token) this.end();
  }

  private end(): void {
    if (this.tokens === null) return;
    this.clear();
    this.ended();
  }
}
