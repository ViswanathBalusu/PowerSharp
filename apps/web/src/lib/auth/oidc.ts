// OpenID Connect: the authorization-code flow with PKCE (RFC 7636), state and nonce, on Web Crypto (FR-AGT-413). Tokens stay in memory. What has to live through the
// redirect (state, nonce, verifier and where the person was) is in sessionStorage until the provider sends the person back; it is no token and is used once.
import { ApiError, type FetchFunction } from '../api/client';
import type { OidcSettings } from './signInSettings';
import type { TokenSet } from './tokenStore';

const KEY = 'powersharp.sign-in';

interface Provider {
  issuer: string;
  authorization_endpoint: string;
  token_endpoint: string;
}

interface Pending {
  state: string;
  nonce: string;
  verifier: string;
  returnTo: string;
}

/** The part of a browser that the flow uses. */
export interface OidcWindow {
  readonly location: { readonly origin: string; readonly pathname: string; readonly search: string; readonly hash: string; assign(url: string): void };
  readonly history: { replaceState(data: unknown, unused: string, url: string): void };
  readonly sessionStorage: Pick<Storage, 'getItem' | 'setItem' | 'removeItem'>;
  readonly crypto: Pick<Crypto, 'getRandomValues' | 'subtle'>;
}

export function base64Url(bytes: Uint8Array): string {
  let text = '';
  for (const byte of bytes) text += String.fromCharCode(byte);
  return btoa(text).replace(/\+/g, '-').replace(/\//g, '_').replace(/=+$/, '');
}

/** The S256 challenge of a verifier. */
export async function challengeOf(verifier: string, subtle: SubtleCrypto): Promise<string> {
  return base64Url(new Uint8Array(await subtle.digest('SHA-256', new TextEncoder().encode(verifier))));
}

const failed = (message: string, hint?: string) => new ApiError(message, { code: 'SIGN-IN', hint: hint ?? 'Sign in again.' });

function claimsOf(token: string): Record<string, unknown> {
  try {
    const part = token.split('.')[1] ?? '';
    const bytes = Uint8Array.from(atob(part.replace(/-/g, '+').replace(/_/g, '/')), (c) => c.charCodeAt(0));
    const claims: unknown = JSON.parse(new TextDecoder().decode(bytes));
    if (typeof claims === 'object' && claims !== null) return claims as Record<string, unknown>;
  } catch {
    // Below.
  }
  throw failed('The provider sent an ID token that cannot be read.');
}

/** Whether the provider has sent the person back to this address. */
export function isReturn(search: string): boolean {
  const query = new URLSearchParams(search);
  return query.has('state') && (query.has('code') || query.has('error'));
}

export class OidcSignIn {
  private provider: Promise<Provider> | null = null;

  constructor(
    private readonly settings: OidcSettings,
    private readonly win: OidcWindow,
    private readonly fetch: FetchFunction,
    private readonly now: () => number = Date.now,
  ) {}

  /** Sends the person to the provider. */
  async start(returnTo: string): Promise<void> {
    const provider = await this.discover();
    const pending: Pending = { state: this.random(), nonce: this.random(), verifier: this.random(), returnTo };
    this.win.sessionStorage.setItem(KEY, JSON.stringify(pending));
    const url = new URL(provider.authorization_endpoint);
    const scopes = new Set(['openid', ...this.settings.scopes]);
    for (const [name, value] of Object.entries({
      response_type: 'code',
      client_id: this.settings.clientId,
      redirect_uri: this.redirectUri,
      scope: [...scopes].join(' '),
      state: pending.state,
      nonce: pending.nonce,
      code_challenge: await challengeOf(pending.verifier, this.win.crypto.subtle),
      code_challenge_method: 'S256',
    })) {
      url.searchParams.set(name, value);
    }
    this.win.location.assign(url.href);
  }

  /** Takes what the provider sent back, out of the address too, and gets the tokens. */
  async complete(): Promise<TokenSet> {
    const query = new URLSearchParams(this.win.location.search);
    const stored = this.win.sessionStorage.getItem(KEY);
    this.win.sessionStorage.removeItem(KEY);
    const pending = stored === null ? null : (JSON.parse(stored) as Pending);
    this.win.history.replaceState(null, '', this.win.location.pathname + (pending?.returnTo.startsWith('#/') ? pending.returnTo : '#/'));

    if (pending === null || query.get('state') !== pending.state) throw failed('The answer of the provider does not belong to a sign-in of this tab.');
    if (query.has('error')) throw failed('The provider did not sign you in.', query.get('error') === 'access_denied' ? 'You or the provider declined.' : undefined);
    const provider = await this.discover();
    // RFC 9207: a provider that names itself has to be the one that was asked.
    const named = query.get('iss');
    if (named !== null && named !== provider.issuer) throw failed('The answer came from another provider.');

    const answer = await this.token({
      grant_type: 'authorization_code',
      code: query.get('code') ?? '',
      redirect_uri: this.redirectUri,
      code_verifier: pending.verifier,
    });
    if (typeof answer.id_token !== 'string') throw failed('The provider sent no ID token.');
    this.checkIdToken(answer.id_token, provider, pending.nonce);
    return this.tokensOf(answer);
  }

  /** Gets another access token without the person, or null when the provider does not give one. */
  refresh = async (refreshToken: string): Promise<TokenSet | null> => {
    try {
      return this.tokensOf(await this.token({ grant_type: 'refresh_token', refresh_token: refreshToken }));
    } catch {
      return null;
    }
  };

  private get redirectUri(): string {
    return this.win.location.origin + '/';
  }

  private random(): string {
    return base64Url(this.win.crypto.getRandomValues(new Uint8Array(32)));
  }

  private discover(): Promise<Provider> {
    this.provider ??= this.readProvider().catch((error: unknown) => {
      this.provider = null;
      throw error;
    });
    return this.provider;
  }

  private async readProvider(): Promise<Provider> {
    const authority = this.settings.authority.replace(/\/+$/, '');
    let provider: Partial<Provider>;
    try {
      const response = await this.fetch(authority + '/.well-known/openid-configuration', { credentials: 'omit', redirect: 'error' });
      if (!response.ok) throw new Error();
      provider = (await response.json()) as Partial<Provider>;
    } catch {
      throw failed('The provider for signing in cannot be reached.', 'Try again in a moment.');
    }
    const { issuer, authorization_endpoint, token_endpoint } = provider;
    if (issuer?.replace(/\/+$/, '') !== authority || !this.isSecure(authorization_endpoint) || !this.isSecure(token_endpoint)) {
      throw failed('The provider for signing in describes itself wrongly.', 'Tell the person who runs this server.');
    }
    return { issuer, authorization_endpoint, token_endpoint };
  }

  // Codes and tokens go over TLS, or to this machine.
  private isSecure(address: string | undefined): address is string {
    if (address === undefined || !URL.canParse(address)) return false;
    const url = new URL(address);
    return url.protocol === 'https:' || (url.protocol === 'http:' && ['localhost', '127.0.0.1', '[::1]'].includes(url.hostname));
  }

  private async token(form: Record<string, string>): Promise<Record<string, unknown>> {
    const provider = await this.discover();
    let response: Response;
    try {
      response = await this.fetch(provider.token_endpoint, {
        method: 'POST',
        body: new URLSearchParams({ ...form, client_id: this.settings.clientId }),
        headers: { Accept: 'application/json' },
        credentials: 'omit',
        redirect: 'error',
      });
    } catch {
      throw failed('The provider for signing in cannot be reached.', 'Try again in a moment.');
    }
    if (!response.ok) throw failed('The provider gave no token.');
    return (await response.json()) as Record<string, unknown>;
  }

  // The token came straight from the provider over TLS, which OpenID Connect Core 3.1.3.7 lets stand for the check of its signature. The server checks every token that it gets.
  private checkIdToken(token: string, provider: Provider, nonce: string): void {
    const claims = claimsOf(token);
    const audiences = Array.isArray(claims['aud']) ? (claims['aud'] as unknown[]) : [claims['aud']];
    const clientId = this.settings.clientId;
    if (claims['nonce'] !== nonce) throw failed('The ID token does not belong to this sign-in.');
    if (claims['iss'] !== provider.issuer || !audiences.includes(clientId) || (audiences.length > 1 && claims['azp'] !== clientId)) {
      throw failed('The ID token is for another app or from another provider.');
    }
    if (typeof claims['exp'] !== 'number' || claims['exp'] * 1000 <= this.now() - 60_000) throw failed('The ID token has ended.', 'Check the clock of this computer, then sign in again.');
  }

  private tokensOf(answer: Record<string, unknown>): TokenSet {
    const { access_token: accessToken, refresh_token: refreshToken, expires_in: seconds, token_type: type } = answer;
    if (typeof accessToken !== 'string' || accessToken === '' || typeof type !== 'string' || type.toLowerCase() !== 'bearer') throw failed('The provider gave no token.');
    return {
      accessToken,
      refreshToken: typeof refreshToken === 'string' ? refreshToken : null,
      expiresAt: typeof seconds === 'number' ? this.now() + seconds * 1000 : null,
    };
  }
}
