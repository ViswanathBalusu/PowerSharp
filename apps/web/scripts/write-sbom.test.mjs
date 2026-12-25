import assert from 'node:assert/strict';
import { mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { compareBuilds } from './compare-builds.mjs';
import { computeClosures, readJson } from './lib/lockfile.mjs';
import { productionPackages } from './lib/packages.mjs';
import { writeNotices } from './write-notices.mjs';
import { writeSbom } from './write-sbom.mjs';

const root = fileURLToPath(new URL('..', import.meta.url));
const schemas = fileURLToPath(new URL('../../../eng/schemas/sbom/', import.meta.url));
// The validator that ESLint brings with it; it is no package of this app.
const Ajv = createRequire(createRequire(import.meta.url).resolve('eslint'))('ajv');

const integrity = `sha512-${Buffer.alloc(64, 7).toString('base64')}`;
const at = (name, version) => ({ version, resolved: `https://registry.npmjs.org/${name}/-/x-${version}.tgz`, integrity });
/** A lock file with what is difficult: a scope, a license expression, one package in two versions, an absent optional peer and a development tool. */
const fixture = {
  packages: {
    '': { name: 'app', version: '1.0.0', license: 'MIT', dependencies: { '@scope/a': '1.0.0', b: '2.0.0' }, devDependencies: { tool: '9.0.0' } },
    'node_modules/@scope/a': { ...at('@scope/a', '1.0.0'), license: 'MIT', dependencies: { b: '^1.0.0' } },
    'node_modules/@scope/a/node_modules/b': { ...at('b', '1.5.0'), license: 'Apache-2.0' },
    'node_modules/b': { ...at('b', '2.0.0'), license: '(MIT OR Apache-2.0)', peerDependencies: { absent: '*' }, peerDependenciesMeta: { absent: { optional: true } } },
    'node_modules/tool': { ...at('tool', '9.0.0'), license: 'MIT', dev: true },
  },
};

function validate(text) {
  const ajv = new Ajv({ allErrors: true, unknownFormats: 'ignore', logger: false });
  for (const name of ['spdx.schema.json', 'jsf-0.82.schema.json']) ajv.addSchema(readJson(join(schemas, name)));
  const check = ajv.compile(readJson(join(schemas, 'bom-1.6.schema.json')));
  check(JSON.parse(text));
  return check.errors ?? [];
}

test('the SBOM of a lock file is valid CycloneDX 1.6', () => assert.deepEqual(validate(writeSbom(fixture)), []));

test('the validator finds what is wrong', () => {
  const bom = JSON.parse(writeSbom(fixture));
  bom.components[0].type = 'thing';
  assert.notDeepEqual(validate(JSON.stringify(bom)), []);
});

test('the SBOM has the production packages with their hashes and what they need', () => {
  const bom = JSON.parse(writeSbom(fixture));
  assert.deepEqual(
    bom.components.map(({ group, name, version, licenses }) => ({ group, name, version, licenses })),
    [
      { group: '@scope', name: 'a', version: '1.0.0', licenses: [{ license: { id: 'MIT' } }] },
      { group: undefined, name: 'b', version: '1.5.0', licenses: [{ license: { id: 'Apache-2.0' } }] },
      { group: undefined, name: 'b', version: '2.0.0', licenses: [{ expression: '(MIT OR Apache-2.0)' }] },
    ],
  );
  assert.deepEqual(bom.components[0].hashes, [{ alg: 'SHA-512', content: '07'.repeat(64) }]);
  assert.deepEqual(bom.dependencies, [
    { ref: 'pkg:npm/app@1.0.0', dependsOn: ['pkg:npm/%40scope/a@1.0.0', 'pkg:npm/b@2.0.0'] },
    { ref: 'pkg:npm/%40scope/a@1.0.0', dependsOn: ['pkg:npm/b@1.5.0'] },
    { ref: 'pkg:npm/b@1.5.0', dependsOn: [] },
    { ref: 'pkg:npm/b@2.0.0', dependsOn: [] },
  ]);
});

test('the SBOM of the web app is valid, complete and the same each time', () => {
  const lock = readJson(join(root, 'package-lock.json'));
  const text = writeSbom(lock);
  assert.deepEqual(validate(text), []);
  assert.equal(text, writeSbom(lock));
  assert.equal(JSON.parse(text).components.length, computeClosures(lock).production.size);
  assert.doesNotMatch(text, /timestamp|serialNumber/);
});

test('the notices have each production package with its license', () => {
  const packages = productionPackages(readJson(join(root, 'package-lock.json')));
  const notices = writeNotices(root, packages, 'Intro.');
  assert.ok(notices.startsWith('Intro.\n\n'));
  for (const { name, entry } of packages) assert.ok(notices.includes(`\n${name} ${entry.version}\nLicense: ${entry.license}\n`), name);
  assert.doesNotMatch(notices, /\r/);
});

test('two builds are the same only when each file is', () => {
  const folder = mkdtempSync(join(tmpdir(), 'powersharp-builds-'));
  try {
    for (const name of ['a', 'b', 'none']) mkdirSync(join(folder, name, 'assets'), { recursive: true });
    for (const name of ['a', 'b']) writeFileSync(join(folder, name, 'assets/x.js'), 'x');
    const compare = (left, right) => compareBuilds(join(folder, left), join(folder, right)).differences;
    assert.deepEqual(compare('a', 'b'), []);
    writeFileSync(join(folder, 'b/assets/x.js'), 'y');
    writeFileSync(join(folder, 'b/new.js'), '');
    writeFileSync(join(folder, 'a/old.js'), '');
    assert.deepEqual(compare('a', 'b').map((line) => line.replace(/: .*/, '')), ['assets/x.js differs', 'old.js is only in the first build.', 'new.js is only in the second build.']);
    assert.equal(compare('none', 'none').length, 1);
    assert.equal(readFileSync(join(folder, 'a/assets/x.js'), 'utf8'), 'x');
  } finally {
    rmSync(folder, { recursive: true });
  }
});
