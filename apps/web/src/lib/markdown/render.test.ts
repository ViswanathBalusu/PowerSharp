import { describe, expect, it, vi } from 'vitest';
import { parseMarkdown, safeHref, toPlainText } from './parse';
import { renderMarkdown } from './render';

/** Just enough of a document to see which elements the renderer makes. A member that is not here throws, so the renderer cannot use innerHTML in secret. */
class FakeNode {
  children: (FakeNode | string)[] = [];
  listeners: Record<string, () => void> = {};
  [property: string]: unknown;
  constructor(readonly name: string) {
    return new Proxy(this, {
      set(target, key, value) {
        if (!['href', 'target', 'rel', 'type', 'className', 'tabIndex', 'start', 'value'].includes(String(key))) throw new Error(`${String(key)} is set`);
        target[String(key)] = value;
        return true;
      },
    });
  }
  append(...nodes: (FakeNode | string)[]) {
    this.children.push(...nodes);
  }
  addEventListener(type: string, listener: () => void) {
    this.listeners[type] = listener;
  }
}

const fakeDocument = {
  createElement: (name: string) => new FakeNode(name),
  createTextNode: (text: string) => text,
  createDocumentFragment: () => new FakeNode('#'),
};

function render(source: string, onRef = vi.fn()) {
  return renderMarkdown(source, { document: fakeDocument as unknown as Document, refLabel: (ref) => (ref === 'slide:404' ? null : `<${ref}>`), onRef }) as unknown as FakeNode;
}

const all = (node: FakeNode): FakeNode[] => [node, ...node.children.flatMap((child) => (typeof child === 'string' ? [] : all(child)))];
const show = (node: FakeNode | string): string =>
  typeof node === 'string' ? node : node.name === '#' ? node.children.map(show).join('') : `<${node.name}>${node.children.map(show).join('')}</${node.name}>`;
const html = (source: string) => show(render(source));

describe('the CommonMark subset', () => {
  it.each([
    ['# A\n### B ###', '<h3>A</h3><h5>B</h5>'],
    ['### A\n#### B\n###### C', '<h3>A</h3><h4>B</h4><h6>C</h6>'],
    ['one\ntwo\n\nthree', '<p>one two</p><p>three</p>'],
    ['one  \ntwo', '<p>one<br></br>two</p>'],
    ['**bold** *it* __b__ _i_ ~~no~~', '<p><strong>bold</strong> <em>it</em> <strong>b</strong> <em>i</em> <del>no</del></p>'],
    ['**a *b* c**', '<p><strong>a <em>b</em> c</strong></p>'],
    ['*a **b** c*', '<p><em>a <strong>b</strong> c</em></p>'],
    ['snake_case_name 2 * 3 * 4', '<p>snake_case_name 2 * 3 * 4</p>'],
    ['`a < b` ``x ` y``', '<p><code>a < b</code> <code>x ` y</code></p>'],
    ['\\*no\\* \\[no\\]', '<p>*no* [no]</p>'],
    ['- a\n- b\n  - c\n- d', '<ul><li>a</li><li><p>b</p><ul><li>c</li></ul></li><li>d</li></ul>'],
    ['3. a\n4. b', '<ol><li>a</li><li>b</li></ol>'],
    ['- a\n\n- b\n\nend', '<ul><li>a</li><li>b</li></ul><p>end</p>'],
    ['text\n- a', '<p>text</p><ul><li>a</li></ul>'],
    ['It was\n2026. A year', '<p>It was 2026. A year</p>'],
    ['> a\n> - b', '<blockquote><p>a</p><ul><li>b</li></ul></blockquote>'],
    ['```js\nlet a = "<b>";\n\n  x\n```\nend', '<pre><code>let a = "<b>";\n\n  x</code></pre><p>end</p>'],
    ['```\nstill streaming', '<pre><code>still streaming</code></pre>'],
    ['a\n\n---\n\nb', '<p>a</p><hr></hr><p>b</p>'],
    ['| a | b |\n|---|:-:|\n| 1 | **2** |\n| 3 |', '<div><table><thead><tr><th>a</th><th>b</th></tr></thead><tbody><tr><td>1</td><td><strong>2</strong></td></tr><tr><td>3</td><td></td></tr></tbody></table></div>'],
  ])('renders %j', (source, expected) => expect(html(source)).toBe(expected));

  it('makes plain text for screen readers', () => {
    expect(toPlainText('## Hi\n\n- **a**\n- [b](https://x.example)\n\n`c`')).toBe('Hi\na\nb\nc');
  });
});

