// Compares the deck viewer that is committed in src/PowerSharp.Mcp with a fresh build (T41.12.06, FR-AGT-336, FR-AIS-232). No .NET project runs npm, so this check is what keeps the file true.
//
// Usage: node scripts/check-viewer.mjs
import { existsSync, readFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';
import { buildViewer, COMMITTED, PAGE } from './build-viewer.mjs';
import { FILE as NOTICES } from './write-notices.mjs';

/** The first line that differs, or null when a committed file is the fresh one. */
export function compareText(name, committed, fresh) {
  if (committed === null) return `${name} is not committed.`;
  if (committed === fresh) return null;
  const [old, now] = [committed.split('\n'), fresh.split('\n')];
  const at = now.findIndex((line, i) => line !== old[i]);
  const show = (line) => (line === undefined ? '(nothing)' : line.trim().slice(0, 160));
  return at < 0 ? `${name} has more than a fresh build.` : `${name}, line ${at + 1}: committed is "${show(old[at])}", and a fresh build has "${show(now[at])}".`;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const { page, notices, version } = await buildViewer();
  const readCommitted = (name) => (existsSync(COMMITTED[name]) ? readFileSync(COMMITTED[name], 'utf8') : null);
  const problems = [compareText(PAGE, readCommitted(PAGE), page), compareText(NOTICES, readCommitted(NOTICES), notices)].filter((problem) => problem !== null);
  for (const problem of problems) console.error(problem);
  if (problems.length > 0) {
    console.error('The committed deck viewer is not the one of these sources. Run "npm run build:viewer" in apps/web and commit src/PowerSharp.Mcp.');
    process.exitCode = 1;
  } else console.log(`The committed deck viewer is a fresh build: ${version}`);
}
