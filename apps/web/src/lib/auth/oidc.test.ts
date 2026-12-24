import { beforeEach, describe, expect, it, vi } from 'vitest';
import type { FetchFunction } from '../api/client';
import { base64Url, challengeOf, isReturn, OidcSignIn } from './oidc';
import { serverSignInSettings } from './signInSettings';

const AUTHORITY = 'https://login.example';
const NOW = 1_800_000_000_000;
const settings = { authority: AUTHORITY + '/', clientId: 'web', scopes: ['decks.read', 'decks.write'] };

const json = (value: unknown, status = 200) => new Response(JSON.stringify(value), { status, headers: { 'Content-Type': 'application/json' } });

function idToken(claims: Record<string, unknown>) {
  const part = (value: unknown) => base64Url(new TextEncoder().encode(JSON.stringify(value)));
  return `${part({ alg: 'RS256' })}.${part(claims)}.c2ln`;
}

function setUp(claims: Record<string, unknown> = {}, answer: Record<string, unknown> | null = {}, provider: Record<string, unknown> = {}) {
  const stored = new Map<string, string>();
  const assigned: string[] = [];
  const win = {
    location: { origin: 'https://decks.example', pathname: '/', search: '', hash: '#/w/7', assign: (url: string) => void assigned.push(url) },
    history: { replaceState: vi.fn() },
    sessionStorage: {
      getItem: (key: string) => stored.get(key) ?? null,
      setItem: (key: string, value: string) => void stored.set(key, value),
      removeItem: (key: string) => void stored.delete(key),
    },
    crypto: globalThis.crypto,
  };
  const sent: URLSearchParams[] = [];
  const nonce = () => new URL(assigned[0] ?? 'https://x').searchParams.get('nonce');
  const fetch: FetchFunction = (url, init) => {
    if (url === AUTHORITY + '/.well-known/openid-configuration') {
      return Promise.resolve(json({ issuer: AUTHORITY, authorization_endpoint: AUTHORITY + '/authorize?tenant=a', token_endpoint: AUTHORITY + '/token', ...provider }));
    }
    expect(url).toBe(AUTHORITY + '/token');
    expect(init?.credentials).toBe('omit');
    sent.push(init?.body as URLSearchParams);
    if (answer === null) return Promise.resolve(json({ error: 'invalid_grant' }, 400));
    return Promise.resolve(
      json({
        access_token: 'access-1',
        refresh_token: 'refresh-1',
        token_type: 'Bearer',
        expires_in: 3600,
        id_token: idToken({ iss: AUTHORITY, aud: 'web', exp: NOW / 1000 + 300, nonce: nonce(), ...claims }),
        ...answer,
      }),
    );
  };
  const flow = new OidcSignIn(settings, win, fetch, () => NOW);
  const comeBack = (changes: Record<string, string> = {}) => {
    const state = new URL(assigned[0] ?? '').searchParams.get('state') ?? '';
    win.location.search = '?' + new URLSearchParams({ code: 'code-1', state, ...changes }).toString();
  };
  return { win, stored, assigned, sent, flow, comeBack };
}

describe('PKCE', () => {
  it('has the challenge of RFC 7636, appendix B', async () => {
    expect(await challengeOf('dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk', crypto.subtle)).toBe('E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM');
  });
});

