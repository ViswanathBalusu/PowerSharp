import { expect, it } from 'vitest';
import { handOver, takeOver } from './handover';
import { languages } from './languages';

it('gives a request that waits for a deck once, and to that deck only', () => {
  handOver('a', 'Translate');
  expect(takeOver('b')).toBeNull();
  expect(takeOver('a')).toBe('Translate');
  expect(takeOver('a')).toBeNull();
});

it('names each language once, in the order of the names', () => {
  const list = languages('en');
  expect(new Set(list.map(({ name }) => name)).size).toBe(list.length);
  expect(list.map(({ name }) => name)).toEqual(list.map(({ name }) => name).toSorted((a, b) => a.localeCompare(b, 'en')));
  expect(list).toContainEqual({ tag: 'pt-BR', name: 'Brazilian Portuguese' });
  for (const { tag } of list) expect(Intl.getCanonicalLocales(tag)).toEqual([tag]);
});
