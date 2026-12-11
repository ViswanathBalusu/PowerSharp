# Corpus contribution guide

This guide is for anyone who adds a file to the PowerSharp test corpus, tags it, puts it in a subset or retires it. It explains the sources, the licenses, the privacy review, the tags and the subsets, and walks through adding a file. The requirements are in [spec 36](../spec/36-testing-conformance.md) sections 3.3 (corpus), 4.3 (pipeline, FR-TST-040 to FR-TST-052), 4.4 (licensing and privacy, FR-TST-070 to FR-TST-076) and 6.6 (ingestion); the schema of a manifest entry is SR-TST-002. The privacy scan and the license checks are described in detail in [corpus-privacy.md](corpus-privacy.md); the subset format is in [corpus/subsets/README.md](../../corpus/subsets/README.md). For writing tests that use the corpus, start with the [testing guide](README.md).

## What is in git and what is not

| In git | Not in git |
|---|---|
| `corpus/manifest/<group>.json`, one manifest per source group | the corpus files themselves |
| `corpus/manifest.schema.json` | `corpus/.cache/`, the local cache filled by `fetch` |
| `corpus/subsets/<name>.txt`, the milestone subsets | the content-addressed store (outside the repository) |
| `corpus/known-issues.json` and `corpus/permissions.json` (each created by the first change that needs it) | hostile files and fuzz findings (private store only) |
| `tools/corpus`, the tool | |

Files are stored by SHA-256 outside git (FR-TST-040). A manifest entry describes one file: its id, hash, size, format, source, license, producer, tags, expectations, whether it may be redistributed, the privacy review and its status. Tests never read the manifests or the store directly: they call `Corpus.Query("format:pptx and feature:table and not malformed")` or `Corpus.Subset("m1-roundtrip")` from `PowerSharp.Testing.Corpus` (FR-TST-043).

## Rules that are never negotiable

