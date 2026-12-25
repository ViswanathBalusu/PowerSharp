# 35. Non-functional requirements and performance

Status: Draft 0.1 · Area code: NFR · Epic: [E35](../backlog/E35-nfr-performance.md) · Depends on: [00](00-overview.md), [01](01-architecture.md), [02](02-platform-build-packaging.md), [03](03-display-list.md), [36](36-testing-conformance.md), [38](38-ai-agent-interface.md), [39](39-ai-services-mcp.md)

## 1. Scope

In scope:

- How performance is measured: reference machines, size classes, corpora, warm and cold methodology, statistics, result format.
- Numeric budgets per operation and size class: PPTX load and save, rendering at 1080p and 4K, thumbnails, PDF and other exports per slide, text layout and fonts, codecs, PPT and ODP, the agent interface (`DeckView`, operations, lint, vision, builder, chunking) and MCP latency.
- Memory budgets and streaming, parallel scaling, startup and NativeAOT, assembly, package and binary sizes.
- The benchmark harness, regression gates and trend store.
- An optional black-box comparison suite against Aspose.Slides, for internal use only and gated by an owner decision on its EULA.
- Reliability: soak, determinism, cancellation, robustness and fallback.
- A STRIDE threat model summary for the parsers, the native core, the operations engine, AI features and the MCP server, and supply-chain integrity (SBOMs, provenance, OpenSSF Scorecard).
- Accessibility (European Accessibility Act, EN 301 549, WCAG 2.2, PDF/UA), localization, and compatibility with PowerPoint 2007–365 and LibreOffice.
- Documentation and observability requirements, the Rust enablement gate, and performance lint rules for agents.

Out of scope: the functional behaviour of each area (its chapter), the test harnesses themselves ([36](36-testing-conformance.md)), and budgets owned by other chapters, which stay authoritative where they are defined (NFR-DLS-001, NFR-AIX-001..003, NFR-AIS-001, NFR-PLT-001..002). Section 9 restates them for one consolidated view and adds the rest. Cross-cutting features such as AI-disclosure marking and security scanning belong to chapter 40; this chapter only states the non-functional obligations they support.

## 2. Normative references

The newest published edition of each reference is normative (ADR-0008).

- ISO/IEC 25010:2023, product quality model (quality characteristics used to group section 9).
- W3C Web Content Accessibility Guidelines (WCAG) 2.2.
- ETSI EN 301 549, latest published harmonised edition (V3.2.1 at the time of writing): clause 9 (web), clause 10 (non-web documents), clause 11 (software).
- Directive (EU) 2019/882 (European Accessibility Act), applicable since 28 June 2025.
- ISO 14289-1:2014 (PDF/UA-1) and ISO 14289-2:2024 (PDF/UA-2); the Matterhorn Protocol as implemented by veraPDF.
- Regulation (EU) 2024/1689 (AI Act), Article 50 (transparency obligations for AI-generated content), applicable from 2 August 2026.
- SPDX 3.0 specification; CycloneDX 1.6 (ECMA-424); SLSA specification v1.0 or later, Build track; OpenSSF Scorecard checks.
- Microsoft STRIDE threat classification; MITRE CWE (latest version) for weakness identifiers.
- OpenTelemetry semantic conventions (latest) for span, metric and attribute naming.

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Budget | An upper bound on time, memory or size for a named operation and input, measured as section 3.4 specifies |
| Size class | A standard input size (section 3.3) |
| Typical slide | 40 shapes (20 text shapes, 10 auto shapes, 4 lines, 2 pictures, one 4 × 5 table, one clustered column chart, 2 groups), about 500 Latin glyphs, theme fonts |
| Warm | Measured after warm-up in a process that has already run the operation |
| Cold | Measured in a fresh process, including JIT or AOT start-up and first-use initialization |
| Gate | An automated check that fails CI or a release when a measurement crosses its threshold |
| Trend store | The append-only history of benchmark results per machine |

### 3.2 Reference machines

| ID | Purpose | Description |
|---|---|---|
| R1 | Absolute budgets and release gates | x86-64 desktop, 8 performance cores of the Zen 4 or Raptor Lake generation or newer, 32 GB RAM, NVMe SSD, Ubuntu 24.04 LTS or newer, latest .NET 10 patch |
| R2 | Pull-request relative gates | The CI provider's 4-vCPU Linux x64 runner with 16 GB RAM |
| R3 | ARM reference | 8-core or larger arm64 machine (Apple M-series with macOS, or Neoverse V2 class with Linux) |
| R4 | Tier 3 smoke | Android emulator, iOS simulator, headless browser for `browser-wasm`; ratios only, no absolute budgets |

Budgets in section 9 are for R1, single-threaded and warm unless a row says otherwise. R3 results are reported against the same budgets for information.

### 3.3 Size classes

| Class | Slides | Content | Media | Approximate file size |
|---|---|---|---|---|
| XS | 1 | one typical slide | 2 JPEG pictures of 0.5 MP | 0.3 MB |
| S | 10 | typical slides, one table and one chart in total | 10 JPEG pictures of 1 MP | 2 MB |
| M | 50 | typical slides, 5 charts, 5 tables, 3 SmartArt diagrams, notes on every slide | 30 pictures of 2 MP, one 20 MB video | 40 MB |
| L | 300 | as M, repeated | 200 pictures, 3 videos | 250 MB |
| XL | 2,000 | text-dominant slides with 20 shapes each | 500 pictures | 600 MB |

### 3.4 Methodology

Warm runs repeat the operation until the last five iterations vary by at most 2% (coefficient of variation), with at most 50 warm-up iterations, then measure at least 15 iterations and at least 1 second in total. An iteration repeats the operation until 100 ms of measured time have passed, at least once, and records the mean time of one operation. Warm-up does not end as stable before 5 seconds of measured time, because until then the code can still run with the counters of the tiered JIT and read several times slower. Cold runs use one fresh process per sample, at least 10 samples. Per-iteration setup (opening the input, allocating the output stream) is excluded from timing. Budgets are medians; the 95th percentile may be at most twice the median budget.

### 3.5 Result format

```csharp
public sealed record BenchmarkResult(
    string Id,                       // "load.pptx.M"
    IReadOnlyList<string> Budgets,   // requirement IDs this benchmark measures, e.g. "NFR-NFR-002"
    string Category, string SizeClass, string InputId, string InputSha256,
    EnvironmentInfo Environment,
    double MedianMs, double P95Ms, double MinMs, int Iterations,
    long AllocatedBytesPerOp, long PeakManagedBytes, long PeakWorkingSetBytes,
    int Gen0, int Gen1, int Gen2,
    string Backend,                  // "managed" or "native"
    string CommitSha, DateTimeOffset Timestamp,
    IReadOnlyList<double> SampleMs,  // for the statistics of section 6.1
    int WarmupIterations, string WarmupEnd, int DegreeOfParallelism);

public sealed record EnvironmentInfo(
    string Machine, string Cpu, int PhysicalCores, int LogicalCores, long MemoryBytes, string Os, string Rid,
    string DotNetVersion, string GcMode, bool ServerGc, bool TieredPgo, bool NativeAot, bool NativeCoreAvailable);
```

