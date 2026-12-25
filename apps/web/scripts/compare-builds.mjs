// Compares two builds file by file (T41.09.04, FR-PLT-084). The `web` workflow builds in two jobs, on two machines, and this check fails when one byte differs.
//
// Usage: node scripts/compare-builds.mjs <folder> <other folder>
import { createHash } from 'node:crypto';
import { readdirSync, readFileSync } from 'node:fs';
import { join, relative, sep } from 'node:path';
import { pathToFileURL } from 'node:url';
import { byCode } from './lib/packages.mjs';

/** The digest of each file under a folder. */
export function digests(folder) {
  const files = readdirSync(folder, { recursive: true, withFileTypes: true }).filter((item) => item.isFile());
  return new Map(
    files
      .map((item) => join(item.parentPath, item.name))
      .map((path) => [relative(folder, path).split(sep).join('/'), createHash('sha256').update(readFileSync(path)).digest('hex')])
      .sort(([a], [b]) => byCode(a, b)),
  );
}

/** What differs, one line for each file. */
export function compareBuilds(folder, other) {
  const [left, right] = [digests(folder), digests(other)];
  const differences = [];
  for (const name of new Set([...left.keys(), ...right.keys()])) {
    if (!right.has(name)) differences.push(`${name} is only in the first build.`);
    else if (!left.has(name)) differences.push(`${name} is only in the second build.`);
    else if (left.get(name) !== right.get(name)) differences.push(`${name} differs: ${left.get(name)} and ${right.get(name)}.`);
  }
  if (left.size === 0) differences.push('The first build has no files.');
  return { files: left, differences };
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [folder, other] = process.argv.slice(2);
  if (other === undefined) throw new Error('Two folders are needed.');
  const { files, differences } = compareBuilds(folder, other);
  for (const [name, digest] of files) console.log(`${digest}  ${name}`);
  for (const difference of differences) console.error(difference);
  if (differences.length > 0) process.exitCode = 1;
}
