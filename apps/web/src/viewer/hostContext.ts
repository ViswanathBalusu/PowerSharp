import { isObject, objectsOf, textOf, type Json } from './protocol/messages';

export type Theme = 'light' | 'dark';

/** What the viewer follows of the host (FR-AGT-334). A value that the host does not give is null, and the viewer then has one of its own. */
export interface HostView {
  theme: Theme | null;
  /** The design tokens that the host replaces. */
  tokens: Readonly<Record<string, string>>;
  locale: string | null;
  displayMode: string;
  canGoFullscreen: boolean;
  /** The room that the host gives, in CSS pixels. */
  height: number | null;
  maxHeight: number | null;
  /** The parts of a screen that something covers, such as a notch: top, right, bottom and left. */
  insets: readonly [number, number, number, number];
  toolName: string | null;
}

/** The design tokens of the viewer (../styles/tokens.css) and the style variables of MCP Apps that replace them. */
export const VARIABLES: Readonly<Record<string, string>> = {
  '--color-background-primary': '--surface',
  '--color-background-secondary': '--bg',
  '--color-background-tertiary': '--sunken',
  '--color-background-info': '--accent-soft',
  '--color-background-danger': '--danger-soft',
  '--color-text-primary': '--text',
  '--color-text-secondary': '--muted',
  '--color-text-info': '--accent',
  '--color-text-danger': '--danger',
  '--color-border-primary': '--edge',
  '--color-border-tertiary': '--line',
  '--font-sans': '--font',
  '--font-mono': '--font-code',
  '--font-text-sm-size': '--size-small',
  '--font-text-md-size': '--size-body',
  '--border-radius-md': '--radius',
};

const MOST_LETTERS = 300;

/** A value goes into a custom property, where it cannot become another declaration. One that could load something is not taken. */
const isPlain = (value: string): boolean => value.length > 0 && value.length <= MOST_LETTERS && !/[;{}\\]|url|image|src|attr|\/\*/i.test(value);

const lengthOf = (value: unknown): number | null => (typeof value === 'number' && Number.isFinite(value) && value > 0 ? value : null);

function isLocale(tag: string): boolean {
  try {
    return new Intl.Locale(tag).language !== '';
  } catch {
    return false;
  }
}

/** Puts a change of the context into the one that the viewer has. The host sends only the members that changed. */
export const merge = (context: Json, change: Json): Json => ({ ...context, ...change });

export function readContext(context: Json): HostView {
  const styles = isObject(context['styles']) && isObject(context['styles']['variables']) ? context['styles']['variables'] : {};
  const tokens: Record<string, string> = {};
  for (const [name, token] of Object.entries(VARIABLES)) {
    const value = textOf(styles[name]);
    if (value !== null && isPlain(value)) tokens[token] = value;
  }
  const room = isObject(context['containerDimensions']) ? context['containerDimensions'] : {};
  const covered = isObject(context['safeAreaInsets']) ? context['safeAreaInsets'] : {};
  const inset = (side: string) => lengthOf(covered[side]) ?? 0;
  const modes: unknown = context['availableDisplayModes'];
  const locale = textOf(context['locale']);
  const [tool] = isObject(context['toolInfo']) ? objectsOf([context['toolInfo']['tool']]) : [];
  return {
    theme: context['theme'] === 'light' || context['theme'] === 'dark' ? context['theme'] : null,
    tokens,
    locale: locale !== null && isLocale(locale) ? locale : null,
    displayMode: textOf(context['displayMode']) ?? 'inline',
    canGoFullscreen: Array.isArray(modes) && modes.includes('fullscreen'),
    height: lengthOf(room['height']),
    maxHeight: lengthOf(room['maxHeight']),
    insets: [inset('top'), inset('right'), inset('bottom'), inset('left')],
    toolName: tool === undefined ? null : textOf(tool['name']),
  };
}

/** The part of an element that this module needs, so that a test needs no page. */
export interface Styled {
  dataset: Record<string, string | undefined>;
  style: { setProperty(name: string, value: string): void; removeProperty(name: string): unknown };
}

/** Gives the page the look of the host, and takes back what the host no longer says. */
export function applyLook(root: Styled, view: HostView): void {
  if (view.theme === null) delete root.dataset['theme'];
  else root.dataset['theme'] = view.theme;
  for (const token of new Set(Object.values(VARIABLES))) {
    const value = view.tokens[token];
    if (value === undefined) root.style.removeProperty(token);
    else root.style.setProperty(token, value);
  }
}
