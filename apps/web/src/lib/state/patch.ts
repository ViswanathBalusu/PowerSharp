// JSON Patch (RFC 6902) with the three operations that the server sends (spec 41 section 6.3). The document is not changed: the parts on the way to a change are copied
// and all others are shared, so a component whose part is the same object has nothing to do.

export type PatchOperation = { op: 'add' | 'replace'; path: string; value: unknown } | { op: 'remove'; path: string };

type Container = unknown[] | Record<string, unknown>;

/** A patch that does not fit its document. */
export class PatchError extends Error {}

function parsePointer(path: string): string[] {
  if (!path.startsWith('/')) throw new PatchError('A path begins with a slash.');
  return path
    .slice(1)
    .split('/')
    .map((part) => part.replaceAll('~1', '/').replaceAll('~0', '~'));
}

function indexOf(key: string, limit: number): number {
  const index = /^(0|[1-9]\d*)$/.test(key) ? Number(key) : -1;
  if (index < 0 || index >= limit) throw new PatchError('An index is outside of its array.');
  return index;
}

function change(target: unknown, keys: string[], depth: number, operation: PatchOperation): Container {
  if (typeof target !== 'object' || target === null) throw new PatchError('A path leads through a value that has no members.');
  const key = keys[depth] ?? '';
  const isLast = depth === keys.length - 1;
  if (Array.isArray(target)) {
    const copy = [...(target as unknown[])];
    if (!isLast) {
      const index = indexOf(key, copy.length);
      copy[index] = change(copy[index], keys, depth + 1, operation);
    } else if (operation.op === 'add') {
      copy.splice(key === '-' ? copy.length : indexOf(key, copy.length + 1), 0, operation.value);
    } else if (operation.op === 'replace') {
      copy[indexOf(key, copy.length)] = operation.value;
    } else {
      copy.splice(indexOf(key, copy.length), 1);
    }
    return copy;
  }

  const copy = { ...(target as Record<string, unknown>) };
  // Spreading makes own members only, so a name such as __proto__ is never there and is refused like any other unknown one, except in an add.
  const exists = Object.hasOwn(copy, key);
  if (key === '__proto__' || (!exists && !(isLast && operation.op === 'add'))) throw new PatchError('A path names a member that is not there.');
  if (!isLast) copy[key] = change(copy[key], keys, depth + 1, operation);
  else if (operation.op === 'remove') delete copy[key];
  else copy[key] = operation.value;
  return copy;
}

/** Applies all operations, or throws and changes nothing. */
export function applyPatch<T extends object>(document: T, patch: readonly PatchOperation[]): T {
  let result: object = document;
  for (const operation of patch) {
    if (operation.op !== 'add' && operation.op !== 'replace' && operation.op !== 'remove') throw new PatchError('The operation is not one that the server sends.');
    result = change(result, parsePointer(operation.path), 0, operation);
  }
  return result as T;
}

/** The number of the state that a patch leads to. Every patch of the server begins with it. */
export function sequenceOf(patch: readonly PatchOperation[]): number | null {
  const first = patch[0];
  return first?.op === 'replace' && first.path === '/seq' && typeof first.value === 'number' ? first.value : null;
}