Results are written as JSON (one file per run, `{ "schemaVersion": "1.0", "results": [...] }`) with a published schema, plus a Markdown summary. `Machine` is the profile ID of the variable `POWERSHARP_BENCH_MACHINE` and never the host name, which can name a person. The state of the frequency boost (FR-NFR-008) has no field and is recorded with the machine profile.

## 4. Functional requirements

### 4.1 Measurement methodology

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-001 | Absolute budgets MUST be measured on R1; CI runners MUST gate relative regressions against baselines from the same runner class, never against absolute budgets. | P0 | M2 | M |
| FR-NFR-002 | Warm measurements MUST follow the warm-up and iteration rules of section 3.4 and report median, 95th percentile, minimum and iteration count. | P0 | M2 | U |
| FR-NFR-003 | Cold measurements MUST use a fresh process per sample with at least 10 samples and report the median. | P0 | M2 | U |
| FR-NFR-004 | Allocation MUST be measured per operation with `GC.GetAllocatedBytesForCurrentThread` for single-threaded benchmarks and `GC.GetTotalAllocatedBytes(true)` for parallel ones. | P0 | M2 | U |
| FR-NFR-005 | Peak managed heap (`GC.GetGCMemoryInfo`) and peak working set MUST be measured and reported separately. | P0 | M2 | U |
| FR-NFR-006 | Every result MUST record the `EnvironmentInfo` of section 3.5 and the commit. | P0 | M2 | U |
| FR-NFR-007 | Single-threaded benchmarks MUST run with workstation concurrent GC and the parallel-scaling benchmarks with server GC, and both settings MUST be recorded. | P1 | M2 | U |
| FR-NFR-008 | R1 runs MUST use the performance power profile with no other workload, record whether frequency boost is enabled, and pin the benchmark process to performance cores where the OS allows. | P1 | M2 | M |
| FR-NFR-009 | A budget MUST count as met only when the median is at or below it and the 95th percentile is at most twice it. | P0 | M2 | B |

### 4.2 Benchmark harness

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-020 | Benchmarks MUST run on the in-house harness `tools/PowerSharp.Bench` (ADR-0004 option B) unless the owner approves BenchmarkDotNet (D-003), and MUST be written against a thin abstraction so that either runner can execute them. | P0 | M2 | A |
| FR-NFR-021 | The harness MUST support warm-up control, iteration counts, setup excluded from timing, allocation and memory measurement, a cold-process mode, and parallel workloads with a configurable degree of parallelism. | P0 | M2 | U |
| FR-NFR-022 | The harness MUST write results as JSON validating against the published schema of section 3.5 and a Markdown summary. | P0 | M2 | U |
| FR-NFR-023 | The harness MUST compare two result sets with the statistics of section 6.1 and list significant regressions and improvements. | P0 | M2 | U |
| FR-NFR-024 | The harness MUST filter by category, tag, size class and budget ID, and MUST provide a quick mode that completes in at most 10 minutes on R2 for pull-request gating. | P0 | M2 | U |
| FR-NFR-025 | The harness MUST capture an EventPipe trace (CPU samples, GC and contention events) for a selected benchmark on request, without code changes. | P2 | M2 | M |
| FR-NFR-026 | Start-up benchmarks MUST publish and run NativeAOT and JIT test apps per scenario and measure process start to a named point. | P1 | M3 | B |
| FR-NFR-027 | Each benchmark MUST declare the budget IDs it measures, the size class and the input, and a CI check MUST fail when a budget row of section 9 has no benchmark. | P0 | M2 | C |

### 4.3 Benchmark inputs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-050 | A deterministic generator `tools/PowerSharp.CorpusGen` MUST produce decks of every size class of section 3.3 from a seed using only PowerSharp APIs, saved as PPTX, PPT and ODP. | P0 | M2 | U |
| FR-NFR-051 | The benchmark corpus MUST combine generated decks with at least 20 licensed real-world decks per size class S, M and L from the corpus of [36](36-testing-conformance.md). | P1 | M3 | M |
| FR-NFR-052 | Every benchmark input MUST be identified by corpus ID and SHA-256, and a changed input MUST start a new baseline. | P0 | M2 | U |
| FR-NFR-053 | The generator MUST produce the typical slide of section 3.1 exactly, so that per-slide budgets are reproducible. | P0 | M2 | U |

### 4.4 Regression gates and trends

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-070 | The pull-request gate MUST run the quick suite on R2 against the main-branch baseline of the same runner class and fail when a median regresses by more than 10% with significance (section 6.1) or allocations per operation regress by more than 2%, unless the change carries the `perf-accepted` label with a written justification. The baseline is the target branch, measured in the same job, because the processors of hosted runners differ. The benchmarks are those of the changed areas. | P0 | M2 | C |
| FR-NFR-071 | A nightly job MUST run the full suite on R1, append the results to the trend store, and open an issue automatically when a benchmark regresses by more than 5% on three consecutive nights. | P0 | M2 | C |
| FR-NFR-072 | The release gate MUST verify every budget of section 9 on R1 for the release commit, and any unmet budget MUST appear in the release notes with the owner's approval. | P0 | M7 | C |
| FR-NFR-073 | Trend charts generated from the trend store MUST be published with the documentation for each release. | P2 | M7 | M |
| FR-NFR-074 | Baselines MUST change only through results produced from the main branch, never by manual edits. | P0 | M2 | C |

### 4.5 Optional black-box comparison with Aspose.Slides

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-090 | A comparison suite against Aspose.Slides MAY be built only after the owner records a decision that the Aspose EULA permits this use and counsel approves it under FR-GEN-006; until then it MUST NOT be built or run. | P3 | M7 | M |
| FR-NFR-091 | The suite MUST live outside the public repository and public CI, in a private pipeline, and Aspose binaries MUST never be committed (FR-GEN-001). | P3 | M7 | M |
| FR-NFR-092 | The suite MUST call Aspose.Slides only through its public API in a separate process, on the same inputs and machine as the PowerSharp benchmarks, and MUST measure only wall time, peak memory and output file size. | P3 | M7 | M |
| FR-NFR-093 | Only aggregate ratios per benchmark MAY reach the PowerSharp team; output files, renders and behavioural observations MUST NOT be shared with implementers (ADR-0006). | P3 | M7 | M |
| FR-NFR-094 | The suite MUST be operated by people who do not implement PowerSharp features, and its results MUST NOT be published without the owner's and counsel's approval. | P3 | M7 | M |

### 4.6 Threat-model process

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-110 | A STRIDE threat model MUST be maintained in `docs/security/threat-model.md` with data-flow diagrams, trust boundaries, threats, mitigations and links to requirements and tests for every component of section 8.1. | P0 | M1 | M |
| FR-NFR-111 | Every mitigation MUST link to at least one requirement and one automated test (unit test, fuzz harness or CI check), and a documentation check MUST fail on missing links. | P0 | M2 | C |
| FR-NFR-112 | The threat model MUST be reviewed at each milestone exit and whenever a parser, transport, trust boundary or AI feature is added. | P0 | M1–M7 | M |

## 5. Serialization mapping

Not applicable: this chapter defines no document format mapping. The benchmark result format is specified in section 3.5.

## 6. Behaviour and algorithms

### 6.1 Regression statistics

