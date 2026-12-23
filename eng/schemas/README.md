# eng/schemas

| File | What |
|---|---|
| dependency-allowlist.schema.json | Written by this repository (MIT): the shape of eng/dependency-allowlist.json. |
| sbom/ | Copies of the JSON schemas that the software bills of materials are validated against (FR-PLT-044, T02.06.04). |

## Copies in sbom/

The files are byte-exact copies (`.gitattributes` marks them `-text`), with one change: the e-mail address of the author was removed from the `$comment` of `jsf-0.82.schema.json`, because this repository holds no personal data. The hash below is that of the changed file. `powersharp-eng` embeds them, so validation needs no network access. To update one, fetch it from the address below at a release tag, replace the file, update the hash here and run tests/PowerSharp.Eng.Tests.

| File | Version | Source | License | SHA-256 |
|---|---|---|---|---|
| bom-1.6.schema.json | CycloneDX 1.6 | https://raw.githubusercontent.com/CycloneDX/specification/1.6/schema/bom-1.6.schema.json | Apache-2.0 | 3e92dddbc30cf7f6a02b80f0942b1a4cfd4fb1c26f1dfc4310afa9d613cafb93 |
| spdx.schema.json | CycloneDX 1.6 (SPDX license identifiers) | https://raw.githubusercontent.com/CycloneDX/specification/1.6/schema/spdx.schema.json | Apache-2.0 | baa9d3bd1ed57b6751b0887edead6b5063ff53ff7429cf85d476c6c94af0166e |
| jsf-0.82.schema.json | JSON Signature Format 0.82, as shipped with CycloneDX 1.6 | https://raw.githubusercontent.com/CycloneDX/specification/1.6/schema/jsf-0.82.schema.json | Apache-2.0 | 09690de376901af3df1887d34464c4565274b117be50f5455fb0c3cc39460323 |
| spdx-2.2.schema.json | SPDX 2.2.2 with errata (branch development/v2.2.2) | https://raw.githubusercontent.com/spdx/spdx-spec/4694d1fe63ecd269262c26bd4370d4e11e6f7f8f/schemas/spdx-schema.json | CC-BY-3.0, copyright the Linux Foundation and its contributors | d791e3ccafef821121867eb46aaeaaf7c81b0decf828a785bed1f588181569af |
| LICENSE-CycloneDX.txt | 1.6 | https://raw.githubusercontent.com/CycloneDX/specification/1.6/LICENSE | (license text) | 6c29f22a4a7385285c6f579ec9f33c5e989f00739d6b257243a0b082ec9447ae |
| LICENSE-spdx-spec.txt | 2.2.2 | https://raw.githubusercontent.com/spdx/spdx-spec/4694d1fe63ecd269262c26bd4370d4e11e6f7f8f/LICENSE | (license text) | 017e38491cccbd2bdb6da0a32a33db9ec245b5dab30fdcd09f2c742c975e5b35 |

The schema of the tag v2.2.2 allows only `PACKAGE_MANAGER` as an external reference category, while the SPDX 2.2.2 text (and Microsoft.Sbom.Targets) write `PACKAGE-MANAGER`; the errata branch of the publisher accepts both, so the copy is taken from it.

Both licenses allow a copy in this repository with the license text, the attribution and the note on the change above. The copies are not packed into any PowerSharp package.

SPDX 3.0 is not here: Microsoft.Sbom.Targets 4.1.13 can write it, but its output does not satisfy the published SPDX 3.0.1 JSON schema (for example its `@context` ends in `.json` and the schema requires `.jsonld`), so packages carry SPDX 2.2 (FR-PLT-044 "newest supported version").
