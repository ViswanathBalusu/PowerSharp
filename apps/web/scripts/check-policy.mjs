// npm policy check for apps/web (T41.09.02; FR-PLT-081, FR-PLT-082, FR-PLT-083, FR-AGT-401,
// FR-AGT-508; spec 02 section 2.4). Reads package.json, package-lock.json and, when installed,
// the packages' own package.json files. Uses Node.js built-ins only.
//
// Usage: node scripts/check-policy.mjs [--dir <project>] [--allowlist <file>]
//                                      [--audit-file <npm-audit.json> | --no-audit]
//
// By default the advisory check runs `npm audit --json` (it needs registry.npmjs.org). Exit code
// 0 means the policy holds, 1 means violations, 2 means the check itself could not run.
import { existsSync, readFileSync } from 'node:fs';
import { spawnSync } from 'node:child_process';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { computeClosures, nameOfKey, readJson } from './lib/lockfile.mjs';

const EXACT_VERSION = /^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/;
const SEVERITY_RANK = { info: 0, low: 1, moderate: 2, high: 3, critical: 4 };

// ---------------------------------------------------------------------------------------------
// SPDX license expressions: identifiers, AND, OR, parentheses. A WITH exception is not allowed
// unless the whole text is itself a listed identifier.
// ---------------------------------------------------------------------------------------------

function tokenize(text) {
  return text.match(/\(|\)|[^\s()]+/g) ?? [];
}

/** True when the SPDX expression is satisfiable using only identifiers that `isAllowed` accepts. */
export function licenseAllowed(expression, isAllowed) {
  if (typeof expression !== 'string' || expression.trim() === '') return false;
  if (isAllowed(expression.trim())) return true;
  const tokens = tokenize(expression);
  let at = 0;
  const parseOr = () => {
    let value = parseAnd();
    while (tokens[at] === 'OR') {
      at++;
      const right = parseAnd();
      value = value || right;
    }
    return value;
  };
  const parseAnd = () => {
    let value = parseAtom();
    while (tokens[at] === 'AND') {
      at++;
      const right = parseAtom();
      value = value && right;
    }
    return value;
  };
  const parseAtom = () => {
    const token = tokens[at++];
    if (token === undefined) throw new SyntaxError('unexpected end');
    if (token === '(') {
      const value = parseOr();
      if (tokens[at++] !== ')') throw new SyntaxError('missing )');
      return value;
    }
    if (token === ')' || token === 'AND' || token === 'OR' || token === 'WITH') {
      throw new SyntaxError(`unexpected ${token}`);
    }
    if (tokens[at] === 'WITH') {
      at += 2;
      return false;
    }
    return isAllowed(token);
  };
  try {
    const value = parseOr();
    return at === tokens.length && value;
  } catch {
    return false;
  }
}

/** The license text of an installed package.json (`license`, legacy `licenses` or `license.type`). */
export function licenseOfManifest(manifest) {
  if (manifest === undefined || manifest === null) return undefined;
  const one = (value) => (typeof value === 'string' ? value : value?.type);
  if (manifest.license !== undefined) return one(manifest.license);
  if (Array.isArray(manifest.licenses)) {
    const parts = manifest.licenses.map(one).filter((part) => typeof part === 'string');
    return parts.length === 0 ? undefined : parts.join(' OR ');
  }
  return undefined;
}

// ---------------------------------------------------------------------------------------------
// The check itself: pure over its inputs, so tests can mutate fixtures in memory.
// ---------------------------------------------------------------------------------------------

/**
 * @param {object} input
 * @param {object} input.pkg parsed package.json
 * @param {object} input.lock parsed package-lock.json
 * @param {object} input.allowlist parsed policy/allowlist.json
 * @param {(key: string) => object | undefined} [input.readInstalled] the installed package.json of a lock key
 * @param {object} [input.audit] parsed `npm audit --json` output; omitted means the advisory check is skipped
 * @returns {{ violations: { rule: string, subject: string, message: string }[], summary: object }}
 */
