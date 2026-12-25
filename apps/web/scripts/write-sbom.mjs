// The software bill of materials of the web app (T41.09.04, FR-PLT-084, FR-AGT-508): CycloneDX 1.6 JSON of the packages that ship to a browser, made from the lock file alone. It has no time and no
// random serial number, so the same lock file gives the same bytes.
//
// Usage: node scripts/write-sbom.mjs [--out <built app>]
import { writeFileSync } from 'node:fs';
import { join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { readJson, resolveKey } from './lib/lockfile.mjs';
import { byCode, productionPackages } from './lib/packages.mjs';

export const FILE = 'sbom.cdx.json';

/** The package URL of an npm package; the '@' of a scope is written as %40. */
export const purlOf = (name, version) => `pkg:npm/${name.replace(/^@/, '%40')}@${version}`;

/** The hashes of an `integrity` value, which has them in base64. */
function hashesOf(integrity) {
  const names = { sha512: 'SHA-512', sha384: 'SHA-384', sha256: 'SHA-256' };
  return (integrity ?? '')
    .split(/\s+/)
    .map((part) => /^(sha512|sha384|sha256)-(.+)$/.exec(part))
    .filter((match) => match !== null)
    .map(([, name, value]) => ({ alg: names[name], content: Buffer.from(value, 'base64').toString('hex') }));
}

export function writeSbom(lock) {
  const root = lock.packages[''];
  const packages = productionPackages(lock);
  const refs = new Map(packages.map(({ key, name, entry }) => [key, purlOf(name, entry.version)]));
  const rootRef = purlOf(root.name, root.version);
  /** What a package needs, as far as it is installed: an optional peer often is not. */
  const needs = (key, entry) =>
    [...new Set(Object.keys({ ...entry.dependencies, ...entry.optionalDependencies, ...entry.peerDependencies }).map((name) => refs.get(resolveKey(lock.packages, key, name))))].filter((ref) => ref !== undefined).sort(byCode);

  // One package at two places of the tree with the same version is one component.
  const components = new Map();
  const dependencies = new Map([[rootRef, new Set(needs('', root))]]);
  for (const { key, name, entry } of packages) {
    const ref = refs.get(key);
    const [scope, bare] = name.startsWith('@') ? name.split('/') : [undefined, name];
    components.set(ref, {
      type: 'library',
      'bom-ref': ref,
      ...(scope === undefined ? {} : { group: scope }),
      name: bare,
      version: entry.version,
      scope: 'required',
      hashes: hashesOf(entry.integrity),
      licenses: [/^[\w.+-]+$/.test(entry.license) ? { license: { id: entry.license } } : { expression: entry.license }],
      purl: ref,
      externalReferences: [{ type: 'distribution', url: entry.resolved }],
    });
    dependencies.set(ref, new Set([...(dependencies.get(ref) ?? []), ...needs(key, entry)]));
  }

  const bom = {
    $schema: 'http://cyclonedx.org/schema/bom-1.6.schema.json',
    bomFormat: 'CycloneDX',
    specVersion: '1.6',
    version: 1,
    metadata: {
      component: { type: 'application', 'bom-ref': rootRef, name: root.name, version: root.version, licenses: [{ license: { id: root.license } }], purl: rootRef },
    },
    components: [...components.values()],
    dependencies: [...dependencies].map(([ref, on]) => ({ ref, dependsOn: [...on].sort(byCode) })),
  };
  return `${JSON.stringify(bom, null, 2)}\n`;
}

if (process.argv[1] !== undefined && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const root = fileURLToPath(new URL('..', import.meta.url));
  const at = process.argv.indexOf('--out');
  const text = writeSbom(readJson(join(root, 'package-lock.json')));
  writeFileSync(join(at < 0 ? join(root, 'dist') : process.argv[at + 1], FILE), text);
  console.log(`${FILE}: ${JSON.parse(text).components.length} packages`);
}
