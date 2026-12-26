import { formats } from '../i18n/t';

/** The languages that a translation is offered into. Any other one can be asked for in the conversation. */
const TAGS = [
  'ar', 'bg', 'bn', 'ca', 'cs', 'da', 'de-DE', 'el', 'en-GB', 'en-US', 'es-419', 'es-ES', 'et', 'fi', 'fr-CA', 'fr-FR', 'he', 'hi', 'hr', 'hu', 'id', 'it-IT', 'ja-JP', 'ko-KR', 'lt', 'lv',
  'ms', 'nb-NO', 'nl-NL', 'pl-PL', 'pt-BR', 'pt-PT', 'ro', 'ru', 'sk', 'sl', 'sr', 'sv-SE', 'ta', 'th', 'tr-TR', 'uk', 'ur', 'vi', 'zh-Hans', 'zh-Hant',
];

/** The languages with their names in the language of the app, in the order of the names. */
export function languages(locale = formats): { tag: string; name: string }[] {
  const names = new Intl.DisplayNames(locale, { type: 'language' });
  return TAGS.map((tag) => ({ tag, name: names.of(tag) ?? tag })).sort((a, b) => a.name.localeCompare(b.name, locale));
}
