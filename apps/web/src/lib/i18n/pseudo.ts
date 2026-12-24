// The two pseudo-locales that Unicode CLDR reserves for tests. A browser that asks for one of them gets the English texts changed: `en-XA` has accents, a third more length and
// brackets around each text, so that text without a catalog and text that is cut off are seen; `ar-XB` runs from right to left, as Arabic and Hebrew do.
const ACCENTS = new Map([...'aeiouyncszAEIOUYNCSZ'].map((letter, i) => [letter, [...'áéíóúýñçšžÁÉÍÓÚÝÑÇŠŽ'][i]!]));

function accented(text: string): string {
  if (!/\p{L}/u.test(text)) return text;
  // In words of a usual length, so that a line can break in it as in a real language.
  const more = '~'.repeat(Math.ceil(text.length / 3)).replace(/~{8}(?=~)/g, '$& ');
  return `[${[...text].map((letter) => ACCENTS.get(letter) ?? letter).join('')}${more}]`;
}

/** Each word in the opposite order, which leaves the letters and the white space as they are. */
const turned = (text: string): string => text.replace(/\p{L}[\p{L}\p{M}\p{N}'’-]*/gu, (word) => `\u202e${word}\u202c`);

/** How a pseudo-locale changes a text, or null for a real locale. */
export function pseudo(locale: string): ((text: string) => string) | null {
  switch (locale.toLowerCase()) {
    case 'en-xa':
      return accented;
    case 'ar-xb':
      return turned;
    default:
      return null;
  }
}
