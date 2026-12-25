// Builds the deck viewer of MCP Apps (T41.12.01, FR-AGT-330, FR-AGT-335, FR-AGT-336) into one HTML file with its script, its style and its icons in it. The same sources, lock file and tools
// give the same bytes: the file names digests and versions, and no time and no commit.
//
// Usage: node scripts/build-viewer.mjs [--out <folder>]   Without --out, it writes the files that are committed in src/PowerSharp.Mcp.
import { createHash } from 'node:crypto';
import { mkdirSync, readFileSync, readdirSync, writeFileSync } from 'node:fs';
import { dirname, join, relative, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { build } from 'vite';
import { readJson } from './lib/lockfile.mjs';
import { byCode, productionPackages } from './lib/packages.mjs';
import { FILE as NOTICES, writeNotices } from './write-notices.mjs';

export const PAGE = 'deck-viewer.html';
/** The most bytes of the file, before any compression. */
export const LIMIT = 300 * 1024;

const ROOT = fileURLToPath(new URL('..', import.meta.url));
const CATALOG = 'src/lib/i18n/messages.en.json';
/** Stands for the texts until the script is built and it is known which of them it uses. */
const TEXTS = '__POWERSHARP_VIEWER_TEXTS__';

const sha256 = (data, encoding = 'hex') => createHash('sha256').update(data).digest(encoding);
const read = (path) => readFileSync(join(ROOT, path), 'utf8').replace(/\r\n?/g, '\n');
const toPath = (file) => relative(ROOT, file).split(sep).join('/');

/** Builds the script and the style, and names the modules that are in them. */
async function bundle() {
  const modules = new Set();
  const output = await build({
    root: ROOT,
    configFile: join(ROOT, 'vite.viewer.config.ts'),
    logLevel: 'warn',
    mode: 'production',
    plugins: [
      {
        name: 'powersharp-viewer',
        enforce: 'pre',
        // The viewer uses a few texts of the catalog. Which ones, its script says when it is built.
        load: (id) => (toPath(id) === CATALOG ? { code: `export default ${TEXTS};`, moduleType: 'js' } : null),
        moduleParsed: ({ id }) => void modules.add(id.replace(/^\0/, '').replace(/\?.*$/, '')),
      },
    ],
  });
  const files = [output].flat().flatMap((part) => part.output);
  const scripts = files.filter((file) => file.type === 'chunk');
  const styles = files.filter((file) => file.type === 'asset' && file.fileName.endsWith('.css'));
  if (scripts.length !== 1 || styles.length !== 1 || files.length !== 2) throw new Error(`The viewer has to be one script and one style sheet, and the build has ${files.map((file) => file.fileName).join(', ')}.`);
  return { script: scripts[0].code.trim(), style: String(styles[0].source).trim(), modules: [...modules] };
}

/** Puts the texts that a script uses into it. The keys are always written out (scripts/check-messages.mjs), so they are all in the script. */
export function withTexts(script, catalog) {
  const strings = new Set([...script.matchAll(/(["'`])([a-z][\w]*(?:\.\w+)+)\1/g)].map((match) => match[2]));
  const used = Object.fromEntries(Object.entries(catalog).filter(([key]) => strings.has(key)));
  if (script.split(TEXTS).length !== 2) throw new Error('The script has to have the texts once.');
  return { script: script.replace(TEXTS, () => JSON.stringify(used)), used };
}

/** One page of a script and a style, with a policy that names both by their hashes. It is stricter than the default of MCP Apps: no 'unsafe-inline', no 'self' and pictures only as data. */
export function writePage({ header, script, style }) {
  // Inside of a script element, these two would end it or change how the rest is read. In a string they are the same with a backslash.
  const code = script.replace(/<\/(script)/gi, '<\\/$1').replace(/<!--/g, '<\\!--');
  if (/<\/style/i.test(style)) throw new Error('The style would end its element.');
  if (/\r/.test(code + style)) throw new Error('A browser changes a carriage return, and then the hash is wrong.');
  const hash = (text) => `'sha256-${sha256(text, 'base64')}'`;
  const policy = `default-src 'none'; script-src ${hash(code)}; style-src ${hash(style)}; img-src data:; base-uri 'none'; form-action 'none'`;
  return `<!doctype html>
<!--
${header.map((line) => `  ${line}`).join('\n')}
-->
<html lang="en" dir="ltr">
<head>
<meta charset="utf-8">
<meta http-equiv="Content-Security-Policy" content="${policy}">
<meta name="viewport" content="width=device-width, initial-scale=1">
<meta name="color-scheme" content="light dark">
<title>PowerSharp</title>
<style>${style}</style>
</head>
<body>
<div id="viewer"></div>
<script type="module">${code}</script>
</body>
</html>
`;
}

/** What is wrong with a page: it is too large, or something in it has another address. */
export function checkPage(page) {
  const problems = [];
  const size = Buffer.byteLength(page);
  if (size > LIMIT) problems.push(`The viewer has ${size} bytes, and ${LIMIT} are allowed.`);
  const markup = page.replace(/<!--[\s\S]*?-->/, '').replace(/(<script type="module">)[\s\S]*?(<\/script>)/, '$1$2').replace(/(<style>)[\s\S]*?(<\/style>)/, '$1$2');
  if (/\s(?:src|href|srcset|action|data|poster)\s*=/i.test(markup)) problems.push('An element of the page has an address.');
  const style = /<style>([\s\S]*?)<\/style>/.exec(page)?.[1] ?? '';
  for (const [, address] of style.matchAll(/url\(\s*["']?([^"')]*)/g)) if (!address.startsWith('data:')) problems.push(`The style loads ${address}.`);
  if (/@import/.test(style)) problems.push('The style imports another one.');
  const script = /<script type="module">([\s\S]*?)<\/script>/.exec(page)?.[1] ?? '';
  // Names of XML and links to explanations are no requests. Everything that could make one is.
  for (const [, address] of script.matchAll(/["'`]((?:https?|wss?):\/\/[^"'`]*)/g)) if (!/^http:\/\/www\.w3\.org\/|^https:\/\/svelte\.dev\/e\//.test(address)) problems.push(`The script has the address ${address}.`);
  if (/\bimport\s*\(|\bfetch\s*\(|XMLHttpRequest|\bWebSocket\b|EventSource|sendBeacon|\bimportScripts\b/.test(script)) problems.push('The script can make a request.');
  if (/\beval\s*\(|new Function\b/.test(script)) problems.push('The script can run text.');
  return problems;
}

/** Everything that the build makes: the page and the notices for the packages in it. */
export async function buildViewer() {
  const { script: code, style, modules } = await bundle();
  const { script, used } = withTexts(code, JSON.parse(read(CATALOG)));

  const own = modules.filter((id) => id.startsWith(ROOT) && !id.includes('node_modules')).map(toPath);
  // The style sheets import each other, which the list of modules does not show.
  const styles = readdirSync(join(ROOT, 'src/styles')).filter((name) => name.endsWith('.css')).map((name) => `src/styles/${name}`);
  const sources = [...new Set([...own, ...styles, 'vite.viewer.config.ts', 'svelte.config.js', 'scripts/build-viewer.mjs'])].sort(byCode);
  const texts = sources.map((path) => `${path}\0${sha256(path === CATALOG ? JSON.stringify(used) : read(path))}\n`);
  const digest = sha256(texts.join(''));
  const lock = readJson(join(ROOT, 'package-lock.json'));
  const lockDigest = sha256(read('package-lock.json'));

  const folders = new Set(modules.map((id) => /^.*node_modules\/(?:@[^/]+\/)?[^/]+/.exec(id.split(sep).join('/'))?.[0]).filter((folder) => folder !== undefined).map(toPath));
  const packages = productionPackages(lock).filter(({ key }) => folders.has(key));
  if (packages.length !== folders.size) throw new Error(`The viewer has a package that is not for production: ${[...folders].join(', ')}`);

  const version = /VIEWER_VERSION = '([^']+)'/.exec(read('src/viewer/version.ts'))[1];
  const toolVersion = (name) => `${name} ${lock.packages[`node_modules/${name}`].version}`;
  const node = read('.nvmrc').trim();
  const page = writePage({
    header: [
      'PowerSharp deck viewer. Copyright (c) PowerSharp contributors. Licensed under the MIT license.',
      'Generated from apps/web/src/viewer. Do not edit this file: run "npm run build:viewer" in apps/web.',
      `Build version: ${version}+${sha256(digest + lockDigest).slice(0, 12)}`,
      `Sources: sha256 ${digest}`,
      `Lock file: sha256 ${lockDigest}`,
      `Tools: Node.js ${node}, ${['vite', '@sveltejs/vite-plugin-svelte', 'svelte'].map(toolVersion).join(', ')}`,
      'Packages in this file: see THIRD-PARTY-NOTICES.md of PowerSharp.Mcp.',
    ],
    script,
    style,
  });
  const problems = checkPage(page);
  if (problems.length > 0) throw new Error(problems.join('\n'));
  const notices = writeNotices(ROOT, packages, 'The deck viewer of PowerSharp.Mcp (Apps/deck-viewer.html) has compiled code of these packages in it. PowerSharp itself is licensed under the MIT license.');
  return { page, notices, version: `${version}+${sha256(digest + lockDigest).slice(0, 12)}`, isPinnedNode: process.versions.node === node };
}

/** Where the files are committed. */
export const COMMITTED = { [PAGE]: join(ROOT, '../../src/PowerSharp.Mcp/Apps', PAGE), [NOTICES]: join(ROOT, '../../src/PowerSharp.Mcp', NOTICES) };

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const at = process.argv.indexOf('--out');
  const { page, notices, version, isPinnedNode } = await buildViewer();
  for (const [name, text] of [[PAGE, page], [NOTICES, notices]]) {
    const path = at < 0 ? COMMITTED[name] : join(process.argv[at + 1], name);
    mkdirSync(dirname(path), { recursive: true });
    writeFileSync(path, text);
  }
  console.log(`${PAGE} ${version}: ${(Buffer.byteLength(page) / 1024).toFixed(1)} KiB of ${LIMIT / 1024} KiB`);
  if (!isPinnedNode) console.warn(`This is Node.js ${process.versions.node}, and .nvmrc has another version. The workflow builds with that one.`);
}