For a baseline sample B and a candidate sample C (at least 15 measurements each), the harness computes the ratio of medians r = median(C) / median(B) and a 95% confidence interval for r by bootstrap (2,000 resamples of each sample with a fixed seed, so the result is deterministic). A regression with threshold t is significant when the lower bound of the interval exceeds 1 + t. An improvement is significant when the upper bound is below 1 − t. Allocation per operation is deterministic for a given input and runtime, so it is compared directly without statistics.

### 6.2 Warm-up detection

After each warm-up iteration the harness computes the coefficient of variation of the last five iteration times. Warm-up ends when it is at most 2% or after 50 iterations, whichever comes first; the harness records which condition ended it. In quick mode warm-up also ends after 5 seconds of measured time (`max-time`).

### 6.3 Soak procedure

A soak run loops over the soak corpus for 24 hours: load, render every slide to PNG, export to PDF, dispose. It samples working set, managed heap, handle count and thread count every minute. After the first hour, the trend line (least squares) of working set over the rest of the run must not grow by more than 5%, and handle and thread counts must stay flat.

### 6.4 Native-core enablement gate

For each RID with a native build, the release pipeline runs the render benchmark suite with the managed and the native backend on the same machine, computes the geometric mean of the per-benchmark speed-ups, runs the parity corpus ([03](03-display-list.md) §7), and collects sanitizer and fuzzing results for the C ABI. The gate outcome and every number are recorded in `docs/perf/native-gate.md`. The native core is enabled by default for that RID only when every condition of NFR-NFR-280 holds.

## 7. Rendering rules

Not applicable: rendering fidelity targets are set by goal G3 of [00](00-overview.md) and verified by [36](36-testing-conformance.md); rendering performance budgets are in section 9.2.

## 8. Errors, limits and security

### 8.1 Threat model summary

Trust boundaries: (1) document bytes entering any reader or importer; (2) model and user output entering the operations engine (agents, MCP clients); (3) the C ABI between managed code and the native core; (4) callbacks supplied by the host (resolvers, font providers, approval handlers, chat clients); (5) MCP transports (stdio, Streamable HTTP); (6) the build and release pipeline; (7) the HTTP endpoints of the agent server (AG-UI, A2A, REST) and everything a browser or a remote agent sends to them, including client-held state ([41](41-agent-host-web-app.md)); (8) the npm dependencies of the web app; (9) the file system and operating system: caller paths, `--allow-root` directories, temporary files, output names and the agent host's data root; (10) the outbound network egress of hosts: requests of the built-in model client and of caller resolvers. `docs/security/threat-model.md` elaborates every row below as components C01 to C21 and numbers these boundaries TB1 to TB10.

| Component | S | T | R | I | D | E | Main mitigations |
|---|---|---|---|---|---|---|---|
| OPC/ZIP and XML readers | — | Zip slip, crafted relationships | — | XXE | Zip and XML bombs, deep nesting | — | Safe XML factories, ZIP limits, part names never used as paths |
| PPT/CFB, ODP readers | — | Malformed records | — | — | Record loops, huge allocations | — | Record-size validation, limits, fuzzing |
| Images, metafiles, SVG, fonts | — | — | — | — | Decompression and pixel bombs, record loops | Memory corruption in unsafe code | Pixel budget, bounds-checked readers, audited `unsafe`, fuzzing |
| PDF and HTML import, workbooks | — | — | — | External resources | Filter bombs, recursion | Scripts in content | Limits of [31](31-import.md), no script execution, resolver-only resources |
| Native core | — | — | — | — | Infinite loops | Memory corruption across the C ABI | Rust memory safety, input validation at the ABI, sanitizers, fuzzing |
| Operations engine | — | Unvalidated changes | Untracked changes | — | Huge batches, regex backtracking | — | Schema and semantic validation, batch limits, regex timeouts, history |
| AI features | Model output posing as instructions | Injected operations | — | Content sent to models | Runaway loops | Tool misuse | Content-as-data (SAF1), operations only (SAF2), approvals (SAF3), redaction (SAF4), budgets (SAF6) |
| MCP server | Unauthenticated HTTP clients, guessed handles | Forged or replayed `requestState` | Missing audit trail | Files outside roots | Expensive calls | Sandbox escape | Loopback default, OAuth 2.1 bearer tokens, random handles bound to a principal, integrity-protected request state, configured-roots sandbox, per-call limits, optional audit log |
| Agent server and web app ([41](41-agent-host-web-app.md)) | Unauthenticated callers, cross-site requests, guessed workspace or artifact IDs | Client-supplied state or history, forged approvals | Changes without a recorded origin | Another user's decks, files or events; content sent to models | Long runs, many open streams, large uploads | Injected instructions in documents driving tools; script injection through model or document text | Bearer tokens or loopback single-user mode, origin checks and no ambient cookies, IDs bound to a principal, server-authoritative state, approvals bound to a batch digest and version, origin-tagged change feed, run budgets and stream limits, upload limits, operations only (SAF2), content security policy and text-only rendering |
| Build and release | Forged packages | Tampered artifacts | — | Leaked secrets | — | Compromised dependencies | Signing, SLSA provenance, SBOMs, Scorecard, dependency audit |
| Cryptography, protection, signatures and labels ([32](32-security.md)) | Signature wrapping, weak legacy algorithms, an untrusted signer shown as trusted | Tampered ciphertext decrypted and parsed, a signed deck changed but still shown as signed | Password, label or signature removed through an agent without a record | Keys and passwords in errors, timing differences | Key-derivation cost, oversized `EncryptionInfo` | Predictable salts from a test random source | Spin-count and size limits (FR-SEC-230, FR-SEC-231), integrity check before parsing (FR-SEC-027), references inside the package and a fixed transform list (FR-SEC-111, FR-SEC-234), constant-time comparison (FR-SEC-232), no secrets in output (FR-SEC-233, NFR-NFR-176), invalid or untrusted signatures never shown as trusted (NFR-NFR-181), approval and a record for destructive security operations (FR-SEC-303), a deterministic random source unreachable from public API (IR-SEC-004) |
| VBA, OLE and ActiveX ([33](33-vba.md), [15](15-media-ole-ink-zoom.md)) | — | — | — | Macro source and package names sent to models as instructions | — | Execution of macros, OLE servers or ActiveX controls | Never executed (NFR-NFR-174, FR-VBA-182, FR-MED-302, FR-PPT-435), package risk flags (FR-SEC-211), text from macros and objects delivered to agents only as delimited data (FR-VBA-183, FR-MED-304, FR-AIX-014) |
| Provenance, inspection and sanitization ([40](40-enhancements.md)) | A verified manifest from an untrusted signer, a stripped manifest claimed authentic | — | AI changes that cannot be told from human changes | Hidden data (comments, author data, linked paths) leaves with a shared deck | Manifest bombs | — | Per-manifest verification results that never assert trust for invalid data (FR-ENH-164, NFR-NFR-181), manifest limits (FR-ENH-408), signing keys from the caller only (FR-ENH-403), hidden-data inspection and sanitization (FR-ENH-081, FR-ENH-082), records of AI-made changes (FR-AIS-207) |
| Host callbacks and resource resolution (TB4) | — | A resolver, font provider or approval handler that throws or returns garbage | — | Server-side request forgery, scheme and UNC abuse, paths or contents in diagnostics | Slow, endless or enormous responses | A file-system resolver that leaves its roots | No HTTP client and a deny-all default (NFR-NFR-175, FR-DIA-230, FR-DIA-231, FR-DIA-266), scheme deny-list (FR-DIA-260), canonical-path sandbox (FR-DIA-261 to FR-DIA-265), diagnostics without contents (FR-DIA-267), timeouts and byte limits (FR-DIA-233, FR-DIA-237, FR-DIA-238, FR-DIA-242), callback failures caught and reported (FR-DIA-240) |
| File system, temporary files and exports (TB9) | — | Path traversal through output names, overwritten files, partial output | — | Spill files readable by other users | Unbounded spooling of non-seekable input | — | Names validated and never used as paths (NFR-NFR-172, FR-LOW-024, FR-PDF-008), overwrite only on request and output moved into place on success (FR-LOW-025, FR-LOW-033), owner-only temporary files (NFR-NFR-177), size checks before spooling (FR-DIA-291) |
| Command-line tool ([34](34-convenience-apis.md)) | — | Existing files overwritten | — | Passwords in process lists and logs | Hostile directories and batch inputs | Links followed outside the input root (open question 6 of [34](34-convenience-apis.md)) | Passwords only from an environment variable or standard input (FR-LOW-144, NFR-NFR-176), limits of [05](05-diagnostics-limits-resources.md), `--max-memory` and `--timeout`, no network, macros or programs (FR-LOW-141, FR-LOW-145) |
| Outbound network egress of hosts (TB10) | — | — | — | Deck content sent to a model the person did not intend | Endless or oversized model responses (open question 17 of [41](41-agent-host-web-app.md)) | — | No network except through the caller's chat client and resolvers (FR-AIS-204, NFR-NFR-175), optional redaction (FR-AIS-203), telemetry without content (FR-AIS-206), the web app names the receiving model (FR-AGT-513), a built-in client without a default address (FR-AGT-359), run budgets (FR-AGT-097) |

