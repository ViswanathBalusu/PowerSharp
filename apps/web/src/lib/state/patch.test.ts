import { describe, expect, it } from 'vitest';
import { recordings } from '../testing/recordings';
import { applyPatch, PatchError, sequenceOf, type PatchOperation } from './patch';

describe('applyPatch', () => {
  it('leads through the golden patches of the server to its golden states', () => {
    let patches = 0;
    let compared = 0;
    for (const [name, segments] of recordings) {
      for (const segment of segments) {
        let state: { seq: number } | null = null;
        let isPatched = false;
        for (const event of segment) {
          if (event.type === 'STATE_SNAPSHOT') {
            const snapshot = event['snapshot'] as { seq: number };
            if (isPatched && state?.seq === snapshot.seq) {
              expect(state, name).toEqual(snapshot);
              compared++;
            }
            state = snapshot;
            isPatched = false;
          } else if (event.type === 'STATE_DELTA' && state !== null) {
            const patch = event['delta'] as PatchOperation[];
            expect(sequenceOf(patch), name).toBe(state.seq + 1);
            state = applyPatch(state, patch);
            isPatched = true;
            patches++;
          }
        }
      }
    }
    expect(patches).toBeGreaterThan(50);
    expect(compared).toBeGreaterThan(4);
  });

  const document = { seq: 1, list: ['a', 'b'], deep: { 'a/b': 1, 'c~d': 2 }, other: { x: 1 } };

  it.each<[string, PatchOperation, unknown]>([
    ['adds at the end', { op: 'add', path: '/list/-', value: 'c' }, { ...document, list: ['a', 'b', 'c'] }],
    ['adds in the middle', { op: 'add', path: '/list/1', value: 'c' }, { ...document, list: ['a', 'c', 'b'] }],
    ['adds a member', { op: 'add', path: '/new', value: null }, { ...document, new: null }],
    ['removes an item', { op: 'remove', path: '/list/0' }, { ...document, list: ['b'] }],
    ['replaces behind escapes', { op: 'replace', path: '/deep/a~1b', value: 9 }, { ...document, deep: { 'a/b': 9, 'c~d': 2 } }],
    ['removes behind escapes', { op: 'remove', path: '/deep/c~0d' }, { ...document, deep: { 'a/b': 1 } }],
  ])('%s', (_, operation, expected) => {
    const before = structuredClone(document);
    expect(applyPatch(document, [operation])).toEqual(expected);
    expect(document).toEqual(before);
  });

  it('shares what does not change', () => {
    expect(applyPatch(document, [{ op: 'replace', path: '/seq', value: 2 }]).other).toBe(document.other);
  });

  it.each([
    ['/list/2', 'replace'],
    ['/list/01', 'replace'],
    ['/list/-', 'replace'],
    ['/missing', 'replace'],
    ['/missing/x', 'add'],
    ['/seq/x', 'add'],
    ['/__proto__/polluted', 'add'],
    ['/__proto__', 'add'],
    ['', 'replace'],
    ['/seq', 'test'],
  ])('refuses %s (%s)', (path, op) => {
    expect(() => applyPatch(document, [{ op, path, value: 1 } as PatchOperation])).toThrow(PatchError);
    expect(({} as Record<string, unknown>)['polluted']).toBeUndefined();
  });
});
