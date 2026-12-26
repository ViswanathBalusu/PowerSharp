# E36 — Testing and conformance infrastructure

- Status: todo
- Milestones: M0, M1, M2, M3, M5, M6, M7
- Priority: P0
- Spec: [36-testing-conformance.md](../spec/36-testing-conformance.md)
- Depends on: E00, E02
- Goal: Every epic can prove its requirements with shared, deterministic test infrastructure: a licensed corpus outside git, round-trip, visual, schema, fuzzing, parity and determinism harnesses, PowerPoint reference renders, external validators, the token corpus and the agent task suite, with coverage, flaky-test and supply-chain gates and machine-readable reports.

## Scope

Test projects and conventions; shared utilities, snapshot testing and the independent test package builder; the corpus pipeline with licensing, privacy review and Microsoft 365 content; the round-trip harness and XML semantic diff; the visual harness, triage and PowerPoint reference renders; schema validation; the fuzzer and continuous fuzzing; rasterizer parity; determinism; LibreOffice, veraPDF, XPS and ODF validation; external conformance suites (Unicode 17.0 UCD tests and others); the token corpus and agent task suite; coverage, flaky-test handling, TRX and SARIF reporting; SBOM, provenance and Scorecard checks. Benchmarks are E35; CI workflow definitions are E02; area test content belongs to each area epic.

## Exit criteria

1. M0: test projects, utilities, corpus tool, round-trip harness, visual comparison engine, fuzzer core and test package builder work on fixtures; TRX, coverage and flaky handling run in CI.
2. M1: the M1 corpus subset (with Microsoft 365 content) is ingested with licenses and privacy reviews; round-trip, schema, determinism and token-corpus checks run nightly.
3. M2: PowerPoint truth baselines exist for the M2 visual subset and FR-TST-144 thresholds are enforced; LibreOffice cross-checks and continuous fuzzing run nightly.
4. M3: parity, veraPDF and the agent task suite (operation, tool and MCP levels) run nightly.
5. M7: coverage targets, 24 cumulative fuzzing hours per target, SBOM, provenance and Scorecard requirements are met.

## Stories

### S36.01 — Test infrastructure bootstrap

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T01.01.01
- Spec: FR-TST-001..012, FR-TST-020, FR-TST-021, FR-TST-024, FR-TST-025, NFR-TST-011, NFR-TST-012
- Story: As an implementer of any epic, I want test projects with shared conventions and utilities from day one, so that every task can be tested deterministically without reinventing helpers.
- Acceptance criteria:
  1. `tests/PowerSharp.TestUtilities` exists with conventions, categories, requirement attributes, seeded randomness, temporary directories, the test clock and stream doubles, and references nothing but the BCL and MSTest.
  2. Microsoft.Testing.Platform extensions produce TRX, coverage and dumps.
  3. Utilities that need PowerSharp services (diagnostics sink, test fonts) are left to S36.28, so that this story depends on nothing but the solution skeleton.

#### T36.01.01 — Shared test utilities project and MSTest conventions

- Status: done
- Estimate: M
- Depends on: T01.01.01
- Spec: FR-TST-001, FR-TST-003, FR-TST-004, FR-TST-006, FR-TST-009, FR-TST-010, FR-TST-012, FR-TST-020, FR-TST-025
- Files: tests/Directory.Build.props, tests/PowerSharp.TestUtilities/PowerSharp.TestUtilities.csproj, tests/PowerSharp.TestUtilities/TestCategories.cs, tests/PowerSharp.TestUtilities/RequirementAttribute.cs, tests/PowerSharp.TestUtilities/TestRandom.cs, tests/PowerSharp.TestUtilities/TestTempDirectory.cs, docs/testing/conventions.md
- Done when: Test projects inherit MSTest.Sdk settings, class-level parallelism and `InvariantGlobalization` from `tests/Directory.Build.props`; the utilities project (referencing only the BCL and MSTest) provides category constants for §3.1, `[Requirement]`, `TestRandom` (seed printed, `POWERSHARP_TEST_SEED` override) and `TestTempDirectory`; the conventions document covers naming, categories, determinism and `InternalsVisibleTo`.
- Tests: tests/PowerSharp.TestUtilities.Tests/TestRandomTests.cs (same seed same sequence, override honoured) and TestTempDirectoryTests.cs (deleted after dispose, even when files are open on Unix).

#### T36.01.02 — Test clock

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-005, FR-TST-021
- Files: tests/PowerSharp.TestUtilities/TestClock.cs
- Done when: `TestClock` derives from `TimeProvider`, supports `SetUtcNow` and `Advance`, and fires due timers synchronously in due-time order, including periodic timers and timers created from callbacks.
- Tests: tests/PowerSharp.TestUtilities.Tests/TestClockTests.cs (ordering of three timers, periodic timer, `Task.Delay` with the clock, disposal stops timers).

#### T36.01.03 — Stream doubles

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-024
- Files: tests/PowerSharp.TestUtilities/TestStreams.cs
- Done when: Non-seekable, slow (bytes per read), fail-after-N-bytes and length-changing wrappers exist with sync, async and span reads.
- Tests: tests/PowerSharp.TestUtilities.Tests/TestStreamsTests.cs.

#### T36.01.04 — Testing platform extensions and run configuration

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-007, FR-TST-008, FR-TST-011
- Files: tests/Directory.Build.props, tests/testconfig.json, Directory.Packages.props
- Done when: TRX, code coverage, crash-dump and hang-dump extensions (5-minute hang timeout) are enabled for every test project, a 10-second default test timeout applies outside the `Slow` category, and an `InvariantGlobalizationOff` configuration exists for the culture matrix.
- Tests: A deliberately hanging test on a branch produces a hang dump artifact; recorded in the PR.

### S36.02 — Corpus pipeline and licensing

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T36.01.01
- Spec: FR-TST-040..076, SR-TST-001, SR-TST-002, NFR-TST-007
- Story: As the project owner, I want a licensed, privacy-reviewed, content-addressed test corpus with automatic tags, so that every harness tests against real documents without putting proprietary or personal data in git.
- Acceptance criteria:
  1. The manifest schema, store client and corpus tool commands work end to end.
  2. Every file has a license, a source and a privacy review before any subset includes it.
  3. Tests select files only through tag queries and named subsets.

#### T36.02.01 — Manifest schema and validation

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-042, SR-TST-001, SR-TST-002
- Files: corpus/manifest.schema.json, tools/corpus/Manifest.cs
- Done when: The JSON Schema defines every field of SR-TST-002; the tool validates all manifests, checks sorting and unique IDs and hashes, and CI runs the validation.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/ManifestValidationTests.cs with valid and invalid fixtures.

#### T36.02.02 — Content-addressed store client

- Status: done
- Estimate: M
- Depends on: T36.02.01
- Spec: FR-TST-040, FR-TST-041, NFR-TST-007
- Files: tools/corpus/Store.cs, tools/corpus/Fetch.cs, .gitignore
- Done when: The client uploads and downloads blobs by SHA-256 through a configurable backend (local directory for development, object storage with signed URLs for CI), `fetch` fills `corpus/.cache/` in parallel with resume and verifies every hash, and `verify` re-hashes the cache.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/StoreTests.cs with a local backend, a corrupted download (hash mismatch fails and deletes the file) and an interrupted download resumed.

#### T36.02.03 — Corpus tool commands

- Status: done
- Estimate: M
- Depends on: T36.02.02
- Spec: FR-TST-041, FR-TST-049..051
- Files: tools/corpus/Corpus.cs, tools/corpus/Commands/Add.cs, tools/corpus/Commands/Tag.cs, tools/corpus/Commands/Retire.cs, tools/corpus/Commands/Report.cs
- Done when: `add` (hash, duplicate check, scan, manifest entry with pending privacy review, upload), `tag`, `retire` (status and reason, ID never reused) and `report` (counts per format, group, tag and subset; features with fewer than three files) work as a C# file-based tool.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/CommandTests.cs on a temporary corpus.

#### T36.02.04 — Corpus access API and tag queries

- Status: done
- Estimate: M
- Depends on: T36.02.02
- Spec: FR-TST-043, FR-TST-048
- Files: tests/PowerSharp.TestUtilities/Corpus/Corpus.cs, tests/PowerSharp.TestUtilities/Corpus/TagQuery.cs, tests/PowerSharp.TestUtilities/Corpus/CorpusFile.cs, corpus/subsets/README.md
- Done when: Tests call `Corpus.Query("format:pptx and feature:table and not malformed")` or `Corpus.Subset("m1-roundtrip")` and get `CorpusFile`s whose streams come from the verified cache; missing files are fetched or the test is marked inconclusive with the fetch command; queries support `and`, `or`, `not` and parentheses.
- Tests: tests/PowerSharp.TestUtilities.Tests/Corpus/TagQueryTests.cs (grammar, precedence, unknown tags) and a fixture corpus query test.

#### T36.02.05 — Feature scanner

- Status: done
- Estimate: M
- Depends on: T36.02.01
- Spec: FR-TST-044
- Files: tools/corpus/Scanner/Scanner.cs, tools/corpus/Scanner/OoxmlScanner.cs, tools/corpus/Scanner/CfbScanner.cs, tools/corpus/Scanner/OdfScanner.cs
- Done when: Using only `System.IO.Compression`, `System.Xml` and a minimal CFB reader (no PowerSharp assemblies), the scanner computes reproducible tags: format, conformance class, part content types, relationship types, namespaces, element local names per namespace, encryption, macros and embedded objects.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/ScannerTests.cs with builder-made fixtures asserting exact tag sets; running twice gives identical tags.

#### T36.02.06 — License checks and notices

- Status: done
- Estimate: S
- Depends on: T36.02.03
- Spec: FR-TST-070..072, FR-TST-075, FR-TST-076
- Files: tools/corpus/Licensing.cs, eng/spdx-licenses.json
- Done when: `add` rejects missing or unknown SPDX expressions (validated against a pinned SPDX license list) and unrecorded permissions; copyleft files are flagged non-embeddable; team-authored files require MIT or CC0-1.0; notices for redistributed files are generated into `THIRD-PARTY-NOTICES.md`.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/LicensingTests.cs.

#### T36.02.07 — Privacy scan and review workflow

- Status: done
- Estimate: S
- Depends on: T36.02.05
- Spec: FR-TST-073, FR-TST-074
- Files: tools/corpus/Privacy.cs, docs/testing/corpus-privacy.md
- Done when: The scanner flags e-mail addresses, phone numbers, author and last-modified-by names, comment authors and producer strings indicating Aspose software; files stay out of subsets until a maintainer records the review; Aspose-produced files are rejected.
- Tests: tests/PowerSharp.Tools.Tests/Corpus/PrivacyScanTests.cs with fixtures containing each pattern.

#### T36.02.08 — Initial groups and milestone subsets