### 8.2 Security requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-170 | Every parser and importer MUST have a fuzz harness ([36](36-testing-conformance.md)) and MUST enforce the limits of [05](05-diagnostics-limits-resources.md). | P0 | M1–M7 | F |
| NFR-NFR-171 | All XML parsing MUST prohibit DTD processing and external entity resolution. | P0 | M0 | U |
| NFR-NFR-172 | ZIP reading MUST bound entry count, uncompressed size and compression ratio, and part names MUST never be used to build file-system paths. The template reader of the source generator is the one place outside the ZIP reader of PowerSharp.Packaging; it runs in the compiler and has the same bounds: 20,000 entries, counted before the archive is opened, 16 MiB for a part, 128 MiB in all, and the ratio of `ResourceLimits`, all of bytes that were really read. | P0 | M0 | U |
| NFR-NFR-173 | Regular expressions evaluated on untrusted input or patterns MUST use a timeout (default 200 ms) and `RegexOptions.NonBacktracking` where the semantics allow it. | P0 | M1 | U |
| NFR-NFR-174 | VBA, ActiveX, OLE servers, document scripts, PDF JavaScript and HTML scripts MUST never be executed. | P0 | M0 | A |
| NFR-NFR-175 | Library code MUST NOT open network connections; external resources MUST be obtained only through caller-supplied resolvers. | P0 | M0 | C |
| NFR-NFR-176 | Passwords, keys and tokens MUST NOT appear in exceptions, diagnostics, telemetry, reports or `DeckView`, and key buffers MUST be cleared after use. | P0 | M5 | U |
| NFR-NFR-177 | Temporary files MUST be created with owner-only permissions in the configured directory and deleted on dispose, including after exceptions. | P0 | M1 | U |
| NFR-NFR-178 | The native core MUST validate every pointer, length and handle crossing the C ABI, keep `unsafe` Rust blocks reviewed and commented, and pass AddressSanitizer and UndefinedBehaviorSanitizer runs of the ABI tests. | P0 | M7 | C |
| NFR-NFR-179 | The MCP server MUST meet the transport, authorization, sandbox and limit requirements of [39](39-ai-services-mcp.md), and its handles MUST carry at least 128 bits of randomness from `RandomNumberGenerator`. | P0 | M3 | U |
| NFR-NFR-180 | The MCP server SHOULD offer an opt-in audit log of applied operations (session, time, tool, operation hashes, outcome) that never contains document content. | P2 | M3 | U |
| NFR-NFR-181 | Invalid, untrusted or unverifiable signatures MUST be reported as not valid and MUST never be presented as trusted. | P0 | M5 | U |
| NFR-NFR-182 | CI MUST audit NuGet and Cargo dependencies for known vulnerabilities, and a release MUST NOT ship with a known high or critical vulnerability in its dependency closure. | P0 | M0 | C |
| NFR-NFR-183 | `SECURITY.md` MUST describe private vulnerability reporting, supported versions and a disclosure window of at most 90 days. | P0 | M0 | M |
| NFR-NFR-184 | Every confirmed security defect MUST get a regression test (unit test or fuzz reproducer) in the fixing change. | P0 | M0–M7 | C |

### 8.3 Supply-chain requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-200 | Every NuGet package and native binary MUST ship SBOMs in SPDX 3.0 and CycloneDX 1.6 formats that validate against their schemas; SPDX 2.2 while the SPDX 3.0 output of the Microsoft SBOM tool does not validate (FR-PLT-044; seen with version 4.1.13). | P0 | M7 | C |
| NFR-NFR-201 | Release artifacts MUST carry SLSA build provenance generated by the release workflow (Build Level 3 targeted, Level 2 at minimum) that consumers can verify. | P0 | M7 | C |
| NFR-NFR-202 | OpenSSF Scorecard MUST run weekly on the default branch with an aggregate score of at least 7.0, and every applicable check scoring 0 MUST have an issue. | P1 | M0 | C |
| NFR-NFR-203 | Rebuilding a release tag MUST reproduce identical managed assemblies and package contents (signatures excluded), verified by a CI job. | P1 | M7 | C |
| NFR-NFR-204 | Packages and native binaries MUST be signed (D-005), and publishing MUST use short-lived OIDC credentials instead of long-lived API keys. | P0 | M7 | C |
| NFR-NFR-205 | Third-party notices MUST be generated from the SBOMs for every package. | P0 | M7 | C |

## 9. Non-functional requirements

Budgets are medians on R1, single-threaded and warm, unless a row says otherwise (section 3.4). Rows that restate a budget owned by another chapter name it; that chapter's row stays authoritative.

