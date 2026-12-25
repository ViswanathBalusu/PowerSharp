// Text and direction check for apps/web (T41.13.08; FR-AGT-421). All text that a person reads comes from the catalogs in src/lib/i18n, so this check fails for
//   - a text between the tags of a component, and in an attribute or a property that is shown or read aloud,
//   - a text in the code of a component or a module that ends up on the page: a message of an ApiError, a notice, an announcement, or any other string that reads as a sentence,
//   - a key that the English catalog does not have, an entry that nothing uses, and values that do not fit the {names} of an entry,
//   - a catalog of another language with other keys or other {names} than the English one,
//   - a CSS property or value that names a side of the screen instead of a side of the text.
// It uses the parser of Svelte, which is there anyway.
//
// Usage: node scripts/check-messages.mjs [--dir <project>]
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { parse } from 'svelte/compiler';

const CATALOGS = 'src/lib/i18n';
/** Attributes and properties of components that people see or hear. */
const SHOWN = new Set(['alt', 'title', 'placeholder', 'label', 'what', 'invitation', 'aria-label', 'aria-description', 'aria-placeholder', 'aria-roledescription', 'aria-valuetext']);
/** What takes a key and values. */
const LOOKUPS = new Map([['t', 1], ['around', 2]]);
/** What shows or says its arguments. */
const SINKS = new Set(['say', 'stream', 'add', 'ApiError', 'failed']);
/** Errors for the people who write this app. */
const INTERNAL = /^(Error|TypeError|RangeError|PatchError|HostError|DOMException)$/;
/** Files with positions on a slide, which has no direction of writing. */
const PLACES_ON_A_SLIDE = new Set(['src/lib/canvas/SelectionOverlay.svelte', 'src/lib/edits/TransformHandles.svelte']);

/** Versioned requests to the agent. A model reads them, and they are the same in every language (FR-AGT-431, FR-AGT-436). */
const FOR_THE_MODEL = /Requests\.v\d+\.ts$/;

/** Words of protocols that nobody reads. */
const PROTOCOL = new Set(['Method not found', 'noopener noreferrer', "attachment; filename*=UTF-8''…"]);

const LETTERS = /\p{L}/u;
const SENTENCE = /\p{L}{2,}[,;:]? \p{L}{2,}|^\p{Lu}\p{Ll}+[.!?…]$/u;
const SIDES = /^(margin|padding|border)-(left|right|top|bottom)(-|$)|^(left|right|top|bottom|width|height|min-width|max-width|min-height|max-height)$|^border-(top|bottom)-(left|right)-radius$/;

const namesOf = (message) => new Set([...(typeof message === 'string' ? message : Object.values(message).join(' ')).matchAll(/\{(\w+)\}/g)].map((match) => match[1]));
const same = (a, b) => a.size === b.size && [...a].every((item) => b.has(item));

function* children(node) {
  for (const [key, value] of Object.entries(node)) {
    if (key === 'parent' || key === 'loc' || key === 'metadata') continue;
    for (const item of Array.isArray(value) ? value : [value]) if (typeof item === 'object' && item !== null && typeof item.type === 'string') yield [key, item];
  }
}

const callee = (node) => (node.callee?.type === 'Identifier' ? node.callee.name : node.callee?.type === 'MemberExpression' && !node.callee.computed ? node.callee.property.name : null);

/** The strings that an expression can have as its value. */
function* results(node) {
  switch (node?.type) {
    case 'Literal':
      if (typeof node.value === 'string') yield [node, node.value];
      break;
    case 'TemplateLiteral':
      yield [node, node.quasis.map((part) => part.value.cooked).join('')];
      for (const item of node.expressions) yield* results(item);
      break;
    case 'ConditionalExpression':
      yield* results(node.consequent);
      yield* results(node.alternate);
      break;
    case 'LogicalExpression':
      yield* results(node.left);
      yield* results(node.right);
      break;
    case 'BinaryExpression':
      if (node.operator === '+') {
        yield* results(node.left);
        yield* results(node.right);
      }
      break;
    case 'TSAsExpression':
    case 'TSSatisfiesExpression':
    case 'TSNonNullExpression':
      yield* results(node.expression);
      break;
  }
}

