// Tests of the npm policy checks (T41.09.02). Run with `npm run test:policy` (node --test).
// Each rule is shown to fail on a bad fixture and to pass on a good one; the real tree is checked
// by `npm run check` itself.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { mkdirSync, mkdtempSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { dirname, join, resolve } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { checkImports, findSpecifiers } from './check-imports.mjs';
import { checkPolicy, licenseAllowed } from './check-policy.mjs';
import { readJson } from './lib/lockfile.mjs';

const web = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const fixtures = join(web, 'policy', 'fixtures');
const allowlist = readJson(join(web, 'policy', 'allowlist.json'));
const fixture = (name) => ({
  dir: join(fixtures, name),
  pkg: readJson(join(fixtures, name, 'package.json')),
  lock: readJson(join(fixtures, name, 'package-lock.json')),
});
const audit = (name) => readJson(join(fixtures, name));
const run = (input) => checkPolicy({ allowlist, ...input });
const rules = (result) => result.violations.map((violation) => violation.rule);

test('the good fixture passes, including a development-only MPL-2.0 package and an optional install script', () => {
  const { pkg, lock } = fixture('ok');
  const result = run({ pkg, lock, audit: audit('audit-ok.json') });
  assert.deepEqual(result.violations, []);
  assert.equal(result.summary.production, 2);
  assert.equal(result.summary.development, 3);
});

test('a package outside the allow-list fails (transitive and direct)', () => {
  const { pkg, lock } = fixture('outside-allowlist');
  const transitive = run({ pkg, lock });
  assert.deepEqual(rules(transitive), ['allow-list']);
  assert.match(transitive.violations[0].subject, /left-pad/);

  const good = fixture('ok');
  const direct = structuredClone(good.pkg);
  direct.dependencies['left-pad'] = '1.3.0';
  assert.ok(rules(run({ pkg: direct, lock: good.lock })).includes('allow-list'));

  const unknownTool = structuredClone(good.pkg);
  unknownTool.devDependencies['webpack'] = '5.0.0';
  assert.ok(rules(run({ pkg: unknownTool, lock: good.lock })).includes('allow-list'));
});

test('a license outside the list fails; MPL-2.0 is allowed in the development closure only (D-152)', () => {
  const { pkg, lock } = fixture('bad-license');
  const bad = run({ pkg, lock });
  assert.deepEqual(rules(bad), ['license']);
  assert.match(bad.violations[0].message, /GPL-3\.0-only/);

  const good = fixture('ok');
  const production = structuredClone(good.lock);
  production.packages['node_modules/zimmerframe'].license = 'MPL-2.0';
  const result = run({ pkg: good.pkg, lock: production });
  assert.deepEqual(rules(result), ['license']);
  assert.match(result.violations[0].message, /production license list/);

  const development = structuredClone(good.lock);
  development.packages['node_modules/lightningcss'].license = 'GPL-2.0-only';
  assert.deepEqual(rules(run({ pkg: good.pkg, lock: development })), ['license']);

  const blueOak = structuredClone(good.lock);
  blueOak.packages['node_modules/lightningcss'].license = 'BlueOak-1.0.0';
  assert.deepEqual(run({ pkg: good.pkg, lock: blueOak }).violations, []);

  const unknown = structuredClone(good.lock);
  delete unknown.packages['node_modules/lightningcss'].license;
  assert.deepEqual(rules(run({ pkg: good.pkg, lock: unknown })), ['license']);
});

test('the installed package.json is read and must agree with the lock file', () => {
  const { pkg, lock } = fixture('ok');
  const readInstalled = (key) => (key === 'node_modules/zimmerframe' ? { license: 'AGPL-3.0' } : undefined);
  const result = run({ pkg, lock, readInstalled });
  assert.ok(result.violations.some((violation) => /installed package says "AGPL-3.0"/.test(violation.message)));
  const legacy = (key) => (key === 'node_modules/lightningcss' ? { licenses: [{ type: 'MPL-2.0' }] } : undefined);
  assert.deepEqual(run({ pkg, lock, readInstalled: legacy }).violations, []);
});