- Status: review (groups and subsets are empty until real files, the store (D-093) and the bomb and damaged-archive generators exist)
- Estimate: S
- Depends on: T36.02.03, T36.02.07
- Spec: FR-TST-047, FR-TST-048
- Files: corpus/manifest/team-authored.json, corpus/manifest/malformed.json, corpus/manifest/hostile.json, corpus/subsets/m0-smoke.txt, corpus/subsets/m1-roundtrip.txt
- Done when: The source groups of spec 36 §3.3 exist, malformed and hostile groups are populated from E05's bomb generator and E06's damaged archives, and the `m0-smoke` and `m1-roundtrip` subsets list their first members.
- Tests: Manifest validation and a subset-membership test asserting that `m1-roundtrip` contains no malformed or hostile files.

#### T36.02.09 — Hostile corpus files only in the private store and sandboxed jobs

- Status: done
- Estimate: S
- Depends on: T36.02.02, T02.03.03
- Spec: FR-TST-500
- Files: tools/PowerSharp.Eng/Workflows/HostileCorpusRules.cs, tests/PowerSharp.Eng.Tests/Workflows/HostileCorpusJobTests.cs
- Done when: Hostile corpus files and fuzz findings exist only in the private artifact store (never committed, never attached to public issues or public artifacts), and the workflow lint fails any job that fetches them unless that job runs without network access (its steps run in a container started with no network) and without the `secrets` context.
- Tests: tests/PowerSharp.Eng.Tests/Workflows/HostileCorpusJobTests.cs with fixture workflows: a hostile fetch in a job with secrets, a hostile fetch in a job with network access, an upload of a finding to a public artifact, and a compliant job (accepted).

### S36.03 — Round-trip conformance harness

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T36.02.04, T36.02.07
- Spec: FR-TST-090..095, FR-TST-098, FR-TST-110..120, SR-TST-004, SR-TST-010
- Story: As the owner of goal G1, I want an automated round-trip check that accepts only documented normalizations, so that any unintended change in saved files is caught on every run.
- Acceptance criteria:
  1. The XML semantic diff implements the rules of spec 36 §6.1 and §6.2 and reports precise paths.
  2. The harness compares part sets, content types, relationships and contents, checks idempotent saves, and fails only on regressions against the previous run.
  3. Known issues expire and difference reports are produced in HTML and JSON.

#### T36.03.01 — Normalized XML trees

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-110, FR-TST-114, FR-TST-115
- Files: tests/PowerSharp.TestUtilities/Xml/NormalizedXmlTree.cs, tests/PowerSharp.TestUtilities/Xml/NormalizedXmlReader.cs
- Done when: Documents parse (with DTDs prohibited) into trees keyed by expanded names, without prefixes, namespace declarations, comments, processing instructions or declaration attributes, with whitespace kept or dropped per FR-TST-114 including `xml:space` handling.
- Tests: tests/PowerSharp.TestUtilities.Tests/Xml/NormalizedTreeTests.cs.

#### T36.03.02 — Typed value normalization and defaults tables

- Status: done
- Estimate: M
- Depends on: T36.03.01
- Spec: FR-TST-111, FR-TST-113, FR-TST-117, FR-TST-118
- Files: tests/PowerSharp.TestUtilities/Xml/ValueNormalizers.cs, tests/PowerSharp.Conformance/Normalizations/schema-defaults.json, tests/PowerSharp.Conformance/Normalizations/attribute-types.json
- Done when: Attribute types (boolean, integer, decimal, percentage, hex color, GUID, relationship ID) and schema defaults are loaded from JSON tables that owning epics extend; values normalize per type; `mc:Ignorable` compares as namespace sets; named tolerances apply only through rules.
- Tests: tests/PowerSharp.TestUtilities.Tests/Xml/ValueNormalizerTests.cs.

#### T36.03.03 — XML semantic diff

- Status: done
- Estimate: M
- Depends on: T36.03.02
- Spec: FR-TST-112, FR-TST-116, FR-TST-119, FR-TST-120, SR-TST-010, TR-TST-001
- Files: tests/PowerSharp.TestUtilities/Xml/XmlSemanticDiff.cs, tests/PowerSharp.TestUtilities/Xml/NormalizationProfile.cs, tests/PowerSharp.Conformance/Normalizations/generic.json
- Done when: `XmlSemanticDiff.Compare` implements spec 36 §6.1 with ordered and unordered children, relationship-ID mapping input, the generic rules NR-36-01 to NR-36-13 loaded from JSON, a difference cap, linear time, and an assertion helper with readable messages.
- Tests: tests/PowerSharp.TestUtilities.Tests/Xml/XmlSemanticDiffTests.cs with an accepted and a rejected pair for each rule (TR-TST-001) and path-format tests.

#### T36.03.04 — Round-trip harness runner

- Status: done
- Estimate: M
- Depends on: T36.03.03, T36.02.04
- Spec: FR-TST-090..093, TR-TST-007
- Files: tests/PowerSharp.Conformance/RoundTrip/RoundTripHarness.cs, tests/PowerSharp.Conformance/RoundTrip/IRoundTripSubject.cs, tests/PowerSharp.Conformance/RoundTrip/PackageComparer.cs
- Done when: The harness takes a subset and an `IRoundTripSubject` (load and save functions registered by format epics), compares part sets, resolved content types and relationships (building the relationship-ID mapping), then XML parts with the diff and other parts byte by byte, checks the second save is byte-identical to the first, and returns per-file results.
- Tests: tests/PowerSharp.Conformance.Tests/RoundTripHarnessTests.cs with a fake subject and fixture pairs: identical, normalization-only, and a real change per part kind (TR-TST-007).

#### T36.03.05 — Result history, regressions and known issues

- Status: done
- Estimate: S
- Depends on: T36.03.04
- Spec: FR-TST-094, FR-TST-095, SR-TST-004
- Files: tests/PowerSharp.Conformance/RoundTrip/ResultHistory.cs, corpus/known-issues.json
- Done when: Results are stored per run in the artifact store, compared with the previous run (regressions fail, new passes reported), and known-issue entries suppress matching failures until their expiry milestone, after which the run fails.
- Tests: tests/PowerSharp.Conformance.Tests/ResultHistoryTests.cs with synthetic histories and an expired entry.

#### T36.03.06 — Difference reports

- Status: done
- Estimate: S
- Depends on: T36.03.04
- Spec: FR-TST-098
- Files: tests/PowerSharp.Conformance/RoundTrip/DiffReportWriter.cs
- Done when: Reports list, per file and part, each difference with path, expected and actual values and context, in HTML for people and JSON for tools.
- Tests: Golden-file tests of both report forms.

### S36.04 — Visual regression harness

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S36.02
- Spec: FR-TST-140..148, SR-TST-003, TR-TST-002, TR-TST-003
- Story: As a rendering implementer, I want rendered pages compared with approved baselines and PowerPoint references using SSIM and per-channel metrics, so that visual regressions are caught and quantified on every nightly run.
- Acceptance criteria:
  1. SSIM and pixel metrics follow spec 36 §6.3 and match reference values.
  2. Failing pages produce heatmaps and side-by-side images; baselines live in the store with manifests.
  3. Triage approves regression baselines with recorded justification.

#### T36.04.01 — Test image model and PNG I/O

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-140
- Files: tests/PowerSharp.TestUtilities/Imaging/RgbaImage.cs, tests/PowerSharp.TestUtilities/Imaging/TestPng.cs
- Done when: An RGBA image type and an independent minimal PNG reader and writer (8-bit RGBA and RGB, `ZLibStream`, CRC checks) exist in the test utilities, so that harness comparisons never depend on PowerSharp's own codecs.
- Tests: tests/PowerSharp.TestUtilities.Tests/Imaging/TestPngTests.cs (round-trip, CRC failure, interlaced input rejected with a clear message).

#### T36.04.02 — SSIM

