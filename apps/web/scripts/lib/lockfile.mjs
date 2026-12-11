// Shared helpers for the npm policy checks (T41.09.02): reading package-lock.json (lockfile
// version 3) and computing the resolved production and development closures. Node.js built-ins
// only (FR-PLT-081, spec 02 section 2.4).
import { readFileSync } from 'node:fs';

export function readJson(path) {
  return JSON.parse(readFileSync(path, 'utf8'));
}

/** The package name of a lock key such as `node_modules/a/node_modules/@s/b`. */
export function nameOfKey(key) {
  const marker = 'node_modules/';
  const at = key.lastIndexOf(marker);
  return at < 0 ? key : key.slice(at + marker.length);
}

/**
 * Finds the lock key that Node resolution picks for `dep` required from the package at `fromKey`
 * ('' is the project root): the nearest enclosing node_modules folder that has it.
 */
export function resolveKey(packages, fromKey, dep) {
  let base = fromKey;
  for (;;) {
    const candidate = base === '' ? `node_modules/${dep}` : `${base}/node_modules/${dep}`;
    if (Object.hasOwn(packages, candidate)) return candidate;
    if (base === '') return undefined;
    const at = base.lastIndexOf('/node_modules/');
    base = at < 0 ? '' : base.slice(0, at);
  }
}

/**
 * Walks the dependency edges of the lock file from the project root.
 * `kind` is 'production' (the root `dependencies` only) or 'all' (also `devDependencies`).
 * Returns the set of reached lock keys and the required dependencies that the lock lacks.
 */
export function closureFrom(lock, kind) {
  const packages = lock.packages ?? {};
  const reached = new Set();
  const unresolved = [];
  const queue = [];

  const visit = (fromKey, entry, includeDev) => {
    const required = new Set(Object.keys(entry.dependencies ?? {}));
    if (includeDev) for (const name of Object.keys(entry.devDependencies ?? {})) required.add(name);
    // Optional and peer dependencies are installed when the lock records them; a missing one
    // (another platform, an optional peer) is not an error.
    const all = new Set([
      ...required,
      ...Object.keys(entry.optionalDependencies ?? {}),
      ...Object.keys(entry.peerDependencies ?? {}),
    ]);
    for (const dep of all) {
      const key = resolveKey(packages, fromKey, dep);
      if (key === undefined) {
        if (required.has(dep)) {
          unresolved.push({ from: fromKey === '' ? '(root)' : fromKey, dependency: dep });
        }
        continue;
      }
      if (!reached.has(key)) {
        reached.add(key);
        queue.push(key);
      }
    }
  };

  visit('', packages[''] ?? {}, kind === 'all');
  while (queue.length > 0) {
    const key = queue.pop();
    visit(key, packages[key], false);
  }
  return { reached, unresolved };
}

/** Production closure, development-only packages and any lock entry no root reaches. */
export function computeClosures(lock) {
  const packages = lock.packages ?? {};
  const production = closureFrom(lock, 'production');
  const everything = closureFrom(lock, 'all');
  const development = new Set();
  const orphans = [];
  for (const key of Object.keys(packages)) {
    if (key === '') continue;
    if (production.reached.has(key)) continue;
    if (everything.reached.has(key)) development.add(key);
    else orphans.push(key);
  }
  return {
    production: production.reached,
    development,
    orphans,
    // The production walk is a subset of the full one, so the full walk reports every gap.
    unresolved: everything.unresolved,
  };
}