describe('links', () => {
  const links = (source: string) => all(render(source)).filter((node) => node.name === 'a');

  it('opens a link in a new tab that knows nothing of this one', () => {
    const [link] = links('[Guide](https://example.com/a_(b)?c=d "Title")');
    expect(link).toMatchObject({ href: 'https://example.com/a_(b)?c=d', target: '_blank', rel: 'noopener noreferrer' });
    expect(links('see https://example.com/x. And <mailto:a@example.com>').map((node) => node['href'])).toEqual(['https://example.com/x', 'mailto:a@example.com']);
  });

  it.each([
    'javascript:alert(1)',
    'JaVaScRiPt:alert(1)',
    'java\nscript:alert(1)',
    'java\tscript:alert(1)',
    '\u0001javascript:alert(1)',
    'data:text/html,<script>alert(1)</script>',
    'vbscript:x',
    'file:///etc/passwd',
    'blob:https://example.com/1',
    'http://example.com',
    '//example.com',
    '/api/v1/workspaces',
    '#token=x',
    '',
    'https:example.com',
    'https://',
    'https://bank.example@evil.example/',
    'https:\\\\evil.example',
    '&#106;avascript:alert(1)',
  ])('makes no link to %j', (address) => {
    expect(safeHref(address)).toBeNull();
    expect(links(`[text](${address}) <${address}>`)).toEqual([]);
    expect(show(render(`[text](${address})`))).toContain('text');
  });
});

describe('refs', () => {
  it('become controls', () => {
    const onRef = vi.fn();
    const buttons = all(render('Look at slide:258/shape:4, `slide:257` and slide:9.', onRef)).filter((node) => node.name === 'button');
    expect(buttons.map((node) => node.children[0])).toEqual(['<slide:258/shape:4>', '<slide:257>', '<slide:9>']);
    expect(buttons[0]).toMatchObject({ type: 'button' });
    buttons[0]!.listeners['click']!();
    expect(onRef).toHaveBeenCalledWith('slide:258/shape:4');
  });

  it.each(['slide:404', 'layout:5', 'myslide:5', 'slide:5x', 'slide:', 'https://example.com/slide:5'])('leaves %s alone', (text) => {
    expect(all(render(text)).filter((node) => node.name === 'button')).toEqual([]);
  });
});

describe('the injection corpus', () => {
  const NAMES = new Set(['#', 'h3', 'h4', 'h5', 'h6', 'p', 'ul', 'ol', 'li', 'blockquote', 'pre', 'code', 'hr', 'br', 'table', 'thead', 'tbody', 'tr', 'th', 'td', 'div', 'strong', 'em', 'del', 'a', 'button']);
  const corpus = [
    '<script>alert(1)</script>',
    '<img src=x onerror=alert(1)>',
    '<svg/onload=alert(1)>',
    '<iframe srcdoc="<script>alert(1)</script>"></iframe>',
    '<a href="javascript:alert(1)" onclick="alert(1)">x</a>',
    '<style>@import "https://evil.example"</style>',
    '<base href="https://evil.example/">',
    '<form action="https://evil.example"><input name=token></form>',
    '![x](https://evil.example/pixel.png)',
    '![x](x" onerror="alert(1))',
    '[x](https://example.com" onclick="alert(1))',
    '[x](https://example.com "a\' onclick=\'alert(1)")',
    '[<img src=x onerror=alert(1)>](https://example.com)',
    '`<script>`<script>alert(1)</script>',
    '```"><script>alert(1)</script>\nx\n```',
    '| <script>alert(1)</script> | b |\n|--|--|\n| <img onerror=x> | [a](javascript:x) |',
    '- <b onmouseover=alert(1)>x</b>\n  > <script>',
    '# <math><mtext></mtext><mglyph><svg><mtext><style><path id="</style><img onerror=alert(1) src>">',
    '</p><script>alert(1)</script>',
    '&lt;script&gt;alert(1)&lt;/script&gt;',
    '<!--<img src="--><img src=x onerror=alert(1)//">',
    '[a]: javascript:alert(1)\n[a]',
    '**<script>**alert(1)**</script>**',
    '\u202e<script>\u0000alert(1)</script>',
  ];

  it.each(corpus)('%j gives known elements and text', (source) => {
    const tree = render(source);
    for (const node of all(tree)) {
      expect(NAMES).toContain(node.name);
      expect(Object.keys(node.listeners)).toEqual([]);
      if (node.name === 'a') expect(node['href']).toMatch(/^https:\/\/(example\.com|evil\.example)\//);
    }
    if (source.includes('alert(1)') && !source.includes('](') && !source.startsWith('```')) expect(show(tree)).toContain('alert(1)');
  });

  it.each<[string, string]>([
    ['open brackets', '['.repeat(100_000)],
    ['open links', '[a]('.repeat(40_000)],
    ['stars', '*'.repeat(100_000)],
    ['stars and letters', '*a '.repeat(60_000)],
    ['strong without an end', '**a'.repeat(60_000)],
    ['underscores', '_a_b'.repeat(50_000)],
    ['backquotes', '`a``b'.repeat(40_000)],
    ['quotes', '>'.repeat(100_000)],
    ['nested lists', Array.from({ length: 2_000 }, (_, i) => ' '.repeat(i * 2) + '- x').join('\n')],
    ['pipes', '|'.repeat(50_000) + '\n' + '|-'.repeat(50_000)],
    ['angle brackets', '<'.repeat(100_000)],
    ['words', 'https://a slide:1 '.repeat(10_000)],
    ['one long line', 'x'.repeat(5_000_000)],
  ])('reads %s in reasonable time', (_, source) => {
    const start = performance.now();
    parseMarkdown(source);
    expect(performance.now() - start).toBeLessThan(3_000);
  });
});
