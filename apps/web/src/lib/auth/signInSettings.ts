// The one place that says how people sign in. Today the server answers GET /api/v1/config only to somebody who has a token (FR-AGT-353), so the app cannot learn the
// authority and the client ID before the sign-in unless the server lets it. How a deployment tells the app is an open decision; when it is made, only this file changes.
import type { FetchFunction } from '../api/client';
import type { Config } from '../api/types';

export interface OidcSettings {
  authority: string;
  clientId: string;
  scopes: string[];
}

export type SignInSettings =
  | { mode: 'loopback' }
  | { mode: 'bearer'; oidc: OidcSettings }
  /** The server wants tokens of a provider and does not say enough to get one. */
  | { mode: 'unknown' };

export type SignInSettingsSource = () => Promise<SignInSettings>;

/** Asks the server without a token. */
export function serverSignInSettings(fetch: FetchFunction): SignInSettingsSource {
  const get = (path: string) => fetch(path, { credentials: 'omit', redirect: 'error', headers: { Accept: 'application/json' } });
  return async () => {
    const response = await get('/api/v1/config');
    if (response.ok) {
      const { authentication } = (await response.json()) as Pick<Config, 'authentication'>;
      if (authentication.mode === 'loopback') return { mode: 'loopback' };
      const { authority, clientId, scopes } = authentication;
      return authority && clientId ? { mode: 'bearer', oidc: { authority, clientId, scopes } } : { mode: 'unknown' };
    }
    // Only a server that takes tokens of a provider has this document (RFC 9728).
    const metadata = await get('/.well-known/oauth-protected-resource');
    return metadata.ok && (metadata.headers.get('Content-Type') ?? '').includes('json') ? { mode: 'unknown' } : { mode: 'loopback' };
  };
}