test('SPDX expressions: OR needs one allowed side, AND needs both, WITH is refused', () => {
  const allowed = new Set(['MIT', 'Apache-2.0']);
  const is = (id) => allowed.has(id);
  assert.equal(licenseAllowed('MIT', is), true);
  assert.equal(licenseAllowed('(MIT OR GPL-3.0-only)', is), true);
  assert.equal(licenseAllowed('MIT AND GPL-3.0-only', is), false);
  assert.equal(licenseAllowed('(MIT AND Apache-2.0) OR GPL-3.0-only', is), true);
  assert.equal(licenseAllowed('MIT OR (GPL-3.0-only AND Apache-2.0)', is), true);
  assert.equal(licenseAllowed('MIT WITH Classpath-exception-2.0', is), false);
  assert.equal(licenseAllowed('(MIT', is), false);
  assert.equal(licenseAllowed('', is), false);
  assert.equal(licenseAllowed('SEE LICENSE IN LICENSE.txt', is), false);
});

test('an install script fails in the production closure and in an unlisted development package', () => {
  const { pkg, lock } = fixture('install-script');
  const production = run({ pkg, lock });
  assert.deepEqual(rules(production), ['install-script']);

  const good = fixture('ok');
  const development = structuredClone(good.lock);
  development.packages['node_modules/lightningcss'].hasInstallScript = true;
  assert.deepEqual(rules(run({ pkg: good.pkg, lock: development })), ['install-script']);

  // The good fixture carries the one listed exception (fsevents, development, optional).
  assert.equal(good.lock.packages['node_modules/fsevents'].hasInstallScript, true);
  assert.deepEqual(run({ pkg: good.pkg, lock: good.lock }).violations, []);
  const unlisted = structuredClone(allowlist);
  delete unlisted.development.installScripts.fsevents;
  assert.deepEqual(rules(checkPolicy({ pkg: good.pkg, lock: good.lock, allowlist: unlisted })), ['install-script']);
});

test('high and critical advisories fail in both closures; moderate ones do not', () => {
  const { pkg, lock } = fixture('ok');
  assert.deepEqual(run({ pkg, lock, audit: audit('audit-ok.json') }).violations, []);
  const high = run({ pkg, lock, audit: audit('audit-high.json') });
  assert.deepEqual(rules(high), ['advisory', 'advisory']);
  assert.ok(high.violations.some((v) => v.subject === 'zimmerframe' && /production/.test(v.message)));
  assert.ok(high.violations.some((v) => v.subject === 'lightningcss' && /development/.test(v.message)));
  const broken = run({ pkg, lock, audit: { error: { code: 'ENOAUDIT', summary: 'offline' } } });
  assert.deepEqual(rules(broken), ['advisory']);
});

test('registry, exact versions, integrity and lock consistency', () => {
  const { pkg, lock } = fixture('ok');

  const elsewhere = structuredClone(lock);
  elsewhere.packages['node_modules/zimmerframe'].resolved = 'https://example.com/zimmerframe-1.0.0.tgz';
  assert.deepEqual(rules(run({ pkg, lock: elsewhere })), ['registry']);

  const noHash = structuredClone(lock);
  delete noHash.packages['node_modules/zimmerframe'].integrity;
  assert.deepEqual(rules(run({ pkg, lock: noHash })), ['registry']);

  const ranged = structuredClone(pkg);
  ranged.dependencies.svelte = '^5.60.2';
  const rangeRules = rules(run({ pkg: ranged, lock }));
  assert.ok(rangeRules.includes('exact-version'));
  assert.ok(rangeRules.includes('lock-file'));

  const orphan = structuredClone(lock);
  orphan.packages['node_modules/extra'] = { ...orphan.packages['node_modules/zimmerframe'] };
  assert.deepEqual(rules(run({ pkg, lock: orphan })), ['lock-file']);

  const missing = structuredClone(lock);
  delete missing.packages['node_modules/zimmerframe'];
  assert.deepEqual(rules(run({ pkg, lock: missing })), ['lock-file']);

  const overridden = structuredClone(pkg);
  overridden.overrides = { zimmerframe: '2.0.0' };
  assert.deepEqual(rules(run({ pkg: overridden, lock })), ['package-json']);
});

