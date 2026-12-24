import type { InputField } from '../api/types';
import { t } from '../i18n/t';

export type FieldType = InputField['type'];

/** A field of a form that is made from a flat schema (FR-AGT-130). */
export interface FormField {
  name: string;
  label: string;
  type: FieldType;
  required: boolean;
  values: string[];
  maxLength: number | null;
  minimum: number | null;
  maximum: number | null;
  /** The kind of input for the format of a string. */
  inputType: 'text' | 'email' | 'url' | 'date' | 'time' | 'datetime-local';
}

const INPUT_TYPES: Record<string, FormField['inputType']> = { email: 'email', uri: 'url', date: 'date', time: 'time', 'date-time': 'datetime-local' };

/** The fields of a schema in their order, or null when it is not flat and no form can be made from it. */
export function fieldsOf(schema: unknown): FormField[] | null {
  if (typeof schema !== 'object' || schema === null) return null;
  const { type, properties, required } = schema as Record<string, unknown>;
  if (type !== 'object' || typeof properties !== 'object' || properties === null) return null;
  const fields: FormField[] = [];
  for (const [name, value] of Object.entries(properties)) {
    if (typeof value !== 'object' || value === null) return null;
    const rule = value as Record<string, unknown>;
    const values = Array.isArray(rule['enum']) ? (rule['enum'] as unknown[]) : null;
    if (values !== null && !values.every((item) => typeof item === 'string')) return null;
    const kind = values !== null ? 'enum' : rule['type'];
    if (kind !== 'enum' && kind !== 'string' && kind !== 'number' && kind !== 'integer' && kind !== 'boolean') return null;
    const number = (key: string) => (typeof rule[key] === 'number' ? rule[key] : null);
    fields.push({
      name,
      label: typeof rule['title'] === 'string' ? rule['title'] : name,
      type: kind,
      required: Array.isArray(required) && required.includes(name),
      values: values ?? [],
      maxLength: number('maxLength'),
      minimum: number('minimum'),
      maximum: number('maximum'),
      inputType: INPUT_TYPES[String(rule['format'])] ?? 'text',
    });
  }
  return fields;
}

export type FormValues = Record<string, string | boolean>;

/** The values of an empty form. */
export function emptyValues(fields: readonly FormField[]): FormValues {
  return Object.fromEntries(fields.map((field) => [field.name, field.type === 'boolean' ? false : '']));
}

/** Makes the answer from what was filled in, with a message for each field that is not right. A field that may be empty and is, is left out. */
export function readForm(fields: readonly FormField[], values: FormValues): { payload: Record<string, unknown>; errors: Record<string, string> } {
  const payload: Record<string, unknown> = {};
  const errors: Record<string, string> = {};
  for (const field of fields) {
    const value = values[field.name] ?? '';
    if (typeof value === 'boolean') {
      payload[field.name] = value;
      continue;
    }
    const text = value.trim();
    if (text === '') {
      if (field.required) errors[field.name] = field.type === 'enum' ? t('form.chooseOne') : t('form.missing');
      continue;
    }
    if (field.type === 'number' || field.type === 'integer') {
      const number = Number(text.replace(',', '.'));
      if (!Number.isFinite(number)) errors[field.name] = t('form.number');
      else if (field.type === 'integer' && !Number.isSafeInteger(number)) errors[field.name] = t('form.integer');
      else if (field.minimum !== null && number < field.minimum) errors[field.name] = t('form.minimum', { minimum: field.minimum });
      else if (field.maximum !== null && number > field.maximum) errors[field.name] = t('form.maximum', { maximum: field.maximum });
      else payload[field.name] = number;
      continue;
    }
    if (field.maxLength !== null && [...value].length > field.maxLength) errors[field.name] = t('form.length', { count: field.maxLength });
    // The server takes a date with a time only with its offset.
    else payload[field.name] = field.inputType === 'datetime-local' ? withOffset(text) : value;
  }
  return { payload, errors };
}

function withOffset(text: string): string {
  const time = new Date(text);
  return Number.isNaN(time.getTime()) ? text : time.toISOString();
}