export function checkPolicy({ pkg, lock, allowlist, readInstalled = () => undefined, audit }) {
  const violations = [];
  const add = (rule, subject, message) => violations.push({ rule, subject, message });
  const packages = lock.packages ?? {};

  // --- package.json: exact versions and the direct dependencies ---------------------------------
  const prodRoots = new Set(Object.keys(allowlist.production?.roots ?? {}));
  const devRoots = new Set(allowlist.development?.roots ?? []);
  for (const section of ['dependencies', 'devDependencies']) {
    for (const [name, range] of Object.entries(pkg[section] ?? {})) {
      if (!EXACT_VERSION.test(range)) {
        add('exact-version', name, `${section}.${name} is "${range}"; versions must be exact (FR-PLT-081)`);
      }
    }
  }
  for (const section of ['optionalDependencies', 'peerDependencies', 'bundleDependencies', 'overrides']) {
    if (pkg[section] !== undefined && Object.keys(pkg[section]).length > 0) {
      add('package-json', section, `package.json must not declare ${section}`);
    }
  }
  for (const name of Object.keys(pkg.dependencies ?? {})) {
    if (!prodRoots.has(name)) {
      add('allow-list', name, `${name} is a run-time dependency outside the allow-list of spec 02 section 2.4`);
    }
  }
  for (const name of Object.keys(pkg.devDependencies ?? {})) {
    if (!devRoots.has(name)) {
      add('allow-list', name, `${name} is a development dependency that spec 02 section 2.4 does not name`);
    }
  }

  // --- the lock file itself ---------------------------------------------------------------------
  if (lock.lockfileVersion !== 3) {
    add('lock-file', 'package-lock.json', `lockfileVersion is ${lock.lockfileVersion}; 3 is required`);
  }
  const lockRoot = packages[''];
  if (lockRoot === undefined) {
    add('lock-file', 'package-lock.json', 'the lock file has no root entry');
  } else {
    for (const section of ['dependencies', 'devDependencies']) {
      const declared = JSON.stringify(Object.entries(pkg[section] ?? {}).sort());
      const locked = JSON.stringify(Object.entries(lockRoot[section] ?? {}).sort());
      if (declared !== locked) {
        add('lock-file', section, `package.json ${section} and the lock file's root entry differ; run npm install`);
      }
    }
  }

  const registry = allowlist.registry ?? 'https://registry.npmjs.org/';
  for (const [key, entry] of Object.entries(packages)) {
    if (key === '') continue;
    if (entry.link === true) {
      add('registry', key, 'linked packages are not allowed');
      continue;
    }
    if (typeof entry.resolved !== 'string' || !entry.resolved.startsWith(registry)) {
      add('registry', key, `resolved from ${entry.resolved ?? '(nowhere)'}; only ${registry} is allowed (FR-PLT-081)`);
    }
    if (typeof entry.integrity !== 'string' || !entry.integrity.startsWith('sha512-')) {
      add('registry', key, 'the lock entry has no sha512 integrity hash');
    }
    if (!EXACT_VERSION.test(entry.version ?? '')) {
      add('exact-version', key, `locked version "${entry.version}" is not an exact version`);
    }
  }

  // --- closures ---------------------------------------------------------------------------------
  const closures = computeClosures(lock);
  for (const item of closures.unresolved) {
    add('lock-file', item.dependency, `${item.from} depends on ${item.dependency}, which the lock file does not contain`);
  }
  for (const key of closures.orphans) {
    add('lock-file', key, 'no dependency path from package.json reaches this lock entry; the lock file is stale or edited');
  }

  const allowedProduction = new Set();
  for (const [root, info] of Object.entries(allowlist.production?.roots ?? {})) {
    allowedProduction.add(root);
    for (const name of info.closure ?? []) allowedProduction.add(name);
  }
  for (const key of closures.production) {
    const name = nameOfKey(key);
    if (!allowedProduction.has(name)) {
      add('allow-list', key, `${name} is in the production closure but outside the allow-list of spec 02 section 2.4 (FR-PLT-082, FR-AGT-401)`);
    }
  }

  // --- licenses ---------------------------------------------------------------------------------
  const baseLicenses = new Set(allowlist.licenses?.base ?? []);
  const devLicenses = new Set([...baseLicenses, ...(allowlist.licenses?.developmentOnly ?? [])]);
  const scope = (key) => (closures.production.has(key) ? 'production' : 'development');
  for (const key of [...closures.production, ...closures.development]) {
    const entry = packages[key];
    const fromLock = typeof entry.license === 'string' ? entry.license : licenseOfManifest(entry);
    const installed = readInstalled(key);
    const fromInstalled = installed === undefined ? undefined : licenseOfManifest(installed);
    if (fromLock === undefined && fromInstalled === undefined) {
      add('license', key, 'no license is declared in the lock file or the installed package');
      continue;
    }
    if (fromLock !== undefined && fromInstalled !== undefined && fromLock !== fromInstalled) {
      add('license', key, `the lock file says "${fromLock}" but the installed package says "${fromInstalled}"`);
    }
    const allowed = scope(key) === 'production' ? baseLicenses : devLicenses;
    for (const license of new Set([fromLock, fromInstalled])) {
      if (license === undefined) continue;
      if (!licenseAllowed(license, (id) => allowed.has(id))) {
        add('license', key, `license "${license}" is outside the ${scope(key)} license list (spec 02 section 2.4)`);
      }
    }
  }

  // --- install scripts --------------------------------------------------------------------------
  const scriptExceptions = allowlist.development?.installScripts ?? {};
  for (const key of [...closures.production, ...closures.development]) {
    if (packages[key].hasInstallScript !== true) continue;
    if (scope(key) === 'development' && Object.hasOwn(scriptExceptions, nameOfKey(key))) continue;
    add('install-script', key, `${nameOfKey(key)} needs an install script; CI installs with --ignore-scripts and such a package is not allowed (FR-PLT-081)`);
  }

  // --- advisories -------------------------------------------------------------------------------
  let advisories = 'skipped';
  if (audit !== undefined) {
    advisories = 'checked';
    if (audit.error !== undefined) {
      add('advisory', 'npm audit', `npm audit failed: ${audit.error.summary ?? audit.error.code ?? 'unknown error'}`);
    }
    const failOn = SEVERITY_RANK[allowlist.audit?.failOn ?? 'high'];
    const productionNames = new Set([...closures.production].map(nameOfKey));
    for (const [name, vulnerability] of Object.entries(audit.vulnerabilities ?? {})) {
      if ((SEVERITY_RANK[vulnerability.severity] ?? 0) >= failOn) {
        const where = productionNames.has(name) ? 'production' : 'development';
        add('advisory', name, `${vulnerability.severity} severity advisory in the ${where} closure (FR-PLT-082, FR-PLT-083)`);
      }
    }
  }

  return {
    violations,
    summary: {
      production: closures.production.size,
      development: closures.development.size,
      advisories,
    },
  };
}

