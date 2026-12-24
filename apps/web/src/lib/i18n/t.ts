// The words of the app (FR-AGT-421). Every text that a person reads comes from a catalog, and every number and time is written in the way of the same locale. English is the
// one catalog that ships; another one is a file messages.<language>.json with the same keys, named in CATALOGS. scripts/check-messages.mjs finds text that is not in a
// catalog, keys that no catalog has and catalogs that differ.
import en from './messages.en.json';
import { pseudo } from './pseudo';

export type MessageKey = keyof typeof en;
/** A text, or one for each plural category of the locale. The number `count` picks the category. */
export type Message = string | Partial<Record<Intl.LDMLPluralRule, string>>;
export type Catalog = Partial<Record<MessageKey, Message>>;
export type Params = Readonly<Record<string, string | number>>;

const CATALOGS: Readonly<Record<string, Catalog>> = { en };

const RIGHT_TO_LEFT = new Set(['ar', 'ckb', 'dv', 'fa', 'he', 'ps', 'sd', 'ug', 'ur', 'yi']);

/** What the languages of a browser lead to: the first one that has a catalog, with its region, and English otherwise. */
export function pickLocale(languages: readonly string[], catalogs: Readonly<Record<string, unknown>> = CATALOGS): { locale: string; language: string } {
  for (const tag of languages) {
    try {
      const locale = new Intl.Locale(tag);
      if (Object.hasOwn(catalogs, locale.language) || pseudo(tag) !== null) return { locale: locale.toString(), language: locale.language };
    } catch {
      // Not the tag of a language.
    }
  }
  return { locale: 'en', language: 'en' };
}

export class Messages {
  readonly locale: string;
  readonly direction: 'ltr' | 'rtl';
  private readonly catalog: Catalog;
  private readonly change: ((text: string) => string) | null;
  private readonly plurals: Intl.PluralRules;
  private readonly numbers: Intl.NumberFormat;

  constructor(languages: readonly string[], catalogs: Readonly<Record<string, Catalog>> = CATALOGS) {
    const { locale, language } = pickLocale(languages, catalogs);
    this.locale = locale;
    this.direction = RIGHT_TO_LEFT.has(language) ? 'rtl' : 'ltr';
    this.change = pseudo(locale);
    // The two pseudo-locales are changed English, so they count as English does.
    const formats = this.change === null ? locale : 'en';
    this.catalog = this.change === null ? (catalogs[language] ?? {}) : {};
    this.plurals = new Intl.PluralRules(formats);
    this.numbers = new Intl.NumberFormat(formats);
    this.formats = formats;
  }

  /** The locale of numbers, times and lists. */
  readonly formats: string;

  /** The text of a key, with values for its `{names}`. A text that the catalog of the locale does not have is the English one. */
  t = (key: MessageKey, params: Params = {}): string => this.template(key, params).replace(/\{(\w+)\}/g, (whole, name: string) => this.value(params, name) ?? whole);

  /** The text before and after one of the `{names}`, for a text with an element in the middle, such as a name in bold. */
  around = (key: MessageKey, name: string, params: Params = {}): [before: string, after: string] => {
    const [before = '', ...after] = this.template(key, params).split(`{${name}}`);
    const fill = (text: string) => text.replace(/\{(\w+)\}/g, (whole, other: string) => this.value(params, other) ?? whole);
    return [fill(before), fill(after.join(`{${name}}`))];
  };

  private template(key: MessageKey, params: Params): string {
    const own = this.catalog[key];
    const message: Message | undefined = own ?? (en as Catalog)[key];
    if (message === undefined) return key;
    // A text that falls back to English takes its form in English too.
    const rules = own === undefined && this.change === null ? ENGLISH : this.plurals;
    const text = typeof message === 'string' ? message : (message[rules.select(Number(params['count'] ?? 0))] ?? message.other ?? key);
    return this.change === null ? text : text.split(/(\{\w+\})/).map((part, i) => (i % 2 === 1 ? part : this.change!(part))).join('');
  }

  private value(params: Params, name: string): string | null {
    const value = params[name];
    if (value === undefined) return null;
    if (typeof value === 'number') return this.numbers.format(value);
    // In a text from right to left, a name of a file or a deck in another script keeps its own order, and does not move what stands beside it.
    return this.direction === 'rtl' ? `\u2068${value}\u2069` : value;
  }
}

const ENGLISH = new Intl.PluralRules('en');

/** The words of this page. Unit tests have no page, and get English. */
export const messages = new Messages(typeof document === 'undefined' ? ['en'] : navigator.languages);
export const { t, around, locale, formats, direction } = messages;

/** Several things in a row, such as "a, b, c". */
export const list = (items: readonly string[]): string => new Intl.ListFormat(formats, { type: 'unit' }).format(items);

/** The text with a capital at its beginning. */
export const capital = (text: string): string => text.slice(0, 1).toLocaleUpperCase(formats) + text.slice(1);

/** Tells the page its language and its direction. */
export function setLanguage(root: HTMLElement): void {
  root.lang = locale;
  root.dir = direction;
}
