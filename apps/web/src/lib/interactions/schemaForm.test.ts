import { describe, expect, it } from 'vitest';
import approval from '../schemas/approval-response.schema.json';
import outlineReview from '../schemas/outline-review-response.schema.json';
import { validate } from './schema';
import { emptyValues, fieldsOf, readForm } from './schemaForm';

const schema = {
  type: 'object',
  properties: {
    speaker: { type: 'string', title: 'Speaker', maxLength: 10 },
    minutes: { type: 'integer', title: 'Minutes', minimum: 1, maximum: 90 },
    price: { type: 'number' },
    tone: { type: 'string', title: 'Tone', enum: ['Formal', 'Relaxed'] },
    handout: { type: 'boolean', title: 'Handout' },
    day: { type: 'string', format: 'date' },
    at: { type: 'string', format: 'date-time' },
  },
  required: ['speaker', 'tone'],
  additionalProperties: false,
};
const fields = fieldsOf(schema)!;

describe('fieldsOf', () => {
  it('makes a field for each member', () => {
    expect(fields.map(({ name, label, type, required, inputType }) => [name, label, type, required, inputType])).toEqual([
      ['speaker', 'Speaker', 'string', true, 'text'],
      ['minutes', 'Minutes', 'integer', false, 'text'],
      ['price', 'price', 'number', false, 'text'],
      ['tone', 'Tone', 'enum', true, 'text'],
      ['handout', 'Handout', 'boolean', false, 'text'],
      ['day', 'day', 'string', false, 'date'],
      ['at', 'at', 'string', false, 'datetime-local'],
    ]);
  });

  it.each([null, true, {}, { type: 'object', properties: { a: { type: 'object' } } }, { type: 'object', properties: { a: { type: 'array' } } }, { type: 'object', properties: { a: { enum: [1] } } }, outlineReview])(
    'makes no form from a schema that is not flat (%#)',
    (value) => expect(fieldsOf(value)).toBeNull(),
  );
});

describe('readForm', () => {
  it('gives an answer that matches the schema', () => {
    const { payload, errors } = readForm(fields, { speaker: 'Ada', minutes: ' 20 ', price: '1,5', tone: 'Formal', handout: true, day: '2026-12-24', at: '2026-12-24T10:00' });
    expect(errors).toEqual({});
    expect(payload).toMatchObject({ speaker: 'Ada', minutes: 20, price: 1.5, tone: 'Formal', handout: true, day: '2026-12-24' });
    expect(payload['at']).toMatch(/^2026-12-2\dT\d\d:00:00\.000Z$/);
    expect(validate(payload, schema)).toEqual([]);
  });

  it('asks for what is required and leaves out what is empty', () => {
    const { payload, errors } = readForm(fields, emptyValues(fields));
    expect(Object.keys(errors)).toEqual(['speaker', 'tone']);
    expect(payload).toEqual({ handout: false });
  });

  it.each([
    [{ minutes: 'many' }, 'minutes'],
    [{ minutes: '1.5' }, 'minutes'],
    [{ minutes: '0' }, 'minutes'],
    [{ minutes: '91' }, 'minutes'],
    [{ price: '1e999' }, 'price'],
    [{ speaker: 'x'.repeat(11) }, 'speaker'],
  ])('refuses %j', (values, name) => {
    const { errors } = readForm(fields, { ...emptyValues(fields), speaker: 'Ada', tone: 'Formal', ...values });
    expect(Object.keys(errors)).toEqual([name]);
  });
});

describe('validate', () => {
  it.each([
    [{ approved: true }, 0],
    [{ approved: false, comment: 'No' }, 0],
    [{}, 1],
    [{ approved: 'yes' }, 1],
    [{ approved: true, comment: 'x'.repeat(2001) }, 1],
    [{ approved: true, extra: 1 }, 1],
    [null, 1],
  ])('checks an approval %#', (value, count) => expect(validate(value, approval)).toHaveLength(count));

  it('follows references within an outline', () => {
    const answer = (bullet: unknown) => ({ approved: true, editedArgs: { outline: { slides: [{ kind: 'bullets', title: 'A', bullets: [{ text: 'a', items: [{ text: 'b', items: [bullet] }] }] }] } } });
    expect(validate(answer({ text: 'c' }), outlineReview)).toEqual([]);
    expect(validate(answer({ text: 7 }), outlineReview)).toEqual(['/editedArgs/outline/slides/0/bullets/0/items/0/items/0/text: is number and not string']);
    expect(validate({ approved: true, editedArgs: { outline: { slides: [{ kind: 'poem' }] } } }, outlineReview)).toHaveLength(1);
  });
});