// ---------------------------------------------------------------------------------------------
// Command line
// ---------------------------------------------------------------------------------------------

function runNpmAudit(dir) {
  // The arguments are constants; the shell is needed only because npm is a .cmd file on Windows.
  const result = spawnSync('npm audit --json', {
    cwd: dir,
    encoding: 'utf8',
    shell: true,
    maxBuffer: 64 * 1024 * 1024,
  });
  try {
    return JSON.parse(result.stdout);
  } catch {
    return { error: { summary: `no JSON from npm audit (${(result.stderr || '').trim().slice(0, 200)})` } };
  }
}

function parseArguments(argv) {
  const options = { dir: undefined, allowlist: undefined, auditFile: undefined, audit: true };
  for (let index = 0; index < argv.length; index++) {
    const argument = argv[index];
    if (argument === '--dir') options.dir = argv[++index];
    else if (argument === '--allowlist') options.allowlist = argv[++index];
    else if (argument === '--audit-file') options.auditFile = argv[++index];
    else if (argument === '--no-audit') options.audit = false;
    else throw new Error(`unknown argument ${argument}`);
  }
  return options;
}

export function main(argv) {
  let options;
  try {
    options = parseArguments(argv);
  } catch (error) {
    console.error(`check-policy: ${error.message}`);
    return 2;
  }
  const defaultDir = resolve(dirname(fileURLToPath(import.meta.url)), '..');
  const dir = resolve(options.dir ?? defaultDir);
  const allowlistPath = resolve(options.allowlist ?? join(defaultDir, 'policy', 'allowlist.json'));
  let input;
  try {
    input = {
      pkg: readJson(join(dir, 'package.json')),
      lock: readJson(join(dir, 'package-lock.json')),
      allowlist: readJson(allowlistPath),
    };
  } catch (error) {
    console.error(`check-policy: cannot read the inputs: ${error.message}`);
    return 2;
  }
  input.readInstalled = (key) => {
    const file = join(dir, key, 'package.json');
    return existsSync(file) ? JSON.parse(readFileSync(file, 'utf8')) : undefined;
  };
  if (options.auditFile !== undefined) input.audit = readJson(resolve(options.auditFile));
  else if (options.audit) input.audit = runNpmAudit(dir);

  const { violations, summary } = checkPolicy(input);
  console.log(
    `check-policy: ${summary.production} production and ${summary.development} development packages, advisories ${summary.advisories}`,
  );
  for (const violation of violations) {
    console.error(`  [${violation.rule}] ${violation.subject}: ${violation.message}`);
  }
  if (violations.length > 0) {
    console.error(`check-policy: FAILED with ${violations.length} violation(s)`);
    return 1;
  }
  console.log('check-policy: ok');
  return 0;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(resolve(process.argv[1])).href) {
  process.exitCode = main(process.argv.slice(2));
}
