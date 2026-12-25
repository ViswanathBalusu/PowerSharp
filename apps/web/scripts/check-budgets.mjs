// The size of the first page (T41.17.03, NFR-AGT-007): what the browser has to load before the app can start. That is what index.html names, and everything that these scripts and styles import
// statically. A chunk that is loaded later by import() does not count. Uses Node.js built-ins only.
//
// Usage: node scripts/check-budgets.mjs [--dir <built app>]
import { existsSync, readFileSync } from 'node:fs';
import { dirname, extname, join, relative, resolve, sep } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { gzipSync } from 'node:zlib';

export const BUDGETS = { '.js': 150 * 1024, '.css': 30 * 1024 };

/** The files that a file of the build needs at once, as they are written there. */
export function findStatic(text, extension) {
  if (extension === '.html') {
    const scripts = [...text.matchAll(/<script\b[^>]*?\ssrc\s*=\s*["']([^"']+)["']/gi)];
    const links = [...text.matchAll(/<link\b[^>]*>/gi)]
      .filter(([tag]) => /\srel\s*=\s*["'](?:stylesheet|modulepreload)["']/i.test(tag))
      .map(([tag]) => /\shref\s*=\s*["']([^"']+)["']/i.exec(tag))
      .filter((match) => match !== null);
    return [...scripts, ...links].map((match) => match[1]);
  }
  if (extension === '.css') return [...text.matchAll(/@import\s*(?:url\(\s*)?["']?([^"')\s;]+)/g)].map((match) => match[1]);
  // A build has `import{a}from"./x.js"`, `import"./x.js"` and `export*from"./x.js"`; `import("./x.js")` is loaded later.
  return [...text.matchAll(/(?:^|[;}\s])(?:import|export)\s*(?:[\w$*{][^"'`;()]*?\bfrom\s*)?["']([^"']+)["']/g)].map((match) => match[1]);
}

/** The files of the first page with their sizes after gzip, and what is wrong with them. */
export function checkBudgets(dir, budgets = BUDGETS) {
  const root = resolve(dir);
  const files = new Map();
  const violations = [];
  const follow = (path) => {
    if (files.has(path)) return;
    if (!path.startsWith(root + sep) || !existsSync(path)) {
      violations.push(`${relative(root, path)} is needed and not in the build.`);
      return;
    }
    const bytes = readFileSync(path);
    files.set(path, gzipSync(bytes, { level: 9 }).length);
    for (const target of findStatic(bytes.toString('utf8'), extname(path))) {
      if (/^(?:[a-z][a-z0-9+.-]*:|\/\/)/i.test(target)) violations.push(`${relative(root, path)} loads ${target}, which is not in the build.`);
      else follow(target.startsWith('/') ? join(root, target) : resolve(dirname(path), target));
    }
  };
  follow(join(root, 'index.html'));

  const sizes = {};
  for (const [extension, budget] of Object.entries(budgets)) {
    const size = [...files].filter(([path]) => extname(path) === extension).reduce((sum, [, bytes]) => sum + bytes, 0);
    sizes[extension] = size;
    if (size === 0) violations.push(`The first page has no ${extension} file, so the check has not found the build.`);
    if (size > budget) violations.push(`The ${extension} files of the first page have ${size} bytes after gzip, and ${budget} are allowed.`);
  }
  return { files: [...files].map(([path, bytes]) => ({ path: relative(root, path).split(sep).join('/'), bytes })), sizes, violations };
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const at = process.argv.indexOf('--dir');
  const { files, sizes, violations } = checkBudgets(at < 0 ? fileURLToPath(new URL('../dist', import.meta.url)) : process.argv[at + 1]);
  for (const { path, bytes } of files) console.log(`${String(bytes).padStart(8)}  ${path}`);
  for (const [extension, size] of Object.entries(sizes)) console.log(`${extension}: ${(size / 1024).toFixed(1)} KiB of ${BUDGETS[extension] / 1024} KiB (gzip)`);
  for (const violation of violations) console.error(violation);
  if (violations.length > 0) process.exitCode = 1;
}