/** The findings of one file. `used` collects the strings that may be keys. */
export function checkFile(path, text, english, used = new Set()) {
  const found = [];
  const isComponent = path.endsWith('.svelte');
  // A module is the script of a component without markup.
  const prefix = isComponent ? '' : '<script lang="ts">';
  const source = isComponent ? text : `${prefix}${text}\n</script>`;
  const report = (node, what) => {
    const line = source.slice(0, node.start).split('\n').length;
    found.push(`${path}:${line}: ${what}`);
  };
  const short = (value) => `"${value.trim().replace(/\s+/g, ' ').slice(0, 60)}"`;
  const reported = new Set();
  const literal = (node, value, why) => {
    if (FOR_THE_MODEL.test(path) || !LETTERS.test(value) || Object.hasOwn(english, value) || PROTOCOL.has(value) || reported.has(node)) return;
    reported.add(node);
    report(node, `${short(value)} ${why}`);
  };

  const attribute = (node) => {
    if (!SHOWN.has(node.name)) return;
    for (const part of Array.isArray(node.value) ? node.value : [node.value]) {
      if (part.type === 'Text') literal(part, part.data, `is the text of ${node.name} and belongs into the catalog`);
      else if (part.type === 'ExpressionTag') for (const [item, value] of results(part.expression)) literal(item, value, `is the text of ${node.name} and belongs into the catalog`);
    }
  };

  const lookup = (node, name) => {
    const [first] = node.arguments;
    const values = node.arguments[LOOKUPS.get(name)];
    for (const [item, key] of results(first)) {
      if (item.type === 'TemplateLiteral') {
        report(item, 'a key is put together, so nobody can find it');
        continue;
      }
      if (!Object.hasOwn(english, key)) {
        report(item, `the catalog has no entry ${short(key)}`);
        continue;
      }
      if (first.type !== 'Literal' || (values !== undefined && (values.type !== 'ObjectExpression' || values.properties.some((property) => property.type !== 'Property')))) continue;
      const given = new Set((values?.properties ?? []).map((property) => property.key.name ?? property.key.value));
      if (name === 'around' && node.arguments[1]?.type === 'Literal') given.add(node.arguments[1].value);
      // A plural picks its form by the count, whether the text has it or not.
      const wanted = namesOf(english[key]);
      if (typeof english[key] !== 'string') wanted.add('count');
      if (!same(given, wanted)) report(item, `the entry ${short(key)} takes {${[...wanted].join(', ')}} and gets {${[...given].join(', ')}}`);
    }
  };

  const walk = (node, parent) => {
    switch (node.type) {
      case 'Text':
        if (parent.type === 'Fragment') literal(node, node.data, 'is text in the markup and belongs into the catalog');
        return;
      case 'Attribute':
        attribute(node);
        break;
      case 'ExpressionTag':
        if (parent.type === 'Fragment') for (const [item, value] of results(node.expression)) literal(item, value, 'is shown and belongs into the catalog');
        break;
      case 'CallExpression':
      case 'NewExpression': {
        const name = callee(node);
        if (LOOKUPS.has(name) && node.callee.type === 'Identifier') lookup(node, name);
        if (INTERNAL.test(name)) return;
        if (SINKS.has(name)) {
          for (const argument of node.arguments) for (const [item, value] of results(argument)) if (/^\p{Lu}/u.test(value) || SENTENCE.test(value)) literal(item, value, 'is said or shown and belongs into the catalog');
        }
        // The names of elements for the DOM are no text.
        if (/^(querySelector(All)?|closest|matches|matchMedia)$/.test(name ?? '')) return;
        break;
      }
      case 'Literal':
        if (typeof node.value === 'string') {
          used.add(node.value);
          if (SENTENCE.test(node.value)) literal(node, node.value, 'reads as a sentence and belongs into the catalog');
        }
        break;
      case 'TemplateLiteral': {
        const value = node.quasis.map((part) => part.value.cooked).join('\u0000');
        if (SENTENCE.test(value)) literal(node, value.replaceAll('\u0000', '…'), 'reads as a sentence and belongs into the catalog');
        break;
      }
      case 'ImportDeclaration':
      case 'Comment':
        return;
      case 'Declaration':
        if (!PLACES_ON_A_SLIDE.has(path) && (SIDES.test(node.property) || (/^(text-align|float|clear)$/.test(node.property) && /\b(left|right)\b/.test(node.value)))) report(node, `${node.property}: ${node.value} names a side of the screen; use the logical property`);
        return;
    }
    for (const [, child] of children(node)) walk(child, node);
  };

  const { fragment, instance, module, css } = parse(source, { modern: true, filename: path });
  for (const part of [module, instance, fragment, css]) if (part !== null && part !== undefined) walk(part, { type: 'Root' });
  return found;
}