describe('OidcSignIn', () => {
  let test: ReturnType<typeof setUp>;
  beforeEach(() => (test = setUp()));

  it('sends the person to the provider with PKCE, state and nonce, new ones each time', async () => {
    await test.flow.start('#/w/7');
    await test.flow.start('#/w/7');
    const [first, second] = test.assigned.map((url) => new URL(url).searchParams);
    expect(test.assigned[0]).toMatch(/^https:\/\/login\.example\/authorize\?tenant=a&/);
    expect(Object.fromEntries(first!)).toMatchObject({
      response_type: 'code',
      client_id: 'web',
      redirect_uri: 'https://decks.example/',
      scope: 'openid decks.read decks.write',
      code_challenge_method: 'S256',
    });
    for (const name of ['state', 'nonce', 'code_challenge']) {
      expect(first!.get(name)).toMatch(/^[A-Za-z0-9_-]{43}$/);
      expect(first!.get(name)).not.toBe(second!.get(name));
    }
    // The verifier stays here.
    const { verifier } = JSON.parse([...test.stored.values()][0]!) as { verifier: string };
    expect(test.assigned[1]).not.toContain(verifier);
  });

  it('gets the tokens for the code, takes both out of the address and stores no token', async () => {
    await test.flow.start('#/w/7');
    const { verifier } = JSON.parse([...test.stored.values()][0]!) as { verifier: string };
    test.comeBack();
    expect(await test.flow.complete()).toEqual({ accessToken: 'access-1', refreshToken: 'refresh-1', expiresAt: NOW + 3_600_000 });
    expect(Object.fromEntries(test.sent[0]!)).toEqual({
      grant_type: 'authorization_code',
      code: 'code-1',
      redirect_uri: 'https://decks.example/',
      code_verifier: verifier,
      client_id: 'web',
    });
    expect(test.win.history.replaceState).toHaveBeenCalledWith(null, '', '/#/w/7');
    expect(test.stored.size).toBe(0);
  });

  it('refuses an answer with another state, and one that nobody asked for', async () => {
    await test.flow.start('#/');
    test.comeBack({ state: 'forged' });
    await expect(test.flow.complete()).rejects.toMatchObject({ code: 'SIGN-IN' });
    test.comeBack();
    await expect(test.flow.complete()).rejects.toMatchObject({ code: 'SIGN-IN' });
    expect(test.sent).toHaveLength(0);
  });

  it('refuses an answer that names another provider', async () => {
    await test.flow.start('#/');
    test.comeBack({ iss: 'https://evil.example' });
    await expect(test.flow.complete()).rejects.toMatchObject({ code: 'SIGN-IN' });
    expect(test.sent).toHaveLength(0);
  });

  it('shows an error of the provider without repeating its text', async () => {
    await test.flow.start('#/');
    const state = new URL(test.assigned[0]!).searchParams.get('state')!;
    test.win.location.search = '?' + new URLSearchParams({ error: 'access_denied', error_description: '<b>Call 555</b>', state }).toString();
    expect(isReturn(test.win.location.search)).toBe(true);
    const error = await test.flow.complete().catch((thrown: unknown) => thrown);
    expect(error).toMatchObject({ code: 'SIGN-IN' });
    expect(JSON.stringify(error) + String(error)).not.toContain('555');
  });

  it.each<[string, Record<string, unknown>]>([
    ['another nonce', { nonce: 'forged' }],
    ['another client', { aud: 'other' }],
    ['several clients without a party', { aud: ['web', 'other'] }],
    ['another issuer', { iss: 'https://evil.example' }],
    ['an end in the past', { exp: NOW / 1000 - 120 }],
  ])('refuses an ID token with %s', async (_, claims) => {
    test = setUp(claims);
    await test.flow.start('#/');
    test.comeBack();
    await expect(test.flow.complete()).rejects.toMatchObject({ code: 'SIGN-IN' });
  });

  it.each<[string, Record<string, unknown> | null]>([
    ['refuses the code', null],
    ['sends no ID token', { id_token: undefined }],
    ['sends no access token', { access_token: undefined }],
    ['sends a token of another kind', { token_type: 'DPoP' }],
    ['sends an ID token that is none', { id_token: 'x' }],
  ])('fails when the provider %s', async (_, answer) => {
    test = setUp({}, answer);
    await test.flow.start('#/');
    test.comeBack();
    await expect(test.flow.complete()).rejects.toMatchObject({ code: 'SIGN-IN' });
  });

  it.each([{ issuer: 'https://evil.example' }, { token_endpoint: 'http://login.example/token' }, { authorization_endpoint: 'javascript:alert(1)' }])(
    'does not go to a provider that describes itself as %j',
    async (provider) => {
      test = setUp({}, {}, provider);
      await expect(test.flow.start('#/')).rejects.toMatchObject({ code: 'SIGN-IN' });
      expect(test.assigned).toHaveLength(0);
    },
  );

  it('renews a token, or says that it cannot', async () => {
    expect(await test.flow.refresh('refresh-0')).toMatchObject({ accessToken: 'access-1' });
    expect(Object.fromEntries(test.sent[0]!)).toEqual({ grant_type: 'refresh_token', refresh_token: 'refresh-0', client_id: 'web' });
    expect(await setUp({}, null).flow.refresh('refresh-0')).toBeNull();
  });
});

describe('serverSignInSettings', () => {
  const source = (answers: Record<string, Response>) => serverSignInSettings((path, init) => {
    expect(new Headers(init?.headers).has('Authorization')).toBe(false);
    return Promise.resolve(answers[path] ?? new Response(null, { status: 404 }));
  })();
  const config = (authentication: object) => ({ '/api/v1/config': json({ authentication }) });

  it('knows the three cases', async () => {
    expect(await source(config({ mode: 'bearer', authority: AUTHORITY, clientId: 'web', scopes: ['a'] }))).toEqual({
      mode: 'bearer',
      oidc: { authority: AUTHORITY, clientId: 'web', scopes: ['a'] },
    });
    expect(await source({ '/api/v1/config': json({}, 401) })).toEqual({ mode: 'loopback' });
    expect(await source({ '/api/v1/config': json({}, 401), '/.well-known/oauth-protected-resource': json({ resource: 'x' }) })).toEqual({ mode: 'unknown' });
    expect(await source(config({ mode: 'bearer', authority: AUTHORITY, clientId: null, scopes: [] }))).toEqual({ mode: 'unknown' });
  });
});