test('check-imports: a development package imported by shipped code fails', () => {
  const good = fixture('ok');
  const passed = checkImports({ root: good.dir, lock: good.lock, allowlist });
  assert.deepEqual(passed.violations, []);
  assert.deepEqual(passed.files, ['index.html', 'src/main.js', 'src/viewer/main.ts']);

  const bad = fixture('dev-import');
  const failed = checkImports({ root: bad.dir, lock: bad.lock, allowlist });
  assert.equal(failed.violations.length, 1);
  assert.match(failed.violations[0].subject, /src\/main\.js -> vitest/);
  assert.match(failed.violations[0].message, /development-time package/);
});

test('check-imports: undeclared packages, Node built-ins, missing files and foreign origins fail', () => {
  const good = fixture('ok');
  const scan = (source, extension = '.js') =>
    findSpecifiers(source, extension);
  assert.deepEqual(scan("import a from 'x'; export * from 'y'; import 'z'; const m = import('w');"), ['x', 'y', 'z', 'w']);
  assert.deepEqual(scan("import type { T } from 'types-only';\n// import q from 'commented';\n/* import r from 'block'; */"), []);
  assert.deepEqual(scan("import {\n  a,\n  b,\n} from './multi';"), ['./multi']);
  assert.deepEqual(scan("@import url('./a.css');\n@import \"b.css\";", '.css'), ['./a.css', 'b.css']);
  assert.deepEqual(scan('<script type="module" src="/src/main.js"></script><link rel="stylesheet" href="/a.css">', '.html'), ['/src/main.js', '/a.css']);

  const missingEntry = checkImports({
    root: good.dir,
    lock: good.lock,
    allowlist: { ...allowlist, shippedEntryPoints: ['index.html', 'missing.html'] },
  });
  assert.equal(missingEntry.violations.length, 1);
  assert.match(missingEntry.violations[0].message, /does not exist/);

  const root = mkdtempSync(join(tmpdir(), 'check-imports-'));
  try {
    mkdirSync(join(root, 'src', 'viewer'), { recursive: true });
    writeFileSync(join(root, 'src', 'viewer', 'main.ts'), '');
    writeFileSync(
      join(root, 'index.html'),
      '<script type="module" src="/src/main.js"></script><script src="https://cdn.example.com/x.js"></script>',
    );
    writeFileSync(
      join(root, 'src', 'main.js'),
      "import 'svelte';\nimport { readFileSync } from 'node:fs';\nimport pad from 'left-pad';\nimport './nope.js';\nexport { readFileSync, pad };\n",
    );
    const result = checkImports({ root, lock: good.lock, allowlist });
    const messages = result.violations.map((violation) => violation.message).join('\n');
    assert.equal(result.violations.length, 4);
    assert.match(messages, /Node\.js built-in/);
    assert.match(messages, /left-pad, which is not in the production closure/);
    assert.match(messages, /does not exist/);
    assert.match(messages, /another origin/);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});

test('the command line exits 0 on the good fixture and 1 on each bad one', () => {
  const policy = (name, extra = []) =>
    spawnSync(process.execPath, [join(web, 'scripts', 'check-policy.mjs'), '--dir', join(fixtures, name), ...extra], { encoding: 'utf8' });
  const imports = (name) =>
    spawnSync(process.execPath, [join(web, 'scripts', 'check-imports.mjs'), '--dir', join(fixtures, name)], { encoding: 'utf8' });
  const okAudit = ['--audit-file', join(fixtures, 'audit-ok.json')];

  assert.equal(policy('ok', okAudit).status, 0);
  assert.equal(policy('outside-allowlist', okAudit).status, 1);
  assert.equal(policy('bad-license', okAudit).status, 1);
  assert.equal(policy('install-script', okAudit).status, 1);
  assert.equal(policy('ok', ['--audit-file', join(fixtures, 'audit-high.json')]).status, 1);
  assert.equal(policy('does-not-exist', ['--no-audit']).status, 2);
  assert.equal(imports('ok').status, 0);
  assert.equal(imports('dev-import').status, 1);
});