/** The findings of the catalogs, and of entries that no file uses. */
export function checkCatalogs(catalogs, used) {
  const { en: english, ...others } = catalogs;
  const found = [];
  for (const key of Object.keys(english)) if (!used.has(key)) found.push(`messages.en.json: nothing uses "${key}"`);
  for (const [language, catalog] of Object.entries({ en: english, ...others })) {
    const categories = new Intl.PluralRules(language).resolvedOptions().pluralCategories;
    for (const [key, message] of Object.entries(catalog)) {
      const at = `messages.${language}.json: "${key}"`;
      if (!Object.hasOwn(english, key)) found.push(`${at} is not in the English catalog`);
      else if (typeof message !== typeof english[key]) found.push(`${at} has another form than the English entry`);
      else if (!same(namesOf(message), namesOf(english[key]))) found.push(`${at} has other values than the English entry`);
      if (typeof message !== 'string' && categories.some((category) => typeof message[category] !== 'string')) found.push(`${at} needs the plural forms ${categories.join(', ')}`);
    }
    for (const key of Object.keys(english)) if (!Object.hasOwn(catalog, key)) found.push(`messages.${language}.json: "${key}" is missing`);
  }
  return found;
}

function* filesIn(directory) {
  for (const entry of readdirSync(directory, { withFileTypes: true })) {
    const path = join(directory, entry.name);
    if (entry.isDirectory()) yield* filesIn(path);
    else yield path;
  }
}

export function check(project) {
  const catalogs = {};
  for (const name of readdirSync(join(project, CATALOGS))) {
    const language = /^messages\.([\w-]+)\.json$/.exec(name)?.[1];
    if (language !== undefined) catalogs[language] = JSON.parse(readFileSync(join(project, CATALOGS, name), 'utf8'));
  }
  if (catalogs.en === undefined) return ['There is no English catalog.'];
  const used = new Set();
  const found = [];
  for (const file of filesIn(join(project, 'src'))) {
    const path = relative(project, file).replaceAll('\\', '/');
    if (!/\.(svelte|ts)$/.test(path) || /\.test\.ts$|^src\/lib\/testing\//.test(path)) continue;
    found.push(...checkFile(path, readFileSync(file, 'utf8'), catalogs.en, used));
  }
  return [...found, ...checkCatalogs(catalogs, used)];
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  const at = process.argv.indexOf('--dir');
  const found = check(resolve(at < 0 ? fileURLToPath(new URL('..', import.meta.url)) : process.argv[at + 1]));
  for (const line of found) console.error(line);
  console.log(found.length === 0 ? 'Every text comes from the catalogs.' : `${found.length} findings.`);
  if (found.length > 0) process.exitCode = 1;
}
