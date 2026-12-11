import { describe, expect, it } from 'vitest';
import {
  createRouter,
  formatHash,
  matchRoute,
  parseHash,
  type RouteDefinition,
  type RouterHost,
} from './router';

const routes: readonly RouteDefinition<'home' | 'workspace' | 'thread'>[] = [
  { name: 'home', pattern: '/' },
  { name: 'workspace', pattern: '/w/:workspaceId' },
  { name: 'thread', pattern: '/w/:workspaceId/t/:threadId' },
];

function fakeHost(initial = ''): RouterHost & { fire(): void; hash: string; listeners: number } {
  const listeners = new Set<() => void>();
  const host = {
    hash: initial,
    get listeners() {
      return listeners.size;
    },
    getHash: () => host.hash,
    setHash(hash: string) {
      host.hash = hash;
      host.fire();
    },
    subscribe(listener: () => void) {
      listeners.add(listener);
      return () => void listeners.delete(listener);
    },
    fire() {
      for (const listener of [...listeners]) listener();
    },
  };
  return host;
}

describe('parseHash', () => {
  it('resolves the empty hash, a bare # and #/ to the root', () => {
    for (const hash of ['', '#', '#/', '#//']) {
      const location = parseHash(hash);
      expect(location.path).toBe('/');
      expect(location.segments).toEqual([]);
    }
  });

  it('splits segments and ignores empty ones and a trailing slash', () => {
    expect(parseHash('#/w/abc/').segments).toEqual(['w', 'abc']);
    expect(parseHash('#/w//abc').path).toBe('/w/abc');
  });

  it('decodes segments and keeps an encoded slash inside one segment', () => {
    const location = parseHash('#/w/a%2Fb%20c');
    expect(location.segments).toEqual(['w', 'a/b c']);
    expect(location.path).toBe('/w/a%2Fb%20c');
  });

  it('parses the query, decodes plus as space and keeps the first of a repeated key', () => {
    const location = parseHash('#/w/x?a=1&b=two+words&a=2&flag&=skipped');
    expect(location.query).toEqual({ a: '1', b: 'two words', flag: '' });
  });

  it('does not treat a non-route fragment such as a loopback token as a route', () => {
    const location = parseHash('#token=secret');
    expect(location.path).toBe('/');
    expect(location.query).toEqual({});
  });

  it('gives the root for malformed percent-encoding instead of throwing', () => {
    expect(parseHash('#/w/%E0%A4%A').path).toBe('/');
  });

  it('keeps __proto__ keys as plain data', () => {
    const location = parseHash('#/?__proto__=x');
    expect(Object.getPrototypeOf(location.query)).toBeNull();
    expect(location.query['__proto__']).toBe('x');
  });
});

describe('formatHash', () => {
  it('formats the root', () => {
    expect(formatHash([])).toBe('#/');
  });

  it('encodes segments and sorts the query for a stable result', () => {
    expect(formatHash(['w', 'a/b c'], { z: '1', a: 'x y' })).toBe('#/w/a%2Fb%20c?a=x%20y&z=1');
  });

  it('round-trips through parseHash', () => {
    const hash = formatHash(['w', 'ü ö', '100%'], { q: 'a&b=c' });
    const location = parseHash(hash);
    expect(location.segments).toEqual(['w', 'ü ö', '100%']);
    expect(location.query).toEqual({ q: 'a&b=c' });
    expect(formatHash(location.segments, location.query)).toBe(hash);
  });
});

describe('matchRoute', () => {
  it('matches the root and captures parameters', () => {
    expect(matchRoute(routes, parseHash('#/'))?.name).toBe('home');
    const match = matchRoute(routes, parseHash('#/w/ws-1'));
    expect(match?.name).toBe('workspace');
    expect(match?.params).toEqual({ workspaceId: 'ws-1' });
  });

  it('matches by segment count and literal segments', () => {
    const match = matchRoute(routes, parseHash('#/w/ws-1/t/th-2'));
    expect(match?.name).toBe('thread');
    expect(match?.params).toEqual({ workspaceId: 'ws-1', threadId: 'th-2' });
    expect(matchRoute(routes, parseHash('#/x/ws-1'))).toBeNull();
    expect(matchRoute(routes, parseHash('#/w/ws-1/t'))).toBeNull();
  });

  it('returns null when nothing matches and the first matching definition wins', () => {
    expect(matchRoute(routes, parseHash('#/nope'))).toBeNull();
    const overlapping = [
      { name: 'a', pattern: '/x/:id' },
      { name: 'b', pattern: '/x/fixed' },
    ] as const;
    expect(matchRoute(overlapping, parseHash('#/x/fixed'))?.name).toBe('a');
  });
});

describe('createRouter', () => {
  it('reports the current route from the host hash', () => {
    const router = createRouter(routes, fakeHost('#/w/ws-9'));
    expect(router.current()?.params).toEqual({ workspaceId: 'ws-9' });
  });

  it('navigates through the host and notifies subscribers with the new match', () => {
    const host = fakeHost('');
    const router = createRouter(routes, host);
    const seen: (string | null)[] = [];
    router.subscribe((match) => seen.push(match?.name ?? null));

    router.navigate(['w', 'ws-1'], { tab: 'slides' });
    router.navigate(['unknown']);

    expect(host.hash).toBe('#/unknown');
    expect(seen).toEqual(['workspace', null]);
  });

  it('stops notifying after unsubscribe', () => {
    const host = fakeHost('');
    const router = createRouter(routes, host);
    let calls = 0;
    const stop = router.subscribe(() => calls++);
    host.fire();
    stop();
    host.fire();
    expect(calls).toBe(1);
    expect(host.listeners).toBe(0);
  });
});