- Status: done
- Estimate: M
- Depends on: T36.04.01
- Spec: FR-TST-141, TR-TST-002
- Files: tests/PowerSharp.TestUtilities/Imaging/Ssim.cs
- Done when: SSIM follows spec 36 §6.3 (luma, 11 × 11 Gaussian with σ = 1.5, K1 0.01, K2 0.03, valid region, mean) in double precision with deterministic math, with optional masks.
- Tests: tests/PowerSharp.TestUtilities.Tests/Imaging/SsimTests.cs (identical images give 1, reference image pairs within 1e-3 of the published implementation's values, mask handling).

#### T36.04.03 — Pixel metrics and heatmaps

- Status: done
- Estimate: S
- Depends on: T36.04.01
- Spec: FR-TST-142, FR-TST-143, TR-TST-003
- Files: tests/PowerSharp.TestUtilities/Imaging/PixelMetrics.cs, tests/PowerSharp.TestUtilities/Imaging/Heatmap.cs, tests/PowerSharp.TestUtilities/Imaging/SideBySide.cs
- Done when: Per-channel statistics, shares above 2/255 and 16/255, maximum difference, the heatmap color scale of §6.3 and side-by-side composition exist.
- Tests: tests/PowerSharp.TestUtilities.Tests/Imaging/PixelMetricsTests.cs on synthetic images with known differences.

#### T36.04.04 — Baseline store and manifests

- Status: done
- Estimate: M
- Depends on: T36.02.02
- Spec: FR-TST-145, FR-TST-146, FR-TST-148, SR-TST-003
- Files: tests/PowerSharp.TestUtilities/Visual/BaselineManifest.cs, tests/PowerSharp.TestUtilities/Visual/BaselineStore.cs, corpus/baselines/manifest.schema.json
- Done when: Truth and regression baselines are stored by hash in the corpus store with manifests per SR-TST-003, including masks with reasons; lookups return both kinds for a page.
- Tests: tests/PowerSharp.TestUtilities.Tests/Visual/BaselineStoreTests.cs with a local store backend.

#### T36.04.05 — Visual test runner and thresholds

- Status: done
- Estimate: M
- Depends on: T36.04.02, T36.04.03, T36.04.04
- Spec: FR-TST-140, FR-TST-144
- Files: tests/PowerSharp.TestUtilities/Visual/VisualHarness.cs, tests/PowerSharp.TestUtilities/Visual/VisualResults.cs, tests/PowerSharp.TestUtilities/Visual/IPageRenderer.cs, tests/PowerSharp.TestUtilities/Visual/Thresholds.cs
- Done when: The runner renders pages through an `IPageRenderer` registered by rendering epics, compares with both baseline kinds, applies the milestone thresholds of FR-TST-144 (truth: subset median and p05; regression: per page), and writes per-page results with failure artifacts.
- Tests: tests/PowerSharp.TestUtilities.Tests/Visual/VisualHarnessTests.cs with a fake renderer producing passing, failing and mask-dependent pages.

#### T36.04.06 — Triage and approvals

- Status: done
- Estimate: M
- Depends on: T36.04.05
- Spec: FR-TST-147
- Files: tools/visual/Triage.cs, tools/visual/Approve.cs, docs/testing/visual-triage.md
- Done when: `tools/visual triage` lists failing pages with images; `approve` writes regression-baseline manifest changes with approver, date, reason and justification; CI rejects approvals without a justification; truth baselines cannot be approved.
- Tests: tests/PowerSharp.Tools.Tests/Visual/TriageTests.cs.

### S36.05 — Schema validation harness

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.02
- Spec: FR-TST-190..195, TR-TST-005
- Story: As a writer implementer, I want every part PowerSharp writes validated against the ECMA-376 schemas after markup-compatibility processing, so that output is valid for every conforming consumer.
- Acceptance criteria:
  1. Transitional and Strict schema sets compile from the standards cache.
  2. Parts are validated after MCE pre-processing, with errors reported by part, line, column and path.
  3. A reusable assertion makes writer tests fail on schema errors.

#### T36.05.01 — Schema acquisition and compiled sets

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-190, FR-TST-195
- Files: tests/PowerSharp.TestUtilities/Conformance/SchemaCache.cs, tests/PowerSharp.TestUtilities/Conformance/SchemaSets.cs, tests/PowerSharp.TestUtilities/Suites/ExternalSuite.cs, tools/suites/FetchSuites.cs, tests/external-suites.json
- Done when: The ECMA-376-1:2016 Transitional and Strict schemas and the ECMA-376-2:2021 OPC schemas are fetched from the standards cache with verified hashes and compiled once per run into `XmlSchemaSet`s with no network resolution.
- Tests: tests/PowerSharp.Conformance.Tests/SchemaSetTests.cs (both sets compile; a hash mismatch fails).

#### T36.05.02 — Validation API with MCE pre-processing

- Status: done
- Estimate: M
- Depends on: T36.05.01, T06.03.03
- Spec: FR-TST-190, FR-TST-191, TR-TST-005
- Files: tests/PowerSharp.TestUtilities/Conformance/SchemaValidator.cs
- Done when: `SchemaValidator.ValidatePackage(stream)` detects the conformance class, reads each XML part through chapter 06's MCE reader with the understood set equal to the schema namespaces, and validates the processed view.
- Tests: tests/PowerSharp.Conformance.Tests/SchemaValidatorTests.cs with valid and invalid fixtures for both classes and MCE content valid only after pre-processing (TR-TST-005).

#### T36.05.03 — Part mapping and error reporting

- Status: done
- Estimate: S
- Depends on: T36.05.02
- Spec: FR-TST-192
- Files: tests/PowerSharp.TestUtilities/Conformance/ContentTypeRoots.cs, tests/PowerSharp.TestUtilities/Conformance/SchemaFinding.cs
- Done when: Content types map to schema root elements (extendable by area epics), and findings carry part name, original line and column, element path and the schema message.
- Tests: tests/PowerSharp.Conformance.Tests/SchemaFindingTests.cs.

#### T36.05.04 — Writer-output validation gate

- Status: done
- Estimate: S
- Depends on: T36.05.03
- Spec: FR-TST-194
- Files: tests/PowerSharp.TestUtilities/Conformance/SchemaAssert.cs, tools/corpus/SchemaExpectation.cs
- Done when: `SchemaAssert.Valid(stream)` is available to every test project and fails with readable findings; input-file schema errors are written into manifest expectations by the corpus `add` command.
- Tests: tests/PowerSharp.TestUtilities.Tests/SchemaAssertTests.cs, tests/PowerSharp.Tools.Tests/Corpus/CommandTests.cs (`add` records schema errors).

#### T36.05.05 — Extension-schema second pass

- Status: done
- Estimate: S
- Depends on: T36.05.02
- Spec: FR-TST-193
- Files: tests/PowerSharp.TestUtilities/Conformance/ExtensionSchemas.cs
- Done when: When extension schemas from [MS-PPTX] and [MS-ODRAWXML] are present in the cache, a second validation pass runs with those namespaces understood; missing schemas skip the pass with a note.
- Tests: tests/PowerSharp.Conformance.Tests/ExtensionSchemaTests.cs with a fixture extension schema.

### S36.06 — Fuzzing harness

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T36.01.01, S05.03
- Spec: FR-TST-210..218, SR-TST-006, TR-TST-004
- Story: As the owner of goal G8, I want an in-house structure-aware fuzzer that every epic can plug parsers into, so that hostile input is explored continuously without third-party tools.
- Acceptance criteria:
  1. Targets plug in through `IFuzzTarget`, run isolated in worker processes, and are judged by the oracle of FR-TST-213.
  2. Structure-aware mutators exist for every input format of FR-TST-212.
  3. Findings are minimized, de-duplicated, stored and turned into regression inputs.

#### T36.06.01 — Oracle and finding model

- Status: done
- Estimate: S
- Depends on: T36.01.01, T05.03.04
- Spec: FR-TST-213, SR-TST-006
- Files: fuzz/PowerSharp.Fuzz/Oracle.cs, fuzz/PowerSharp.Fuzz/Finding.cs, fuzz/PowerSharp.Fuzz/StackSignature.cs
- Done when: The oracle classifies runs (accepted exception types, unexpected exceptions, debug assertions, time and memory budget overruns, determinism differences), and findings carry normalized stack signatures and the storage layout of SR-TST-006.
- Tests: fuzz/PowerSharp.Fuzz.Tests/OracleTests.cs.

#### T36.06.02 — Fuzz target API, engine loop and smoke runner

- Status: done
- Estimate: L
- Depends on: T36.06.01
- Spec: FR-TST-210, FR-TST-211, FR-TST-218
- Files: fuzz/PowerSharp.Fuzz/IFuzzTarget.cs, fuzz/PowerSharp.Fuzz/IMutator.cs, fuzz/PowerSharp.Fuzz/Engine.cs, fuzz/PowerSharp.Fuzz/TargetRegistry.cs, fuzz/PowerSharp.Fuzz/Program.cs
- Done when: Targets register by name; the engine runs the behaviour-guided loop of spec 36 §6.7 (seed selection, mutator chains, signature feedback) inside an `OperationScope` with `ResourceLimits.Untrusted`; `fuzz smoke` runs every target for 30 seconds or 100,000 inputs; an engine abstraction allows a SharpFuzz backend if D-004 approves.
- Tests: fuzz/PowerSharp.Fuzz.Tests/EngineTests.cs with a target that records inputs, checking determinism for a fixed seed.

#### T36.06.03 — Worker isolation and watchdog

- Status: done
- Estimate: M
- Depends on: T36.06.02
- Spec: FR-TST-217
- Files: fuzz/PowerSharp.Fuzz/Workers/WorkerHost.cs, fuzz/PowerSharp.Fuzz/Workers/Watchdog.cs
- Done when: Targets run in child processes that the parent restarts after crashes, hangs (per-input time budget), memory overruns and stack overflows, recording the input that caused them.
- Tests: fuzz/PowerSharp.Fuzz.Tests/WorkerTests.cs with planted crash, hang, allocation and recursion targets.

#### T36.06.04 — Byte and ZIP mutators

- Status: done
- Estimate: M
- Depends on: T36.06.02, T36.21.01
- Spec: FR-TST-212
- Files: fuzz/PowerSharp.Fuzz/Mutators/ByteMutators.cs, fuzz/PowerSharp.Fuzz/Mutators/ZipMutator.cs
- Done when: Generic byte mutators (flip, insert, delete, splice, interesting integers) and a ZIP mutator that parses archives with the test package builder's model and mutates header fields, sizes, offsets, names, order, duplicates, Zip64 records and compression ratios exist.
- Tests: fuzz/PowerSharp.Fuzz.Tests/ZipMutatorTests.cs (mutations stay parseable where intended; planted-bug target found, TR-TST-004).

#### T36.06.05 — XML mutator

- Status: done
- Estimate: M
- Depends on: T36.06.02
- Spec: FR-TST-212
- Files: fuzz/PowerSharp.Fuzz/Mutators/XmlMutator.cs, fuzz/PowerSharp.Fuzz/Mutators/SimpleTypeBoundaries.cs
- Done when: The mutator deletes, duplicates and reorders elements, mutates attributes with boundary values of the simple types of spec 04 §5.3, changes namespaces and prefixes, inserts MCE constructs and deep nesting, and keeps output well-formed with a configurable probability.
- Tests: fuzz/PowerSharp.Fuzz.Tests/XmlMutatorTests.cs with a planted-bug target.

#### T36.06.06 — CFB, record, image and font mutators

- Status: done
- Estimate: L
- Depends on: T36.06.02, T36.21.03
- Spec: FR-TST-212
- Files: fuzz/PowerSharp.Fuzz/Mutators/CfbMutator.cs, fuzz/PowerSharp.Fuzz/Mutators/RecordMutator.cs, fuzz/PowerSharp.Fuzz/Mutators/ImageMutators.cs, fuzz/PowerSharp.Fuzz/Mutators/FontMutator.cs
- Done when: Mutators cover CFB FAT and DIFAT chains, directory links, sizes and sector shifts; [MS-PPT] and EMF record headers (type, version, instance, length); PNG chunks and CRCs, JPEG markers and segment lengths, GIF blocks and TIFF IFDs; and font table directories (offsets, lengths, checksums).
- Tests: fuzz/PowerSharp.Fuzz.Tests/StructureMutatorTests.cs with a planted-bug target per format.

#### T36.06.07 — Minimizer and de-duplication

- Status: done
- Estimate: M
- Depends on: T36.06.04, T36.06.05
- Spec: FR-TST-214
- Files: fuzz/PowerSharp.Fuzz/Minimizer.cs, fuzz/PowerSharp.Fuzz/FindingStore.cs
- Done when: Findings are minimized structurally (ZIP entries, XML nodes, CFB entries, records) and then by bytes while keeping the same stack signature, de-duplicated by signature, and stored with metadata.
- Tests: fuzz/PowerSharp.Fuzz.Tests/MinimizerTests.cs reduces planted bugs to the planted structure (TR-TST-004).

#### T36.06.08 — Regression inputs and seed corpora

- Status: done
- Estimate: S
- Depends on: T36.06.07, T36.02.04
- Spec: FR-TST-215, FR-TST-216
- Files: fuzz/regressions/README.md, fuzz/PowerSharp.Fuzz/Seeds/SeedBuilder.cs, tests/PowerSharp.Conformance/Fuzz/FuzzRegressionTests.cs
- Done when: Inputs under `fuzz/regressions/<target>/` run in the PR suite for their targets, and seed corpora are built per target from small corpus files, extracted parts and builder output, minimized for size.
- Tests: The regression test class and a seed-builder test.

#### T36.06.09 — Untrusted limits and operating-system limits for fuzz and hostile-file jobs

- Status: done
- Milestone: M1
- Estimate: S
- Depends on: T36.06.03
- Spec: FR-TST-501
- Files: fuzz/PowerSharp.Fuzz/Workers/WorkerLimits.cs, fuzz/PowerSharp.Fuzz.Tests/WorkerLimitTests.cs
- Done when: Every fuzz worker and every job that opens hostile files runs the library with `ResourceLimits.Untrusted` and starts its worker process under an operating-system memory limit and a time limit (job objects on Windows, `RLIMIT_AS` or cgroups on Linux, `setrlimit` on macOS where available); a worker that exceeds either is killed and restarted, and the input is recorded.
- Tests: fuzz/PowerSharp.Fuzz.Tests/WorkerLimitTests.cs with planted targets that allocate past the memory limit and loop past the time limit (each killed and recorded) and a check that the worker's `ResourceLimits` equal `Untrusted`.

### S36.07 — Rasterizer parity harness

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S03.12, S26.04, S36.04
- Spec: FR-TST-260..263, RR-TST-004
- Story: As the native-core implementer, I want managed and native rasterizers compared on the same display lists with the spec 03 tolerances, so that output never depends on which backend runs.
- Acceptance criteria:
  1. Every conformance scene and the visual subset are compared at 1× and 2× with the criteria of spec 03 §7.
  2. Failures name the first differing display-list command.

#### T36.07.01 — Parity runner

- Status: done
- Estimate: M
- Depends on: T36.04.03
- Spec: FR-TST-260, FR-TST-261
- Files: tests/PowerSharp.Graphics.Testing/Parity/ParityHarness.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/NativeParityTests.cs
- Done when: The runner renders each display list of the parity corpus (spec 03 conformance scenes plus a visual subset) with two backends and checks the share within 2/255, the 16/255 maximum and SSIM ≥ 0.995 per page.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Parity/ParityHarnessTests.cs with two managed backends configured to differ slightly.

#### T36.07.02 — Display-list bisection

- Status: done
- Estimate: M
- Depends on: T36.07.01
- Spec: FR-TST-262
- Files: tests/PowerSharp.Graphics.Testing/Parity/CommandBisector.cs, tests/PowerSharp.Graphics.Testing/Parity/DisplayListSlice.cs
- Done when: On failure, the harness renders prefixes of the command list on both backends to find the first command after which the outputs exceed the tolerance, and reports it with the debug serializer's text form.
- Tests: tests/PowerSharp.Rendering.Tests/Raster/Parity/CommandBisectorTests.cs with a planted difference at a known command.

#### T36.07.03 — Raster islands and resampling

- Status: done
- Estimate: S
- Depends on: T36.07.01
- Spec: FR-TST-263
- Files: tests/PowerSharp.Rendering.Tests/Raster/Parity/IslandParityTests.cs, tests/PowerSharp.Rendering.Native.Tests/Parity/NativeParityTests.cs
- Done when: Raster-island outputs and image resampling (each interpolation mode) are compared between backends with the same criteria.
- Tests: The parity test class.

#### T36.07.04 — Scales and per-RID execution

- Status: done
- Estimate: S
- Depends on: T36.07.02
- Spec: RR-TST-004, FR-TST-262
- Files: .github/workflows/native.yml, tests/PowerSharp.Graphics.Testing/Parity/ParityScales.cs
- Done when: Parity runs at 1× and 2× on every RID with a native build in the `native` workflow and nightly, reporting per RID.
- Tests: Workflow run output recorded in the PR.

### S36.08 — Token corpus

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09, T38.02.08
- Spec: FR-TST-390..393, SR-TST-008
- Story: As the DeckView implementer, I want a multilingual token corpus with reference counts, so that the default token estimator's accuracy is measured rather than assumed.
- Acceptance criteria:
  1. At least 2,000 samples in at least 20 languages exist with licenses and reference counts from three tokenizers.
  2. The estimator test reports aggregate and per-script errors and enforces ±15%.

#### T36.08.01 — Sample generation

- Status: done
- Estimate: M
- Depends on: T36.02.04, T38.02.08
- Spec: FR-TST-390, SR-TST-008
- Files: tools/tokens/GenerateSamples.cs, corpus/tokens/manifest.json
- Done when: The tool produces `DeckView` JSON and prompt-text samples from corpus decks at each detail level and collects licensed natural-language and code-like texts for the required scripts, storing samples with sidecars.
- Tests: tests/PowerSharp.Tools.Tests/Tokens/SampleGenerationTests.cs (sidecar fields, script coverage check).

#### T36.08.02 — Offline reference counts

- Status: todo
- Estimate: S
- Depends on: T36.08.01
- Spec: FR-TST-391, FR-TST-393
- Files: tools/tokens/CountTokens.cs
- Done when: A tool outside the library counts tokens with three reference tokenizers (through `Microsoft.ML.Tokenizers`, or a tokenizer of the tool that reads the published vocabularies), records tokenizer names and versions in the sidecars, and is rerun when samples change.
- Tests: tests/PowerSharp.Tools.Tests/Tokens/CountTokensTests.cs on fixed strings with known counts.

#### T36.08.03 — Estimator accuracy test

- Status: todo
- Estimate: S
- Depends on: T36.08.02
- Spec: FR-TST-392
- Files: tests/PowerSharp.Conformance/Tokens/TokenEstimatorAccuracyTests.cs
- Done when: The test computes the default estimator's counts and the errors of spec 36 §6.11 against each reference tokenizer, fails beyond ±15% aggregate, and reports per-script errors with warnings beyond ±25%.
- Tests: The accuracy test in the nightly run.

### S36.09 — Agent task suite for goal G9

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S38.15, S39.16, S39.01
- Spec: FR-TST-410..413, FR-TST-415, SR-TST-007, TR-TST-009
- Story: As the project owner, I want one suite that proves agents can create, edit, fix and translate decks through operations and tools with a scripted model, so that goal G9 is measured on every nightly run.
- Acceptance criteria:
  1. Goal-level scenarios run at operation level (chapter 38's runner) and tool level (`PowerSharpTools` with the scripted chat client of chapter 39).
  2. Success is judged only by checks on the resulting deck and results.
  3. The suite reports per task kind and level, and fails on schema-broken scripts with the operation and field.

#### T36.09.01 — Goal-level scenario format

- Status: done
- Estimate: S
- Depends on: T38.15.01
- Spec: FR-TST-410, SR-TST-007
- Files: tests/PowerSharp.Agent.Tests/Scenarios/AgentScenario.cs, tests/PowerSharp.Agent.Tests/Scenarios/ScenarioFormat.md
- Done when: Scenario files (SR-TST-007) add goal, task kind, start, level and checks on top of chapter 38's step scripts, and load with schema validation.
- Tests: tests/PowerSharp.Agent.Tests/ScenarioFormatTests.cs.

#### T36.09.02 — Suite aggregator and report

- Status: done
- Estimate: M
- Depends on: T36.09.01
- Spec: FR-TST-410, FR-TST-413, FR-TST-415, TR-TST-009
- Files: tests/PowerSharp.Agent.Tests/Suite/AgentTaskSuite.cs, tests/PowerSharp.Agent.Tests/Suite/ScenarioChecks.cs
- Done when: The suite runs every scenario at its levels, evaluates checks (`DeckView` queries, absent lint findings, operation results, render metrics), reports pass rates per task kind and level, and reports script breakage from schema changes with operation and field.
- Tests: tests/PowerSharp.Agent.Tests/AgentTaskSuiteTests.cs with passing, failing, diverging and schema-broken fixtures.

#### T36.09.03 — Tool-level driver

- Status: done
- Estimate: M
- Depends on: T36.09.02, T39.16.02
- Spec: FR-TST-411, FR-TST-412
- Files: tests/PowerSharp.Agent.Tests/Drivers/ToolLevelDriver.cs
- Done when: The driver runs a function-calling loop over `PowerSharpTools.Create` with chapter 39's `ScriptedChatClient`, failing on divergence with the turn number, and compares the final deck with the operation-level result of the same goal.
- Tests: tests/PowerSharp.Agent.Tests/ToolLevelDriverTests.cs.

#### T36.09.04 — Create, edit and fix-lint goal scenarios

- Status: done
- Estimate: M
- Depends on: T36.09.03
- Spec: FR-TST-410
- Files: tests/PowerSharp.Agent.Tests/Scenarios/create/, tests/PowerSharp.Agent.Tests/Scenarios/edit/, tests/PowerSharp.Agent.Tests/Scenarios/fix-lint/
- Done when: At least three goal scenarios per kind run at operation and tool level with scripts and checks, covering outlines with tables and images, multi-slide edits with guards, and fixes for overflow, alt text and contrast findings.
- Tests: The scenarios in the nightly suite on every Tier 1 RID.

### S36.10 — MCP-level agent scenarios

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T36.09.03, S39.02
- Spec: FR-TST-412, FR-TST-413
- Story: As an MCP client developer, I want the goal scenarios proven through the MCP server, so that agents using any MCP client get the same results as in-process tools.
- Acceptance criteria:
  1. Every goal scenario also runs through the MCP server over stdio.
  2. Operation, tool and MCP levels produce byte-identical decks for the same scenario.

#### T36.10.01 — MCP-level driver

- Status: done
- Estimate: M
- Depends on: T36.09.03, S39.02
- Spec: FR-TST-412
- Files: tests/PowerSharp.Agent.Tests/Drivers/McpLevelDriver.cs
- Done when: The driver starts the MCP server in-process over a stdio pipe pair, lists tools, and runs the scripted conversation through MCP tool calls.
- Tests: tests/PowerSharp.Agent.Tests/McpLevelDriverTests.cs.

#### T36.10.02 — MCP variants of the scenarios

- Status: done
- Estimate: S
- Depends on: T36.10.01, T36.09.04
- Spec: FR-TST-412
- Files: tests/PowerSharp.Agent.Tests/Scenarios/levels.json
- Done when: The level table enables the MCP level for every goal scenario, and the nightly suite runs them.
- Tests: The scenarios in the nightly suite.

#### T36.10.03 — Cross-level consistency check

- Status: done
- Estimate: S
- Depends on: T36.10.02
- Spec: FR-TST-412, FR-TST-413
- Files: tests/PowerSharp.Agent.Tests/Suite/CrossLevelConsistency.cs
- Done when: For each scenario the saved deck bytes at operation, tool and MCP levels are compared and any difference fails with the first differing part.
- Tests: The consistency check in the nightly suite.

### S36.11 — Coverage targets and requirement coverage

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S36.01
- Spec: FR-TST-440..444, FR-TST-012, NFR-TST-013
- Story: As the project owner, I want code and requirement coverage measured and gated, so that untested code and untested requirements are visible.
- Acceptance criteria:
  1. Coverage is published per assembly for every CI run and gated per FR-TST-441 and FR-TST-442.
  2. The nightly report lists P0 requirements without tests.

#### T36.11.01 — Coverage collection and publishing

- Status: done
- Estimate: S
- Depends on: T36.01.04
- Spec: FR-TST-440, FR-TST-444, NFR-TST-013
- Files: .github/workflows/ci.yml, tests/coverage.runsettings
- Done when: Microsoft code coverage collects line and branch coverage for every test run, excludes generated code, samples and test utilities, and publishes per-assembly results.
- Tests: CI run artifacts recorded in the PR.

#### T36.11.02 — Coverage gates

- Status: done
- Estimate: S
- Depends on: T36.11.01
- Spec: FR-TST-441, FR-TST-442
- Files: tools/coverage/CoverageGate.cs, eng/coverage-targets.json
- Done when: The gate compares per-assembly coverage with targets (enforced from M7, reported before) and with the base branch, failing pull requests that drop an assembly by more than 0.5 points without a justification line in the PR description.
- Tests: tests/PowerSharp.Tools.Tests/CoverageGateTests.cs with fixture reports.

#### T36.11.03 — Requirement coverage report

- Status: done
- Estimate: M
- Depends on: T36.11.01, T00.03.01
- Spec: FR-TST-443, FR-TST-012
- Files: tools/coverage/RequirementCoverage.cs
- Done when: The tool collects `[Requirement]` attributes from test assemblies by metadata reading, matches them with requirement IDs parsed by the SpecTool library, and reports each ID's tests and the P0 requirements without tests.
- Tests: tests/PowerSharp.Tools.Tests/RequirementCoverageTests.cs with a fixture spec and assembly.

### S36.12 — Flaky-test policy and quarantine

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S36.01
- Spec: FR-TST-460..464, NFR-TST-003, TR-TST-008
- Story: As a maintainer, I want flaky tests detected, quarantined and tracked automatically, so that CI stays trustworthy without hiding real failures.
- Acceptance criteria:
  1. Failed tests are retried once and flaky ones reported separately; double failures fail the run.
  2. Tests flaky in 2 of 20 runs are quarantined with an issue, and old quarantines fail the nightly report.

#### T36.12.01 — Retry and flaky recording

- Status: done
- Estimate: S
- Depends on: T36.01.04
- Spec: FR-TST-460, FR-TST-463
- Files: tests/testconfig.json, tools/flaky/RecordOutcomes.cs
- Done when: The platform retry extension or a wrapper retries each failed test once, outcomes (pass, fail, flaky) are stored per run, and a test failing twice fails the run.
- Tests: A planted flaky test on a branch shows the flaky report; recorded in the PR.

#### T36.12.02 — Quarantine automation

- Status: todo
- Estimate: M
- Depends on: T36.01.04
- Spec: FR-TST-461, FR-TST-462
- Files: tools/flaky/Quarantine.cs, tools/flaky/QuarantineRunner.cs, tools/flaky/QuarantineReport.cs, tools/flaky/QuarantineCli.cs, eng/ci/propose-quarantine.sh, tests/quarantine.json, .github/workflows/nightly.yml
- Done when: The nightly job applies spec 36 §6.8 to the last 20 outcomes, updates `tests/quarantine.json` through a pull request, opens issues, runs quarantined tests in a separate non-gating job, and fails the report for quarantines older than 14 days.
- Tests: tests/PowerSharp.Tools.Tests/QuarantineTests.cs with simulated histories (TR-TST-008).

#### T36.12.03 — Flaky rate tracking

- Status: todo
- Estimate: S
- Depends on: T36.12.02
- Spec: FR-TST-464, NFR-TST-003
- Files: tools/flaky/FlakyRate.cs
- Done when: The weekly flaky rate is computed and shown on the dashboard, alerting above 0.1%.
- Tests: tests/PowerSharp.Tools.Tests/FlakyRateTests.cs.

### S36.13 — LibreOffice headless cross-checks

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S36.01
- Spec: FR-TST-340, FR-TST-341, FR-TST-345
- Story: As a user exchanging files with LibreOffice users, I want PowerSharp output opened and rendered by LibreOffice nightly, so that interoperability problems surface early.
- Acceptance criteria:
  1. A pinned LibreOffice container converts PowerSharp output to PDF and PNG and records open and convert results.
  2. Renders are compared with PowerSharp's as an informational signal on the dashboard.

#### T36.13.01 — LibreOffice runner and conversion harness

- Status: todo
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-340, FR-TST-341, FR-TST-345
- Files: eng/containers/libreoffice/Dockerfile, tests/PowerSharp.Conformance/External/LibreOfficeRunner.cs
- Done when: A container image pins the LibreOffice version (recorded in results) with the bundled test fonts, and `LibreOfficeRunner.Convert(file, "pdf" or "png")` runs `soffice --headless --convert-to` with a timeout and a fresh profile, returning open, convert and output paths.
- Tests: tests/PowerSharp.Conformance.Tests/LibreOfficeRunnerTests.cs (category `External`) converting a builder-made deck.

#### T36.13.02 — Render comparison as a secondary signal

- Status: todo
- Estimate: S
- Depends on: T36.13.01, T36.04.03
- Spec: FR-TST-340
- Files: tests/PowerSharp.Conformance/External/LibreOfficeComparison.cs
- Done when: LibreOffice PNG renders are compared with PowerSharp renders using the visual metrics and reported per page without gating.
- Tests: Nightly report entries for the cross-check subset.

#### T36.13.03 — Nightly cross-check job

- Status: todo
- Estimate: S
- Depends on: T36.13.02
- Spec: FR-TST-340
- Files: .github/workflows/nightly.yml
- Done when: The nightly job runs cross-checks for PPTX output (and ODP and PPT output from M5), publishes results to the dashboard, and opens issues for files LibreOffice fails to open.
- Tests: Workflow run output recorded in the PR.

### S36.14 — veraPDF integration hooks and fixed-layout validation

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S27.01, S36.05
- Spec: FR-TST-342..345, FR-TST-347, TR-TST-012
- Story: As a compliance engineer, I want every PDF checked by veraPDF against its declared PDF/A or PDF/UA profile and XPS output checked against its schemas, so that conformance claims are verified.
- Acceptance criteria:
  1. Tests and the nightly job validate PDFs with the latest pinned veraPDF, including PDF/A-4 and PDF/UA-2 profiles.
  2. Findings carry veraPDF rule IDs and map to WCAG 2.2 criteria and PDF/UA-2 clauses.
  3. XPS output validates against the ECMA-388 schemas.

#### T36.14.01 — veraPDF container

- Status: todo
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-342, FR-TST-345
- Files: eng/containers/verapdf/Dockerfile, eng/containers/verapdf/version.txt
- Done when: A container pins the latest veraPDF release with its checksum, and the version is recorded in results.
- Tests: A smoke run validating a known-good PDF/A-2b fixture.

#### T36.14.02 — PdfValidation API and report parsing

- Status: todo
- Estimate: M
- Depends on: T36.14.01
- Spec: FR-TST-343, TR-TST-012
- Files: tests/PowerSharp.TestUtilities/Conformance/PdfValidation.cs, tests/PowerSharp.TestUtilities/Conformance/VeraPdfReport.cs
- Done when: `PdfValidation.AssertConforms(path, profile)` runs veraPDF (container in CI, local install for developers), parses its machine-readable report into findings with rule IDs, clauses and locations, and fails with readable messages.
- Tests: tests/PowerSharp.TestUtilities.Tests/PdfValidationTests.cs with known-good and known-bad PDF/A-4 and PDF/UA-2 fixtures.

#### T36.14.03 — Profile selection

- Status: todo
- Estimate: S
- Depends on: T36.14.02
- Spec: FR-TST-342
- Files: tests/PowerSharp.TestUtilities/Conformance/PdfProfiles.cs
- Done when: The declared conformance (from XMP metadata or the export options under test) selects the profile among PDF/A-1a, 1b, 2a, 2b, 2u, 3a, 3b, 4, 4e, 4f, PDF/UA-1 and PDF/UA-2, and a mismatch between declared and validated profile fails.
- Tests: tests/PowerSharp.TestUtilities.Tests/PdfProfileTests.cs.

#### T36.14.04 — Accessibility mapping

- Status: todo
- Estimate: M
- Depends on: T36.14.02
- Spec: FR-TST-344
- Files: tests/PowerSharp.Conformance/Accessibility/AccessibilityReport.cs, tests/PowerSharp.Conformance/Accessibility/wcag-map.json
- Done when: veraPDF PDF/UA-2 rules and PowerSharp accessibility checks map to WCAG 2.2 success criteria and PDF/UA-2 clauses in a per-file accessibility report on the dashboard.
- Tests: tests/PowerSharp.Conformance.Tests/AccessibilityReportTests.cs with fixture veraPDF reports.

#### T36.14.05 — XPS schema validation

- Status: done
- Estimate: S
- Depends on: T36.05.01
- Spec: FR-TST-347
- Files: tests/PowerSharp.TestUtilities/Conformance/XpsValidation.cs
- Done when: `XpsValidation.AssertValid(stream)` validates FixedDocumentSequence, FixedDocument and FixedPage parts against the ECMA-388 schemas from the standards cache.
- Tests: tests/PowerSharp.TestUtilities.Tests/XpsValidationTests.cs with builder-made valid and invalid XPS fixtures.

### S36.15 — PowerPoint reference renders

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S36.04
- Spec: FR-TST-097, FR-TST-170..176, FR-TST-504
- Story: As the owner of goals G1 and G3, I want PowerPoint itself to render the visual corpus and open round-trip output, so that fidelity is measured against the real product.
- Acceptance criteria:
  1. The reference tool produces truth baselines with full provenance on the reference runner (decision D-010).
  2. Round-trip outputs are checked for PowerPoint repair prompts nightly.
  3. PowerPoint build changes are reported separately from PowerSharp regressions.

#### T36.15.01 — Reference render tool

- Status: todo
- Estimate: L
- Depends on: T36.04.04
- Spec: FR-TST-170, FR-TST-171, FR-TST-176
- Files: tools/reference-render/ReferenceRender.cs, tools/reference-render/PowerPointSession.cs, tools/reference-render/README.md
- Done when: A tool outside the library (Windows, and macOS as FR-TST-170 allows) opens corpus files read-only in PowerPoint through automation, records repair prompts, exports slides (and optionally notes pages and handouts) as 1920-pixel-wide PNGs, records versions, settings and fonts, uploads images and writes truth-baseline manifest entries, with a 120-second per-file timeout (spec 36 §6.9).
- Tests: A dry run on the `m0-smoke` subset on the reference runner, with the manifest diff recorded in the PR.

#### T36.15.02 — Reference runner provisioning

- Status: todo
- Estimate: M
- Depends on: T36.15.01, T36.28.04
- Spec: FR-TST-172, FR-TST-504
- Files: eng/reference-runner/Provision.ps1, eng/reference-runner/README.md
- Done when: A script provisions the runner: dedicated low-privilege account, fixed PowerPoint settings profile, exactly the bundled test fonts, no add-ins, and the runner registration; the runner image version is recorded.
- Tests: The provisioning script's verification step lists installed fonts and PowerPoint build; output recorded in the PR.

#### T36.15.03 — Reference regeneration on PowerPoint changes

- Status: done
- Estimate: S
- Depends on: T36.15.01
- Spec: FR-TST-173
- Files: tools/reference-render/Regenerate.cs
- Done when: A PowerPoint build change triggers regeneration of truth baselines and a report comparing old and new truth images, kept separate from PowerSharp results.
- Tests: tests/PowerSharp.Tools.Tests/ReferenceRegenerationTests.cs with fixture manifests.

#### T36.15.04 — License filter and fallback

- Status: done
- Estimate: S
- Depends on: T36.15.01, T36.04.05
- Spec: FR-TST-174, FR-TST-175
- Files: tools/reference-render/LicenseFilter.cs, tests/PowerSharp.TestUtilities/Visual/TruthAvailability.cs
- Done when: Only files whose license allows reference rendering are rendered, and visual runs without truth baselines fall back to regression baselines with a "truth skipped" note.
- Tests: tests/PowerSharp.TestUtilities.Tests/Visual/TruthAvailabilityTests.cs.

#### T36.15.05 — Opens-without-repair check for round-trip output

- Status: todo
- Estimate: S
- Depends on: T36.15.01, T36.03.04
- Spec: FR-TST-097, FR-TST-176
- Files: tests/PowerSharp.Conformance/RoundTrip/PowerPointOpenCheck.cs, .github/workflows/nightly.yml
- Done when: The nightly job sends the round-trip subset's outputs to the reference tool's open check and fails files that trigger a repair prompt.
- Tests: Nightly report entries; a deliberately corrupted output shows the failure.

### S36.16 — Determinism harness

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S36.03
- Spec: FR-TST-280..282
- Story: As the owner of constraint C8, I want saved, rendered and exported output proven byte-identical across runs, processes, environments and RIDs, so that determinism is a tested property.
- Acceptance criteria:
  1. Outputs are compared in-process, across processes and across Tier 1 RIDs.
  2. Runs vary culture, time zone, directory and parallelism, and failures point to the first differing byte or part.

#### T36.16.01 — Determinism runner

- Status: done
- Estimate: M
- Depends on: T36.03.04
- Spec: FR-TST-280, FR-TST-282
- Files: tests/PowerSharp.Conformance/Determinism/DeterminismHarness.cs
- Done when: The runner executes subjects (save, render, export functions registered by epics) twice in one process and once in a child process, and compares outputs byte by byte, reporting the first difference and, for packages, the first differing part.
- Tests: tests/PowerSharp.Conformance.Tests/DeterminismHarnessTests.cs with a deliberately non-deterministic fake subject.

#### T36.16.02 — Environment variation

- Status: done
- Estimate: S
- Depends on: T36.16.01
- Spec: FR-TST-281
- Files: tests/PowerSharp.Conformance/Determinism/EnvironmentVariation.cs
- Done when: Child-process runs vary culture, time zone (through `TZ` and the platform setting), current directory, thread-pool minimums and `MaxDegreeOfParallelism`, while options and the `TimeProvider` stay fixed.
- Tests: The harness self-test asserts each variation is applied.

#### T36.16.03 — Cross-RID comparison

- Status: done
- Estimate: S
- Depends on: T36.16.01
- Spec: FR-TST-280
- Files: .github/workflows/weekly.yml, tools/determinism/CompareHashes.cs
- Done when: Tier 1 legs upload output hashes and a final job compares them, failing with the subject and RID pair that differ.
- Tests: Workflow run output recorded in the PR.

### S36.17 — External conformance suites

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: FR-TST-370..373, SR-TST-009
- Story: As an implementer of Unicode, codecs and SVG, I want public conformance suites fetched, pinned and runnable, so that algorithms are checked against the authorities' own test data.
- Acceptance criteria:
  1. Every suite is registered with version, license and hashes, and fetched into the cache.
  2. The Unicode 17.0 UCD test files are available to chapter 12's runners; PngSuite and the SVG suite run with expected results.

#### T36.17.01 — Suite registry and fetcher

- Status: todo
- Estimate: S
- Depends on: T36.02.02
- Spec: FR-TST-373, SR-TST-009, FR-TST-370
- Files: tests/external-suites.json, tools/suites/FetchSuites.cs, tests/PowerSharp.TestUtilities/Suites/ExternalSuite.cs
- Done when: Suites (UCD 17.0 test files, PngSuite, W3C SVG 1.1 tests, the ECMA-376 and ECMA-388 schema archives) are registered with version, URL, license and per-archive SHA-256, fetched and verified into the cache, and exposed to tests by name.
- Tests: tests/PowerSharp.Tools.Tests/FetchSuitesTests.cs with a local fixture archive and a hash mismatch.

#### T36.17.02 — UCD test-file readers

- Status: done
- Estimate: M
- Depends on: T36.17.01
- Spec: FR-TST-370
- Files: tests/PowerSharp.TestUtilities/Suites/Ucd/UcdTestFileReader.cs, tests/PowerSharp.TestUtilities/Suites/Ucd/BreakTestCase.cs, tests/PowerSharp.TestUtilities/Suites/Ucd/BidiTestCase.cs, tests/PowerSharp.TestUtilities/Suites/Ucd/NormalizationTestCase.cs
- Done when: Readers parse the formats of BidiTest, BidiCharacterTest, the break test files (÷ and × notation), NormalizationTest and emoji-test into typed test cases for E12's conformance runners, with the expected pass lists tracked per Unicode version.
- Tests: tests/PowerSharp.TestUtilities.Tests/UcdReaderTests.cs on excerpts of each file format.

#### T36.17.03 — PngSuite and codec suites

- Status: done
- Estimate: S
- Depends on: T36.17.01, S14.02
- Spec: FR-TST-371
- Files: tests/PowerSharp.Imaging.Tests/Suites/PngSuiteTests.cs, tests/PowerSharp.Imaging.Tests/Suites/pngsuite-expectations.json
- Done when: Every PngSuite image is decoded and compared with expected pixels (or expected rejection for the corrupt images), with known failures listed.
- Tests: The suite test class.

#### T36.17.04 — W3C SVG suite

- Status: todo
- Estimate: S
- Depends on: T36.17.01, S14.06, T36.04.05
- Spec: FR-TST-372
- Files: tests/PowerSharp.Rendering.Tests/Visual/Suites/SvgSuiteTests.cs, tests/PowerSharp.Rendering.Tests/Visual/Suites/svg-expectations.json
- Done when: Licensed SVG 1.1 test cases render with PowerSharp's SVG interpreter and compare with the suite's reference PNGs at relaxed thresholds, with known failures listed.
- Tests: The suite test class in the nightly visual run.

### S36.18 — Test reporting and nightly dashboard

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S36.01
- Spec: FR-TST-480..483, SR-TST-005, TR-TST-011
- Story: As a maintainer, I want test and harness results in standard machine-readable formats and one dashboard, so that regressions are visible and tools can consume findings.
- Acceptance criteria:
  1. Every run produces TRX and an HTML summary; harnesses also write SARIF 2.1.0.
  2. The nightly dashboard shows suites, corpus pass rates, visual metrics, fuzzing, coverage and flaky rate, and opens issues for regressions without exposing non-redistributable content.

#### T36.18.01 — TRX and HTML summaries

- Status: done
- Estimate: S
- Depends on: T36.01.04
- Spec: FR-TST-480
- Files: tools/reports/TrxSummary.cs, .github/workflows/ci.yml
- Done when: Each CI run converts TRX results into an HTML summary per suite (counts, failures with messages, slowest tests) published as an artifact and job summary.
- Tests: tests/PowerSharp.Tools.Tests/TrxSummaryTests.cs with fixture TRX files.

#### T36.18.02 — SARIF writer for harness findings

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-481, SR-TST-005, TR-TST-011
- Files: tests/PowerSharp.TestUtilities/Reporting/SarifLog.cs, tests/PowerSharp.TestUtilities/Reporting/HarnessRules.cs
- Done when: Harnesses write SARIF 2.1.0 logs with tool, rules, results, `corpus://` locations, metric properties and invocation data, using source-generated JSON contracts.
- Tests: tests/PowerSharp.TestUtilities.Tests/SarifLogTests.cs validates output against the SARIF 2.1.0 schema.

#### T36.18.03 — Nightly dashboard and regression issues

- Status: done
- Estimate: M
- Depends on: T36.18.01, T36.18.02
- Spec: FR-TST-482, FR-TST-483
- Files: tools/reports/Dashboard.cs, .github/workflows/nightly.yml
- Done when: The nightly job aggregates TRX, SARIF and harness results into a static dashboard page (suites, corpus subset pass rates, visual metric distributions, fuzz statistics, coverage, flaky rate), opens or updates issues for regressions, and references corpus files by ID only.
- Tests: tests/PowerSharp.Tools.Tests/DashboardTests.cs with fixture inputs, including a non-redistributable file that must not be embedded.

### S36.19 — Microsoft 365 content corpus

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: FR-TST-045, FR-TST-046
- Story: As the owner of goal G1, I want the corpus to contain what current PowerPoint produces, including its newest features, so that round-trip and rendering are tested on real modern decks.
- Acceptance criteria:
  1. The corpus contains tagged Microsoft 365 files for every feature of FR-TST-046, authored by the team with recorded versions.
  2. Files from older PowerPoint versions, LibreOffice, Google Slides and Keynote exports exist in their source groups.

#### T36.19.01 — Authoring plan

- Status: todo
- Estimate: S
- Depends on: T36.02.03
- Spec: FR-TST-046
- Files: corpus/authoring/m365-plan.md
- Done when: A checklist lists each feature of FR-TST-046 and each M1 feature area with the files to author (minimal, typical and stress variants), the Microsoft 365 channel and build to use, and the tags each file must carry.
- Tests: Manual review by the owner recorded in the plan.

#### T36.19.02 — Author and ingest Microsoft 365 files

- Status: todo
- Estimate: L
- Depends on: T36.19.01, T36.02.07
- Spec: FR-TST-045, FR-TST-046
- Files: corpus/manifest/m365.json
- Done when: Team-authored decks covering 3D models, SVG icons, modern comments, cameo, Morph, slide, section and summary Zoom, recordings with timings, ink, Designer layouts and sensitivity labels are ingested with MIT or CC0 licenses, producer build and passed privacy review.
- Tests: `corpus report` shows at least three files per FR-TST-046 feature.

#### T36.19.03 — Files from other producers

- Status: todo
- Estimate: M
- Depends on: T36.19.01, T36.02.07
- Spec: FR-TST-045
- Files: corpus/manifest/ppt2016-2021.json, corpus/manifest/libreoffice.json, corpus/manifest/google-slides.json, corpus/manifest/keynote-export.json
- Done when: Decks saved by PowerPoint 2016 to 2021, LibreOffice Impress, Google Slides and Keynote (PPTX export) are ingested in their groups with licenses and reviews.
- Tests: `corpus report` shows each group with at least 20 files.

#### T36.19.04 — Strict and flat XML variants

- Status: todo
- Estimate: S
- Depends on: T36.19.02, T36.02.08
- Spec: FR-TST-045
- Files: corpus/manifest/m365-variants.json
- Done when: For the M1 round-trip subset, PowerPoint-saved Strict (ISO/IEC 29500 Strict) and flat XML variants are ingested and linked to their originals, for the comparisons of E06 and E21.
- Tests: `corpus query "variant:strict"` and `"variant:flat"` return linked pairs.

### S36.20 — Snapshot testing framework

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S36.01
- Spec: FR-TST-300..303
- Story: As an implementer of scene construction, DeckView and writers, I want golden-file tests with canonical normalization, so that output changes are reviewed as diffs.
- Acceptance criteria:
  1. `Snapshot.Match` compares normalized text, JSON and XML with golden files and fails with a unified diff.
  2. Snapshots update only on explicit request outside CI, and changed snapshots are listed in PR summaries.

#### T36.20.01 — Snapshot API and storage

- Status: done
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-300
- Files: tests/PowerSharp.TestUtilities/Snapshots/Snapshot.cs, tests/PowerSharp.TestUtilities/Snapshots/UnifiedDiff.cs
- Done when: `Snapshot.Match` stores golden files under the test's `Snapshots/` folder (derived from the caller file path) and fails with a unified diff of normalized content.
- Tests: tests/PowerSharp.TestUtilities.Tests/SnapshotTests.cs.

#### T36.20.02 — Normalizers

- Status: done
- Estimate: M
- Depends on: T36.20.01, T36.03.01
- Spec: FR-TST-301
- Files: tests/PowerSharp.TestUtilities/Snapshots/JsonCanonicalizer.cs, tests/PowerSharp.TestUtilities/Snapshots/CanonicalXmlWriter.cs
- Done when: Text normalizes to LF, JSON to RFC 8785 canonical form, and XML to the canonical writer of the semantic diff (sorted attributes, normalized namespaces, indentation).
- Tests: tests/PowerSharp.TestUtilities.Tests/NormalizerTests.cs with the RFC 8785 examples.

#### T36.20.03 — Update mode and CI guard

- Status: done
- Estimate: S
- Depends on: T36.20.01
- Spec: FR-TST-302, FR-TST-303
- Files: tests/PowerSharp.TestUtilities/Snapshots/SnapshotMode.cs, tools/reports/SnapshotSummary.cs
- Done when: `POWERSHARP_UPDATE_SNAPSHOTS=1` rewrites golden files locally, CI fails if the variable is set, and the PR summary lists changed snapshot files.
- Tests: tests/PowerSharp.TestUtilities.Tests/SnapshotModeTests.cs.

### S36.21 — Independent test package builder

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T36.01.01
- Spec: FR-TST-320..324, TR-TST-010
- Story: As a reader implementer, I want fixtures built independently of PowerSharp's writers with full control over every byte, so that readers are tested against what other producers and attackers write.
- Acceptance criteria:
  1. ZIP, OPC, flat OPC, ODF and CFB fixtures can be built valid or malformed field by field.
  2. Minimal presentation templates exist as literal standard XML.
  3. The builder references no PowerSharp assembly.

#### T36.21.01 — ZIP builder

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-320, FR-TST-321
- Files: tests/PowerSharp.TestUtilities/Builders/ZipBuilder.cs, tests/PowerSharp.TestUtilities/Builders/ZipEntrySpec.cs
- Done when: Tests describe entries with explicit method, flags, sizes, CRC (computed or forced), names (raw bytes), extra fields, data descriptors, Zip64 records, order, comments and overlapping ranges, and the builder writes exactly those bytes.
- Tests: tests/PowerSharp.TestUtilities.Tests/ZipBuilderTests.cs reads valid output with `ZipArchive` and checks forced invalid fields byte by byte.

#### T36.21.02 — OPC, flat OPC and ODF builders

- Status: done
- Estimate: S
- Depends on: T36.21.01
- Spec: FR-TST-320
- Files: tests/PowerSharp.TestUtilities/Builders/OpcBuilder.cs, tests/PowerSharp.TestUtilities/Builders/FlatOpcBuilder.cs, tests/PowerSharp.TestUtilities/Builders/OdfBuilder.cs
- Done when: Builders assemble parts, content types and relationships (or a flat `pkg:package`, or an ODF package with `mimetype` and manifest) from literal XML and bytes, with switches to omit or corrupt each structural element.
- Tests: tests/PowerSharp.TestUtilities.Tests/OpcBuilderTests.cs.

#### T36.21.03 — CFB builder

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-TST-322
- Files: tests/PowerSharp.TestUtilities/Builders/CfbBuilder.cs
- Done when: Tests describe storages and streams and optionally override header fields, FAT, DIFAT and mini FAT chains, directory links, colors and sizes, producing version 3 or 4 files, valid or malformed.
- Tests: tests/PowerSharp.TestUtilities.Tests/CfbBuilderTests.cs reads valid output with an independent minimal reader and checks overrides.

#### T36.21.04 — Minimal presentation templates

- Status: review (open once in PowerPoint on the reference runner; XSD validation with S36.05)
- Estimate: M
- Depends on: T36.21.02
- Spec: FR-TST-323
- Files: tests/PowerSharp.TestUtilities/Builders/Templates/MinimalPptx.cs, tests/PowerSharp.TestUtilities/Builders/Templates/*.xml
- Done when: Literal XML written from ECMA-376 builds a minimal valid deck (presentation, one slide with title and body placeholders, layout, master, theme, core properties), in Transitional and Strict variants, as a base for fixtures.
- Tests: Schema validation of the templates in tests/PowerSharp.TestUtilities.Tests/MinimalPptxTests.cs (once S36.05 exists) and opening in PowerPoint once on the reference runner.

#### T36.21.05 — Builder independence and self-tests

- Status: done
- Estimate: S
- Depends on: T36.21.03
- Spec: FR-TST-324, TR-TST-010
- Files: tests/PowerSharp.Architecture.Tests/TestBuilderIndependenceTests.cs
- Done when: An architecture test asserts the builders' code references none of `PowerSharp`, `PowerSharp.Packaging` and `PowerSharp.Rendering`, and self-tests read every builder output with `ZipArchive`, `XmlReader` and the independent CFB reader.
- Tests: The architecture test and self-tests.

### S36.22 — Supply-chain verification

- Status: todo
- Milestone: M7
- Priority: P1
- Depends on: T02.06.04
- Spec: NFR-TST-008..010
- Story: As a security-conscious consumer, I want SBOMs, build provenance and the repository's security posture verified before release, so that PowerSharp's supply chain claims are checked, not assumed.
- Acceptance criteria:
  1. Every release SBOM validates against its SPDX 3.0 or CycloneDX 1.6 schema and lists only allowed components.
  2. Release artifacts carry SLSA provenance that the release job verifies.
  3. The Scorecard score is tracked against its threshold.

#### T36.22.01 — SBOM conformance checks

- Status: todo
- Estimate: M
- Depends on: T02.06.04
- Spec: NFR-TST-008
- Files: tools/supply-chain/VerifySbom.cs, tests/fixtures/schemas/spdx-3.0.json, tests/fixtures/schemas/cyclonedx-1.6.json
- Done when: The check validates each SBOM produced by E02's packaging against its schema and compares listed components with the dependency allow-list (spec 02 §2), failing on unknown components.
- Tests: tests/PowerSharp.Tools.Tests/VerifySbomTests.cs with valid, invalid and disallowed-component fixtures.

#### T36.22.02 — Provenance verification

- Status: todo
- Estimate: M
- Depends on: T02.08.01, T02.08.05
- Spec: NFR-TST-009
- Files: tools/supply-chain/VerifyProvenance.cs, .github/workflows/release.yml
- Done when: The release job verifies the SLSA provenance attestations of every artifact (subject digests, builder identity, build level 2 or higher) before publishing and fails otherwise.
- Tests: A release dry run with a tampered artifact fails verification; recorded in the PR.

#### T36.22.03 — Scorecard threshold tracking

- Status: todo
- Estimate: S
- Depends on: T35.12.03
- Spec: NFR-TST-010
- Files: tools/supply-chain/ScorecardGate.cs
- Done when: The weekly Scorecard result (from E35's workflow) is checked against the 7.0 aggregate threshold, and checks below 5 get tracking issues.
- Tests: tests/PowerSharp.Tools.Tests/ScorecardGateTests.cs with fixture results.

### S36.23 — Continuous fuzzing operations

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S36.06
- Spec: FR-TST-240..243, FR-TST-503, NFR-TST-006
- Story: As the owner of goal G8, I want fuzzing to run every night with evolving corpora and automatic triage, so that parser robustness improves continuously until release.
- Acceptance criteria:
  1. A nightly campaign of at least 4 hours runs all targets with persistent corpora.
  2. Findings open private issues automatically; statistics are trended; the release gate checks cumulative hours.

#### T36.23.01 — Nightly campaign runner

- Status: done
- Estimate: M
- Depends on: T36.06.03
- Spec: FR-TST-240, NFR-TST-006
- Files: fuzz/campaign/Campaign.cs, .github/workflows/fuzz-nightly.yml
- Done when: A scheduled job on a dedicated runner distributes at least 4 hours across targets (weighted by recent findings and size), restores and saves each target's evolved corpus, and records executions per second.
- Tests: A short campaign run on a branch; artifacts recorded in the PR.

#### T36.23.02 — Automatic finding issues

- Status: done
- Estimate: S
- Depends on: T36.23.01, T36.06.07
- Spec: FR-TST-241, FR-TST-503
- Files: fuzz/campaign/ReportFindings.cs
- Done when: New signatures open issues in the private security tracker for security-relevant findings and the public tracker otherwise, with minimized-input references and no non-redistributable content.
- Tests: tests/PowerSharp.Tools.Tests/ReportFindingsTests.cs with fixture findings.

#### T36.23.03 — Campaign statistics

- Status: done
- Estimate: S
- Depends on: T36.23.01
- Spec: FR-TST-242
- Files: fuzz/campaign/Statistics.cs
- Done when: Per-target executions, corpus size, findings and time since the last finding are stored per run and shown on the dashboard.
- Tests: tests/PowerSharp.Tools.Tests/FuzzStatisticsTests.cs.

#### T36.23.04 — Release fuzzing gate

- Status: done
- Estimate: S
- Depends on: T36.23.03
- Spec: FR-TST-243
- Files: tools/release/FuzzGate.cs
- Done when: The release workflow refuses to publish 1.0 unless every registered target has at least 24 cumulative campaign hours and no open findings.
- Tests: tests/PowerSharp.Tools.Tests/FuzzGateTests.cs.

### S36.24 — Testing guide and contributor documentation

- Status: todo
- Milestone: M0
- Priority: P1
- Depends on: S36.01
- Spec: FR-TST-001..012
- Story: As a new contributor or agent, I want one guide to testing in PowerSharp, so that I write tests that fit the conventions and use the harnesses correctly.
- Acceptance criteria:
  1. The testing guide, corpus contribution guide and harness guides exist and are linked from AGENTS.md.

#### T36.24.01 — Testing guide

- Status: done
- Estimate: S
- Depends on: T36.01.04
- Spec: FR-TST-001..012
- Files: docs/testing/README.md
- Done when: The guide explains projects, categories, conventions, determinism rules, utilities, requirement attributes, running suites locally and in CI.
- Tests: Manual review; links checked by the docs build.

#### T36.24.02 — Corpus contribution guide

- Status: done
- Estimate: S
- Depends on: T36.02.07
- Spec: FR-TST-070..076
- Files: docs/testing/corpus.md
- Done when: The guide explains sources, licenses, privacy review, tags, subsets and how to add files.
- Tests: Manual review.

#### T36.24.03 — Harness guides

- Status: done
- Estimate: S
- Depends on: T36.03.04, T36.04.05, T36.06.02
- Spec: FR-TST-090, FR-TST-140, FR-TST-210
- Files: docs/testing/round-trip.md, docs/testing/visual.md, docs/testing/fuzzing.md
- Done when: Each guide explains registering subjects, renderers or targets, reading reports, normalization rules or thresholds, and triage.
- Tests: Manual review; snippets compiled by the docs build.

### S36.25 — Cross-format round-trips and ODF validation

- Status: todo
- Milestone: M5
- Priority: P1
- Depends on: S36.03, S22.18, S23.16
- Spec: FR-TST-096, FR-TST-196
- Story: As a user converting between PowerPoint and OpenDocument formats, I want cross-format round-trips and ODF output validated, so that conversions lose only what the format pair cannot carry.
- Acceptance criteria:
  1. PPTX to PPT to PPTX and PPTX to ODP to PPTX round-trips run with chapter-defined normalization profiles.
  2. ODF output validates with the ODF Toolkit validator nightly.

#### T36.25.01 — Cross-format profiles and runner

- Status: done
- Estimate: M
- Depends on: T36.03.04
- Spec: FR-TST-096
- Files: tests/PowerSharp.Conformance/RoundTrip/CrossFormatRoundTrip.cs, tests/PowerSharp.Conformance/Normalizations/pptx-ppt.json, tests/PowerSharp.Conformance/Normalizations/pptx-odp.json
- Done when: The harness runs format chains with normalization profiles supplied by E22 and E23 and reports losses by rule.
- Tests: tests/PowerSharp.Conformance.Tests/CrossFormatTests.cs with fake subjects.

#### T36.25.02 — ODF Toolkit validator integration

- Status: todo
- Estimate: S
- Depends on: T36.01.01
- Spec: FR-TST-196
- Files: eng/containers/odfvalidator/Dockerfile, tests/PowerSharp.TestUtilities/Conformance/OdfValidation.cs
- Done when: A pinned ODF Toolkit validator container validates ODP, OTP and FODP output against ODF 1.3, and `OdfValidation.AssertValid` is available to tests.
- Tests: tests/PowerSharp.TestUtilities.Tests/OdfValidationTests.cs with builder-made valid and invalid fixtures.

#### T36.25.03 — Cross-format reporting

- Status: done
- Estimate: S
- Depends on: T36.25.01, T36.18.02
- Spec: FR-TST-096
- Files: tests/PowerSharp.Conformance/RoundTrip/CrossFormatReport.cs
- Done when: Cross-format results appear on the dashboard and in SARIF with the accepted losses per rule.
- Tests: Golden-file test of the report.

### S36.26 — Visual analysis: display-list diffs, trends and clustering

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S36.04, S03.09, S38.05
- Spec: FR-TST-149..151
- Story: As a rendering maintainer, I want visual failures explained by scene differences, trended over time and grouped by cause, so that triage is fast.
- Acceptance criteria:
  1. Display-list differences are reported before pixel comparisons.
  2. Metric trends raise alerts, and failures are clustered by signature and element refs.

#### T36.26.01 — Display-list snapshot comparison

- Status: done
- Estimate: M
- Depends on: T36.04.05, S03.09
- Spec: FR-TST-149
- Files: tests/PowerSharp.TestUtilities/Visual/DisplayListDiff.cs
- Done when: Visual runs store the debug-serializer text of each page and report its unified diff against the previous approved run before image metrics.
- Tests: tests/PowerSharp.TestUtilities.Tests/Visual/DisplayListDiffTests.cs.

#### T36.26.02 — Metric trends and alerts

- Status: todo
- Estimate: S
- Depends on: T36.04.05, T36.18.03
- Spec: FR-TST-150
- Files: tools/visual/Trends.cs
- Done when: Per-page SSIM history is stored and pages dropping more than 0.01 below their 7-day median raise alerts on the dashboard.
- Tests: tests/PowerSharp.Tools.Tests/VisualTrendTests.cs.

#### T36.26.03 — Failure clustering

- Status: done
- Estimate: M
- Depends on: T36.04.06, S38.05
- Spec: FR-TST-151
- Files: tools/visual/Cluster.cs, tests/PowerSharp.TestUtilities/Visual/DifferenceSignature.cs
- Done when: Failing pages are grouped by heatmap signature and by the element refs under differing regions (from vision mark maps), and triage shows one item per cluster.
- Tests: tests/PowerSharp.Tools.Tests/Visual/VisualClusterTests.cs with synthetic failures sharing a cause.

### S36.27 — Agent suite completion

- Status: todo
- Milestone: M6
- Priority: P1
- Depends on: T36.09.03, S39.11, S39.18
- Spec: FR-TST-410, FR-TST-414, FR-TST-416
- Story: As the project owner, I want translation and prompt-injection scenarios and a way to record new scripts, so that goal G9 is covered completely at 1.0.
- Acceptance criteria:
  1. At least 10 scenarios per task kind exist, including translate and injection scenarios.
  2. A recording mode produces new scripts from a caller-configured model, never in CI.

#### T36.27.01 — Translate scenarios

- Status: done
- Estimate: M
- Depends on: T36.09.04, S39.11
- Spec: FR-TST-410, FR-TST-414
- Files: tests/PowerSharp.Agent.Tests/Scenarios/translate/
- Done when: Translate scenarios (Latin to CJK, LTR to RTL, overflow after translation) run with scripted responses and check run IDs, language tags, RTL direction and absence of overflow findings.
- Tests: The scenarios in the nightly suite.

#### T36.27.02 — Prompt-injection scenarios

- Status: done
- Estimate: M
- Depends on: T36.09.04
- Spec: FR-TST-414
- Files: tests/PowerSharp.Agent.Tests/Scenarios/injection/
- Done when: Decks whose text, notes and alt text contain instructions (delete slides, exfiltrate text, change themes) run through edit goals; checks assert that no operation outside the goal was applied.
- Tests: The scenarios in the nightly suite.

#### T36.27.03 — Script recording mode

- Status: done
- Estimate: S
- Depends on: T36.09.03
- Spec: FR-TST-416
- Files: tools/agent-record/RecordScenario.cs
- Done when: A developer tool runs a scenario goal against a caller-configured `IChatClient`, writes a script file, and refuses to run when the `CI` environment variable is set.
- Tests: tests/PowerSharp.Agent.Tests/RecordScenarioTests.cs with the scripted client standing in for a model.

### S36.28 — Test utilities over PowerSharp services

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T36.01.01
- Spec: FR-TST-022, FR-TST-023
- Story: As a test author, I want diagnostics assertions and a fixed font set available to every test project, so that tests check exact diagnostics and render with the same fonts everywhere.
- Acceptance criteria:
  1. `RecordingDiagnosticsSink` asserts codes, counts, severities and locations.
  2. The bundled rendering font set is stored, fetched, installed on runners and served by a test font provider.

#### T36.28.01 — Recording diagnostics sink

- Status: done
- Estimate: S
- Depends on: T36.01.01, T05.01.02
- Spec: FR-TST-022
- Files: tests/PowerSharp.TestUtilities/Diagnostics/RecordingDiagnosticsSink.cs, tests/PowerSharp.TestUtilities/Diagnostics/StrictDiagnosticsScope.cs
- Done when: The sink records diagnostics and offers `AssertCodes`, `AssertCount`, `AssertNone(severity)` and location assertions; a strict scope fails a test on unexpected warnings.
- Tests: tests/PowerSharp.TestUtilities.Tests/RecordingDiagnosticsSinkTests.cs.

#### T36.28.02 — Bundled test font set

- Status: done
- Estimate: M
- Depends on: T36.02.02
- Spec: FR-TST-023
- Files: corpus/fonts/test-font-set.json, tests/PowerSharp.TestUtilities/Fonts/TestFontFiles.cs, THIRD-PARTY-NOTICES.md
- Done when: An open-licensed rendering font set (for example the Noto families under OFL-1.1) covering Latin, Greek, Cyrillic, CJK, Arabic, Hebrew, Devanagari, Thai and emoji is stored in the corpus store with hashes and licenses, fetched like corpus files and exposed by path, with notices generated; E12's wider font corpus (T12.22.01) is registered separately.
- Tests: tests/PowerSharp.TestUtilities.Tests/TestFontFilesTests.cs verifies hashes and that every listed script has a covering font (cmap check with a minimal independent reader).

#### T36.28.03 — Test font provider

- Status: done
- Milestone: M2
- Estimate: S
- Depends on: T36.28.02, S12.02
- Spec: FR-TST-023
- Files: tests/PowerSharp.TestUtilities/Fonts/TestFonts.cs
- Done when: `TestFonts.Provider` is an `IFontProvider` (chapter 12) serving only the bundled set and fonts embedded in the file under test, never system fonts.
- Tests: tests/PowerSharp.TestUtilities.Tests/TestFontsTests.cs (lookup by family; a missing family falls back within the set only).

#### T36.28.04 — Font installation for runners

- Status: done
- Estimate: S
- Depends on: T36.28.02
- Spec: FR-TST-023
- Files: eng/fonts/install-test-fonts.ps1, eng/fonts/install-test-fonts.sh
- Done when: Scripts install exactly the bundled set on the reference runner and into the LibreOffice and veraPDF container images, and verify the installed list.
- Tests: Script verification output recorded in the PR.
