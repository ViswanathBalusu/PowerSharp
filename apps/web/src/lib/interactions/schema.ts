// Checks a value against a JSON Schema: the part of JSON Schema that the server uses for its contracts and for the answers to questions. An answer is checked before it is
// sent (T41.10.10); the server checks it again. A keyword that is not known here says nothing, so what only the server knows is left to the server.

import { t } from '../i18n/t';

type Schema = boolean | Record<string, unknown>;

const typeOf = (value: unknown): string => (value === null ? 'null' : Array.isArray(value) ? 'array' : typeof value);

function hasType(value: unknown, type: unknown): boolean {
  if (type === 'integer') return typeof value === 'number' && Number.isInteger(value);
  return typeOf(value) === type;
}

function resolve(root: Schema, ref: string): Schema {
  let target: unknown = root;
  for (const part of ref.replace(/^#\/?/, '').split('/').filter((item) => item !== '')) {
    const key = part.replaceAll('~1', '/').replaceAll('~0', '~');
    target = typeof target === 'object' && target !== null && Object.hasOwn(target, key) ? (target as Record<string, unknown>)[key] : undefined;
  }
  if (typeof target !== 'boolean' && (typeof target !== 'object' || target === null)) throw new Error(`The schema has no ${ref}.`);
  return target as Schema;
}

/** What is wrong with a value, as "pointer: reason". Empty when it matches. */
export function validate(value: unknown, schema: unknown): string[] {
  const root = schema as Schema;
  const errors: string[] = [];

  const check = (item: unknown, rule: Schema, at: string, report: string[]): void => {
    if (typeof rule === 'boolean') {
      if (!rule) report.push(t('schema.at', { at: at || '/', reason: t('schema.nothing') }));
      return;
    }
    const wrong = (reason: string) => void report.push(t('schema.at', { at: at || '/', reason }));
    if (typeof rule['$ref'] === 'string') check(item, resolve(root, rule['$ref']), at, report);
    const { type } = rule;
    if (type !== undefined && !(Array.isArray(type) ? type : [type]).some((name) => hasType(item, name))) {
      wrong(t('schema.type', { is: typeOf(item), wanted: String(type) }));
      return;
    }
    if (Array.isArray(rule['enum']) && !rule['enum'].includes(item)) wrong(t('schema.enum'));
    if ('const' in rule && rule['const'] !== item) wrong(t('schema.const'));
    if (Array.isArray(rule['anyOf'])) {
      const isAny = (rule['anyOf'] as Schema[]).some((option) => {
        const found: string[] = [];
        check(item, option, at, found);
        return found.length === 0;
      });
      if (!isAny) wrong(t('schema.anyOf'));
    }

    const limit = (name: string, size: number, isOver: (size: number, bound: number) => boolean) => {
      const bound = rule[name];
      if (typeof bound === 'number' && isOver(size, bound)) wrong(t('schema.limit', { name, bound }));
    };
    const more = (a: number, b: number) => a > b;
    const less = (a: number, b: number) => a < b;
    if (typeof item === 'string') {
      const { length } = [...item];
      limit('maxLength', length, more);
      limit('minLength', length, less);
      if (typeof rule['pattern'] === 'string' && !new RegExp(rule['pattern'], 'u').test(item)) wrong(t('schema.pattern'));
    } else if (typeof item === 'number') {
      limit('maximum', item, more);
      limit('minimum', item, less);
      limit('exclusiveMinimum', item, (a, b) => a <= b);
      limit('exclusiveMaximum', item, (a, b) => a >= b);
    } else if (Array.isArray(item)) {
      limit('maxItems', item.length, more);
      limit('minItems', item.length, less);
      if (rule['items'] !== undefined) item.forEach((entry, i) => check(entry, rule['items'] as Schema, `${at}/${i}`, report));
    } else if (typeof item === 'object' && item !== null) {
      const members = item as Record<string, unknown>;
      const properties = (rule['properties'] ?? {}) as Record<string, Schema>;
      for (const name of (rule['required'] ?? []) as string[]) if (!Object.hasOwn(members, name)) wrong(t('schema.required', { name }));
      for (const [name, member] of Object.entries(members)) {
        if (Object.hasOwn(properties, name)) check(member, properties[name]!, `${at}/${name}`, report);
        else if (rule['additionalProperties'] !== undefined) check(member, rule['additionalProperties'] as Schema, `${at}/${name}`, report);
      }
    }
  };

  check(value, root, '', errors);
  return errors;
}
