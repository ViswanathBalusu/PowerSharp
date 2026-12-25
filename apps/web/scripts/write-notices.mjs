// The third-party notices of the web app (T41.09.04, FR-PLT-084, FR-AGT-508): each production package with its license text, as redistribution requires. The same packages give the same bytes.
//
// Usage: node scripts/write-notices.mjs [--out <built app>]
import { readFileSync, writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { readJson } from './lib/lockfile.mjs';
import { licenseTexts, productionPackages } from './lib/packages.mjs';

export const FILE = 'THIRD-PARTY-NOTICES.txt';
const RULE = '-'.repeat(80);

/** What a package without a file for its license says of itself. */
function declared(folder, license) {
  const manifest = JSON.parse(readFileSync(join(folder, 'package.json'), 'utf8'));
  const author = typeof manifest.author === 'object' ? manifest.author?.name : manifest.author?.replace(/\s*[<(].*$/, '');
  return `The package has no file with its license. Its manifest names the license ${license}${author ? ` and the author ${author}` : ''}.`;
}

/**
 * @param packages What is listed: { key, name, entry } of the lock file.
 * @param intro What the packages are part of.
 */
export function writeNotices(root, packages, intro) {
  const blocks = packages.map(({ key, name, entry }) => {
    const folder = join(root, key);
    const texts = licenseTexts(folder);
    return [RULE, `${name} ${entry.version}`, `License: ${entry.license}`, RULE, '', ...(texts.length === 0 ? [declared(folder, entry.license)] : [texts.join('\n\n')]), ''].join('\n');
  });
  return `${intro}\n\n${blocks.join('\n')}`;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = fileURLToPath(new URL('..', import.meta.url));
  const at = process.argv.indexOf('--out');
  const packages = productionPackages(readJson(join(root, 'package-lock.json')));
  writeFileSync(join(at < 0 ? join(root, 'dist') : process.argv[at + 1], FILE), writeNotices(root, packages, 'The PowerSharp web app is built from these packages. PowerSharp itself is licensed under the MIT license.'));
  console.log(`${FILE}: ${packages.length} packages`);
}