### 9.1 PPTX load and save

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-001 | Loading an S deck MUST take at most 15 ms. | P1 | M7 | B |
| NFR-NFR-002 | Loading an M deck MUST take at most 60 ms, reading no media payload bytes (NFR-ARC-002). | P1 | M7 | B |
| NFR-NFR-003 | Loading an L deck MUST take at most 350 ms. | P1 | M7 | B |
| NFR-NFR-004 | Loading an XL deck MUST take at most 2.5 s. | P2 | M7 | B |
| NFR-NFR-005 | Saving with `ForceRewrite` MUST take at most 20 ms for S, 80 ms for M and 500 ms for L decks, media copied as stored. | P1 | M7 | B |
| NFR-NFR-006 | Saving an unchanged M deck with verbatim part copy MUST take at most 25 ms plus the time to copy its media bytes. | P1 | M7 | B |
| NFR-NFR-007 | Load, ten text edits and save of an M deck MUST take at most 120 ms. | P1 | M7 | B |
| NFR-NFR-008 | `Presentation.Inspect` MUST take at most 2 ms for any size class. | P1 | M7 | B |
| NFR-NFR-009 | Opening an agile-encrypted M deck (SHA-512, spin count 100,000) MUST add at most 120 ms to the load time. | P2 | M7 | B |
| NFR-NFR-010 | Loading a flat OPC version of an M deck MUST take at most 90 ms. | P2 | M7 | B |

### 9.2 Rendering

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-020 | Rendering a typical slide at 1920 × 1080 with the managed rasterizer, excluding encoding, MUST take at most 30 ms with warm font and image caches. | P1 | M7 | B |
| NFR-NFR-021 | Rendering a typical slide at 3840 × 2160 MUST take at most 100 ms. | P1 | M7 | B |
| NFR-NFR-022 | Rendering a 320 × 180 thumbnail of a typical slide MUST take at most 5 ms. | P1 | M7 | B |
| NFR-NFR-023 | Encoding a 1920 × 1080 frame MUST take at most 25 ms as PNG (default compression) and 12 ms as JPEG (quality 85). | P1 | M7 | B |
| NFR-NFR-024 | The first render of an S deck slide after load, with cold caches, MUST take at most 120 ms. | P2 | M7 | B |
| NFR-NFR-025 | A slide with ten shapes carrying shadows, glow and soft edges MUST render at 1080p in at most 80 ms. | P2 | M7 | B |
| NFR-NFR-026 | Scene construction plus display-list build for a typical slide MUST take at most 3 ms (display-list build alone: NFR-DLS-001). | P1 | M7 | B |
| NFR-NFR-027 | A slide with a clustered column chart of 4 series × 12 categories, or with a 10-node SmartArt diagram, MUST render at 1080p in at most 40 ms. | P2 | M7 | B |

### 9.3 Export

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-040 | PDF export MUST take at most 12 ms per typical slide, and at most 900 ms for an M deck including font subsetting and image pass-through. | P1 | M7 | B |
| NFR-NFR-041 | PDF/A-2b export MUST add at most 20%, and PDF/UA tagging at most 25%, to plain PDF export time. | P2 | M7 | B |
| NFR-NFR-042 | XPS export MUST take at most 15 ms, and SVG and EMF export at most 10 ms, per typical slide. | P2 | M7 | B |
| NFR-NFR-043 | HTML5 export of an M deck MUST take at most 1.5 s, and Markdown export at most 100 ms. | P2 | M7 | B |
| NFR-NFR-044 | Three raster islands at 300 DPI MUST add at most 40 ms to the PDF export of a slide. | P2 | M7 | B |

