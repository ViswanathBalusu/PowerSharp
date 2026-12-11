// Hash-based routing, written in the repository (FR-AGT-400, FR-AGT-401).
//
// The module has no dependency on Svelte or on a browser global: the browser is reached
// through the small RouterHost interface, so the logic runs under Node.js in unit tests.
//
// Hash format: `#/segment/segment?key=value`. A hash that does not start with `#/` (for
// example the `#token=...` fragment of loopback mode, FR-AGT-413) is not a route: it
// resolves to the root path and is never interpreted here.

/** A parsed location. `path` always starts with `/` and has no trailing slash except the root. */
export interface RouteLocation {
  readonly path: string;
  readonly segments: readonly string[];
  readonly query: Readonly<Record<string, string>>;
}

/** A route definition: `pattern` is a path whose `:name` segments capture a value. */
export interface RouteDefinition<TName extends string = string> {
  readonly name: TName;
  readonly pattern: string;
}

export interface RouteMatch<TName extends string = string> {
  readonly name: TName;
  readonly params: Readonly<Record<string, string>>;
  readonly location: RouteLocation;
}

const ROOT: RouteLocation = Object.freeze({ path: '/', segments: [], query: Object.freeze({}) });

function decode(part: string): string | null {
  try {
    return decodeURIComponent(part);
  } catch {
    return null; // malformed percent-encoding
  }
}

/** Parses a `location.hash` value. Never throws; anything that is not a route gives the root. */
export function parseHash(hash: string): RouteLocation {
  if (!hash.startsWith('#/')) return ROOT;

  const body = hash.slice(1);
  const queryStart = body.indexOf('?');
  const rawPath = queryStart < 0 ? body : body.slice(0, queryStart);
  const rawQuery = queryStart < 0 ? '' : body.slice(queryStart + 1);

  const segments: string[] = [];
  for (const part of rawPath.split('/')) {
    if (part === '') continue;
    const decoded = decode(part);
    if (decoded === null) return ROOT;
    segments.push(decoded);
  }

  const query: Record<string, string> = Object.create(null) as Record<string, string>;
  if (rawQuery !== '') {
    for (const pair of rawQuery.split('&')) {
      if (pair === '') continue;
      const eq = pair.indexOf('=');
      const key = decode((eq < 0 ? pair : pair.slice(0, eq)).replaceAll('+', ' '));
      const value = decode(eq < 0 ? '' : pair.slice(eq + 1).replaceAll('+', ' '));
      if (key === null || value === null || key === '' || key in query) continue; // first wins
      query[key] = value;
    }
  }

  return { path: '/' + segments.map(encodeURIComponent).join('/'), segments, query };
}

/** Builds a hash for the given path segments and query. Inverse of `parseHash`. */
export function formatHash(
  segments: readonly string[],
  query: Readonly<Record<string, string>> = {},
): string {
  const path = '/' + segments.map(encodeURIComponent).join('/');
  const pairs = Object.keys(query)
    .sort()
    .map((key) => `${encodeURIComponent(key)}=${encodeURIComponent(query[key] ?? '')}`);
  return '#' + path + (pairs.length > 0 ? '?' + pairs.join('&') : '');
}

/** Returns the first definition whose pattern matches the location, or null. */
export function matchRoute<TName extends string>(
  definitions: readonly RouteDefinition<TName>[],
  location: RouteLocation,
): RouteMatch<TName> | null {
  for (const definition of definitions) {
    const pattern = definition.pattern.split('/').filter((part) => part !== '');
    if (pattern.length !== location.segments.length) continue;

    const params: Record<string, string> = Object.create(null) as Record<string, string>;
    let matched = true;
    for (let i = 0; i < pattern.length; i++) {
      const expected = pattern[i] as string;
      const actual = location.segments[i] as string;
      if (expected.startsWith(':')) {
        params[expected.slice(1)] = actual;
      } else if (expected !== actual) {
        matched = false;
        break;
      }
    }
    if (matched) return { name: definition.name, params, location };
  }
  return null;
}

/** The part of the browser the router needs; `browserHost` implements it for a window. */
export interface RouterHost {
  getHash(): string;
  setHash(hash: string): void;
  /** Calls `listener` when the hash changes; returns the function that stops listening. */
  subscribe(listener: () => void): () => void;
}

/** The subset of `Window` that `browserHost` uses. */
export interface HashWindow {
  readonly location: { hash: string };
  addEventListener(type: 'hashchange', listener: () => void): void;
  removeEventListener(type: 'hashchange', listener: () => void): void;
}

export function browserHost(win: HashWindow): RouterHost {
  return {
    getHash: () => win.location.hash,
    setHash: (hash) => {
      win.location.hash = hash;
    },
    subscribe: (listener) => {
      win.addEventListener('hashchange', listener);
      return () => win.removeEventListener('hashchange', listener);
    },
  };
}

export interface Router<TName extends string = string> {
  /** The current match, or null when no definition matches (render a "not found" view). */
  current(): RouteMatch<TName> | null;
  /** Navigates by setting the hash; listeners run when the host reports the change. */
  navigate(segments: readonly string[], query?: Readonly<Record<string, string>>): void;
  /** Listens to route changes; the listener is not called for the current route. */
  subscribe(listener: (match: RouteMatch<TName> | null) => void): () => void;
}

export function createRouter<TName extends string>(
  definitions: readonly RouteDefinition<TName>[],
  host: RouterHost,
): Router<TName> {
  const current = (): RouteMatch<TName> | null =>
    matchRoute(definitions, parseHash(host.getHash()));

  return {
    current,
    navigate: (segments, query) => host.setHash(formatHash(segments, query)),
    subscribe: (listener) => host.subscribe(() => listener(current())),
  };
}
