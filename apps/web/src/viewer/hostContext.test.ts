import { describe, expect, it } from 'vitest';
import tokensCss from '../styles/tokens.css?raw';
import { applyLook, merge, readContext, VARIABLES, type Styled } from './hostContext';
import { ViewerSession } from './session.svelte';
import { ScriptedHost } from './testing/scriptedHost';
import themeCss from './theme.css?raw';

function page() {
  const values = new Map<string, string>();
  const root: Styled = { dataset: {}, style: { setProperty: (name, value) => void values.set(name, value), removeProperty: (name) => values.delete(name) } };
  return { root, values };
}

const everything = {
  theme: 'dark',
  styles: { variables: { '--color-background-primary': 'light-dark(#fff, #111)', '--font-sans': 'Inter, sans-serif', '--color-of-nobody': 'red' } },
  locale: 'de-CH',
  displayMode: 'fullscreen',
  availableDisplayModes: ['inline', 'fullscreen'],
  containerDimensions: { width: 700, maxHeight: 480 },
  safeAreaInsets: { top: 10, right: 0, bottom: 20, left: 0 },
  toolInfo: { id: 1, tool: { name: 'render_slide' } },
};

describe('the context of the host', () => {
  it('is taken when it is there', () => {
    expect(readContext(everything)).toEqual({
      theme: 'dark',
      tokens: { '--surface': 'light-dark(#fff, #111)', '--font': 'Inter, sans-serif' },
      locale: 'de-CH',
      displayMode: 'fullscreen',
      canGoFullscreen: true,
      height: null,
      maxHeight: 480,
      insets: [10, 0, 20, 0],
      toolName: 'render_slide',
    });
    expect(readContext({ containerDimensions: { height: 300, maxWidth: 500 } }).height).toBe(300);
  });

  const nothing = { theme: null, tokens: {}, locale: null, displayMode: 'inline', canGoFullscreen: false, height: null, maxHeight: null, insets: [0, 0, 0, 0], toolName: null };
  it('has a value of the viewer for each that is missing', () => expect(readContext({})).toEqual(nothing));
  it('has a value of the viewer for each that is none', () => {
    expect(
      readContext({ theme: 'pink', styles: { variables: [] }, locale: 'not a language', displayMode: 4, availableDisplayModes: 'fullscreen', containerDimensions: { height: -1, maxHeight: 'all' }, safeAreaInsets: null, toolInfo: { tool: 'x' } }),
    ).toEqual(nothing);
  });

  it.each(['url(https://example.com/a.png)', 'URL(//x)', 'image-set("a" 1x)', 'red; background: blue', '} body {', '\\75rl(x)', 'a'.repeat(301), ''])('does not take the style %s', (value) => {
    expect(readContext({ styles: { variables: { '--color-background-primary': value } } }).tokens).toEqual({});
  });

  it('changes only the members that a change has', () => {
    const next = readContext(merge(everything, { theme: 'light' }));
    expect(next.theme).toBe('light');
    expect(next.locale).toBe('de-CH');
  });
});

describe('the look of the page', () => {
  it('follows the host, and goes back to that of the viewer', () => {
    const { root, values } = page();
    applyLook(root, readContext(everything));
    expect(root.dataset).toEqual({ theme: 'dark' });
    expect(Object.fromEntries(values)).toEqual({ '--surface': 'light-dark(#fff, #111)', '--font': 'Inter, sans-serif' });
    applyLook(root, readContext({}));
    expect(root.dataset).toEqual({});
    expect(values.size).toBe(0);
  });

  it('has a token for each variable that it takes', () => {
    for (const token of Object.values(VARIABLES)) expect(tokensCss).toContain(`${token}:`);
  });

  it('has the same dark colours for a host that says so as for a system that does', () => {
    const declarations = (css: string, from: string) => [...(css.split(from)[1]?.split('}')[0] ?? '').matchAll(/--[\w-]+:[^;]+;/g)].map((match) => match[0]);
    const system = declarations(tokensCss, '@media (prefers-color-scheme: dark) {');
    expect(system.length).toBeGreaterThan(10);
    expect(declarations(themeCss, ":root[data-theme='dark'] {")).toEqual(system);
  });
});

describe('a session', () => {
  it('takes the context at the start and each change while it is open', async () => {
    const host = new ScriptedHost({ theme: 'light', locale: 'en-GB' });
    const session = new ViewerSession(host.port);
    await session.start();
    expect(session.host.theme).toBe('light');
    expect(session.words.locale).toBe('en-GB');
    host.notify('ui/notifications/host-context-changed', { theme: 'dark', locale: 'ar-XB', displayMode: 'fullscreen' });
    expect(session.host).toMatchObject({ theme: 'dark', displayMode: 'fullscreen' });
    expect(session.words.direction).toBe('rtl');
  });
});
