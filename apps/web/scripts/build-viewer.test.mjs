import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { test } from 'node:test';
import { buildViewer, checkPage, LIMIT, withTexts, writePage } from './build-viewer.mjs';
import { compareText } from './check-viewer.mjs';

const hashOf = (text) => `'sha256-${createHash('sha256').update(text).digest('base64')}'`;
const built = buildViewer();

test('the viewer is one file with one script and one style, and names no other address', async () => {
  const { page } = await built;
  assert.deepEqual(checkPage(page), []);
  assert.equal(page.match(/<script\b/g).length, 1);
  assert.equal(page.match(/<style\b/g).length, 1);
  assert.doesNotMatch(page, /<(?:link|img|iframe|object|base)\b[^>]*\s(?:src|href)=/i);
  assert.ok(Buffer.byteLength(page) <= LIMIT);
  assert.ok(Buffer.byteLength(page) > 20 * 1024, 'the script is in it');
});

test('the hashes of the policy are those of the script and the style, and nothing is allowed without one', async () => {
  const { page } = await built;
  const policy = /http-equiv="Content-Security-Policy" content="([^"]+)"/.exec(page)[1];
  const script = /<script type="module">([\s\S]*?)<\/script>/.exec(page)[1];
  const style = /<style>([\s\S]*?)<\/style>/.exec(page)[1];
  assert.equal(policy, `default-src 'none'; script-src ${hashOf(script)}; style-src ${hashOf(style)}; img-src data:; base-uri 'none'; form-action 'none'`);
  assert.ok(page.indexOf('http-equiv="Content-Security-Policy"') < page.indexOf('<style>'), 'the policy comes before what it is for');
});

test('a second build has the same bytes', async () => {
  const [first, second] = [await built, await buildViewer()];
  assert.equal(first.page, second.page);
  assert.equal(first.notices, second.notices);
});

test('the header has the version, the digests and the tools, and no commit', async () => {
  const { page, version } = await built;
  const header = /<!--([\s\S]*?)-->/.exec(page)[1];
  assert.match(version, /^\d+\.\d+\.\d+\+[0-9a-f]{12}$/);
  assert.ok(header.includes(`Build version: ${version}\n`));
  assert.match(header, /Sources: sha256 [0-9a-f]{64}\n/);
  assert.match(header, /Lock file: sha256 [0-9a-f]{64}\n/);
  assert.match(header, /Tools: Node\.js 24\.\d+\.\d+, vite [\d.]+, @sveltejs\/vite-plugin-svelte [\d.]+, svelte [\d.]+\n/);
  assert.doesNotMatch(header, /(?<![0-9a-f])[0-9a-f]{40}(?![0-9a-f])/);
});

test('the notices have the packages whose code is in the page', async () => {
  const { notices } = await built;
  assert.match(notices, /^svelte \d+\.\d+\.\d+\nLicense: MIT$/m);
  assert.match(notices, /Svelte Contributors/);
  assert.doesNotMatch(notices, /@ag-ui/);
});

test('only the texts that the script uses are in it, and a script without the place for them fails', () => {
  const { script, used } = withTexts('t("a.one");t(`b.two.Three`);x="c";y=__POWERSHARP_VIEWER_TEXTS__', { 'a.one': 'One $&', 'b.two.Three': { one: '1', other: '2' }, 'c.no': 'No' });
  assert.deepEqual(used, { 'a.one': 'One $&', 'b.two.Three': { one: '1', other: '2' } });
  assert.ok(script.endsWith('y={"a.one":"One $&","b.two.Three":{"one":"1","other":"2"}}'));
  assert.throws(() => withTexts('nothing', {}));
});

test('a script cannot end its element, and a carriage return is refused', () => {
  const page = writePage({ header: ['x'], script: 'const a = "</script><!--";', style: 'a{}' });
  assert.equal(page.match(/<\/script>/g).length, 1);
  assert.ok(page.includes('"<\\/script><\\!--"'));
  assert.throws(() => writePage({ header: [], script: 'a\r', style: '' }));
  assert.throws(() => writePage({ header: [], script: '', style: '</style>' }));
});

test('the check finds a page that is too large, that loads something or that runs text', () => {
  const page = (script, style = '') => writePage({ header: ['x'], script, style });
  assert.match(checkPage(page(`"${'a'.repeat(LIMIT)}"`))[0], /bytes/);
  assert.match(checkPage(page('fetch ("x")'))[0], /request/);
  assert.match(checkPage(page('import("./x.js")'))[0], /request/);
  assert.match(checkPage(page('a="https://example.com/x"'))[0], /example\.com/);
  assert.match(checkPage(page('eval ("1")'))[0], /run text/);
  assert.match(checkPage(page('', 'a{background:url(https://example.com/a.png)}'))[0], /example\.com/);
  assert.match(checkPage(page('', 'a{background:url("//example.com/a.png")}'))[0], /example\.com/);
  assert.match(checkPage(page('', '@import "x.css";'))[0], /imports/);
  assert.match(checkPage(page('').replace('<div', '<img src="x"><div'))[0], /address/);
  assert.deepEqual(checkPage(page('', 'a{background:url(data:image/png;base64,AA==)}')), []);
});

test('a committed file that is not the fresh one is named with its first difference', () => {
  assert.equal(compareText('a', 'x\ny\n', 'x\ny\n'), null);
  assert.match(compareText('a', 'x\ny\n', 'x\nz\n'), /a, line 2: committed is "y", and a fresh build has "z"/);
  assert.match(compareText('a', 'x\ny', 'x'), /more/);
  assert.match(compareText('a', null, 'x'), /not committed/);
});