### 9.4 Text layout and fonts

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-050 | Opening a 1 MB OpenType font (table directory, `cmap`, `hmtx`) MUST take at most 3 ms, and a warm glyph-outline lookup at most 2 µs. | P1 | M7 | B |
| NFR-NFR-051 | Shaping MUST sustain at least 3 million glyphs per second for Latin with kerning and ligatures, 1 million for Arabic and 0.8 million for Devanagari, per thread. | P1 | M7 | B |
| NFR-NFR-052 | Line breaking (UAX #14) MUST process at least 50 MB/s and bidirectional analysis (UAX #9) at least 30 MB/s of UTF-16 text. | P1 | M7 | B |
| NFR-NFR-053 | Laying out a 100-word Latin paragraph MUST take at most 0.15 ms, and computing normal autofit for a 300-word placeholder at most 2 ms. | P1 | M7 | B |
| NFR-NFR-054 | Subsetting 500 glyphs from a 15 MB CJK font MUST take at most 40 ms, and 100 glyphs from a 500 KB Latin font at most 2 ms. | P1 | M7 | B |
| NFR-NFR-055 | A warm font-fallback lookup per run MUST take at most 5 µs. | P2 | M7 | B |
| NFR-NFR-056 | Steady-state rendering of the M corpus MUST reach a glyph-outline cache hit rate of at least 95%. | P2 | M7 | B |

### 9.5 Codecs

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-060 | Decoding a 12 MP RGBA PNG MUST take at most 70 ms. | P1 | M7 | B |
| NFR-NFR-061 | Decoding a 12 MP baseline JPEG MUST take at most 60 ms, a progressive one at most 120 ms, and encoding 2 MP at quality 85 at most 12 ms. | P1 | M7 | B |
| NFR-NFR-062 | Decoding a 1 MP GIF frame MUST take at most 8 ms, a 12 MP LZW TIFF at most 120 ms and a 12 MP BMP at most 15 ms. | P2 | M7 | B |
| NFR-NFR-063 | Interpreting a 1 MB EMF or EMF+ metafile into a display list MUST take at most 25 ms, and a 1 MB WMF at most 20 ms. | P1 | M7 | B |
| NFR-NFR-064 | Parsing a 500 KB SVG into a display list MUST take at most 30 ms. | P2 | M7 | B |
| NFR-NFR-065 | High-quality downsampling from 12 MP to 2 MP MUST take at most 30 ms. | P2 | M7 | B |

### 9.6 Legacy formats

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-070 | Loading an M deck saved as PPT MUST take at most 110 ms, and saving it at most 140 ms. | P1 | M7 | B |
| NFR-NFR-071 | Loading an M deck saved as ODP MUST take at most 100 ms, saving it at most 120 ms, and loading it as FODP at most 130 ms. | P1 | M7 | B |
| NFR-NFR-072 | RC4 CryptoAPI decryption MUST add at most 10% to PPT load time. | P2 | M7 | B |
| NFR-NFR-073 | Format detection MUST take at most 0.2 ms and read at most 64 KiB. | P1 | M7 | B |

### 9.7 Agent interface and MCP

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-080 | `Describe` on a 50-slide deck MUST take at most 5 ms at `Outline`, 30 ms at `Content` (NFR-AIX-001), 40 ms at `Layout`, 60 ms at `Style` and 90 ms at `Full`. | P1 | M7 | B |
| NFR-NFR-081 | `ToPromptText` of a 50-slide `Content` view MUST take at most 8 ms, and budgeted truncation to 4,000 tokens at most 10 ms more. | P1 | M7 | B |
| NFR-NFR-082 | Parsing and resolving an `ElementRef` MUST take at most 2 µs warm. | P2 | M7 | B |
| NFR-NFR-083 | Validating and applying a single `setText` operation MUST take at most 0.5 ms, and a 50-operation batch at most 20 ms (NFR-AIX-002), dry runs included. | P1 | M7 | B |
| NFR-NFR-084 | Structural lint of a 50-slide deck MUST take at most 15 ms, and layout lint at most 400 ms. | P1 | M7 | B |
| NFR-NFR-085 | `RenderForVision` at a 1,568-pixel long edge with marks MUST take at most 50 ms, and a 50-slide contact sheet at most 1.2 s with parallel rendering allowed. | P1 | M7 | B |
| NFR-NFR-086 | `DeckBuilder` MUST build a 20-slide outline in at most 250 ms including text measurement. | P2 | M7 | B |
| NFR-NFR-087 | Chunking a 50-slide deck MUST take at most 20 ms. | P2 | M7 | B |
| NFR-NFR-088 | Excluding transport time, MCP `tools/list` MUST answer in at most 5 ms, `describe_slide` in at most 50 ms (NFR-AIS-001), `apply_operations` with 10 operations in at most 30 ms, `render_slide` in at most 120 ms including encoding, and `open_presentation` of an M deck in at most 120 ms. | P1 | M7 | B |
| NFR-NFR-089 | An MCP session with one open M deck MUST use at most 80 MB of managed memory. | P2 | M7 | B |
| NFR-NFR-090 | Undoing a 50-operation batch MUST take at most 5 ms. | P2 | M7 | B |

### 9.8 Memory and streaming

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-100 | After loading an M deck, the managed heap MUST be at most three times the size of the parsed XML parts plus 16 MB. | P1 | M7 | B |
| NFR-NFR-101 | The model MUST use at most 2 KB per typical shape plus 4 bytes per text character. | P2 | M7 | B |
| NFR-NFR-102 | Exporting L and XL decks to PDF MUST stream page by page, with peak managed heap at most 256 MB for L and 384 MB for XL. | P1 | M7 | B |
| NFR-NFR-103 | Rendering a deck to image files sequentially MUST keep peak memory at most 64 MB plus twice the size of one page surface. | P1 | M7 | B |
| NFR-NFR-104 | A 1 GB media part MUST never be held in memory: saving copies it through streams with buffers of at most 1 MB. | P0 | M7 | B |
| NFR-NFR-105 | Steady-state rendering MUST allocate at most 64 KB of managed memory per slide excluding output buffers, with no large-object-heap allocation after warm-up. | P2 | M7 | B |
| NFR-NFR-106 | Steady-state batch conversion MUST trigger at most one generation-2 collection per 20 slides. | P2 | M7 | B |
| NFR-NFR-107 | When `MaxInMemoryBytes` is exceeded, the blob store MUST spill to temporary files and keep its memory within the budget plus 8 MB. | P1 | M7 | B |
| NFR-NFR-108 | Pixel buffers MUST come from a per-session pool that enforces the pixel budget of [05](05-diagnostics-limits-resources.md). | P1 | M7 | U |
| NFR-NFR-109 | After `Dispose`, a presentation and its caches MUST become collectable, verified with weak references in leak tests. | P0 | M7 | U |

### 9.9 Parallel scaling

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-120 | Converting 100 M decks to PDF with one deck per worker on 8 cores MUST reach at least 6.4 times the single-core throughput. | P1 | M7 | B |
| NFR-NFR-121 | Rendering the slides of one M deck with `MaxDegreeOfParallelism = 8` MUST be at least 5 times faster than sequential rendering on 8 cores. | P1 | M7 | B |
| NFR-NFR-122 | Lock contention MUST stay below 2% of CPU time in the scaling benchmarks. | P2 | M7 | B |
| NFR-NFR-123 | Font and glyph caches MUST be shared by all presentations in a process, and memory beyond per-deck state MUST grow by at most 25% from 1 to 8 workers. | P2 | M7 | B |
| NFR-NFR-124 | Without threads (`browser-wasm`), parallel APIs MUST run sequentially and produce identical output. | P0 | M7 | U |

### 9.10 Start-up and NativeAOT

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-130 | A JIT process MUST complete its first load of an S deck within 500 ms of process start. | P2 | M7 | B |
| NFR-NFR-131 | A NativeAOT app MUST complete its first load of an S deck within 40 ms and its first render within 120 ms of process start. | P1 | M7 | B |
| NFR-NFR-132 | The NativeAOT MCP binary MUST answer `server/discover` on stdio within 100 ms of process start, and the `powersharp-mcp` dotnet tool within 800 ms. | P1 | M7 | B |
| NFR-NFR-133 | `powersharp convert` of an S deck to PDF MUST complete within 400 ms as a NativeAOT binary. | P2 | M7 | B |
| NFR-NFR-134 | No library type initializer MUST take more than 1 ms or allocate more than 64 KB; large tables MUST load lazily. | P1 | M7 | B |

### 9.11 Sizes

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-140 | The `PowerSharp` core assembly MUST stay within the limit of NFR-PLT-002 (12 MB). | P1 | M7 | B |
| NFR-NFR-141 | A trimmed NativeAOT app on linux-x64 MUST stay within 25 MB for load and save (NFR-PLT-002), 40 MB with rendering and PDF export, and the MCP binary within 60 MB. | P1 | M7 | B |
| NFR-NFR-142 | Each stripped native-core binary MUST be at most 8 MB. | P1 | M7 | B |
| NFR-NFR-143 | Embedded data resources (preset geometries, hatch patterns, themes, glyph lists, CMaps, entity tables) MUST total at most 4 MB compressed. | P2 | M7 | B |
| NFR-NFR-144 | Each NuGet package MUST be at most 15 MB, except `PowerSharp.Rendering.Native` with all RIDs at most 80 MB. | P2 | M7 | B |
| NFR-NFR-145 | A PPTX saved by PowerSharp MUST be at most 105% of the size PowerPoint saves for the same content. | P2 | M7 | B |

### 9.12 Reliability

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-150 | The 24-hour soak of section 6.3 MUST show working-set growth of at most 5% after the first hour, flat handle and thread counts, and no unhandled exception. | P0 | M7 | B |
| NFR-NFR-151 | PPTX, PDF and managed-backend PNG output MUST be byte-identical across 10 runs and across Tier 1 RIDs for the determinism corpus (C8). | P0 | M7 | R |
| NFR-NFR-152 | Cancellation MUST be observed within 100 ms during load, render, export, import and operation batches on L decks. | P1 | M7 | U |
| NFR-NFR-153 | At least 99.5% of valid corpus files MUST load without exception, and corrupt files MUST raise only the exceptions of [01](01-architecture.md) §10. | P0 | M7 | R |
| NFR-NFR-154 | Fuzzing MUST find no crash, hang or limit violation in the 30 nightly runs before a release. | P0 | M7 | F |
| NFR-NFR-155 | Eight threads reading and rendering one unmodified presentation for 10 minutes MUST produce identical results without exceptions. | P0 | M7 | U |
| NFR-NFR-156 | When the native core fails to load or reports an ABI mismatch, PowerSharp MUST fall back to the managed backend within 50 ms with a diagnostic. | P0 | M7 | U |
| NFR-NFR-157 | Exceeding any resource limit MUST leave the process and its shared caches usable for subsequent documents. | P0 | M7 | U |
| NFR-NFR-158 | A release MUST have no open P0 defect, and fuzzing crashes MUST be fixed within 7 days of discovery. | P0 | M7 | M |

### 9.13 Accessibility

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-210 | Each release MUST publish an accessibility conformance report stating, per output format, conformance with the applicable EN 301 549 clauses (clause 10 for documents, clause 9 for HTML output, clause 11 for the CLI), which incorporate WCAG 2.x level AA. | P0 | M7 | M |
| NFR-NFR-211 | Tagged PDF export of the accessible corpus MUST pass veraPDF PDF/UA-1 validation with no failures, and PDF/UA-2 validation when chapter 27 targets PDF 2.0. | P0 | M7 | C |
| NFR-NFR-212 | HTML and HTML5 export of the accessible corpus MUST pass an in-house checker for language, alternative text, heading order, table headers and contrast (WCAG 2.2 success criteria 1.1.1, 1.3.1, 1.4.3, 2.4.6 and 3.1.1). | P1 | M7 | C |
| NFR-NFR-213 | Alt text, decorative marks, titles, reading order and language tags MUST survive PPTX, PPT and ODP round trips and MUST be written to PDF and HTML exports. | P0 | M7 | R |
| NFR-NFR-214 | Accessibility lint rules (PSL3810–PSL3814, PSL3823) MUST be enabled by default in the AI tools and the MCP server, and their results MUST feed the conformance report. | P1 | M7 | U |
| NFR-NFR-215 | Export defaults MUST favour accessibility: structure tags, alternative text and language metadata MUST be written whenever the format and the document provide them, unless the caller disables them. | P1 | M7 | U |
| NFR-NFR-216 | The documentation site MUST meet WCAG 2.2 level AA. | P1 | M7 | M |
| NFR-NFR-217 | The CLI MUST NOT convey information by color alone, MUST honour `NO_COLOR`, and MUST offer `--json` output for every command. | P1 | M7 | U |
| NFR-NFR-218 | Enhancement: a deck-level accessibility report (findings of the accessibility lint rules mapped to WCAG 2.2 and EN 301 549 clauses, with suggested operations) MUST be available through the lint API and an agent tool. | P2 | M7 | U |

### 9.14 Localization

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-230 | Output MUST be byte-identical under the cultures en-US, de-DE, tr-TR, ar-SA, ja-JP and th-TH and under `InvariantGlobalization=true` for the localization corpus (C7). | P0 | M7 | R |
| NFR-NFR-231 | Culture-sensitive APIs MUST NOT be called without an explicit culture, enforced by the analyzers CA1304, CA1305, CA1307, CA1309 and CA1310 as errors. | P0 | M0 | C |
| NFR-NFR-232 | With a fixed `TimeProvider`, output MUST be identical under the time zones UTC, America/Los_Angeles, Asia/Kolkata and Pacific/Chatham. | P0 | M7 | R |
| NFR-NFR-233 | Every text path MUST handle supplementary-plane characters, combining sequences, emoji ZWJ sequences, bidirectional text and CJK text, using the Unicode version chosen by [12](12-fonts-text-layout.md). | P0 | M7 | U |
| NFR-NFR-234 | Exception and diagnostic messages MUST be English in 1.0 and identified by stable codes so that hosts can localize them. | P1 | M7 | A |
| NFR-NFR-235 | Locale-dependent formatting of document fields (dates, slide numbers) MUST use tables shipped with PowerSharp and MUST NOT depend on ICU availability. | P1 | M7 | U |
| NFR-NFR-236 | File APIs MUST accept Unicode and long paths, and MUST NOT assume a case-sensitive or case-insensitive file system. | P1 | M7 | U |

### 9.15 Compatibility

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-240 | PPTX output of the compatibility corpus MUST open without a repair prompt in PowerPoint 2007 SP3, 2010, 2013, 2016, 2019, 2021, 2024 and Microsoft 365 (current channel) on Windows, and in current PowerPoint for Mac. | P0 | M7 | M |
| NFR-NFR-241 | PPTX and ODP output MUST open without error in the current and previous stable releases of LibreOffice Impress. | P0 | M7 | M |
| NFR-NFR-242 | Features newer than PowerPoint 2007 MUST be written with `mc:AlternateContent` fallbacks or extension lists so that older versions open the file and show a fallback. | P0 | M7 | R |
| NFR-NFR-243 | PPT output MUST open without repair in PowerPoint 2007–365 and in LibreOffice Impress. | P1 | M7 | M |
| NFR-NFR-244 | PDF output MUST open without errors in current Adobe Acrobat Reader, pdf.js, PDFium and macOS Preview. | P0 | M7 | M |
| NFR-NFR-245 | SVG and HTML5 output MUST render in current Chromium, Firefox and WebKit browsers. | P1 | M7 | M |
| NFR-NFR-246 | Strict OOXML (ISO/IEC 29500 Strict) input MUST load. | P1 | M7 | R |
| NFR-NFR-247 | The compatibility matrix MUST be verified before each release, automatically where tools allow and with a recorded manual checklist otherwise. | P0 | M7 | M |

### 9.16 Documentation

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-260 | Every public member MUST have XML documentation (API9), and every feature area MUST have a task-oriented guide under `docs/guides` with runnable snippets. | P0 | M7 | C |
| NFR-NFR-261 | Samples covering every persona of [00](00-overview.md) §4 MUST compile and run in CI. | P0 | M7 | C |
| NFR-NFR-262 | Code snippets in the documentation MUST be extracted and compiled in CI. | P1 | M7 | C |
| NFR-NFR-263 | The documentation site MUST be built in CI with link checking and published per release with version selection. | P1 | M7 | C |
| NFR-NFR-264 | Every diagnostic, operation error and lint code MUST have a documentation page generated from the code catalog (FR-AIX-091). | P0 | M7 | C |
| NFR-NFR-265 | Each release MUST have a changelog that lists breaking changes and deprecations. | P0 | M7 | M |
| NFR-NFR-266 | The budgets of this chapter and the values measured for the release MUST be published in `docs/perf`. | P1 | M7 | M |

### 9.17 Observability

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-270 | Instrumentation MUST add at most 0.5% to load and render benchmarks with no listener attached, and at most 3% with an `ActivityListener` and `MeterListener` attached. | P1 | M7 | B |
| NFR-NFR-271 | Span, metric and attribute names MUST use the `powersharp.` prefix with OpenTelemetry semantic-convention style, and MUST be listed in a published telemetry catalog. Calls of models, agents and tools, errors and exceptions use the names of the OpenTelemetry semantic conventions (`gen_ai.`, `error.`, `exception.`). | P1 | M7 | C |
| NFR-NFR-272 | Telemetry MUST NOT contain document content, file paths or user data unless the caller opts in. | P0 | M7 | U |
| NFR-NFR-273 | The default diagnostics sink MUST NOT hold locks while calling user code and MUST add at most 1 µs per diagnostic. The default sink holds no lock of its own; the reporter calls sinks one at a time (FR-DIA-047). | P2 | M7 | B |
| NFR-NFR-274 | The native core MUST report its counters through the managed telemetry and MUST NOT log by itself. | P1 | M7 | U |

### 9.18 Native-core enablement gate

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-NFR-280 | The native core MUST be enabled by default on a RID only when it is at least 1.5 times faster than the managed rasterizer (geometric mean over the render suite, ADR-0003), meets the parity tolerance of [03](03-display-list.md) §7, has no sanitizer findings, has a clean C ABI fuzzing record for 7 nights, is at most 8 MB, and passes the load-failure fallback test. | P0 | M7 | B |
| NFR-NFR-281 | The gate MUST be evaluated for every release and RID and recorded in `docs/perf/native-gate.md`; RIDs that fail it MUST keep the native core opt-in. | P0 | M7 | M |
| NFR-NFR-282 | When an enabled RID's speed-up falls below 1.3 in a release candidate, the native core MUST be switched back to opt-in for that RID. | P1 | M7 | B |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-NFR-001 | Every budget row of section 9 MUST be measured by at least one benchmark that names it, checked by FR-NFR-027. | P0 | M7 | C |
| TR-NFR-002 | The harness MUST have unit tests for medians, percentiles, bootstrap intervals with a fixed seed, warm-up detection and the result schema. | P0 | M2 | U |
| TR-NFR-003 | The 24-hour soak MUST run before each release candidate. | P0 | M7 | B |
| TR-NFR-004 | A nightly job MUST compare output hashes of the determinism corpus across the Tier 1 RIDs. | P0 | M3 | R |
| TR-NFR-005 | A nightly job MUST run the culture and time-zone matrices of NFR-NFR-230 and NFR-NFR-232. | P0 | M3 | R |
| TR-NFR-006 | The compatibility matrix MUST be checked with PowerPoint on the Windows reference-render runner (D-010) and LibreOffice in headless mode, with a manual checklist for PowerPoint for Mac. | P0 | M7 | M |
| TR-NFR-007 | Release CI MUST validate SBOMs against the SPDX 3.0 and CycloneDX 1.6 schemas, verify provenance attestations, and record the Scorecard result. | P0 | M7 | C |
| TR-NFR-008 | Release CI MUST run veraPDF PDF/UA validation and the HTML accessibility checker on the accessible corpus and generate the conformance report. | P0 | M7 | C |
| TR-NFR-009 | A documentation check MUST verify that every threat-model mitigation links to a requirement and a test. | P0 | M2 | C |
| TR-NFR-010 | A benchmark MUST measure instrumentation overhead with and without listeners. | P1 | M7 | B |
| TR-NFR-011 | The native-gate job MUST produce the gate report for every native RID on release candidates. | P0 | M7 | B |
| TR-NFR-012 | Leak tests MUST verify NFR-NFR-109 for load, render, export, import and MCP sessions. | P0 | M7 | U |
| TR-NFR-013 | A stress test MUST verify NFR-NFR-155 nightly. | P0 | M7 | U |
| TR-NFR-014 | Cancellation-latency tests MUST verify NFR-NFR-152 for every listed operation. | P1 | M7 | U |
| TR-NFR-015 | Lint rules PSL3501–PSL3503 MUST have positive and negative fixtures. | P2 | M7 | U |

Epic exit criteria: every P0 and P1 budget is met on R1 for the 1.0 release candidate or carries an owner-approved exception; the soak, determinism, culture, compatibility, accessibility and supply-chain checks pass; the native gate report exists for every native RID.

## 11. Feature coverage matrix

Not applicable: no inventoried Aspose.Slides type maps to this chapter. Its requirements are cross-cutting qualities of the types covered in chapters 04–34 and 38–39.

## 12. AI surface

Agents rely on the latency budgets of section 9.7 and on the determinism of NFR-NFR-151. This chapter adds no `DeckView` field, no ref step and no operation. It owns three performance lint rules, which run in the core package from model data only:

| Rule | Severity | Checks | Threshold (default) | Suggested fix |
|---|---|---|---|---|
| PSL3501 | info | Slide is expensive to render | more than 2,000 shapes, more than 200,000 path points, or more than 20 effects with radius above 20 pt | Simplify or group shapes; for imported pages, re-import as `pictureWithText` (PSL3101) |
| PSL3502 | info | Picture resolution far above what the slide needs | effective resolution above 660 DPI at slide size and more than 4 MP | Compress pictures (convenience APIs of [34](34-convenience-apis.md)) or `replaceImage` with a smaller image |
| PSL3503 | warning | Deck is large for sharing | file size above 200 MB or embedded media above 100 MB | Compress media or link large videos |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-NFR-300 | PSL3501 MUST compute shape count, path points and effect count per slide from the model, without rendering, and report the measured values. | P2 | M7 | U |
| FR-NFR-301 | PSL3502 MUST compute effective resolution from the picture's pixel size, crop and displayed size, and report it with the picture ref. | P2 | M7 | U |
| FR-NFR-302 | PSL3503 MUST estimate the saved size from part sizes and blob sizes without saving. | P2 | M7 | U |

## 13. Open questions

1. Exact R1 hardware model, owned by the project for stable numbers, or a fixed cloud instance type. Default: a dedicated desktop machine. Owner decides. Tracked as D-089.
2. BenchmarkDotNet or the in-house harness (D-003). Default: in-house harness, with benchmarks written against an abstraction. Owner decides.
3. Whether the Aspose.Slides comparison suite is wanted at all, given the EULA and the clean-room rules. Default: not built. Owner decides with counsel. Tracked as D-090.
4. Target SLSA build level for 1.0 (Level 2 or 3). Default: Level 3 using the CI provider's attestation support. Owner decides. Tracked as D-091.
5. Whether PowerPoint 2007 SP3 stays in the compatibility matrix after 1.0 given its age. Default: keep for 1.0. Owner decides. Tracked as D-092.
6. Location of the trend store (a branch of the repository, CI artifacts, or an external bucket). Default: a dedicated `perf-results` branch with JSON files. Epic decides. Decided: a folder of JSON files, one per run, kept as an artifact that each night extends, because the workflows have read access only.
7. Milestone inversion of the AI safety controls (threat model gap G-12). The MCP server (S39.02, S39.05, S39.07) and the agent host and server (S41.01 to S41.06, S41.08) ship at M3, but SAF1 to SAF7 and their tests (S39.14, FR-AIS-200 to FR-AIS-206), the red-team suites (TR-AIS-003, S39.18, S41.16), the fuzz targets for the agent doors (FR-AGT-509, T41.16.04) are scheduled at M6, and the total-memory limit of the agent server (NFR-AGT-006, S41.17) at M7; the red-team corpus (TR-AIS-007) also does not name instructions carried by images (vision input). The M3 doors have controls of their own (FR-AGT-502, FR-AGT-108, FR-AGT-134, FR-AIS-011, FR-AGT-504), so the inversion is in verification and in the remaining controls, not a complete absence. `backlog validate` passes because no M3 task waits on M6 work, but the rule that work must not wait on a later milestone is met only by leaving the controls late. Moving a task changes a milestone, which is an owner call, and SAF1 and SAF2 depend on S39.06 (T39.06.02, T39.06.03), which would move with them. Proposed: bring SAF1 to SAF3 (T39.14.01 to T39.14.03 with the model-feature infrastructure they need), the door fuzz targets (T41.16.04) and a total-memory budget for the agent server into M3, and add vision-borne injection scenarios to the red-team corpus (T39.18.01, TR-AIS-007). Until the owner decides, the backlog keeps M6 and M7 unchanged. Owner decides. Tracked as D-144.
8. Culture, found by T35.14.01 to T35.14.06. The rules are in eng/Culture.globalconfig and not in .editorconfig, so that the probe project of their test gets them too. The matrix leaves out date and number fields and uses a deck built in code, since no localization corpus exists. The sign-off of the message policy is pending; exceptions, operation errors and lint findings carry no named message arguments, so hosts cannot translate them fully.