1. **Nothing produced by Aspose.** No file made by Aspose software, no file taken from Aspose samples or documentation, and nothing found below an `Aspose.Slides` directory of this repository (ADR-0006, FR-TST-074). `add` rejects files that name Aspose as their producer and never opens a file below an `Aspose.Slides` directory. If you are unsure where a file came from, do not add it.
2. **A license for every file.** An SPDX expression, or a written permission recorded in `corpus/permissions.json` (FR-TST-070). No license, no entry.
3. **A privacy review for every file** before it is in any subset (FR-TST-073). A file with personal data of people who have not consented is not added.
4. **Hostile files stay private.** They go only to the private store and are never committed, attached to public issues or uploaded as public artifacts (FR-TST-500). See [Hostile files](#hostile-files-and-the-private-store).
5. **Subsets name only reviewed files.** A file with a pending review stays out of every subset.

## Source groups

Every file belongs to exactly one source group, so that provenance stays visible. The group is the part of the id before the slash (`team-authored/blank-16x9`) and the name of the manifest. The ten groups of spec 36 section 3.3 exist as manifests (`corpus/manifest/<group>.json`), all empty until files are contributed:

| Group | What belongs in it |
|---|---|
| `m365` | files saved by current Microsoft 365 PowerPoint, with the version and build in `--producer-version` and `--producer-build` (FR-TST-045). It must also cover the current content of FR-TST-046: 3D models, SVG icons, modern comments, cameo objects, Morph transitions, slide, section and summary Zoom objects, recordings with timings, ink, Designer layouts and sensitivity labels, each with a manual tag. |
| `ppt2016-2021` | files saved by PowerPoint 2016, 2019 or 2021 |
| `libreoffice` | files saved by LibreOffice Impress (PPTX, PPT and ODP) |
| `google-slides` | exports of Google Slides |
| `keynote-export` | PPTX exports of Keynote |
| `team-authored` | files the PowerSharp team made on purpose, with PowerPoint or LibreOffice (author, tool version and purpose recorded, FR-TST-075) |
| `public-web` | files from public sources whose license allows use; `--source` is the URL |
| `powersharp-generated` | files PowerSharp itself saved (the library, or test builders such as `MinimalPptx`) |
| `malformed` | damaged or invalid files that are not a security threat: truncated archives, missing parts, wrong content types |
| `hostile` | files made to exhaust resources or exploit a parser: ZIP, XML, image and CFB bombs. Private store only. |

A new group needs a reason in the pull request: it is a new name in the schema (lower-case letters and digits separated by single hyphens) and a new manifest. Malformed and hostile files are kept in their own groups and carry the tag `malformed` or `hostile`; round-trip, schema and visual subsets never include them unless a test selects them on purpose (FR-TST-047). `add` gives an entry of these two groups the tag of its group automatically.

## Licenses

| Case | License to give | Notes |
|---|---|---|
| A file the team made | `MIT` or `CC0-1.0` (FR-TST-075) | `--source team`; record the tool version (`--producer-version`) and the purpose (`--notes`); the author goes into `--attribution` |
| A public file under a permissive license | for example `CC-BY-4.0`, `Apache-2.0`, `MIT` | `--redistributable` is allowed; put the attribution the license asks for in `--attribution` |
| A copyleft file, for example MPL-2.0 LibreOffice test documents | its SPDX id | testing only: `add` tags it `license:non-embeddable`, and it is never embedded in a package, sample or documentation (FR-TST-072) |
| A file used with the owner's written permission | `LicenseRef-permission-<n>` | record the permission in `corpus/permissions.json` in the same pull request; such a file is never embeddable |
| A file with non-commercial or no-derivatives terms | its SPDX id | not redistributable: do not pass `--redistributable`; only CI and authorized maintainers fetch it (FR-TST-071) |

`--redistributable` is for files whose license allows redistribution, and only those. When a license requires attribution and the file is redistributed, `notices` generates the entry in `THIRD-PARTY-NOTICES.md` (FR-TST-076); commit the result. The rules and the finding codes (`LIC001` and following) are in [corpus-privacy.md](corpus-privacy.md#licenses).

## Adding a file

Run the tool from the repository root. `dotnet run --project tools/corpus -c Release -- help` lists every command and option.

1. **Check the file yourself.** Open it in the application that made it and remove names, e-mail addresses, phone numbers, comments, notes with personal content, hidden slides and pictures of people or documents ([contributors' steps](corpus-privacy.md#contributors)).
2. **Scan it, nothing is written yet.**

   ```bash
   dotnet run --project tools/corpus -c Release -- scan path/to/deck.pptx
   dotnet run --project tools/corpus -c Release -- privacy-scan path/to/deck.pptx
   ```

   `scan` prints the tags the scanner computes (format, conformance class, content types, relationship types, namespaces, elements, encryption, macros, embedded objects). `privacy-scan` prints the findings of the privacy review, with values masked, so the output is safe to paste in a pull request.
3. **Add it.** The id is `<group>/<name>`; the name is the file name unless `--name` says otherwise.

   ```bash
   dotnet run --project tools/corpus -c Release -- add path/to/deck.pptx \
     --group public-web --license CC-BY-4.0 --source https://example.com/deck.pptx \
     --attribution "Deck by A. Author" --producer PowerPoint --producer-version 16.0 \
     --manual-tag feature:table --redistributable --store <directory-or-url>
   ```

   `add` hashes the file, rejects content that is already in any manifest (retired entries included), checks the license, runs the privacy scan, scans for tags, writes the manifest entry with the privacy review pending, keeps the entries sorted, validates all manifests and uploads the file to the store. If any step fails nothing is written. The store is `--store` or the variable `POWERSHARP_CORPUS_STORE`; a directory serves for development, CI uses an HTTPS store with signed queries (D-093, `POWERSHARP_CORPUS_STORE_WRITE_QUERY` for writes).

   | Option | Meaning |
   |---|---|
   | `--group`, `--license`, `--source` | required (FR-TST-049); `--source` is `team` or the URL |
   | `--name` | the part of the id after the slash: lower-case letters, digits, `.`, `_` and `-` |
   | `--attribution` | the attribution text the license requires; default `none` |
   | `--producer`, `--producer-version`, `--producer-build` | the application that made the file; default `unknown` |
   | `--manual-tag` | repeatable; see [Tags](#tags) |
   | `--known-issue` | repeatable; an id or link of a known issue that affects the file |
   | `--opens-without-repair`, `--schema-valid` | what harnesses may expect; the default follows the scanner, so a damaged file is expected not to open |
   | `--redistributable` | the license allows redistribution |
   | `--notes` | free text: the purpose of a team file, anything a reviewer needs |
4. **Fix or explain every finding.** A real personal datum means you clean the file and add the cleaned file instead (retire the old entry if it is already in the corpus). A harmless finding is explained in the pull request description.
5. **Validate.**

   ```bash
   dotnet run --project tools/corpus -c Release -- validate
   dotnet run --project tools/corpus -c Release -- check-licenses
   ```
6. **Open a pull request** with the manifest change (and `corpus/permissions.json`, `THIRD-PARTY-NOTICES.md` when they change). Say where the file came from and why it is useful: which feature or producer it covers.
7. **A maintainer records the privacy review** (`fetch`, then `privacy-review <id> --reviewer "<name>" --accept`, see [corpus-privacy.md](corpus-privacy.md#maintainers-recording-the-review)). You cannot record your own review in a contributor pull request.

## Tags

Every entry has two lists of tags, and a query sees both (FR-TST-044):

- **Scanner tags** (`tags`) are computed from the content and are reproducible; you never edit them. They start with `format:`, `conformance:`, `container:`, `ct:` (content type), `rel:` and `rel-external:` (relationship types), `ns:` (namespace), `el:` (element), `part:`, `encrypted`, `macro` and `embedded:`; `scan:` tags report a limit that was hit or a part that could not be read.
- **Manual tags** (`manualTags`) are added by hand with `add --manual-tag` or later with `tag`. They name what the scanner cannot see: `feature:<name>` for a feature of the document (`feature:table`, and for the Microsoft 365 content of FR-TST-046 one tag per kind of content), `malformed` and `hostile` for the two special groups, `license:non-embeddable` (added by `add`), and tags a harness needs such as `smoke`. A manual tag has no spaces or parentheses and is at most 300 characters, because tags are words of the query language.

```bash
dotnet run --project tools/corpus -c Release -- tag team-authored/blank-16x9 +feature:table +smoke -old-tag
```

`tag` adds (`+`) and removes (`-`) manual tags only; the lists stay sorted. Tests select by tag query: `and`, `or`, `not` and parentheses, `not` binding tightest. A query with a prefix that no file uses is an error, so a mistyped tag cannot silently select nothing.

## Subsets

A subset is a list of ids with fixed membership in `corpus/subsets/<name>.txt`, one `<group>/<name>` per line, `#` for comments, blank lines ignored, sorted (FR-TST-048). Harnesses use the milestone subsets (`m0-smoke`, `m1-roundtrip`, later `m2-visual`, `m3-pdf` and so on) so that results of two runs compare. The full rules are in [corpus/subsets/README.md](../../corpus/subsets/README.md); in short:

- A member is an active entry whose privacy review is recorded. `Corpus.Subset(name)` fails with the file and line otherwise, and `privacy-check` fails on a pending member.
- Round-trip subsets contain no `malformed` or `hostile` file; a robustness subset lists them on purpose.
- A subset change is its own pull request editing only the list, with the reason for each added or removed member in the description (spec 36 section 6.6, step 4).
- Keep the per-pull-request subsets small: they must fetch within the budget of NFR-TST-007 and run within NFR-TST-001.

## Retiring a file

A file that is wrong, unlicensed or no longer useful is retired, not deleted:

```bash
dotnet run --project tools/corpus -c Release -- retire team-authored/old-deck --reason "contains a real author name"
```

The entry stays in its manifest with status `retired` and the reason in `notes`; its id and hash are never reused for other content (FR-TST-050), and `add` refuses the same content again. `retire` warns (`RET010`) when a subset still lists the id: remove it from the subset in the same pull request. If a file with personal data has to disappear from the store too, tell a maintainer, who removes the blob there.

## Hostile files and the private store

Hostile files (bombs, hostile archives, fuzz findings) can hurt whoever opens them. They exist only in the private artifact store and are processed only in sandboxed CI jobs without network access or secrets (FR-TST-500). So:

- Never commit one, never attach one to an issue or pull request, never upload one as a public workflow artifact.
- Add them with `--store` pointing to the private store, in the `hostile` group; the manifest gets only the hash, the size and the tags, which are safe to publish. `add` scans the file with defensive limits, so it does not open the content the way a harness would.
- Reports and artifacts refer to non-redistributable and hostile files by id only (FR-TST-483).
- The deterministic generators of the library (the bomb corpus of E05, `tools/bombs/GenerateBombs.cs`, and the damaged archives of E06, `tools/bombs/GenerateDamagedZips.cs`) are the preferred source: a generated file needs no license review of its content, and its id and hash can be checked against a regeneration. They fill the `hostile` and `malformed` groups once they exist.
- Files in the `malformed` group (damaged but harmless) may live in the normal store.

## Looking at the corpus

```bash
dotnet run --project tools/corpus -c Release -- report
dotnet run --project tools/corpus -c Release -- report --format text
```

`report` shows counts per format, source group, tag and subset, and the features that fewer than three files cover (FR-TST-051); use it to decide what to contribute next. `fetch` fills `corpus/.cache/` from the store and verifies every hash; `verify` re-hashes the cache.

## Current state and what remains

The structure exists; the corpus has no files yet. This is what each piece holds today and what fills it (T36.02.08):

| Piece | Today | To fill |
|---|---|---|
| `corpus/manifest/*.json` for the ten groups | empty `entries` | `add` the first files of every group; an entry needs a file in the store, and the store location is open (D-093, default: object storage with SHA-256 keys and signed read URLs for CI) |
| `team-authored` | empty | blank and simple decks made with PowerPoint or LibreOffice (tool version and purpose recorded), licensed MIT or CC0-1.0 |
| `powersharp-generated` | empty | decks the library saves, once it can save |
| `malformed` | empty | the damaged archives of T06.07.04 (truncated at 10 offsets, central directory removed, garbage prefix, corrupted local header) |
| `hostile` | empty | the bomb corpus of T05.13.01 (high-ratio ZIP entry, overlapping entries, Zip64 with absurd counts, deep XML nesting, many attributes, huge image header, CFB chain loop and directory cycle, recursive SVG, big timing tree, agile encryption with a huge spin count), private store only |
| `m365`, `ppt2016-2021`, `libreoffice`, `google-slides`, `keynote-export`, `public-web` | empty | M1: the content of FR-TST-045 and FR-TST-046, with licenses and privacy reviews |
| `corpus/subsets/m0-smoke.txt` | no members | the smallest reviewed `team-authored` and `powersharp-generated` decks, one per format |
| `corpus/subsets/m1-roundtrip.txt` | no members | the reviewed files of the clean groups that every M1 round-trip run covers; never `malformed` or `hostile` |

The tests in `tests/PowerSharp.Tools.Tests/Corpus/InitialCorpusTests.cs` read the real `corpus/` directory and keep holding as files arrive: the ten manifests exist and validate, `report`, `check-licenses`, `privacy-check` and `notices --check` pass, every subset lists only active, reviewed files, and `m0-smoke` and `m1-roundtrip` contain no malformed or hostile file.
