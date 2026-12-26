// An OpenID Connect provider for tests: it signs in one person without asking, and checks what a real one checks (PKCE, the client, the address to come back to).
import { createHash, generateKeyPairSync, randomBytes, sign } from 'node:crypto';
import { createServer, type IncomingMessage } from 'node:http';

export interface IdentityProvider {
  origin: string;
  /** What the app asked for, without the values that are secret. */
  requests: string[];
  close(): Promise<void>;
}

export async function startIdentityProvider(options: { port: number; app: string; clientId: string; audience: string; scope: string; lifetime?: number }): Promise<IdentityProvider> {
  const { privateKey, publicKey } = generateKeyPairSync('rsa', { modulusLength: 2048 });
  const origin = `http://127.0.0.1:${options.port}`;
  const requests: string[] = [];
  const codes = new Map<string, { challenge: string; nonce: string }>();
  const refreshTokens = new Set<string>();

  const token = (claims: object): string => {
    const part = (value: object) => Buffer.from(JSON.stringify(value)).toString('base64url');
    const now = Math.floor(Date.now() / 1000);
    const text = `${part({ alg: 'RS256', typ: 'JWT', kid: 'test' })}.${part({ iss: origin, sub: 'person-1', iat: now, exp: now + 3600, ...claims })}`;
    return `${text}.${sign('sha256', Buffer.from(text), privateKey).toString('base64url')}`;
  };

  const readForm = async (request: IncomingMessage) => {
    const parts: Buffer[] = [];
    for await (const part of request) parts.push(part as Buffer);
    return new URLSearchParams(Buffer.concat(parts).toString('utf8'));
  };

  const answer = async (request: IncomingMessage): Promise<{ status: number; body?: object; location?: string }> => {
    const url = new URL(request.url ?? '/', origin);
    switch (url.pathname) {
      case '/.well-known/openid-configuration':
        return { status: 200, body: { issuer: origin, authorization_endpoint: `${origin}/authorize`, token_endpoint: `${origin}/token`, jwks_uri: `${origin}/keys` } };
      case '/keys':
        return { status: 200, body: { keys: [{ ...publicKey.export({ format: 'jwk' }), kid: 'test', use: 'sig', alg: 'RS256' }] } };
      case '/authorize': {
        const query = url.searchParams;
        const isRight = query.get('client_id') === options.clientId && query.get('redirect_uri') === `${options.app}/` && query.get('response_type') === 'code' && query.get('code_challenge_method') === 'S256';
        requests.push(isRight ? 'authorize' : 'a wrong authorize');
        if (!isRight) return { status: 400, body: { error: 'invalid_request' } };
        const code = randomBytes(16).toString('hex');
        codes.set(code, { challenge: query.get('code_challenge') ?? '', nonce: query.get('nonce') ?? '' });
        return { status: 302, location: `${options.app}/?${new URLSearchParams({ code, state: query.get('state') ?? '', iss: origin }).toString()}` };
      }
      case '/token': {
        const form = await readForm(request);
        const grant = form.get('grant_type');
        const issued = codes.get(form.get('code') ?? '');
        codes.delete(form.get('code') ?? '');
        const isRight =
          grant === 'authorization_code'
            ? issued !== undefined && createHash('sha256').update(form.get('code_verifier') ?? '').digest('base64url') === issued.challenge
            : grant === 'refresh_token' && refreshTokens.delete(form.get('refresh_token') ?? '');
        requests.push(isRight ? String(grant) : `a wrong ${String(grant)}`);
        if (!isRight) return { status: 400, body: { error: 'invalid_grant' } };
        const next = randomBytes(16).toString('hex');
        refreshTokens.add(next);
        return {
          status: 200,
          body: {
            token_type: 'Bearer',
            access_token: token({ aud: options.audience, scope: options.scope }),
            refresh_token: next,
            expires_in: options.lifetime ?? 3600,
            ...(issued === undefined ? {} : { id_token: token({ aud: options.clientId, nonce: issued.nonce }) }),
          },
        };
      }
      default:
        return { status: 404, body: {} };
    }
  };

  const server = createServer((request, response) => {
    answer(request)
      .then(({ status, body, location }) => {
        response.writeHead(status, {
          'Access-Control-Allow-Origin': options.app,
          'Cache-Control': 'no-store',
          ...(location === undefined ? { 'Content-Type': 'application/json' } : { Location: location }),
        });
        response.end(body === undefined ? undefined : JSON.stringify(body));
      })
      // A page that goes away while it sends a request ends the request, not the test.
      .catch(() => response.destroy());
  });
  await new Promise<void>((resolve, reject) => server.once('error', reject).listen(options.port, '127.0.0.1', resolve));
  return {
    origin,
    requests,
    close: () =>
      new Promise((resolve) => {
        server.close(() => resolve());
        server.closeAllConnections();
      }),
  };
}
