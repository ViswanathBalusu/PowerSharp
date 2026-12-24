import { describe, expect, it } from 'vitest';
import { capital, list, Messages, pickLocale, t, type Catalog } from './t';

const polish: Catalog = { 'strip.hidden': 'Ukryty', 'count.slides': { one: '{count} slajd', few: '{count} slajdy', many: '{count} slajdów', other: '{count} slajdu' } };
const catalogs = { en: {}, pl: polish, he: { 'action.downloadOf': 'הורדה {name}' } satisfies Catalog };

describe('messages', () => {
  it('puts values into a text and writes numbers in the way of the locale', () => {
    expect(t('slide.titled', { number: 3, title: 'Plan {number}' })).toBe('Slide 3: Plan {number}');
    expect(t('count.slides', { count: 1200 })).toBe('1,200 slides');
    expect(new Messages(['en-IN']).t('count.tokens', { count: 1_200_000 })).toBe('12,00,000 tokens');
  });

  it('picks the plural form of the locale', () => {
    expect([0, 1, 2].map((count) => t('count.slides', { count }))).toEqual(['0 slides', '1 slide', '2 slides']);
    const messages = new Messages(['pl-PL'], catalogs);
    expect([1, 3, 5, 1.5].map((count) => messages.t('count.slides', { count }))).toEqual(['1 slajd', '3 slajdy', '5 slajdów', '1,5 slajdu']);
  });

  it('falls back to English for an entry that a catalog does not have, with the plural form of English', () => {
    const messages = new Messages(['pl'], catalogs);
    expect(messages.t('strip.hidden')).toBe('Ukryty');
    expect(messages.t('strip.noTitle')).toBe('No title');
    expect(messages.t('count.findings', { count: 3 })).toBe('3 findings');
  });

  it('shows the key when no catalog has it, and a name that has no value', () => {
    expect(t('nobody.wrote.this' as never)).toBe('nobody.wrote.this');
    expect(t('slide.Number')).toBe('Slide {number}');
  });

  it('gives the text around an element', () => {
    const messages = new Messages(['en']);
    expect(messages.around('failure.code', 'code')).toEqual(['Code ', '']);
    expect(messages.around('compare.beforeOf', 'slide')).toEqual(['', ', before']);
  });

  it('takes the first language that has a catalog, and English without one', () => {
    expect(pickLocale(['de-DE', 'en-GB', 'en'])).toEqual({ locale: 'en-GB', language: 'en' });
    expect(pickLocale(['de-DE', 'not a tag'])).toEqual({ locale: 'en', language: 'en' });
    expect(pickLocale(['de', 'pl-PL'], catalogs)).toEqual({ locale: 'pl-PL', language: 'pl' });
    expect(pickLocale([])).toEqual({ locale: 'en', language: 'en' });
  });

  it('knows the direction, and keeps foreign names in their own order', () => {
    const hebrew = new Messages(['he'], catalogs);
    expect(hebrew.direction).toBe('rtl');
    expect(hebrew.t('action.downloadOf', { name: 'plan.pdf' })).toBe('הורדה \u2068plan.pdf\u2069');
    expect(new Messages(['pl'], catalogs).direction).toBe('ltr');
  });

  it('has two locales for tests', () => {
    const accents = new Messages(['en-XA']);
    expect([accents.direction, accents.t('count.slides', { count: 2 })]).toEqual(['ltr', '2[ šlídéš~~~]']);
    const turned = new Messages(['ar-XB']);
    expect([turned.direction, turned.t('strip.noTitle')]).toEqual(['rtl', '\u202eNo\u202c \u202etitle\u202c']);
  });

  it('makes lists and sentences', () => {
    expect(list(['a', 'b', 'c'])).toBe('a, b, c');
    expect([capital('slide 2'), capital('')]).toEqual(['Slide 2', '']);
  });
});
