// Import-graph check for apps/web (T41.09.02; FR-PLT-083, FR-AGT-401). Starts at the shipped
// entry points named in policy/allowlist.json (HTML files, scripts or style sheets), follows
// every static import, re-export, dynamic import with a literal specifier and CSS @import, and
// fails when code that ships imports a package outside the production closure of the lock file
// (a development-time tool, or a package nobody declared), a Node.js built-in module, or a file
// that does not exist. Uses Node.js built-ins only.
//
// Usage: node scripts/check-imports.mjs [--dir <project>] [--allowlist <file>]
import { existsSync, readFileSync, statSync } from 'node:fs';
import { builtinModules } from 'node:module';
import { dirname, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { computeClosures, nameOfKey, readJson } from './lib/lockfile.mjs';

const CODE_EXTENSIONS = new Set(['.ts', '.mts', '.js', '.mjs', '.svelte']);
const TRY_EXTENSIONS = ['.ts', '.js', '.mts', '.mjs', '.svelte', '.css', '.json'];
const BUILTINS = new Set(builtinModules);

/** Removes block comments and whole-line `//` comments so that prose does not look like imports. */
function stripComments(text) {
  return text.replace(/\/\*[\s\S]*?\*\//g, '').replace(/^[ \t]*\/\/.*$/gm, '');
}

/** The module specifiers a source file imports, with a flag for CSS and HTML references. */
export function findSpecifiers(text, extension) {
  const found = [];
  if (extension === '.html') {
    for (const match of text.matchAll(/<script\b[^>]*?\ssrc\s*=\s*["']([^"']+)["']/gi)) found.push(match[1]);
    for (const match of text.matchAll(/<link\b[^>]*?\shref\s*=\s*["']([^"']+)["']/gi)) found.push(match[1]);
    return found;
  }
  if (extension === '.css') {
    const css = text.replace(/\/\*[\s\S]*?\*\//g, '');
    for (const match of css.matchAll(/@import\s+(?:url\(\s*)?["']?([^"')\s;]+)["']?/g)) found.push(match[1]);
    return found;
  }
  const code = stripComments(text);
  // import x from 'm' / import {x} from 'm' / export * from 'm'; `import type` is erased.
  for (const match of code.matchAll(/\b(import|export)(\s+type\b)?\s[^'";]*?\sfrom\s*(["'])([^"']+)\3/g)) {
    if (match[2] === undefined) found.push(match[4]);
  }
  for (const match of code.matchAll(/\bimport\s*(["'])([^"']+)\1/g)) found.push(match[2]);
  for (const match of code.matchAll(/\bimport\s*\(\s*(["'])([^"']+)\1\s*\)/g)) found.push(match[2]);
  return found;
}

function packageNameOf(specifier) {
  const parts = specifier.split('/');
  return specifier.startsWith('@') ? parts.slice(0, 2).join('/') : parts[0];
}

function resolveFile(root, fromFile, specifier) {
  const clean = specifier.split(/[?#]/)[0];
  const base = clean.startsWith('/') ? join(root, clean) : resolve(dirname(fromFile), clean);
  const candidates = [base];
  if (/\.(?:js|mjs)$/.test(base)) candidates.push(base.replace(/\.(m?)js$/, '.$1ts'));
  for (const extension of TRY_EXTENSIONS) candidates.push(base + extension);
  for (const extension of TRY_EXTENSIONS) candidates.push(join(base, `index${extension}`));
  return candidates.find((candidate) => existsSync(candidate) && statSync(candidate).isFile());
}

/**
 * @param {object} input
 * @param {string} input.root project folder (apps/web)
 * @param {object} input.lock parsed package-lock.json
 * @param {object} input.allowlist parsed policy/allowlist.json
 * @returns {{ violations: { rule: string, subject: string, message: string }[], files: string[] }}
 */
export function checkImports({ root, lock, allowlist }) {
  const violations = [];
  const closures = computeClosures(lock);
  const productionNames = new Set([...closures.production].map(nameOfKey));
  const developmentNames = new Set([...closures.development].map(nameOfKey));
  const show = (file) => relative(root, file).split(sep).join('/');

  const visited = new Set();
  const queue = [];
  for (const entry of allowlist.shippedEntryPoints ?? []) {
    const file = resolve(root, entry);
    if (existsSync(file)) queue.push(file);
    else violations.push({ rule: 'import-graph', subject: entry, message: 'the shipped entry point does not exist' });
  }

  while (queue.length > 0) {
    const file = queue.pop();
    if (visited.has(file)) continue;
    visited.add(file);
    const extension = extname(file);
    if (extension !== '.html' && extension !== '.css' && !CODE_EXTENSIONS.has(extension)) continue;
    const text = readFileSync(file, 'utf8');
    for (const specifier of findSpecifiers(text, extension)) {
      if (/^(?:https?:)?\/\//.test(specifier) || specifier.startsWith('data:')) {
        if (extension === '.html' || extension === '.css') {
          violations.push({ rule: 'import-graph', subject: `${show(file)} -> ${specifier}`, message: 'shipped code must not load a script or style from another origin (spec 41 section 8.2)' });
        }
        continue;
      }
      if (specifier.startsWith('.') || specifier.startsWith('/')) {
        const target = resolveFile(root, file, specifier);
        if (target === undefined) {
          violations.push({ rule: 'import-graph', subject: `${show(file)} -> ${specifier}`, message: 'the imported file does not exist' });
        } else {
          queue.push(target);
        }
        continue;
      }
      if (specifier.startsWith('node:') || BUILTINS.has(specifier.split('/')[0])) {
        violations.push({ rule: 'import-graph', subject: `${show(file)} -> ${specifier}`, message: 'shipped code imports a Node.js built-in module' });
        continue;
      }
      const name = packageNameOf(specifier);
      if (productionNames.has(name)) continue;
      const message = developmentNames.has(name)
        ? `shipped code imports ${name}, a development-time package (FR-PLT-083)`
        : `shipped code imports ${name}, which is not in the production closure of the lock file (FR-AGT-401)`;
      violations.push({ rule: 'import-graph', subject: `${show(file)} -> ${specifier}`, message });
    }
  }
  return { violations, files: [...visited].map(show).sort() };
}

export function main(argv) {
  const defaultDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
  let dir = defaultDir;
  let allowlistPath;
  for (let index = 0; index < argv.length; index++) {
    if (argv[index] === '--dir') dir = resolve(argv[++index]);
    else if (argv[index] === '--allowlist') allowlistPath = resolve(argv[++index]);
    else {
      console.error(`check-imports: unknown argument ${argv[index]}`);
      return 2;
    }
  }
  let lock;
  let allowlist;
  try {
    lock = readJson(join(dir, 'package-lock.json'));
    allowlist = readJson(allowlistPath ?? join(defaultDir, 'policy', 'allowlist.json'));
  } catch (error) {
    console.error(`check-imports: cannot read the inputs: ${error.message}`);
    return 2;
  }
  const { violations, files } = checkImports({ root: dir, lock, allowlist });
  console.log(`check-imports: ${files.length} shipped file(s) reachable from the entry points`);
  for (const violation of violations) console.error(`  [${violation.rule}] ${violation.subject}: ${violation.message}`);
  if (violations.length > 0) {
    console.error(`check-imports: FAILED with ${violations.length} violation(s)`);
    return 1;
  }
  console.log('check-imports: ok');
  return 0;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  process.exitCode = main(process.argv.slice(2));
}
