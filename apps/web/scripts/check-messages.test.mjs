// The check of the texts finds what it is for (T41.13.08).
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { check, checkCatalogs, checkFile } from './check-messages.mjs';

const english = { 'a.plain': 'Plain', 'a.named': 'Hello {name}', 'a.count': { one: '{count} slide', other: '{count} slides' } };
const component = (markup, script = '') => `<script lang="ts">\n  import { t } from '../i18n/t';\n${script}\n</script>\n${markup}\n`;
const of = (text, path = 'src/Example.svelte') => checkFile(path, text, english);

test('the app has no text outside of its catalogs', () => assert.deepEqual(check(fileURLToPath(new URL('..', import.meta.url))), []));

test('a component with its texts in the catalog is fine', () => {
  assert.deepEqual(of(component("<p class=\"hint\">{t('a.plain')} · 12</p><img alt=\"\" src=\"x\" style:width=\"{1}px\" /><b title={t('a.named', { name: 'x' })}>{t('a.count', { count: 2 })}</b>")), []);
  assert.deepEqual(of(component('', "  const kind = event.key === 'Escape' ? 'topLevel' : 'all';\n  throw new Error('This is for people who write the app.');")), []);
});

for (const [what, markup] of [
  ['text in the markup', '<p>Try again</p>'],
  ['one word in the markup', '<p>{count} slides</p>'],
  ['the text of an attribute', '<button aria-label="Close"></button>'],
  ['text beside a value in an attribute', '<button aria-label="Remove {name}"></button>'],
  ['the text of a property', '<Dialog title="Export"></Dialog>'],
  ['a word that an expression shows', "<p>{isOpen ? 'Open' : t('a.plain')}</p>"],
  ['a word in an attribute with an expression', "<p title={isOpen ? 'open' : null}></p>"],
]) {
  test(`${what} is found`, () => assert.equal(of(component(markup)).length, 1));
}

for (const [what, code] of [
  ['an announcement', "announcer.say('Undone.');"],
  ['a notice', "notices.add('Failed', error);"],
  ['the message of a failure', "throw new ApiError('Gone', { code: 'X' });"],
  ['a hint', "throw new ApiError(t('a.plain'), { hint: 'Try it again later.' });"],
  ['a sentence with a value', 'export const words = (n: number) => `about ${n} slides are left`;'],
]) {
  test(`${what} in a module is found`, () => assert.equal(of(`import { t } from './t';\n${code}\n`, 'src/example.ts').length, 1));
}

test('a versioned request to the agent is for a model and not for the page', () => {
  const code = "export const request = 'Fix the finding on this slide.';\n";
  assert.equal(of(code, 'src/lib/lint/fixRequests.v1.ts').length, 0);
  assert.equal(of(code, 'src/lib/lint/fixRequests.ts').length, 1);
});

test('keys and values have to be those of an entry', () => {
  assert.match(of(component("{t('a.other')}"))[0], /no entry "a\.other"/);
  assert.match(of(component("{t('a.named')}"))[0], /takes \{name\} and gets \{\}/);
  assert.match(of(component("{t('a.plain', { name: 'x' })}"))[0], /takes \{\} and gets \{name\}/);
  assert.match(of(component('{t(`a.${kind}`)}'))[0], /put together/);
  assert.deepEqual(of(component("{t(isOne ? 'a.plain' : 'a.named', values)}")), []);
});

test('a side of the screen is found in a style', () => {
  assert.equal(of('<p></p>\n<style>\n  p { margin-left: 1rem; text-align: left; width: 2rem; }\n</style>').length, 3);
  assert.deepEqual(of('<p></p>\n<style>\n  p { margin-inline-start: 1rem; text-align: start; inline-size: 2rem; border-radius: 2px; }\n</style>'), []);
});

test('catalogs have the same keys, the same values and all plural forms', () => {
  const used = new Set(Object.keys(english));
  const german = { 'a.plain': 'Schlicht', 'a.named': 'Hallo {name}', 'a.count': { one: '{count} Folie', other: '{count} Folien' } };
  assert.deepEqual(checkCatalogs({ en: english, de: german }, used), []);
  assert.match(checkCatalogs({ en: english }, new Set(['a.plain', 'a.named']))[0], /nothing uses "a\.count"/);
  assert.match(checkCatalogs({ en: english, de: { ...german, 'a.named': 'Hallo' } }, used)[0], /other values/);
  assert.match(checkCatalogs({ en: english, de: { ...german, 'b.new': 'x' } }, used).join('\n'), /b\.new" is not in the English/);
  const { 'a.plain': _, ...less } = german;
  assert.match(checkCatalogs({ en: english, de: less }, used)[0], /"a\.plain" is missing/);
  assert.match(checkCatalogs({ en: english, pl: german }, used)[0], /plural forms/);
});
