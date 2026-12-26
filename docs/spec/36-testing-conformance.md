# 36. Testing and conformance strategy

Status: Draft 0.1 · Area code: TST · Epic: [E36](../backlog/E36-testing-conformance.md) · Depends on: [00](00-overview.md), [01](01-architecture.md), [02](02-platform-build-packaging.md), [03](03-display-list.md), [05](05-diagnostics-limits-resources.md), [06](06-packaging.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

How PowerSharp proves that it meets its goals (spec 00 §2): the test projects and conventions, the shared test utilities, the licensed corpus, and the harnesses that every area epic uses.

In scope:

- **Test organization:** projects, categories, naming, determinism rules, timeouts, parallelism and the Microsoft.Testing.Platform extensions (ADR-0004).
- **Shared utilities:** test clock, temporary directories, diagnostics assertions, seeded randomness, bundled test fonts, stream doubles, the independent test package builder, and snapshot (golden-file) testing.
- **Corpus pipeline and licensing:** sources, the per-file manifest, SHA-256 content addressing, automatic feature tagging, milestone subsets, storage outside git, privacy review, and the Microsoft 365 PowerPoint content the corpus must contain.
- **Harnesses:** round-trip conformance with the XML semantic diff and its normalization rules; visual regression with SSIM, per-channel differences, heatmaps, baselines and triage; PowerPoint reference renders (decision D-010); schema validation with ECMA-376 Transitional and Strict XSDs after markup-compatibility pre-processing; the in-house structure-aware fuzzer (SharpFuzz optional, D-004) and continuous fuzzing; rasterizer parity (spec 03 §7); determinism.
- **External validators and suites:** LibreOffice headless cross-checks, veraPDF (latest release, including PDF/A-4 and PDF/UA-2 profiles), Info-ZIP tools, the ODF validator, the Unicode 17.0 UCD test files and other permissively licensed conformance suites.
- **AI verification:** the token corpus for the `DeckView` token estimator (FR-AIX-013) and the agent task suite with a scripted model (goal G9).
- **Quality gates and reporting:** coverage targets, requirement coverage, the flaky-test policy, TRX and SARIF 2.1.0 reports, the nightly dashboard, and supply-chain verification (SBOM, SLSA provenance, OpenSSF Scorecard).

Out of scope:

- Benchmarks and performance budgets ([35](35-nfr-performance.md)); this chapter only covers the time budgets of the test suites themselves.
- CI workflow definitions and runner provisioning ([02](02-platform-build-packaging.md#8-continuous-integration)); this chapter states what the workflows must run.
- The content of area tests: each area chapter's section 10 and epic define them, using the harnesses defined here.
- The MCP protocol conformance suite ([39](39-ai-services-mcp.md), TR-AIS-002), which reuses the agent scenario format defined here.
- The agent host, AG-UI, A2A and A2UI conformance and interoperability suites and the web app's unit, end-to-end and accessibility tests ([41](41-agent-host-web-app.md) section 10). They use the scripted model of this chapter and run in the `web` workflow of [02](02-platform-build-packaging.md#8-continuous-integration).
- Deck comparison as a user feature: chapter 40. The XML semantic diff here is test infrastructure.

## 2. Normative references

| Reference | Used for |
|---|---|
| ECMA-376-1:2016 (5th edition) Annex A schemas, Transitional and Strict; ECMA-376-2:2021 (5th edition) OPC schemas; ECMA-376-3:2015 (5th edition) markup compatibility | Schema validation harness |
| [MS-PPTX], [MS-ODRAWXML] (latest revisions), published extension schemas | Optional extension-schema validation |
| W3C Canonical XML Version 1.1 (2008); Exclusive XML Canonicalization 1.0 (2002) | Baseline for the XML semantic diff, which adds type-aware rules |
| RFC 8785 (2020), JSON Canonicalization Scheme | Canonical JSON in snapshot tests |
| Z. Wang, A. C. Bovik, H. R. Sheikh, E. P. Simoncelli, "Image quality assessment: from error visibility to structural similarity", IEEE Transactions on Image Processing 13(4), 2004 | SSIM |
| ITU-R BT.709-6 | Luma coefficients for SSIM |
| ISO 32000-2:2020; ISO 19005-4:2020 (PDF/A-4) and ISO 19005-1, -2, -3; ISO 14289-2:2024 (PDF/UA-2) and ISO 14289-1; veraPDF (latest release) validation profiles | PDF conformance checks |
| W3C WCAG 2.2 (2023) | Accessibility checks of exports |
| ECMA-388 (OpenXPS) schemas | XPS output validation |
| OASIS ODF 1.3 (2021) schemas; ODF Toolkit validator | ODF output validation |
| Unicode 17.0 UCD test files: BidiTest.txt, BidiCharacterTest.txt, LineBreakTest.txt, GraphemeBreakTest.txt, WordBreakTest.txt, SentenceBreakTest.txt, NormalizationTest.txt; UTS #51 emoji-test.txt | Unicode conformance tests |
| OASIS SARIF 2.1.0 (2020) | Machine-readable harness reports |
| SPDX 3.0 (2024); CycloneDX 1.6 (ECMA-424, 2024); SPDX License List (current) | SBOMs and corpus license identifiers |
| SLSA specification v1.0 or later; in-toto attestation framework | Build provenance |
| OpenSSF Scorecard (current release) | Repository security posture |
| PKWARE APPNOTE 6.3.10; [MS-CFB] (latest revision) | Test package builder and fuzz mutators |

## 3. Concepts and model

### 3.1 Test kinds and projects

| Kind | Category | Project | Runs | RIDs |
|---|---|---|---|---|
| Unit | `Unit` | `tests/<Assembly>.Tests` | every PR | Tier 1 (Tier 2 nightly) |
| Integration | `Integration` | `tests/PowerSharp.Integration.Tests` | every PR | Tier 1 |
| Round-trip | `RoundTrip` | `tests/PowerSharp.Conformance` | fast subset per PR, full nightly | linux-x64, win-x64 |
| Schema | `Schema` | `tests/PowerSharp.Conformance` | fast subset per PR, full nightly | linux-x64 |
| Visual | `Visual` | the test project of the assembly that draws; the harness is in `tests/PowerSharp.TestUtilities/Visual` | nightly | linux-x64 (spec 02 §3) |
| Parity | `Parity` | the test projects of the renderers; the harness is in `tests/PowerSharp.Graphics.Testing/Parity` | nightly and `native` workflow | every RID with a native build |
| Determinism | `Determinism` | `tests/PowerSharp.Conformance` | nightly, cross-RID weekly | Tier 1 |
| Fuzz | `Fuzz` | `fuzz/PowerSharp.Fuzz` | smoke per PR, campaign nightly | linux-x64 |
| External | `External` | `tests/PowerSharp.Conformance` | nightly | Linux containers with pinned tools |
| Reference | `ReferenceRunner` | `tools/reference-render` | on demand and nightly | Windows reference runner (D-010) |
| Agent | `Agent` | `tests/PowerSharp.Agent.Tests` | every PR (operation level), nightly (tool and MCP level) | linux-x64 |
| Slow | `Slow` | any | nightly | Tier 1 |

### 3.2 Shared test utilities

```csharp
namespace PowerSharp.Testing;                       // tests/PowerSharp.TestUtilities

public sealed class TestClock : TimeProvider        // deterministic time and timers
{
    public TestClock(DateTimeOffset start);
    public void Advance(TimeSpan by);
    public void SetUtcNow(DateTimeOffset value);
}
public sealed class TestTempDirectory : IDisposable { public string Path { get; } }
public sealed class RecordingDiagnosticsSink : IDiagnosticsSink
{
    public IReadOnlyList<Diagnostic> Diagnostics { get; }
    public void AssertCodes(params string[] expectedCodes);       // exact multiset
    public void AssertNone(DiagnosticSeverity atOrAbove);
}
public static class TestRandom { public static Random Create([CallerMemberName] string? test = null); }   // seed printed, overridable
public static class TestFonts { public static IFontProvider Provider { get; } }                         // bundled open-licensed fonts
public static class TestStreams
{
    public static Stream NonSeekable(Stream inner);
    public static Stream FailAfter(Stream inner, long bytes);
    public static Stream Slow(Stream inner, int bytesPerRead);
}
public static class Snapshot
{
    public static void Match(string actual, string snapshotName, SnapshotKind kind = SnapshotKind.Text,
        [CallerFilePath] string? file = null);
}
public static class Corpus
{
    public static IReadOnlyList<CorpusFile> Query(string tagQuery);
    public static Stream Open(CorpusFile file);
}
public sealed record CorpusFile(string Id, string Sha256, long Size, string Format, IReadOnlyList<string> Tags, CorpusExpectations Expectations);
```

### 3.3 Corpus

- Files live in a content-addressed store keyed by SHA-256, outside git; the repository holds `corpus/manifest/*.json` (one manifest per source group), `corpus/subsets/*.txt` (fixed membership per milestone subset), `corpus/known-issues.json` and the corpus tool.
- Developers and CI fetch files by hash into `corpus/.cache/` (ignored by git) and verify them.
- Source groups separate provenance: `m365` (current Microsoft 365 PowerPoint), `ppt2016-2021`, `libreoffice`, `google-slides`, `keynote-export`, `team-authored`, `public-web` (with licenses), `powersharp-generated`, `malformed`, `hostile`.
- Tags are computed by a scanner (formats, part types, element and attribute names, namespaces, relationship types, content types, features) plus manual tags; harnesses select files only through tag queries and named subsets.

### 3.4 Harness model

```csharp
namespace PowerSharp.Testing.Harness;

public sealed record XmlDiffOptions(NormalizationProfile Profile, int MaxDifferences = 1000);
public static class XmlSemanticDiff
{
    public static XmlDiffResult Compare(Stream expected, Stream actual, XmlDiffOptions options);
}
public sealed record XmlDifference(string Path, DifferenceKind Kind, string? Expected, string? Actual, string? AcceptedByRule);

public sealed record ImageComparison(double Ssim, double ShareAbove2, double ShareAbove16, int MaxChannelDifference,
    ChannelStats Red, ChannelStats Green, ChannelStats Blue, ChannelStats Alpha);
public static class ImageComparer
{
    public static ImageComparison Compare(RgbaImage expected, RgbaImage actual, ImageMask? mask = null);
    public static RgbaImage Heatmap(RgbaImage expected, RgbaImage actual);
}

public interface IFuzzTarget
{
    string Name { get; }
    InputFormat Format { get; }                     // Zip, Xml, Cfb, PptRecords, EmfRecords, Png, Jpeg, Gif, Tiff, Font, Text, Bytes
    void Run(ReadOnlySpan<byte> input, OperationScope scope);
}
public interface IMutator { string Name { get; } bool TryMutate(ReadOnlySpan<byte> input, Random random, IBufferWriter<byte> output); }

// The scripted model is the ScriptedChatClient of the chapter 39 test kit; operation-level scenarios use the
// scenario runner of chapter 38. This chapter adds goal-level scenarios and the suite that aggregates all levels.
public sealed record AgentScenario(string Id, AgentTaskKind Kind, string Goal, ScenarioStart Start,
    ScenarioLevel Level, string ScriptPath, IReadOnlyList<ScenarioCheck> Checks);
public enum AgentTaskKind { Create, Edit, FixLint, Translate }
public enum ScenarioLevel { Operations, Tools, Mcp }
public static class AgentTaskSuite { public static AgentSuiteReport Run(IEnumerable<AgentScenario> scenarios, AgentSuiteOptions options); }
```

### 3.5 Terms

| Term | Meaning |
|---|---|
| Subset | A named, versioned list of corpus IDs used by a harness at a milestone |
| Normalization rule | A documented, ID'd difference that the round-trip harness accepts (§6.2) |
| Truth baseline | A PowerPoint reference render of a page |
| Regression baseline | An approved PowerSharp render of a page |
| Finding | A failing input or result reported by a harness, with a rule ID |
| Scripted model | A deterministic `IChatClient` double that replays a scenario script |

## 4. Functional requirements

### 4.1 Test projects and conventions

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-001 | Every library assembly MUST have a unit test project `tests/<Assembly>.Tests` on `MSTest.Sdk` and Microsoft.Testing.Platform (ADR-0004). | P0 | M0 | C |
| FR-TST-002 | Cross-assembly tests MUST live in `tests/PowerSharp.Integration.Tests`, corpus-driven tests in `tests/PowerSharp.Conformance`, visual and parity tests in the test project of the assembly that draws, under the categories `Visual` and `Parity` (there is no project `PowerSharp.Visual`: where a backlog task names `tests/PowerSharp.Visual/<Area>/<File>`, the file goes to `tests/<Assembly>.Tests/<Area>/`), fuzz targets in `fuzz/PowerSharp.Fuzz` and agent scenarios in `tests/PowerSharp.Agent.Tests` (spec 02 §4). | P0 | M0 | A |
| FR-TST-003 | Tests MUST carry one of the `TestCategory` values of §3.1, and CI MUST select suites by category: per PR `Unit`, `Integration`, `Agent` and the fast `RoundTrip` and `Schema` subsets; nightly every category. | P0 | M0 | C |
| FR-TST-004 | Test methods MUST be named `Method_Condition_Expectation`, and data-driven tests MUST use `DataRow` or `DynamicData` with readable display names. | P1 | M0 | A |
| FR-TST-005 | Tests MUST NOT access the network, the user profile, system font directories or the wall clock; they MUST use `TestClock`, test temporary directories and the bundled test fonts. | P0 | M0 | C |
| FR-TST-006 | Random inputs MUST come from `TestRandom`, whose seed is printed on failure and can be fixed with the `POWERSHARP_TEST_SEED` environment variable. | P0 | M0 | U |
| FR-TST-007 | Tests outside the `Slow` category MUST finish in under 10 seconds each. | P0 | M0 | C |
| FR-TST-008 | Test projects MUST run with `InvariantGlobalization` on (spec 02 §5); the culture-matrix tests of chapter 04 MUST also run in a configuration with it off. | P0 | M0 | C |
| FR-TST-009 | Tests MUST run in parallel at class level by default; tests needing exclusivity MUST use `DoNotParallelize`. | P1 | M0 | C |
| FR-TST-010 | Tests MUST reach library internals only through `InternalsVisibleTo` granted to the library's own test project. | P1 | M0 | A |
| FR-TST-011 | Microsoft.Testing.Platform extensions MUST be enabled for TRX reports, code coverage, crash dumps and hang dumps with a 5-minute hang timeout per test. | P0 | M0 | C |
| FR-TST-012 | Tests that verify a requirement MUST carry `[Requirement("FR-…")]` attributes naming the requirement IDs they verify. | P0 | M0 | C |

### 4.2 Shared utilities

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-020 | `tests/PowerSharp.TestUtilities` MUST provide `TestClock`, `TestTempDirectory`, `RecordingDiagnosticsSink`, `TestRandom`, `TestFonts`, `TestStreams`, `Snapshot`, `Corpus` access, XML diff and image assertions, and host the cancellation and limit kits of chapter 05. | P0 | M0 | U |
| FR-TST-021 | `TestClock` MUST support setting and advancing time and MUST fire due timers synchronously in due-time order during `Advance`. | P0 | M0 | U |
| FR-TST-022 | `RecordingDiagnosticsSink` MUST let tests assert exact codes, counts, severities and locations, and MUST fail a test on unexpected warnings when the test opts into strict mode. | P0 | M0 | U |
| FR-TST-023 | `TestFonts` MUST provide a bundled set of open-licensed fonts covering Latin, Greek, Cyrillic, CJK, Arabic, Hebrew, Devanagari, Thai and emoji, used by every rendering test and installed on the reference runner, with licenses in `THIRD-PARTY-NOTICES.md`. | P0 | M1 | C |
| FR-TST-024 | `TestStreams` MUST provide non-seekable, slow, failing-after-N-bytes and length-changing stream wrappers. | P1 | M0 | U |
| FR-TST-025 | Test utilities MUST NOT depend on packages outside the test dependency list of spec 02 §2.2. | P0 | M0 | C |

### 4.3 Corpus pipeline

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-040 | Corpus files MUST be stored outside git in a content-addressed store keyed by SHA-256; the repository MUST hold only manifests, subset lists, known issues, tooling and small hand-written text expectation tables (such as the number-format pairs of chapter 16 in `corpus/charts/numfmt/`) under `corpus/`. | P0 | M0 | C |
| FR-TST-041 | `tools/corpus` MUST provide the commands `add`, `fetch`, `verify`, `scan`, `tag`, `query`, `retire` and `report`; `fetch` MUST download by hash into `corpus/.cache/` and verify every hash. | P0 | M0 | U |
| FR-TST-042 | Each corpus file MUST have a manifest entry with the fields of SR-TST-002. | P0 | M0 | C |
| FR-TST-043 | Harnesses MUST select corpus files only through tag queries (for example `format:pptx and feature:table and not malformed`) or named subsets. | P0 | M0 | U |
| FR-TST-044 | The scanner MUST compute tags reproducibly from file content (format, part types, element and attribute names, namespaces, relationship types, content types, encryption, macros); manual tags MAY be added and MUST be marked as manual. | P1 | M1 | U |
| FR-TST-045 | The corpus MUST contain files produced by current Microsoft 365 PowerPoint (with version and build recorded), PowerPoint 2016 to 2021, LibreOffice Impress, Google Slides and Keynote exports, and PowerSharp itself, each in its own source group. | P0 | M1 | M |
| FR-TST-046 | The corpus MUST contain current Microsoft 365 PowerPoint content: 3D models, SVG icons, modern comments, cameo (camera feed) objects, Morph transitions, slide, section and summary Zoom objects, recordings (audio, video and screen recordings with timings), ink, Designer layouts and sensitivity labels, each tagged. | P0 | M1 | M |
| FR-TST-047 | Malformed and hostile files MUST be tagged `malformed` or `hostile`, kept in separate source groups, and excluded from round-trip and visual subsets unless a test selects them. | P0 | M0 | U |
| FR-TST-048 | Named subsets per milestone (`m1-roundtrip`, `m2-visual`, `m3-pdf` and so on) MUST have fixed membership versioned in the repository, so that results are comparable across runs. | P0 | M0 | U |
| FR-TST-049 | `add` MUST run the scanner, validate the manifest against its schema, reject duplicates by hash, and require source, license and privacy-review fields. | P0 | M0 | U |
| FR-TST-050 | Retired files MUST remain in the manifest with status `retired` and a reason, and an ID MUST never be reused for different content. | P1 | M0 | C |
| FR-TST-051 | `report` MUST show counts per format, source group, tag and subset, and the features with fewer than three corpus files. | P1 | M1 | U |
| FR-TST-052 | Enhancement: the scanner MUST map tags to requirement IDs through the element and part tables of each chapter's serialization section, so that the report lists requirements without corpus coverage. | P2 | M2 | U |

### 4.4 Corpus licensing and privacy

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-070 | Every corpus file MUST carry an SPDX license expression or a reference to a recorded written permission, and `add` MUST reject files without one. | P0 | M0 | C |
| FR-TST-071 | Only files whose license allows redistribution MUST be marked `redistributable`; other files MUST be fetchable only by CI and authorized maintainers. | P0 | M0 | C |
| FR-TST-072 | Copyleft-licensed files (for example MPL-2.0 LibreOffice test documents) MAY be used for testing and MUST NOT be embedded in packages or samples (ADR-0009). | P0 | M0 | C |
| FR-TST-073 | Corpus files MUST NOT contain personal data of people who have not consented; each file MUST pass a privacy review recorded in its manifest entry, and the scanner MUST flag e-mail addresses, phone numbers, author names and comment authors for review. | P0 | M0 | M |
| FR-TST-074 | No file produced by Aspose software or taken from Aspose samples MAY enter the corpus (ADR-0006). | P0 | M0 | M |
| FR-TST-075 | Files the PowerSharp team creates with PowerPoint or LibreOffice MUST record author, tool version and purpose, and MUST be licensed MIT or CC0-1.0. | P0 | M0 | C |
| FR-TST-076 | `THIRD-PARTY-NOTICES.md` entries MUST be generated for redistributed corpus files whose licenses require attribution. | P1 | M1 | C |

### 4.5 Round-trip harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-090 | The round-trip harness MUST load each file of a subset, save it without edits to the same format, and compare input and output: XML parts with the semantic diff (§6.1), other parts byte by byte. | P0 | M0 | R |
| FR-TST-091 | Before comparing contents, the harness MUST compare part sets, resolved content types and relationships, mapping relationship IDs between input and output by source, type and target. | P0 | M0 | R |
| FR-TST-092 | Every accepted difference MUST cite a normalization rule (§6.2); any other difference MUST fail the file. | P0 | M0 | R |
| FR-TST-093 | The harness MUST also run load, save, load, save and require the two saved outputs to be byte-identical. | P0 | M1 | R |
| FR-TST-094 | The harness MUST record per-file results (pass, fail with differences, known issue), compare them with the previous run, and fail CI on regressions while reporting new passes. | P0 | M1 | R |
| FR-TST-095 | Known issues MUST be listed in `corpus/known-issues.json` with file ID, harness, difference signature, issue link and expiry milestone; an expired entry MUST fail the run. | P1 | M1 | C |
| FR-TST-096 | The harness MUST support cross-format round trips (PPTX to PPT to PPTX, PPTX to ODP to PPTX) with normalization profiles defined by chapters 22 and 23. A rule of a profile names the loss codes of which a step has to report one; a loss that nobody reported fails the file. | P1 | M5 | R |
| FR-TST-097 | Nightly, the round-trip subset's outputs MUST be opened in PowerPoint on the reference runner and any repair prompt MUST fail the file (goal G1). | P0 | M2 | C |
| FR-TST-098 | Difference reports MUST show for each difference the part, the element path, the expected and actual values and minimal context, in HTML and JSON. | P1 | M1 | U |

### 4.6 XML semantic diff

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-110 | The diff MUST parse both documents with the safe XML reader and compare elements by expanded name (namespace URI and local name), ignoring prefixes and where namespaces are declared. | P0 | M0 | U |
| FR-TST-111 | Attributes MUST be compared as sets keyed by expanded name; an attribute whose value equals its schema default MUST count as absent when the owning chapter's defaults table lists it. | P0 | M1 | U |
| FR-TST-112 | Child order MUST be significant except under elements whose content model is `xsd:all` or that the owning chapter lists as unordered. | P0 | M1 | U |
| FR-TST-113 | Values whose simple type is known MUST be compared after type-aware normalization: booleans ("1" and "true"), integers (leading zeros, '+'), decimals ("1.0" and "1"), percentages (Transitional integers and Strict strings), hex colors (case) and GUIDs (case). | P0 | M1 | U |
| FR-TST-114 | Whitespace-only text MUST be ignored between elements of element-only content and kept in mixed content, in text elements such as `a:t`, and under `xml:space="preserve"`. | P0 | M0 | U |
| FR-TST-115 | Comments, processing instructions and the XML declaration's encoding and standalone values MUST be ignored. | P0 | M0 | U |
| FR-TST-116 | Attributes of relationship-ID type (`r:id`, `r:embed`, `r:link`, `r:pict` and the others the owning chapters list) MUST be compared through the relationship mapping of FR-TST-091, not literally. | P0 | M1 | U |
| FR-TST-117 | `mc:Ignorable` values MUST be compared as sets of namespace URIs. | P1 | M1 | U |
| FR-TST-118 | Numeric comparison MUST be exact by default; normalization rules MAY allow a tolerance for named attributes (for example rounding to model precision, chapter 04). | P1 | M1 | U |
| FR-TST-119 | The diff MUST run in time linear in document size and stop after `MaxDifferences` differences per part. | P1 | M1 | B |
| FR-TST-120 | The diff MUST be usable outside the harness through `XmlSemanticDiff.Compare` and as a test assertion with a readable failure message. | P0 | M0 | U |

### 4.7 Visual regression harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-140 | The visual harness MUST render the pages of a subset with PowerSharp at the settings of §7, compare each page with its baselines, and fail pages whose metrics fall below their thresholds. | P0 | M0 | V |
| FR-TST-141 | SSIM MUST be computed on luma (BT.709 coefficients on gamma-encoded 8-bit values) with an 11 × 11 Gaussian window (σ = 1.5), K1 = 0.01, K2 = 0.03 and L = 255 over the valid region, reporting the mean over the image (Wang et al. 2004). | P0 | M0 | U |
| FR-TST-142 | Comparison MUST also report per-channel statistics (R, G, B, A), the share of pixels differing by more than 2/255 and by more than 16/255 in any channel, and the maximum difference. | P0 | M0 | U |
| FR-TST-143 | For each failing page the harness MUST produce a heatmap of per-pixel maximum channel difference, a side-by-side image (baseline, actual, heatmap) and the metrics, linked from the report. | P0 | M0 | U |
| FR-TST-144 | Thresholds MUST follow goal G3: against truth baselines, median SSIM ≥ 0.95 over the subset at M2 and ≥ 0.97 with p05 ≥ 0.92 at 1.0; against regression baselines, SSIM ≥ 0.999 and at most 0.1% of pixels above 2/255 per page. A page without a reference, or with a font that is not installed, is inconclusive with that reason. It is not a pass. | P0 | M2 | V |
| FR-TST-145 | Baselines MUST be of two kinds, truth (PowerPoint reference renders, §4.8) and regression (approved PowerSharp renders), and each page result MUST report both comparisons when both exist. | P0 | M1 | V |
| FR-TST-146 | Baseline images MUST be kept in the content-addressed store with a baseline manifest (SR-TST-003), never in git. | P0 | M0 | C |
| FR-TST-147 | A triage command MUST list failing pages with their images and let a maintainer approve new regression baselines, recording approver, date, reason and the requirement or issue that justifies the change. | P0 | M1 | M |
| FR-TST-148 | Per-page masks MUST be able to exclude regions (for example fields showing the current date) with a reason recorded in the baseline manifest. | P1 | M1 | V |
| FR-TST-149 | The harness MUST compare display-list snapshots (spec 03 §9) before images when both runs produce them, so that scene changes are reported precisely even when pixels stay within tolerance. | P1 | M2 | U |
| FR-TST-150 | The harness MUST trend per-page metrics across nightly runs and alert when a page's SSIM drops by more than 0.01 below its 7-day median. | P1 | M2 | V |
| FR-TST-151 | Enhancement: failing pages MUST be clustered by heatmap signature and by the element refs under the differing regions (from vision marks, spec 38 §8), so that one root cause appears as one triage item. | P2 | M3 | V |

### 4.8 PowerPoint reference renders

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-170 | Truth baselines MUST be produced by Microsoft PowerPoint with a tool outside the library code; constraint C3 applies to library code only. The reference platform is Windows, on a dedicated reference runner (decision D-010). The tool MAY also run PowerPoint for macOS. A picture of one platform is never a baseline of the other: a page can have one truth baseline for each platform, and a run compares with one platform only, by default Windows. The thresholds of FR-TST-144 apply to Windows. | P0 | M2 | M |
| FR-TST-171 | The reference tool MUST export each slide (and, when a subset asks and the platform can, notes pages and handouts) as PNG at 1920 pixels width, recording platform, PowerPoint version and build, operating system version, export settings, installed font files, color profile and runner image version. A picture of another width MUST be refused, not scaled. The tool MUST store the pixels only, because the exported files can name the account. | P0 | M2 | M |
| FR-TST-172 | The reference runner MUST have exactly the bundled test fonts installed, plus fonts embedded in the corpus file being rendered, so that both renderers lay out text with the same fonts. On a computer that is not the reference runner the baseline MUST record that other fonts were installed (`bundledFontsOnly` false). | P0 | M2 | M |
| FR-TST-173 | Truth baselines MUST be regenerated when the PowerPoint build changes, and differences between old and new truth baselines MUST be reported separately, so that PowerPoint changes are not mistaken for PowerSharp regressions. | P1 | M2 | M |
| FR-TST-174 | Truth baselines MUST be produced only for corpus files whose license allows it, and stored with their provenance. | P0 | M2 | C |
| FR-TST-175 | When the reference runner is unavailable, visual runs MUST compare against regression baselines only and report that truth comparisons were skipped. | P1 | M2 | V |
| FR-TST-176 | The reference tool MUST record whether PowerPoint opened each file without a repair prompt, which provides the "opens without repair" check of goal G1. The tool MUST NOT answer a dialog of PowerPoint or of the operating system, change a permission, or touch a presentation that it did not open. On Windows it opens files with the repair switched off, so PowerPoint refuses such a file. PowerPoint for macOS asks a person: the file is recorded as "no answer", and the run ends. | P0 | M2 | M |

### 4.9 Schema validation harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-190 | The schema harness MUST validate XML parts against the ECMA-376-1:2016 Transitional or Strict schemas (by detected conformance class) and the ECMA-376-2:2021 OPC schemas with a compiled `XmlSchemaSet` loaded from the standards cache. | P0 | M0 | C |
| FR-TST-191 | Before validation, each part MUST be processed by the MCE reader of chapter 06 configured to understand exactly the namespaces of the schema set, so that ignorable extensions are removed and `mc:AlternateContent` choices are selected as a conforming consumer would. | P0 | M0 | C |
| FR-TST-192 | Parts MUST be mapped to their schema root elements by content type, and errors MUST be reported with part name, line, column, element path and schema message. | P0 | M0 | U |
| FR-TST-193 | Enhancement: when the extension schemas published with [MS-PPTX] and [MS-ODRAWXML] are in the cache, the harness MUST validate extension content in a second pass with those namespaces understood. The schemas are read from the published documents, which are downloaded and never committed. | P2 | M2 | C |
| FR-TST-194 | Every file PowerSharp writes in round-trip, generation and operation tests MUST pass schema validation; schema errors in input files MUST be recorded as expectations in their manifest entries. | P0 | M1 | C |
| FR-TST-195 | Schema files MUST be fetched from the standards cache with verified SHA-256 (FR-GEN-005) and committed only when their license allows redistribution. | P0 | M0 | C |
| FR-TST-196 | ODF output MUST be validated nightly with the ODF Toolkit validator against the ODF 1.3 schemas, and flat XML outputs (flat OPC, FODP) as standalone documents. | P1 | M5 | C |

### 4.10 Fuzzing harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-210 | The fuzzing harness MUST be an in-house, structure-aware mutation fuzzer (ADR-0004 option B) with behaviour-guided scheduling (§6.7), and MUST also support SharpFuzz with libFuzzer as an optional coverage-guided engine if decision D-004 approves it. | P0 | M0 | F |
| FR-TST-211 | A fuzz target MUST implement `IFuzzTarget` (name, input format, `Run`) and run each input inside an `OperationScope` with `ResourceLimits.Untrusted`. | P0 | M0 | U |
| FR-TST-212 | The harness MUST provide structure-aware mutators for ZIP (header fields, sizes, offsets, names, order, duplication, Zip64 records, ratio bombs), XML (element deletion, duplication and reordering, attribute mutation, boundary values from chapter 04's simple-type ranges, namespace and prefix changes, MCE constructs, deep nesting), CFB (FAT and DIFAT chains, directory links, sizes, sector shifts), binary records ([MS-PPT] and EMF record headers: type, version, instance, length), images (PNG chunks and CRCs, JPEG markers and segment lengths, GIF blocks, TIFF IFDs) and fonts (table directory offsets, lengths, checksums), plus generic byte mutators. | P0 | M1 | F |
| FR-TST-213 | The oracle MUST fail an input on: an exception other than `PowerSharpException` subtypes, `OperationCanceledException` and documented `ArgumentException`s; a debug assertion; exceeding the per-input time budget (10 s by default) or the memory budget; or different results on a repeated run when the target requests a determinism check. | P0 | M0 | F |
| FR-TST-214 | Failing inputs MUST be minimized (structure-aware delta debugging, then byte-level), de-duplicated by a normalized stack signature, and stored with seed, target and engine version (SR-TST-006). | P0 | M1 | F |
| FR-TST-215 | Each fixed finding MUST become a regression input under `fuzz/regressions/<target>/` that runs in the PR suite. | P0 | M1 | F |
| FR-TST-216 | Seed corpora MUST be built per target from small corpus files, extracted parts and test package builder output, minimized for size. | P1 | M1 | F |
| FR-TST-217 | Targets MUST run in child worker processes with a watchdog for hangs, memory and stack overflow, so that a crash does not end a campaign. | P0 | M1 | F |
| FR-TST-218 | The PR smoke run MUST execute each target for 30 seconds or 100,000 inputs, whichever comes first, and the nightly run each target for at least 10 minutes. | P0 | M1 | F |

### 4.11 Continuous fuzzing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-240 | Enhancement: continuous fuzzing MUST run nightly on a dedicated runner for at least 4 hours across all targets, keeping each target's evolved corpus between runs. | P1 | M2 | F |
| FR-TST-241 | New findings MUST open issues automatically with the minimized input reference, stack signature and target, and MUST NOT attach non-redistributable content to public issues. | P1 | M2 | F |
| FR-TST-242 | Campaign statistics (executions per second, corpus size, findings, time since the last finding) MUST be reported per target and trended. | P2 | M2 | F |
| FR-TST-243 | Before 1.0, every target MUST have run at least 24 cumulative hours with no open findings (goal G8). | P0 | M7 | F |

### 4.12 Rasterizer parity

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-260 | The parity harness MUST render every page of the parity corpus with the managed rasterizer and the native core at the same settings and apply spec 03 §7: at least 99.9% of pixels within 2/255 per channel, no pixel above 16/255, and SSIM ≥ 0.995 per page. | P0 | M3 | V |
| FR-TST-261 | The parity corpus MUST consist of the display-list conformance scenes of spec 03 (every command, paint, stroke, blend mode and effect) plus a visual-corpus subset. | P0 | M3 | V |
| FR-TST-262 | Parity tests MUST run on every RID with a native build, and a failure MUST report the first display-list command whose output differs, found by bisecting the command list. | P1 | M3 | V |
| FR-TST-263 | The harness MUST also compare raster-island output and image resampling between the backends. | P1 | M3 | V |

### 4.13 Determinism harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-280 | The determinism harness MUST save, render and export a corpus subset twice in one process, in two processes, and on every Tier 1 RID, and require byte-identical outputs (constraint C8). | P0 | M1 | U |
| FR-TST-281 | Runs MUST vary culture, time zone, current directory, thread-pool size and `MaxDegreeOfParallelism`, while keeping options and the `TimeProvider` fixed. | P0 | M1 | U |
| FR-TST-282 | A failure MUST report the first differing output and byte offset, and for packages the first differing part. | P1 | M1 | U |

### 4.14 Snapshot testing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-300 | `Snapshot.Match` MUST compare an output (display-list text, `DeckView` JSON, prompt text, XML parts, diagnostics lists) with a golden file under the test's `Snapshots/` folder and fail with a unified diff. | P0 | M0 | U |
| FR-TST-301 | Outputs and golden files MUST be normalized before comparison: LF line ends, JSON canonicalized per RFC 8785, XML written by the diff's canonical writer. | P0 | M0 | U |
| FR-TST-302 | Golden files MUST be updated only when `POWERSHARP_UPDATE_SNAPSHOTS=1` is set, never in CI. | P0 | M0 | C |
| FR-TST-303 | CI MUST list changed snapshot files in the pull-request summary so that reviewers check them like code. | P1 | M1 | M |

### 4.15 Independent test package builder

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-320 | `TestPackageBuilder` MUST build OPC packages (ZIP and flat OPC), ODF packages and compound files from explicit parts, entries and streams without PowerSharp's writers, so that readers are tested against independent input. | P0 | M0 | U |
| FR-TST-321 | The ZIP builder MUST let tests control every header field (method, flags, sizes, CRC, names, extra fields, data descriptors, Zip64 records, entry order and overlapping ranges) to build valid and malformed archives. | P0 | M0 | U |
| FR-TST-322 | The CFB builder MUST let tests control header fields, FAT and DIFAT chains, directory entries and links, including invalid structures. | P0 | M0 | U |
| FR-TST-323 | The builder MUST provide minimal valid presentation templates (a slide with title and body placeholders, its layout, master and theme) written as literal XML from the standard, as starting points for fixtures. | P0 | M1 | U |
| FR-TST-324 | The builder MUST NOT reference the `PowerSharp`, `PowerSharp.Packaging` or `PowerSharp.Rendering` assemblies; it MAY use `System.IO.Compression`, `System.IO.Hashing` and `System.Xml`. | P0 | M0 | A |

### 4.16 External validators

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-340 | LibreOffice headless cross-checks MUST convert PowerSharp-written PPTX, ODP and PPT files with `soffice --headless --convert-to` to PDF and PNG, record whether each file opened and converted, and compare the renders with PowerSharp's as a secondary signal that does not gate merges. | P1 | M2 | C |
| FR-TST-341 | Cross-check runners MUST pin the LibreOffice version in their container image and record it in results. | P1 | M2 | C |
| FR-TST-342 | Every PDF produced by the PDF test suite MUST be validated with the latest veraPDF release against the profile of its declared conformance: PDF/A-1a, 1b, 2a, 2b, 2u, 3a, 3b, 4, 4e, 4f, PDF/UA-1 or PDF/UA-2. | P0 | M3 | C |
| FR-TST-343 | `PdfValidation.AssertConforms(path, profile)` MUST call veraPDF from tests and the nightly job, parse its machine-readable report into findings with rule IDs, and pin the veraPDF version. | P0 | M3 | U |
| FR-TST-344 | Accessibility results of exports MUST be mapped to WCAG 2.2 success criteria and PDF/UA-2 clauses in the report, combining veraPDF rules and PowerSharp's own checks. | P1 | M3 | C |
| FR-TST-345 | External tools MUST run only in CI containers or on the reference runner with pinned versions and checksums, never inside library code or ordinary unit tests. | P0 | M0 | C |
| FR-TST-346 | Linux CI images MUST include Info-ZIP `unzip` and `zipinfo` for ZIP verification (chapter 06). | P1 | M1 | C |
| FR-TST-347 | XPS output MUST be validated against the ECMA-388 schemas. | P2 | M3 | C |

### 4.17 External conformance suites

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-370 | The Unicode 17.0 UCD test files listed in §2 MUST be registered in the external-suite registry and fetched with verified hashes for chapter 12's conformance runners; moving to a new Unicode version MUST update the files and the expected pass lists in one change. | P0 | M2 | U |
| FR-TST-371 | Codec tests MUST run PngSuite and other permissively licensed codec test sets with expected decode results (chapter 14). | P1 | M2 | U |
| FR-TST-372 | SVG tests MUST use the W3C SVG 1.1 test suite where its license permits, comparing PowerSharp renders with the suite's reference images at relaxed thresholds. | P2 | M2 | V |
| FR-TST-373 | Each external suite MUST be registered in `tests/external-suites.json` (SR-TST-009). | P0 | M2 | C |

### 4.18 Token corpus

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-390 | The token corpus MUST contain at least 2,000 samples of `DeckView` JSON and prompt text generated from the corpus, plus natural-language text in at least 20 languages covering Latin, Cyrillic, Greek, Arabic, Hebrew, Devanagari, Thai, Han, Hangul and Kana scripts, and code-like content, each with a license like any corpus file. | P1 | M1 | B |
| FR-TST-391 | Each sample MUST carry token counts from at least three reference tokenizers (for example `o200k_base`, `cl100k_base` and a Llama-family vocabulary), computed offline by a tool that records tokenizer versions. | P1 | M1 | B |
| FR-TST-392 | A test MUST compute the default heuristic estimator's count for every sample and require the aggregate error against each reference tokenizer to be within ±15% (FR-AIX-013), reporting per-script errors. | P1 | M1 | B |
| FR-TST-393 | Reference counts MUST be computed outside library code; the offline tool MAY use `Microsoft.ML.Tokenizers` (allowed for `PowerSharp.Ai.Tokenizers`, spec 02 §2.1). | P1 | M1 | M |

### 4.19 Agent task suite

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-410 | The agent task suite MUST contain scenarios for create, edit, fix-lint and translate tasks (goal G9), each with a starting deck or outline, a goal statement, a script and machine-checkable success criteria, and MUST aggregate results across the operation, tool and MCP levels. | P0 | M3 | U |
| FR-TST-411 | The scripted model MUST be the deterministic `ScriptedChatClient` of the chapter 39 test kit, which replays a scenario's responses (tool calls, structured outputs, text) turn by turn and fails when a request diverges from the script's expected request summary. | P0 | M3 | U |
| FR-TST-412 | Operation-level scenarios MUST run through the scenario runner of chapter 38 without `PowerSharp.Ai`; tool-level and MCP-level scenarios MUST drive `PowerSharpTools` and the MCP server of chapter 39 with the scripted model, and the same goal MUST produce the same deck at every level. | P0 | M3 | U |
| FR-TST-413 | Success criteria MUST be checks on the result (`DeckView` queries, the text with its formatting, absent lint findings, operation results, the parts that differ from the starting deck, render metrics) and MUST NOT depend on model text. | P0 | M2 | U |
| FR-TST-414 | The suite MUST contain at least 10 scenarios per task kind at 1.0, including injection scenarios in which deck text contains instructions that must not be followed (TR-AIS-003). | P1 | M6 | U |
| FR-TST-415 | Scripts MUST be versioned with the operation schemas; a schema change that breaks a script MUST fail the suite naming the operation and field. | P0 | M2 | U |
| FR-TST-416 | Enhancement: a recording mode MAY run a scenario's goal against a real model through a caller-configured `IChatClient` to produce a new script, but CI MUST never call a live model (TR-AIS-001). | P2 | M6 | M |

### 4.20 Coverage

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-440 | Line and branch coverage MUST be collected for every CI test run with Microsoft code coverage and published per assembly. | P0 | M0 | C |
| FR-TST-441 | Coverage targets at 1.0 MUST be: `PowerSharp.Primitives` and `PowerSharp.Packaging` ≥ 90% lines and ≥ 80% branches; `PowerSharp`, `PowerSharp.Graphics`, `PowerSharp.Text`, `PowerSharp.Imaging` and `PowerSharp.Rendering` ≥ 85% lines and ≥ 75% branches; exporters and importers ≥ 80% lines; overall ≥ 85% lines. | P0 | M7 | C |
| FR-TST-442 | A pull request MUST NOT lower the line coverage of an assembly it touches by more than 0.5 percentage points unless its description states why. | P1 | M1 | C |
| FR-TST-443 | Requirement coverage MUST be reported from `[Requirement]` attributes: each spec requirement ID with the tests that verify it, and P0 requirements without tests listed in the nightly report. | P0 | M1 | C |
| FR-TST-444 | Generated code, samples and test utilities MUST be excluded from coverage percentages. | P1 | M0 | C |

### 4.21 Flaky tests

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-460 | CI MUST retry each failed test once; a test that fails and then passes MUST be recorded as flaky and reported separately. | P0 | M0 | C |
| FR-TST-461 | A test flaky in 2 of its last 20 runs MUST be quarantined automatically: listed in `tests/quarantine.json`, excluded from gating, run in a separate job, and tracked by an automatically opened issue. | P0 | M0 | C |
| FR-TST-462 | Quarantined tests MUST be fixed or removed within 14 days; older quarantines MUST fail the nightly report. | P1 | M0 | C |
| FR-TST-463 | A test that fails on both attempts MUST fail the run; retries MUST NOT hide deterministic failures. | P0 | M0 | C |
| FR-TST-464 | The flaky rate (flaky test executions divided by all test executions) MUST be tracked weekly. | P1 | M1 | C |

### 4.22 Reporting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-480 | Every CI test run MUST produce TRX results and an HTML summary per suite. | P0 | M0 | C |
| FR-TST-481 | Harness findings (round-trip differences, schema errors, visual failures, fuzz findings, veraPDF results, parity failures) MUST also be written as SARIF 2.1.0 logs per SR-TST-005, one run per harness. | P1 | M1 | C |
| FR-TST-482 | The nightly job MUST publish a dashboard with suite results, pass rates per corpus subset, visual metric distributions, fuzz statistics, coverage and flaky rate, and open issues automatically for regressions (spec 02 §8). | P1 | M1 | C |
| FR-TST-483 | Reports and artifacts MUST reference non-redistributable corpus files by ID only and MUST NOT embed their content in public outputs. | P0 | M0 | C |

## 5. Serialization mapping

This chapter defines the formats of test artifacts, not document formats.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TST-001 | Corpus manifests MUST be JSON documents `corpus/manifest/<source-group>.json`, one per source group, valid against `corpus/manifest.schema.json` (JSON Schema 2020-12), with entries sorted by ID. | P0 | M0 | C |
| SR-TST-002 | A manifest entry MUST contain `id` (`<source-group>/<name>`, stable), `sha256`, `size`, `format`, `source` (URL or `team`), `license` (SPDX expression or `LicenseRef-permission-<n>`), `attribution`, `producer` (application, version, build), `tags`, `manualTags`, `expectations` (`opensWithoutRepair`, `schemaValid`, `knownIssues`), `redistributable`, `privacyReview` (reviewer, date), `added`, `status` (`active` or `retired`) and optional `notes`. | P0 | M0 | C |
| SR-TST-003 | Baseline manifests MUST record per page: corpus ID, page kind and index, renderer (`powerpoint` or `powersharp`), renderer version and build, settings (width, DPI, color mode), image SHA-256, masks with reasons, approval (approver, date, reason, justification), for a truth baseline the provenance (`platform` `windows` or `macos`, `osVersion`, `runner`, `date`, `fontsSha256`, `bundledFontsOnly` and, when it is not sRGB, `colorProfile`), and optionally the SHA-256 of the display-list text (`displayListSha256`). | P0 | M1 | C |
| SR-TST-004 | `corpus/known-issues.json` entries MUST contain corpus ID, harness, difference signature or rule, issue link and expiry milestone. | P1 | M1 | C |
| SR-TST-005 | Harness SARIF logs MUST set `tool.driver.name` to the harness name, list the harness rule table in `tool.driver.rules`, and write results with `ruleId`, `level`, `message`, a location whose artifact URI is `corpus://<id>/<part>` with a region when known, and `properties` holding the metrics; `invocations` MUST record the subset and tool versions. | P1 | M1 | C |
| SR-TST-006 | Fuzz findings MUST be stored as `<target>/<signature-hash>/` with `input.bin`, `minimized.bin`, `stack.txt` and `meta.json` (target, engine and version, seed, first and last seen). | P1 | M1 | C |
| SR-TST-007 | Agent scenarios MUST be JSON files with `id`, `kind`, `goal`, `levels` (`operation`, `tool`, `mcp`), `start` (corpus ID, outline or empty deck; the step runner gets a corpus ID as `start.deck`), `script` (`steps` for the operation level, `turns` with expected request summary and response for the others), `checks` and `schemaVersion`. | P0 | M2 | C |
| SR-TST-008 | Token corpus samples MUST be UTF-8 text files with a JSON sidecar listing language, script, source, license and counts per tokenizer with tokenizer names and versions. | P1 | M1 | C |
| SR-TST-009 | `tests/external-suites.json` MUST record per suite: name, version, source URL, license, SHA-256 per archive, cache path, and the expected pass and known-failure lists. | P0 | M2 | C |
| SR-TST-010 | Normalization rules MUST be JSON entries in `tests/PowerSharp.Conformance/Normalizations/*.json` with rule ID, owning chapter, scope (content type, element or attribute), description and justification. | P0 | M0 | C |

## 6. Behaviour and algorithms

### 6.1 XML semantic diff

1. Read both documents with the safe XML reader (chapter 06); fail on malformed XML with a parse finding.
2. Build normalized trees: elements keyed by expanded name; attributes as a map keyed by expanded name, excluding namespace declarations and attributes equal to listed schema defaults; text kept per the whitespace rules of FR-TST-114; typed values normalized per FR-TST-113 when the attribute's simple type is known from the owning chapter's tables; relationship-ID attributes replaced by the target key of the relationship mapping.
3. Compare recursively: element names, then attributes as sets, then children in order (or as multisets under unordered elements), then text.
4. For each raw difference, look up normalization rules whose scope matches; an applicable rule marks the difference as accepted with the rule ID; otherwise it is a failure.
5. Report differences with paths of the form `/p:sld/p:cSld/p:spTree/p:sp[3]/p:txBody/a:p[1]/a:r[2]/a:rPr@sz`.

### 6.2 Normalization rules

Generic rules owned by this chapter (`NR-36-nn`); area chapters add rules with their own chapter number (`NR-21-nn` for PPTX-specific normalizations).

| Rule | Accepted difference |
|---|---|
| NR-36-01 | Namespace prefixes and the placement of namespace declarations |
| NR-36-02 | Attribute order |
| NR-36-03 | Attributes equal to their schema default present on one side only, where the owning chapter lists the default |
| NR-36-04 | Lexically different forms of the same typed value (booleans, integers, decimals, percentage syntaxes, hex case) |
| NR-36-05 | Relationship IDs that differ but map to the same source, type and target |
| NR-36-06 | Child order under `xsd:all` content models and elements listed as unordered |
| NR-36-07 | `mc:Ignorable` prefix order and prefix names for the same namespaces |
| NR-36-08 | Whitespace-only text in element-only content |
| NR-36-09 | XML declaration attributes, comments and processing instructions |
| NR-36-10 | ZIP entry order, compression method, compression level and timestamps (package level) |
| NR-36-11 | `Default` versus `Override` content-type entries that resolve to the same content type per part |
| NR-36-12 | Relationship order within a relationships part |
| NR-36-13 | Values rounded to model precision (chapter 04), for example Strict percentages with more than three decimals |

### 6.3 SSIM and pixel metrics

1. Both images must have the same size; otherwise the page fails with a size finding.
2. Composite each image over opaque white (and, for thumbnails, also over black; RR-TST-005); apply masks by copying the baseline's pixels into the actual image inside masked regions.
3. Compute luma Y = 0.2126 R + 0.7152 G + 0.0722 B on 8-bit gamma-encoded values.
4. Convolve with the normalized 11 × 11 Gaussian (σ = 1.5) over the valid region to get local means, variances and covariance; compute SSIM per window with C1 = (0.01 × 255)² and C2 = (0.03 × 255)²; report the mean.
5. Per-channel metrics are computed on the unmasked straight-alpha RGBA values: mean and maximum absolute difference per channel, and the share of pixels whose maximum channel difference exceeds 2 and 16.
6. The heatmap maps the per-pixel maximum channel difference d to colors: d = 0 black, d ≤ 2 dark blue, d ≤ 16 yellow, d > 16 red, d > 64 white.

The implementation computes in double precision with `DeterministicMath` so that metrics are identical on every RID.

### 6.4 Visual triage

1. The nightly visual job writes failing pages (metrics, side-by-side images, heatmaps, display-list diff when available) to the artifact store and the dashboard.
2. `tools/visual triage` lists failing pages grouped by cluster (FR-TST-151) and shows each group.
3. A maintainer either opens an issue (the page stays failing and may get a known-issue entry) or approves a new regression baseline with a reason and a requirement or issue reference.
4. Approvals are pull requests that change only the baseline manifest; CI checks that every approval has a justification.
5. Truth baselines are never approved by triage; they change only through FR-TST-173.

### 6.5 Schema validation pipeline

1. Detect the package's conformance class (chapter 06).
2. Choose the schema set (Transitional or Strict Part 1 schemas, Part 2 OPC schemas) and compile it once per run.
3. For each XML part: map its content type to a root element; read it through the MCE reader with `Understood` set to the schema set's namespaces (plus extension namespaces in the optional second pass); feed the processed view to a validating `XmlReader`.
4. Map validation messages to the original line and column (the MCE reader keeps line information) and report them with the element path.

### 6.6 Corpus ingestion

1. `corpus add <file> --group <g> --license <spdx> --source <url>`: compute SHA-256, reject duplicates, run the scanner for tags and personal-data flags, run detection and a load with diagnostics, and run schema validation to fill expectations.
2. Write the manifest entry with `privacyReview` pending; upload the file to the store.
3. A maintainer completes the privacy review; until then the file is excluded from all subsets.
4. Subset changes are pull requests editing `corpus/subsets/*.txt`.

### 6.7 Fuzzer architecture

- **Engine loop:** pick a seed from the target's corpus (weighted toward recent and small inputs); apply a chain of one to five mutators (structure-aware ones for the input format, then byte mutators with lower probability); run the target in a worker; evaluate the oracle (FR-TST-213).
- **Behaviour-guided feedback (in-house engine):** each run yields a signature made of the set of diagnostic codes raised, the exception type, the limits hit and bucketed counts of parsed elements or records; inputs producing a new signature are added to the corpus. With SharpFuzz (D-004), libFuzzer's coverage feedback is used instead.
- **Minimization:** structure-aware delta debugging (remove ZIP entries, XML elements and attributes, CFB entries, records), then byte-level ddmin, keeping the same stack signature.
- **De-duplication:** stack signatures normalize frames to method names within PowerSharp assemblies, ignoring line numbers and generic arguments.
- **Isolation:** workers are child processes with `ResourceLimits.Untrusted`, a memory cap and a hang watchdog; the parent restarts crashed workers and records the input.

### 6.8 Flaky-test detection

Each CI run stores per-test outcomes (pass, fail, flaky after retry). Every system of a run is one run of each of its tests, and the unit is the test method, with all its data rows. A nightly job (`quarantine`) reads the last 20 outcomes per test, of `ci` on `main` and of `nightly`; skipped tests have no outcome. Two or more flaky outcomes quarantine the test (FR-TST-461): a pull request adds it to `tests/quarantine.json`, and an issue is opened. The CI test step leaves out the tests of that file and names them; the job `quarantined-tests` runs them on three systems, once and without a retry. A quarantined test with 10 consecutive passes there (a night counts when no system fails), or one that no longer exists, is proposed for release. The report fails for a quarantine older than 14 days and for a quarantined test that did not run.

### 6.9 Reference render production

The reference tool (`tools/reference-render`) drives a licensed PowerPoint through one interface with two sessions: COM automation on the Windows reference runner (D-010), and AppleScript on macOS.

1. The settings profile of the runner is fixed (no add-ins, no start screen, no graphics acceleration, fixed locale); `eng/reference-runner/Provision.ps1` writes and verifies it. On macOS the tool changes no setting.
2. The tool stops when a presentation is open that it did not open.
3. For each corpus file of the requested subset whose license allows it, in one PowerPoint: open a write-protected copy read-only; record the number of slides and whether PowerPoint refused the file; export every slide to PNG at 1920 pixels width; optionally export notes pages (Windows only; no version exports a handout as a picture).
4. Close without saving. A file that takes more than 120 seconds is recorded as a reference failure. On Windows the tool then ends the PowerPoint that it started and starts another; on macOS the run ends, because PowerPoint may wait for a person.
5. Hash each picture, write the baseline manifest entries with versions, settings and provenance, and copy the pictures to the store when the call names one. A file is recorded with all its pages or not at all.

### 6.10 Agent scenario execution

1. Create the starting deck (corpus file, outline through `DeckBuilder`, or empty presentation) with the test clock and test fonts.
2. Run the agent loop under test with `ScriptedChatClient`: at each turn the client checks the incoming request against the script's expected summary (tools offered, roles, key content) and returns the scripted response; divergence fails the scenario with the turn number.
3. After the script ends, evaluate the checks against the deck and the results; every check must pass.
4. Record the operations applied, lint findings and timing in the report.

### 6.11 Token estimator evaluation

For a reference tokenizer t, the aggregate error is (Σ estimate − Σ reference_t) / Σ reference_t over all samples, and per-script errors use the samples of one script. The default estimator passes when the aggregate error is within ±15% for every reference tokenizer; per-script errors above ±25% are reported as warnings to guide estimator improvements in E38.

## 7. Rendering rules

Rules for how tests render, so that results are comparable.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-TST-001 | Visual tests MUST render slides at 1920 pixels width (height from the slide's aspect ratio) in sRGB with 8 bits per channel, antialiasing on, and only the bundled test fonts plus fonts embedded in the file. | P0 | M2 | V |
| RR-TST-002 | Visual tests MUST use a fixed `TimeProvider`, so that date and time fields render the same values in every run, and truth baselines MUST mask such fields. | P0 | M2 | V |
| RR-TST-003 | Visual tests MUST render with `MaxDegreeOfParallelism` 1 and with the default, and the outputs MUST be byte-identical. | P1 | M2 | V |
| RR-TST-004 | Parity tests MUST render at 1× and 2× scale to expose subpixel differences. | P1 | M3 | V |
| RR-TST-005 | Shape and element thumbnails MUST be compared after compositing over white and over black, so that alpha errors are visible. | P1 | M2 | V |

## 8. Errors, limits and security

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TST-500 | Hostile corpus files and fuzz findings MUST be stored only in the private artifact store and processed only in sandboxed CI jobs without network access or secrets. | P0 | M0 | C |
| FR-TST-501 | Fuzz and hostile-file jobs MUST run with `ResourceLimits.Untrusted` and an operating-system memory and time limit on the worker process. | P0 | M1 | F |
| FR-TST-502 | CI secrets (artifact store credentials, reference runner access) MUST be available only to jobs on protected branches and scheduled runs, never to pull requests from forks. | P0 | M0 | C |
| FR-TST-503 | Security-relevant findings (parser crashes, limit escapes, resolver sandbox escapes) MUST go through the private security reporting process, not public issues, until fixed. | P0 | M1 | M |
| FR-TST-504 | Test tools that automate PowerPoint or LibreOffice MUST run under a dedicated low-privilege account on their runners and MUST NOT process files outside the corpus store. | P0 | M2 | M |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-TST-001 | The PR suite (unit, integration, agent operation level, and fast round-trip and schema subsets) MUST complete in under 10 minutes per Tier 1 runner. | P0 | M1 | B |
| NFR-TST-002 | The nightly suite MUST complete in under 4 hours, excluding continuous fuzzing. | P1 | M2 | B |
| NFR-TST-003 | The weekly flaky rate MUST stay below 0.1% of test executions. | P0 | M1 | C |
| NFR-TST-004 | Comparing a 1920 × 1080 page pair (SSIM and pixel metrics) MUST take under 150 ms on one core. | P1 | M1 | B |
| NFR-TST-005 | The XML semantic diff MUST compare a pair of 10 MB parts in under 1 second. | P1 | M1 | B |
| NFR-TST-006 | The in-house fuzzer MUST sustain at least 1,000 executions per second per core for part-name, value-codec and relationship targets, and 50 per second for whole-package targets. | P2 | M2 | B |
| NFR-TST-007 | Fetching the M1 corpus subset MUST complete in under 10 minutes on CI and reuse the runner cache between runs. | P2 | M1 | B |
| NFR-TST-008 | Release builds MUST produce an SBOM for every package in SPDX 3.0 or CycloneDX 1.6 (or a later version of either), and CI MUST validate each SBOM against its schema and check every listed component against the dependency allow-list (spec 02 §2). | P0 | M7 | C |
| NFR-TST-009 | Release artifacts (NuGet packages, native libraries, NativeAOT executables) MUST carry SLSA build provenance at Build Level 2 or higher generated by CI, and the release job MUST verify the attestations before publishing. | P1 | M7 | C |
| NFR-TST-010 | The OpenSSF Scorecard workflow MUST run weekly on the repository, the aggregate score MUST stay at or above 7.0, and every check scoring below 5 MUST be tracked by an issue. | P1 | M7 | C |
| NFR-TST-011 | Test projects MUST build with the library settings (warnings as errors, analyzers), except AOT and trimming analysis. | P0 | M0 | C |
| NFR-TST-012 | Test infrastructure MUST run on Windows, Linux and macOS Tier 1 runners; only the reference tool requires Windows. | P0 | M0 | C |
| NFR-TST-013 | Coverage collection MUST add under 30% to the PR suite duration. | P2 | M1 | B |

## 10. Test and acceptance

The harnesses are tested themselves:

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-TST-001 | The XML semantic diff MUST have, for each normalization rule, a pair that differs only by that rule (accepted) and a pair with a real change (rejected), plus path-reporting tests. | P0 | M0 | U |
| TR-TST-002 | SSIM MUST equal 1 for identical images and reproduce the published implementation's values on reference image pairs within 1e-3. | P0 | M0 | U |
| TR-TST-003 | Pixel metrics and heatmaps MUST be tested on synthetic images with known differences. | P0 | M0 | U |
| TR-TST-004 | The fuzzer MUST find planted bugs (a crash on a specific structure per input format) within a bounded number of iterations with each structure-aware mutator, and the minimizer MUST reduce each to the planted structure. | P0 | M1 | F |
| TR-TST-005 | The schema harness MUST be tested with valid and invalid fixtures for both conformance classes and with MCE content that is valid only after pre-processing. | P0 | M0 | C |
| TR-TST-006 | The corpus tool MUST be tested for add, fetch with a corrupted download (hash mismatch), query, tag computation, privacy flags and manifest validation. | P0 | M0 | U |
| TR-TST-007 | The round-trip harness MUST be tested with fixture pairs: identical, normalization-only, and a real difference in each kind of part. | P0 | M0 | R |
| TR-TST-008 | The flaky-test detector MUST be tested with simulated run histories at the quarantine thresholds. | P1 | M0 | U |
| TR-TST-009 | The agent suite aggregator MUST be tested with passing, failing and diverging fixture scenarios at each level, and with a script broken by a schema change. | P0 | M3 | U |
| TR-TST-010 | The test package builder MUST be tested by reading its output with `ZipArchive`, `XmlReader` and the independent CFB reader. | P0 | M0 | U |
| TR-TST-011 | Harness SARIF logs MUST validate against the SARIF 2.1.0 schema. | P1 | M1 | C |
| TR-TST-012 | The veraPDF hook MUST be tested with known-good and known-bad PDF/A-4 and PDF/UA-2 fixtures. | P0 | M3 | C |

Exit criteria for E36 (per milestone):

1. M0: test projects and utilities exist; the corpus tool, round-trip harness, schema harness, visual comparison engine, fuzzer core and test package builder work on fixtures; TRX, coverage and flaky handling run in CI.
2. M1: the M1 corpus subset (including Microsoft 365 content) is ingested with licenses and privacy reviews; round-trip, schema, determinism and token-corpus checks run nightly.
3. M2: PowerPoint truth baselines exist for the M2 visual subset; visual thresholds of FR-TST-144 are enforced; LibreOffice cross-checks and continuous fuzzing run nightly.
4. M3: parity, veraPDF and the agent task suite (operation, tool and MCP levels) run nightly.
5. M7: coverage targets, 24-hour fuzzing per target, SBOM, provenance and Scorecard requirements are met.

## 11. Feature coverage matrix

No inventoried Aspose.Slides types are assigned to this chapter; it defines test infrastructure only.

## 12. AI surface

This chapter adds no operations, `ElementRef` steps or lint rules. It verifies the AI surface of every other chapter:

- **Agent task suite** (§4.19, §6.10): create, edit, fix-lint and translate scenarios with a scripted model, at operation level (chapter 38) and tool and MCP level (chapter 39), as goal G9 requires.
- **Token corpus** (§4.18, §6.11): the reference data for FR-AIX-013.
- **Snapshot tests** (§4.14): golden `DeckView` JSON and prompt text for TR-AIX-001, and golden operation results.
- **Schema validation** (§4.9) of every file produced by operation tests (FR-TST-194).
- **Visual checks** of vision renders and mark maps use the comparison engine of §6.3.

Requirements: FR-TST-390 to FR-TST-416.

## 13. Open questions

1. D-004: SharpFuzz with libFuzzer as a dev-only exception. Default: in-house engine only. Decides: owner.
2. D-010: the PowerPoint reference-render runner (Windows machine with a licensed PowerPoint, its location and access). Default: one self-hosted runner used nightly. Decides: owner.
3. Corpus store location and access control (object storage with signed URLs, or a private package feed). Default: object storage with SHA-256 keys and signed read URLs for CI. Decides: owner. Tracked as D-093.
4. Which reference tokenizers define FR-AIX-013. Default: `o200k_base`, `cl100k_base` and one Llama-family vocabulary. Decides: E38 with E36.
5. Coverage targets in FR-TST-441. Default: as written. Decides: owner. Tracked as D-094.
6. Whether LibreOffice cross-check results should ever gate merges. Default: no, informational only. Decides: owner. Tracked as D-095.
7. Whether the Open XML SDK may be used as an additional test-time validator (ADR-0002 allows it only with owner approval). Default: no; the schema harness covers validation. Decides: owner. Tracked as D-096.
8. OpenSSF Scorecard threshold (7.0). Default: as written. Decides: owner. Tracked as D-097.
9. Round-trip harness, found by T36.03.01 to T36.03.04. The speed of NFR-TST-005 is not shown yet: 1.3 s at best on a busy machine against 1 s, and the test allows 3 s. Section 6.2 is silent on relative against absolute relationship targets, unused content-type entries and prefix lists of markup compatibility, which are accepted, and on folder entries, archive comments, lost empty relationship parts and renamed parts, which are reported. Schema defaults cover only the elements of the present decks; the area epics extend them. The project PowerSharp.Conformance.Tests is not listed in this chapter or in chapter 02.
10. Theme round trip, found by T08.01.08: writing a LibreOffice theme again adds an empty lstStyle, objectDefaults and extraClrSchemeLst, which the test accepts by name; chapter 36 has no rule for it.

