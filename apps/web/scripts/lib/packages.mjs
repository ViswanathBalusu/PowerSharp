// The production packages of apps/web and their licenses, for the SBOM and the notices (T41.09.04). Node.js built-ins only.
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { computeClosures, nameOfKey } from './lockfile.mjs';

/** Compares by code unit, so that the order is the same on every computer. */
export const byCode = (a, b) => (a < b ? -1 : a > b ? 1 : 0);

/** The packages that ship to a browser: the lock key, the name and the version of each, in a fixed order. */
export function productionPackages(lock) {
  return [...computeClosures(lock).production]
    .map((key) => ({ key, name: nameOfKey(key), entry: lock.packages[key] }))
    .sort((a, b) => byCode(a.name, b.name) || byCode(a.entry.version, b.entry.version) || byCode(a.key, b.key));
}

/** The texts of the licenses that a package has with it. */
export function licenseTexts(folder) {
  if (!existsSync(folder)) return [];
  return readdirSync(folder)
    .filter((name) => /^(licen[cs]e|copying|notice)(\.|-|$)/i.test(name))
    .sort(byCode)
    .map((name) => readFileSync(join(folder, name), 'utf8').replace(/\r\n?/g, '\n').trim());
}
