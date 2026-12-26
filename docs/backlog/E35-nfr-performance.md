# E35 — Non-functional requirements and performance

- Status: todo
- Milestones: M1, M2, M3, M4, M5, M6, M7
- Priority: P0
- Spec: [35-nfr-performance.md](../spec/35-nfr-performance.md)
- Depends on: E02, E36
- Goal: Performance, memory, start-up and size budgets are measured continuously with regression gates, and reliability, security, supply-chain, accessibility, localization, compatibility, documentation and observability requirements are verified before every release.

## Scope

The benchmark harness, methodology, corpus generator and the benchmarks for every budget of chapter 35; regression gates and the trend store; soak, determinism, cancellation and stress testing; the threat model and security checks; SBOMs, provenance, Scorecard and reproducible builds; accessibility conformance; culture and time-zone matrices; compatibility checks with PowerPoint, LibreOffice, PDF viewers and browsers; documentation and telemetry gates; the native-core enablement gate; performance lint rules; and the optional, legally gated comparison suite. Area epics own the code that has to meet the budgets; this epic measures and gates it.

## Exit criteria

1. Every budget row of chapter 35 has a benchmark, and all P0 and P1 budgets are met on R1 for the 1.0 release candidate or carry an owner-approved exception.
2. Pull-request, nightly and release performance gates are active.
3. Soak, determinism, culture, time-zone, compatibility, accessibility and supply-chain checks pass for the release candidate.
4. The threat model links every mitigation to a requirement and a test.
5. The native-core gate report exists for every native RID.

## Stories

### S35.01 — Methodology and reference machines

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T02.03.02, T02.03.03
- Spec: FR-NFR-001..009
- Story: As a performance engineer, I want a written methodology and stable reference machines, so that every number in the spec is reproducible.
- Acceptance criteria:
  1. The methodology document covers warm, cold, allocation, memory and environment rules.
  2. R1 is registered as a CI runner and produces results with full environment data.

#### T35.01.01 — Methodology and machine profiles

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-NFR-001, FR-NFR-002, FR-NFR-003, FR-NFR-008, FR-NFR-009
- Files: docs/perf/methodology.md, docs/perf/machines.md
- Done when: The documents describe R1–R4, warm and cold rules, budget semantics and machine preparation exactly as spec §3.2–3.4.
- Tests: Manual review; the docs build with link checking.

#### T35.01.02 — Environment capture

- Status: done
- Estimate: S
- Depends on: T35.02.01
- Spec: FR-NFR-006, FR-NFR-007
- Files: tools/PowerSharp.Bench/EnvironmentProbe.cs
- Done when: Every run records the `EnvironmentInfo` fields, GC mode, server GC, tiered PGO, AOT, native-core availability and commit.
- Tests: tools/PowerSharp.Bench.Tests/EnvironmentProbeTests.cs asserts every field is populated on the CI legs.

#### T35.01.03 — R1 runner provisioning

- Status: todo
- Estimate: S
- Depends on: T35.01.01, T02.03.02, T02.03.03
- Spec: FR-NFR-001, FR-NFR-008
- Files: docs/perf/r1-runbook.md, .github/workflows/perf-nightly.yml
- Done when: The runbook covers OS image, power profile, core pinning and maintenance; the nightly workflow targets the R1 runner label.
- Tests: A recorded nightly run on R1 with complete environment data.

### S35.02 — Benchmark harness

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T35.01.01, S36.01
- Spec: FR-NFR-020..027, TR-NFR-002
- Story: As a contributor, I want one harness that measures time, allocations and memory and compares runs, so that every area can add benchmarks and gates without new tooling.
- Acceptance criteria:
  1. A benchmark written once runs warm, cold and parallel and writes schema-valid JSON.
  2. Comparing two runs lists significant regressions deterministically.

#### T35.02.01 — Runner core

- Status: done
- Estimate: M
- Depends on: T36.01.01
- Spec: FR-NFR-002, FR-NFR-021
- Files: tools/PowerSharp.Bench/PowerSharp.Bench.csproj, tools/PowerSharp.Bench/BenchmarkRunner.cs, tools/PowerSharp.Bench/IBenchmark.cs
- Done when: Benchmarks implement `IBenchmark` (setup, run, teardown); the runner applies the warm-up rule, iteration minimums and setup exclusion, and runs parallel workloads at a set degree.
- Tests: tools/PowerSharp.Bench.Tests/BenchmarkRunnerTests.cs uses synthetic workloads with known timings.

#### T35.02.02 — Allocation and memory measurement

- Status: done
- Estimate: S
- Depends on: T35.02.01
- Spec: FR-NFR-004, FR-NFR-005
- Files: tools/PowerSharp.Bench/MemoryProbe.cs
- Done when: Per-operation allocations, peak managed heap, peak working set and GC counts are measured as spec §4.1 requires.
- Tests: tools/PowerSharp.Bench.Tests/MemoryProbeTests.cs allocates known amounts and checks the readings.

#### T35.02.03 — Cold-process and AOT start-up mode

- Status: done
- Estimate: M
- Depends on: T35.02.01, T02.04.01
- Spec: FR-NFR-003, FR-NFR-026
- Files: tools/PowerSharp.Bench/ColdRunner.cs, benchmarks/PowerSharp.Startup/
- Done when: Cold samples run in fresh processes, and start-up scenarios publish JIT and NativeAOT apps and time process start to a marker written on stdout.
- Tests: tools/PowerSharp.Bench.Tests/ColdRunnerTests.cs runs a trivial scenario 10 times.

#### T35.02.04 — Result schema and summaries

- Status: done
- Estimate: S
- Depends on: T35.02.02
- Spec: FR-NFR-022
- Files: tools/PowerSharp.Bench/BenchmarkResult.cs, tools/PowerSharp.Bench/ResultWriter.cs, schemas/perf/benchmark-result.schema.json
- Done when: Results serialize with a source-generated context to schema-valid JSON and a Markdown summary.
- Tests: tools/PowerSharp.Bench.Tests/ResultWriterTests.cs validates output against the schema.

#### T35.02.05 — Statistics and comparison

- Status: done
- Estimate: M
- Depends on: T35.02.04
- Spec: FR-NFR-023, TR-NFR-002
- Files: tools/PowerSharp.Bench/Statistics.cs, tools/PowerSharp.Bench/Comparer.cs
- Done when: Medians, percentiles and the fixed-seed bootstrap of spec §6.1 classify regressions and improvements; allocation changes are compared exactly.
- Tests: tools/PowerSharp.Bench.Tests/StatisticsTests.cs covers known distributions and determinism of the bootstrap.

#### T35.02.06 — Filters, quick mode and budget metadata

- Status: done
- Estimate: S
- Depends on: T35.02.04
- Spec: FR-NFR-024, FR-NFR-027
- Files: tools/PowerSharp.Bench/BenchmarkCatalog.cs, tools/PowerSharp.Bench/BudgetCoverageCheck.cs
- Done when: Benchmarks declare budget IDs, size class and input; the CLI filters by them; quick mode fits 10 minutes on R2; a check fails when a chapter 35 budget has no benchmark.
- Tests: tools/PowerSharp.Bench.Tests/BudgetCoverageCheckTests.cs uses a fixture spec with an unmeasured budget.

#### T35.02.07 — Runner abstraction and optional BenchmarkDotNet adapter

- Status: done
- Estimate: S
- Depends on: T35.02.01
- Spec: FR-NFR-020
- Files: tools/PowerSharp.Bench/Adapters/README.md, tools/PowerSharp.Bench.BenchmarkDotNet/Adapter.cs
- Done when: The abstraction is documented; when D-003 approves BenchmarkDotNet, the adapter runs the same `IBenchmark` classes (the adapter project stays unbuilt otherwise).
- Tests: tools/PowerSharp.Bench.Tests/AbstractionTests.cs runs a benchmark through the in-house runner via the abstraction.

#### T35.02.08 — Trace capture

- Status: done
- Estimate: S
- Depends on: T35.02.01
- Spec: FR-NFR-025
- Files: tools/PowerSharp.Bench/TraceCapture.cs
- Done when: `--trace <benchmark>` collects CPU sampling, GC and contention events into a `.nettrace` file, written by the EventPipe of the .NET runtime of the measured process, so that no tool has to be installed.
- Tests: Manual run recorded in docs/perf/tracing.md.

### S35.03 — Corpus generator and size classes

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T35.02.07, S07.01, S09.01, S11.01, S13.01, S14.01, T36.02.07
- Spec: FR-NFR-050..053
- Story: As a performance engineer, I want deterministic decks for every size class, so that budgets are measured on identical inputs everywhere.
- Acceptance criteria:
  1. The same seed produces byte-identical decks on every Tier 1 RID.
  2. Every benchmark input is registered with corpus ID and hash.

#### T35.03.01 — Generator core and typical slide

- Status: done
- Estimate: M
- Depends on: T35.02.01
- Spec: FR-NFR-050, FR-NFR-053
- Files: tools/PowerSharp.CorpusGen/CorpusGen.cs, tools/PowerSharp.CorpusGen/TypicalSlide.cs
- Done when: The generator builds the typical slide of spec §3.1 from a seed through public APIs only, adding charts and SmartArt once their epics provide APIs.
- Tests: tools/PowerSharp.CorpusGen.Tests/TypicalSlideTests.cs asserts shape counts, glyph count and determinism.

#### T35.03.02 — Size classes and formats

- Status: done
- Estimate: S
- Depends on: T35.03.01
- Spec: FR-NFR-050
- Files: tools/PowerSharp.CorpusGen/SizeClasses.cs
- Done when: XS to XL decks match spec §3.3 and are saved as PPTX, and as PPT and ODP once those writers exist.
- Tests: tools/PowerSharp.CorpusGen.Tests/SizeClassTests.cs checks slide counts, media counts and file-size ranges.

#### T35.03.03 — Input registration

- Status: todo
- Estimate: S
- Depends on: T35.03.02, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: FR-NFR-051, FR-NFR-052
- Files: corpus/perf/manifest.json, tools/PowerSharp.Bench/InputCatalog.cs
- Done when: Generated and licensed real-world inputs are registered with IDs and SHA-256; a changed hash starts a new baseline.
- Tests: tools/PowerSharp.Bench.Tests/InputCatalogTests.cs covers hash changes and missing inputs.

### S35.04 — Load, save and format benchmarks

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: T35.03.02, S21.01, S21.02
- Spec: NFR-NFR-001..010, NFR-NFR-070..073
- Story: As a server developer, I want load and save speed measured per size class and format, so that I can rely on documented throughput.
- Acceptance criteria:
  1. Each load, save and format budget has a benchmark reporting against it.
  2. Nightly results show every benchmark with trend history.

#### T35.04.01 — PPTX load benchmarks

- Status: done
- Estimate: S
- Depends on: T35.03.02
- Spec: NFR-NFR-001, NFR-NFR-002, NFR-NFR-003, NFR-NFR-004, NFR-NFR-008, NFR-NFR-010
- Files: benchmarks/PowerSharp.Benchmarks/Load/PptxLoadBenchmarks.cs
- Done when: Load per size class, `Inspect` and flat OPC load are measured, asserting that no media bytes are read.
- Tests: Benchmarks run in the nightly job; a unit test checks the media-read counter is zero.

#### T35.04.02 — PPTX save and edit benchmarks

- Status: done
- Estimate: S
- Depends on: T35.04.01
- Spec: NFR-NFR-005, NFR-NFR-006, NFR-NFR-007
- Files: benchmarks/PowerSharp.Benchmarks/Save/PptxSaveBenchmarks.cs
- Done when: `ForceRewrite` saves, verbatim saves and the load-edit-save scenario are measured per size class.
- Tests: Benchmarks run in the nightly job.

#### T35.04.03 — Encrypted open benchmark

- Status: done
- Milestone: M5
- Estimate: S
- Depends on: T35.04.01, S32.01
- Spec: NFR-NFR-009
- Files: benchmarks/PowerSharp.Benchmarks/Load/EncryptedLoadBenchmarks.cs
- Done when: Agile-encrypted M decks are opened and the added time is reported.
- Tests: Benchmark run in the nightly job.

#### T35.04.04 — PPT and ODP benchmarks

- Status: todo
- Milestone: M5
- Estimate: S
- Depends on: T35.04.01, S22.05, S22.08, S22.19, S22.20, S23.05, S23.08, S23.16, S23.17, S32.02
- Spec: NFR-NFR-070, NFR-NFR-071, NFR-NFR-072, NFR-NFR-073
- Files: benchmarks/PowerSharp.Benchmarks/Formats/LegacyFormatBenchmarks.cs
- Done when: PPT, ODP and FODP load and save, RC4 decryption overhead and format detection are measured.
- Tests: Benchmarks run in the nightly job.

### S35.05 — Rendering, export, text and codec benchmarks

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T35.03.02, S24.01, S25.01, S25.07, S27.01, S12.05, S14.02
- Spec: NFR-NFR-020..027, NFR-NFR-040..044, NFR-NFR-050..056, NFR-NFR-060..065
- Story: As a server developer, I want rendering, export, text and codec costs measured, so that thumbnails, previews and PDF conversion have known throughput.
- Acceptance criteria:
  1. Every rendering, export, text and codec budget has a benchmark.
  2. Managed and native backends are reported side by side where both exist.

#### T35.05.01 — Rendering benchmarks

- Status: done
- Estimate: M
- Depends on: T35.03.01, S25.07
- Spec: NFR-NFR-020, NFR-NFR-021, NFR-NFR-022, NFR-NFR-023, NFR-NFR-024, NFR-NFR-025, NFR-NFR-026
- Files: benchmarks/PowerSharp.Benchmarks/Rendering/RenderBenchmarks.cs
- Done when: 1080p, 4K, thumbnail, encoding, cold first render, effects-heavy and scene-construction scenarios are measured for each available backend.
- Tests: Benchmarks run in the nightly job.

#### T35.05.02 — Chart and SmartArt rendering benchmarks

- Status: done
- Milestone: M4
- Estimate: S
- Depends on: T35.05.01, S16.01, S18.01
- Spec: NFR-NFR-027
- Files: benchmarks/PowerSharp.Benchmarks/Rendering/RichContentRenderBenchmarks.cs
- Done when: Chart and SmartArt slides of the spec sizes are generated and measured.
- Tests: Benchmarks run in the nightly job.

#### T35.05.03 — PDF, XPS, SVG and EMF export benchmarks

- Status: done
- Estimate: M
- Depends on: T35.05.01, S27.01, S28.02, S29.01, S29.13
- Spec: NFR-NFR-040, NFR-NFR-041, NFR-NFR-042, NFR-NFR-043, NFR-NFR-044
- Files: benchmarks/PowerSharp.Benchmarks/Export/ExportBenchmarks.cs
- Done when: PDF (plain, PDF/A-2b, PDF/UA), XPS, SVG and EMF exports and raster islands are measured; HTML5 and Markdown exports are measured by T35.05.06.
- Tests: Benchmarks run in the nightly job.

#### T35.05.04 — Text and font benchmarks

- Status: todo
- Estimate: M
- Depends on: T35.02.06, S12.01, S12.04, S12.05, S12.06
- Spec: NFR-NFR-050, NFR-NFR-051, NFR-NFR-052, NFR-NFR-053, NFR-NFR-054, NFR-NFR-055, NFR-NFR-056
- Files: benchmarks/PowerSharp.Benchmarks/Text/TextBenchmarks.cs
- Done when: Font opening, outline lookup, shaping per script, line breaking, bidi, paragraph layout, autofit, subsetting, fallback and cache hit rate are measured.
- Tests: Benchmarks run in the nightly job.

#### T35.05.05 — Codec benchmarks

- Status: todo
- Estimate: S
- Depends on: T35.02.06, S14.02, S14.03, S14.05, S14.06
- Spec: NFR-NFR-060, NFR-NFR-061, NFR-NFR-062, NFR-NFR-063, NFR-NFR-064, NFR-NFR-065
- Files: benchmarks/PowerSharp.Benchmarks/Imaging/CodecBenchmarks.cs
- Done when: PNG, JPEG, GIF, TIFF, BMP, EMF, WMF, SVG and downsampling scenarios are measured on licensed images.
- Tests: Benchmarks run in the nightly job.

#### T35.05.06 — HTML5 and Markdown export benchmarks

- Status: todo
- Milestone: M6
- Estimate: S
- Depends on: T35.05.01, S30.13, S30.17, S30.18
- Spec: NFR-NFR-040, NFR-NFR-044
- Files: benchmarks/PowerSharp.Benchmarks/Export/WebExportBenchmarks.cs
- Done when: HTML5 (single page and the player bundle) and Markdown (CommonMark and the LLM profile) exports of the M and L reference decks are measured with the same harness and budgets as T35.05.03.
- Tests: The benchmark project runs a smoke iteration of each benchmark in CI and the nightly job records full results.

### S35.06 — Agent interface and MCP benchmarks

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T35.03.02, T38.02.05, T38.02.08, S38.03, S38.04, S38.05, S38.06, S38.08, T38.09.05, S39.02
- Spec: NFR-NFR-080..090
- Story: As an AI agent developer, I want the agent paths measured, so that tool calls stay fast enough for interactive loops.
- Acceptance criteria:
  1. Every agent and MCP budget has a benchmark.
  2. MCP latencies are measured in process, excluding transport.

#### T35.06.01 — DeckView and ref benchmarks

- Status: done
- Estimate: S
- Depends on: T35.03.02, S38.02
- Spec: NFR-NFR-080, NFR-NFR-081, NFR-NFR-082
- Files: benchmarks/PowerSharp.Benchmarks/Agent/DeckViewBenchmarks.cs
- Done when: Each detail level, prompt text, budgeted truncation and ref resolution are measured on a 50-slide deck.
- Tests: Benchmarks run in the nightly job.

#### T35.06.02 — Operation, history and lint benchmarks

- Status: done
- Estimate: S
- Depends on: T35.06.01, S38.03, S38.04, S38.06
- Spec: NFR-NFR-083, NFR-NFR-084, NFR-NFR-090
- Files: benchmarks/PowerSharp.Benchmarks/Agent/OperationBenchmarks.cs
- Done when: Single operations, 50-operation batches, dry runs, undo, structural lint and layout lint are measured.
- Tests: Benchmarks run in the nightly job.

#### T35.06.03 — Vision, builder and chunking benchmarks

- Status: done
- Estimate: S
- Depends on: T35.06.01, S38.05, S38.08, S38.09
- Spec: NFR-NFR-085, NFR-NFR-086, NFR-NFR-087
- Files: benchmarks/PowerSharp.Benchmarks/Agent/VisionAndBuilderBenchmarks.cs
- Done when: Vision renders with marks, contact sheets, outline builds and chunking are measured.
- Tests: Benchmarks run in the nightly job.

#### T35.06.04 — MCP latency and session memory

- Status: todo
- Estimate: M
- Depends on: T35.06.01, S39.02
- Spec: NFR-NFR-088, NFR-NFR-089
- Files: benchmarks/PowerSharp.Benchmarks/Mcp/McpLatencyBenchmarks.cs
- Done when: An in-process MCP client measures `tools/list`, `describe_slide`, `apply_operations`, `render_slide` and `open_presentation`, and session memory with one M deck.
- Tests: Benchmarks run in the nightly job.

### S35.07 — Memory budgets and streaming

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T35.03.02, S01.07, S27.01
- Spec: NFR-NFR-100..109, TR-NFR-012
- Story: As a server operator, I want memory use bounded and leak-free, so that conversion services run with predictable footprints.
- Acceptance criteria:
  1. Large and extra-large exports stay within their peak-memory budgets.
  2. Leak tests prove that disposed presentations are collectable.

#### T35.07.01 — Load and model memory

- Status: in-progress (the benchmark is written and was never run)
- Estimate: S
- Depends on: T35.03.02
- Spec: NFR-NFR-100, NFR-NFR-101
- Files: benchmarks/PowerSharp.Benchmarks/Memory/ModelMemoryBenchmarks.cs
- Done when: Heap after load and per-shape model memory are measured for each size class.
- Tests: Benchmarks run in the nightly job.

#### T35.07.02 — Streaming export and render memory

- Status: todo
- Estimate: M
- Depends on: T35.07.01, S27.01
- Spec: NFR-NFR-102, NFR-NFR-103, NFR-NFR-104
- Files: benchmarks/PowerSharp.Benchmarks/Memory/StreamingBenchmarks.cs
- Done when: L and XL PDF exports, sequential image rendering and a 1 GB media copy-through are measured for peak memory and buffer size.
- Tests: Benchmarks run in the nightly job.

#### T35.07.03 — Steady-state allocations and GC

- Status: todo
- Estimate: S
- Depends on: T35.07.01, S25.01
- Spec: NFR-NFR-105, NFR-NFR-106
- Files: benchmarks/PowerSharp.Benchmarks/Memory/SteadyStateBenchmarks.cs
- Done when: Per-slide allocations, large-object-heap allocations and generation-2 collections during batch conversion are measured.
- Tests: Benchmarks run in the nightly job.

#### T35.07.04 — Blob spill and pixel pool checks

- Status: todo
- Estimate: S
- Depends on: T35.07.01, S05.02
- Spec: NFR-NFR-107, NFR-NFR-108
- Files: tests/PowerSharp.Integration.Tests/Memory/BudgetEnforcementTests.cs
- Done when: Spill keeps memory within budget plus 8 MB, and the pixel pool rejects work beyond the pixel budget.
- Tests: The integration tests themselves.

#### T35.07.05 — Leak tests

- Status: todo
- Estimate: M
- Depends on: T35.07.01
- Spec: NFR-NFR-109, TR-NFR-012
- Files: tests/PowerSharp.Integration.Tests/Memory/LeakTests.cs
- Done when: Load, render, export, import and MCP session scenarios release every presentation and cache after dispose, verified with weak references and forced collections.
- Tests: The leak tests in CI.

### S35.08 — Parallel scaling, start-up and sizes

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T35.03.02, T02.04.03, T02.06.02, T02.06.04, T02.06.05, T02.06.06
- Spec: NFR-NFR-120..124, NFR-NFR-130..134, NFR-NFR-140..145
- Story: As a server and app developer, I want scaling, start-up and size measured, so that PowerSharp fits batch servers, serverless functions and mobile apps.
- Acceptance criteria:
  1. Scaling, start-up and size budgets each have a benchmark or check.
  2. Size checks fail CI when an artifact exceeds its budget.

#### T35.08.01 — Batch scaling and contention

- Status: in-progress (the benchmark is written and was never run)
- Estimate: M
- Depends on: T35.03.02, S27.01
- Spec: NFR-NFR-120, NFR-NFR-121, NFR-NFR-122, NFR-NFR-123
- Files: benchmarks/PowerSharp.Benchmarks/Scaling/BatchScalingBenchmarks.cs
- Done when: Per-deck workers and per-slide parallel rendering are measured at 1, 2, 4 and 8 workers with server GC, with contention time and shared-cache memory.
- Tests: Benchmarks run in the nightly job.

#### T35.08.02 — Sequential fallback without threads

- Status: in-progress (the simulated switch passes; the browser leg must be seen on GitHub)
- Estimate: S
- Depends on: T02.03.02, T02.03.03
- Spec: NFR-NFR-124
- Files: tests/PowerSharp.Integration.Tests/Platform/SequentialFallbackTests.cs
- Done when: With threading unavailable (browser-wasm leg or a simulated switch), parallel APIs run sequentially with identical output hashes.
- Tests: The tests on the weekly browser-wasm leg and in a simulated mode on Tier 1.

#### T35.08.03 — Start-up benchmarks

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: M
- Depends on: T35.02.03, S39.02
- Spec: NFR-NFR-130, NFR-NFR-131, NFR-NFR-132, NFR-NFR-133
- Files: tools/PowerSharp.Bench/StartupPublisher.cs, tools/PowerSharp.Bench/ColdRunner.cs, benchmarks/PowerSharp.Startup/Program.cs, src/PowerSharp.Cli/PowerSharp.Cli.csproj, .github/workflows/nightly.yml
- Done when: JIT and NativeAOT first load, first render, MCP `server/discover` and CLI conversion are timed from process start.
- Tests: Cold benchmarks run in the nightly job.

#### T35.08.04 — Type-initializer audit

- Status: done
- Estimate: M
- Depends on: T35.02.02
- Spec: NFR-NFR-134
- Files: tests/PowerSharp.Architecture.Tests/TypeInitializerTests.cs
- Done when: A test runs every public type's static initializer in isolation and asserts the time and allocation limits.
- Tests: The test in CI.

#### T35.08.05 — Size budget checks

- Status: in-progress (the check works; the core assembly is 21.7 MB, the budget is 12, see D-182)
- Estimate: S
- Depends on: T02.06.06
- Spec: NFR-NFR-140, NFR-NFR-141, NFR-NFR-142, NFR-NFR-143, NFR-NFR-144, NFR-NFR-145
- Files: eng/size-budgets.json, tools/SizeCheck/SizeCheck.cs, .github/workflows/ci.yml
- Done when: CI measures assembly, AOT app, MCP binary, native binary, resource and package sizes and saved-PPTX size ratios against the budgets file and fails on excess.
- Tests: The size check in CI; a fixture over budget proves the failure.

### S35.09 — Regression gates and trend store

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T35.02.07, T02.03.03
- Spec: FR-NFR-070..074, NFR-NFR-266
- Story: As a maintainer, I want performance regressions blocked or reported automatically, so that budgets do not erode as features land.
- Acceptance criteria:
  1. A pull request with a deliberate 20% regression fails the gate.
  2. Nightly trends are stored and a sustained regression opens an issue.

#### T35.09.01 — Pull-request quick gate

- Status: review (the workflow perf-pr needs a pull request with an injected slowdown that fails)
- Estimate: M
- Depends on: T35.02.05, T35.02.06
- Spec: FR-NFR-070
- Files: .github/workflows/perf-pr.yml, tools/PowerSharp.Bench/Gate.cs
- Done when: The quick benchmarks of the changed areas (`eng/benchmark-areas.json`) run on R2 for the target branch and for the change in the same job; the gate applies the time and allocation thresholds, measures a regression a second time, and honours the `perf-accepted` label with a required justification.
- Tests: A branch with an injected slowdown fails; the run log is recorded in the PR.

#### T35.09.02 — Nightly suite on R1

- Status: todo
- Estimate: M
- Depends on: T35.09.01, T35.01.03, T35.09.06
- Spec: FR-NFR-071, FR-NFR-074
- Files: .github/workflows/perf-nightly.yml
- Done when: The full suite runs on R1 nightly and appends its results to the trend store of T35.09.06.
- Tests: The nightly job on R1.

#### T35.09.03 — Regression issue automation

- Status: todo
- Estimate: S
- Depends on: T35.09.02
- Spec: FR-NFR-071
- Files: tools/PowerSharp.Bench/RegressionReporter.cs, .github/workflows/perf-nightly.yml
- Done when: A regression above 5% on three consecutive nights opens one issue per benchmark with the trend and suspect commits.
- Tests: tools/PowerSharp.Bench.Tests/RegressionReporterTests.cs uses a synthetic trend.

#### T35.09.04 — Release budget gate

- Status: todo
- Estimate: S
- Depends on: T35.09.02
- Spec: FR-NFR-072
- Files: .github/workflows/release.yml, tools/PowerSharp.Bench/ReleaseGate.cs
- Done when: Release candidates fail unless every chapter 35 budget is met on R1 or listed with an owner-approved exception in `docs/perf/exceptions.md`.
- Tests: A dry run on a test tag with a failing budget stops the release.

#### T35.09.05 — Trend charts and published budgets

- Status: todo
- Estimate: S
- Depends on: T35.09.06
- Spec: FR-NFR-073, NFR-NFR-266
- Files: tools/PowerSharp.Bench/TrendReport.cs, docs/perf/README.md
- Done when: Static trend charts and a budget-versus-measured table are generated for the docs site per release.
- Tests: The docs build includes the generated pages; a snapshot test covers the table format.

#### T35.09.06 — Trend store

- Status: done
- Estimate: S
- Depends on: T35.09.01
- Spec: FR-NFR-071
- Files: tools/PowerSharp.Bench/TrendStore.cs
- Done when: Benchmark results are appended to a store of plain files with the commit, the branch and the computer of each run; baselines come only from results of the main branch on the same computer. The store needs no reference computer.
- Tests: tools/PowerSharp.Bench.Tests/TrendStoreTests.cs covers append-only writes and baseline selection.

### S35.10 — Reliability: soak, determinism, cancellation and robustness

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: T35.03.02, S36.03, S36.06
- Spec: NFR-NFR-150..158, TR-NFR-003, TR-NFR-004, TR-NFR-013, TR-NFR-014
- Story: As a service operator, I want long-running, concurrent and cancelled workloads proven stable and deterministic, so that PowerSharp can run unattended.
- Acceptance criteria:
  1. The 24-hour soak passes on the release candidate.
  2. Output hashes match across runs and Tier 1 RIDs.

#### T35.10.01 — Soak harness

- Status: in-progress (runs of 4 minutes pass; those of 30 minutes and 24 hours were not done)
- Estimate: M
- Depends on: T35.03.02
- Spec: NFR-NFR-150, TR-NFR-003
- Files: tools/PowerSharp.Soak/Soak.cs, .github/workflows/soak.yml
- Done when: The procedure of spec §6.3 runs for a configurable duration, samples resources every minute, fits the trend and reports pass or fail.
- Tests: tools/PowerSharp.Soak.Tests/TrendFitTests.cs; a 30-minute run in CI and the 24-hour run before releases.

#### T35.10.02 — Cross-RID determinism job

- Status: todo
- Estimate: M
- Depends on: S36.03
- Spec: NFR-NFR-151, TR-NFR-004
- Files: .github/workflows/determinism.yml, tests/PowerSharp.Conformance/Determinism/OutputHashTests.cs
- Done when: Each Tier 1 leg produces PPTX, PDF and PNG hashes for the determinism corpus over 10 runs, and a final job compares them across legs.
- Tests: The job in the nightly workflow.

#### T35.10.03 — Cancellation latency tests

- Status: in-progress (30 of 32 long forms pass; Html and Html5 were corrected and not run again)
- Estimate: S
- Depends on: T35.03.02
- Spec: NFR-NFR-152, TR-NFR-014
- Files: tests/PowerSharp.Integration.Tests/Reliability/CancellationLatencyTests.cs
- Done when: Load, render, export, import and operation batches on L decks are cancelled at random points and observed within 100 ms.
- Tests: The tests in the nightly job.

#### T35.10.04 — Corpus robustness and exception audit

- Status: in-progress (the 11 faults are repaired; the long form was not run since)
- Estimate: S
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: NFR-NFR-153, NFR-NFR-157
- Files: tests/PowerSharp.Conformance/Robustness/CorpusRobustnessTests.cs
- Done when: Valid corpus files load at a rate of at least 99.5%, corrupt files raise only documented exceptions, and limit hits leave shared caches usable.
- Tests: The suite in the nightly conformance job.

#### T35.10.05 — Thread-safety stress

- Status: done
- Estimate: S
- Depends on: S25.01
- Spec: NFR-NFR-155, TR-NFR-013
- Files: tests/PowerSharp.Integration.Tests/Reliability/ConcurrentReadStressTests.cs
- Done when: Eight threads read and render one unmodified presentation for 10 minutes with identical results and no exceptions.
- Tests: The stress test nightly.

#### T35.10.06 — Native fallback test

- Status: in-progress (passes on macOS; must be seen on the other platforms on GitHub)
- Estimate: S
- Depends on: S26.01
- Spec: NFR-NFR-156
- Files: tests/PowerSharp.Integration.Tests/Reliability/NativeFallbackTests.cs
- Done when: Missing, corrupt and ABI-mismatched native libraries fall back to managed within 50 ms with a diagnostic.
- Tests: The tests on Tier 1 legs with native assets.

#### T35.10.07 — Release reliability checklist

- Status: todo
- Estimate: XS
- Depends on: T35.10.01
- Spec: NFR-NFR-154, NFR-NFR-158
- Files: docs/release/reliability-checklist.md
- Done when: The checklist covers fuzzing history, open P0 defects and fix times, and is linked from the release workflow.
- Tests: Manual sign-off recorded per release.

### S35.11 — Threat model and security checks

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S00.01, S01.02
- Spec: FR-NFR-110..112, NFR-NFR-170..184, TR-NFR-009
- Story: As the project owner, I want a maintained threat model whose mitigations are tested, so that security is designed in and stays verified.
- Acceptance criteria:
  1. The threat model covers every component of spec §8.1 with linked requirements and tests.
  2. Security architecture tests fail on forbidden XML settings, network APIs or secret leaks.

#### T35.11.01 — Threat model document

- Status: review (draft pending owner review)
- Estimate: M
- Depends on: none
- Spec: FR-NFR-110, FR-NFR-112
- Files: docs/security/threat-model.md, docs/security/data-flows.md
- Done when: Data-flow diagrams, trust boundaries and a STRIDE table per component exist with mitigations and links, plus a review log.
- Tests: Manual review at milestone exit; checked by T35.11.02.

#### T35.11.02 — Mitigation link check

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-NFR-111, TR-NFR-009
- Files: tools/DocChecks/ThreatModelLinks.cs
- Done when: A check fails when a mitigation lacks a requirement ID or a test path, or links to one that does not exist.
- Tests: tools/DocChecks.Tests/ThreatModelLinksTests.cs with a fixture document.

#### T35.11.03 — Regex safety

- Status: done
- Estimate: S
- Depends on: T01.03.03
- Spec: NFR-NFR-173
- Files: tools/PowerSharp.Analyzers/RegexTimeoutAnalyzer.cs
- Done when: An analyzer reports `Regex` construction on untrusted input without a timeout in library projects.
- Tests: tests/PowerSharp.Analyzers.Tests/RegexTimeoutAnalyzerTests.cs.

#### T35.11.04 — Secret hygiene tests

- Status: done
- Estimate: S
- Depends on: S01.08
- Spec: NFR-NFR-176
- Files: tests/PowerSharp.Integration.Tests/Security/SecretHygieneTests.cs
- Done when: Marker passwords and tokens used in load, import and MCP flows never appear in captured exceptions, diagnostics, telemetry, reports or `DeckView` output.
- Tests: The tests scan every captured channel for the markers.

#### T35.11.05 — Temporary-file permissions

- Status: done
- Estimate: S
- Depends on: S01.07
- Spec: NFR-NFR-177
- Files: tests/PowerSharp.Integration.Tests/Security/TempFileTests.cs
- Done when: Temporary files are owner-only on Unix and Windows and are deleted after dispose and after exceptions.
- Tests: The tests on Linux, macOS and Windows legs.

#### T35.11.06 — Dependency vulnerability audit

- Status: done
- Estimate: S
- Depends on: T02.03.02, T02.03.03
- Spec: NFR-NFR-182
- Files: .github/workflows/ci.yml, eng/vulnerability-allowlist.json
- Done when: CI fails on known high or critical vulnerabilities in the NuGet and Cargo closures, with a reviewed allow-list for false positives.
- Tests: A branch with a known vulnerable test-only reference fails the job.

#### T35.11.07 — Security policy and regression rule

- Status: done
- Estimate: XS
- Depends on: none
- Spec: NFR-NFR-183, NFR-NFR-184
- Files: SECURITY.md, .github/pull_request_template.md
- Done when: `SECURITY.md` defines private reporting, supported versions and a 90-day window; the PR template asks for the regression test of security fixes.
- Tests: Manual review.

#### T35.11.08 — Security architecture tests

- Status: done
- Estimate: S
- Depends on: T01.02.01
- Spec: NFR-NFR-170, NFR-NFR-171, NFR-NFR-172, NFR-NFR-174, NFR-NFR-175
- Files: tests/PowerSharp.Architecture.Tests/SecurityArchitectureTests.cs
- Done when: Tests assert that every `XmlReaderSettings` in libraries prohibits DTDs, no library references network or script APIs, every parser has a registered fuzz target, and ZIP readers use the limited factory.
- Tests: The architecture tests in CI.

### S35.12 — Supply-chain integrity

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: T02.06.02, T02.06.04, T02.06.05, T02.06.06, T02.03.02, T02.03.03
- Spec: NFR-NFR-200..205, TR-NFR-007
- Story: As a consumer in a regulated organization, I want verifiable SBOMs, provenance and signatures, so that I can approve PowerSharp under supply-chain policies.
- Acceptance criteria:
  1. Every package and binary of a release candidate has valid SPDX 3.0 and CycloneDX 1.6 SBOMs and provenance.
  2. A rebuild of the release tag reproduces the packages.

#### T35.12.01 — SBOM generation

- Status: wont-do (duplicate of T02.06.04, which carries NFR-NFR-200 and NFR-NFR-205)
- Estimate: M
- Depends on: S02.06
- Spec: NFR-NFR-200, NFR-NFR-205
- Files: eng/Sbom.targets, tools/SbomTools/SbomMerge.cs
- Done when: SPDX 3.0 and CycloneDX 1.6 SBOMs are produced for each package and native binary (including Cargo crates), and third-party notices are generated from them.
- Tests: Schema validation of every SBOM in the release dry run.

#### T35.12.02 — Build provenance

- Status: wont-do (duplicate of T02.08.05, which carries NFR-NFR-201)
- Estimate: M
- Depends on: T35.12.01
- Spec: NFR-NFR-201
- Files: .github/workflows/release.yml, docs/security/verify-provenance.md
- Done when: The release workflow attests SLSA provenance for every artifact, and the docs show consumers how to verify it.
- Tests: A dry-run release verifies its own attestations.

#### T35.12.03 — OpenSSF Scorecard

- Status: todo
- Estimate: S
- Depends on: T02.03.02, T02.03.03
- Spec: NFR-NFR-202
- Files: .github/workflows/scorecard.yml
- Done when: Scorecard runs weekly on the default branch, publishes results, and opens issues for applicable checks scoring 0.
- Tests: The first run's report recorded in docs/security/scorecard.md.

#### T35.12.04 — Reproducible build verification

- Status: wont-do (duplicate of T02.07.02 and T02.06.02; T02.07.02 carries NFR-NFR-203)
- Estimate: M
- Depends on: S02.06
- Spec: NFR-NFR-203
- Files: .github/workflows/reproducibility.yml, tools/SbomTools/PackageDiff.cs
- Done when: A job rebuilds the release tag in a clean environment and compares assemblies and package contents, excluding signatures.
- Tests: The job on release candidates.

#### T35.12.05 — Signing and OIDC publishing

- Status: wont-do (duplicate of T02.08.03 and T02.08.06, which carry NFR-NFR-204)
- Estimate: S
- Depends on: T35.12.02
- Spec: NFR-NFR-204
- Files: .github/workflows/release.yml
- Done when: Packages and native binaries are signed with the D-005 certificate, and publishing uses short-lived OIDC credentials only.
- Tests: Dry-run release logs show signature verification and token type.

#### T35.12.06 — Release supply-chain validation

- Status: todo
- Estimate: S
- Depends on: T02.06.04, T02.08.03, T02.08.05, T35.12.03
- Spec: TR-NFR-007
- Files: tools/SbomTools/ReleaseValidation.cs
- Done when: The release gate validates SBOM schemas, provenance and signatures and records the Scorecard score.
- Tests: The gate on a test tag.

### S35.13 — Accessibility conformance

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S27.01, S38.04, T30.03.04, T30.11.01, T30.11.02, T30.11.03
- Spec: NFR-NFR-210..217, TR-NFR-008
- Story: As a compliance engineer, I want measurable accessibility conformance per output format, so that products built on PowerSharp can meet the European Accessibility Act and EN 301 549.
- Acceptance criteria:
  1. The accessible corpus passes PDF/UA validation and the HTML accessibility checker.
  2. Each release ships a conformance report mapped to EN 301 549 clauses.

#### T35.13.01 — PDF/UA validation job

- Status: todo
- Estimate: S
- Depends on: S27.01, S36.05
- Spec: NFR-NFR-211
- Files: .github/workflows/accessibility.yml, tests/PowerSharp.Conformance/Accessibility/PdfUaTests.cs
- Done when: veraPDF validates tagged PDF exports of the accessible corpus for PDF/UA-1 (and PDF/UA-2 when available) with zero failures.
- Tests: The job nightly.

#### T35.13.02 — HTML accessibility checker

- Status: done
- Estimate: M
- Depends on: T30.11.01, T30.11.02, T30.11.03
- Spec: NFR-NFR-212
- Files: tests/PowerSharp.Conformance/Accessibility/HtmlAccessibilityChecker.cs
- Done when: An in-house checker verifies language, alternative text, heading order, table headers and contrast in HTML and HTML5 exports.
- Tests: Checker unit tests with failing fixtures plus the corpus run.

#### T35.13.03 — Accessibility metadata round trips

- Status: done
- Estimate: M
- Depends on: S36.03, S22.19, S22.20, S23.16, S23.17
- Spec: NFR-NFR-213
- Files: tests/PowerSharp.Conformance/Accessibility/A11yRoundTripTests.cs
- Done when: Alt text, decorative marks, titles, reading order and language tags survive PPTX, PPT and ODP round trips and appear in PDF and HTML exports.
- Tests: The suite in the nightly job.

#### T35.13.04 — Accessible defaults audit

- Status: done
- Estimate: S
- Depends on: S38.04, S39.01
- Spec: NFR-NFR-214, NFR-NFR-215
- Files: tests/PowerSharp.Integration.Tests/Accessibility/DefaultsTests.cs
- Done when: Tests assert that AI tools and MCP enable the accessibility lint rules and that exporters write tags, alt text and languages by default.
- Tests: The tests in CI.

#### T35.13.05 — Conformance report generator

- Status: todo
- Estimate: M
- Depends on: T35.13.01, T35.13.02, T35.13.03
- Spec: NFR-NFR-210, TR-NFR-008
- Files: tools/A11yReport/A11yReport.cs, docs/accessibility/conformance-template.md
- Done when: A report per release maps each output format to EN 301 549 clauses with results from the automated checks and manual notes.
- Tests: Snapshot test of the generated report for a fixture run.

#### T35.13.06 — Documentation site and CLI accessibility

- Status: todo
- Estimate: S
- Depends on: T35.16.04
- Spec: NFR-NFR-216, NFR-NFR-217
- Files: tests/PowerSharp.Cli.Tests/AccessibleOutputTests.cs, docs/accessibility/site-audit.md
- Done when: CLI output honours `NO_COLOR`, never uses color alone and supports `--json`; the docs site audit against WCAG 2.2 AA is recorded.
- Tests: CLI tests in CI; the audit record per release.

### S35.14 — Localization and culture independence

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: S36.03
- Spec: NFR-NFR-230..236, TR-NFR-005
- Story: As a global developer, I want identical output on every culture, time zone and globalization mode, so that servers and devices anywhere produce the same files.
- Acceptance criteria:
  1. The culture and time-zone matrices produce identical hashes.
  2. Culture-sensitive API use fails the build.

#### T35.14.01 — Culture matrix

- Status: done
- Estimate: M
- Depends on: S36.03
- Spec: NFR-NFR-230, TR-NFR-005
- Files: .github/workflows/culture-matrix.yml, tests/PowerSharp.Conformance/Localization/CultureMatrixTests.cs
- Done when: The localization corpus runs under the six cultures and invariant globalization, comparing output hashes.
- Tests: The nightly job.

#### T35.14.02 — Culture analyzers

- Status: done
- Estimate: XS
- Depends on: T01.02.02
- Spec: NFR-NFR-231
- Files: .editorconfig, Directory.Build.props
- Done when: CA1304, CA1305, CA1307, CA1309 and CA1310 are errors in library projects.
- Tests: A probe file with a culture-sensitive call fails to build.

#### T35.14.03 — Time-zone matrix

- Status: done
- Estimate: S
- Depends on: T35.14.01
- Spec: NFR-NFR-232
- Files: tests/PowerSharp.Conformance/Localization/TimeZoneMatrixTests.cs
- Done when: The four time zones with a fixed `TimeProvider` produce identical output hashes.
- Tests: The nightly job.

#### T35.14.04 — Unicode stress corpus

- Status: done
- Estimate: S
- Depends on: S12.03, T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: NFR-NFR-233
- Files: corpus/localization/unicode-stress/manifest.json, tests/PowerSharp.Conformance/Localization/UnicodeStressTests.cs
- Done when: Decks with supplementary characters, combining sequences, emoji ZWJ sequences, bidi and CJK text round-trip, render and export without loss.
- Tests: The suite nightly.

#### T35.14.05 — ICU independence and paths

- Status: done
- Estimate: S
- Depends on: T35.14.01
- Spec: NFR-NFR-235, NFR-NFR-236
- Files: tests/PowerSharp.Integration.Tests/Localization/IcuIndependenceTests.cs, tests/PowerSharp.Integration.Tests/Platform/PathTests.cs
- Done when: Field formatting is identical with and without ICU, and Unicode and long paths work on every Tier 1 OS.
- Tests: The tests in CI with an invariant-globalization leg.

#### T35.14.06 — Message and code policy

- Status: done
- Estimate: XS
- Depends on: T05.01.01
- Spec: NFR-NFR-234
- Files: docs/api/messages-and-codes.md
- Done when: The policy states English messages with stable codes in 1.0 and how hosts localize by code.
- Tests: API review sign-off.

### S35.15 — Compatibility verification

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S36.03, S21.02
- Spec: NFR-NFR-240..247, TR-NFR-006
- Story: As a user, I want files PowerSharp writes to open cleanly in every supported application, so that recipients never see repair prompts.
- Acceptance criteria:
  1. The compatibility corpus opens without repair in every PowerPoint version of the matrix and in LibreOffice.
  2. PDF, SVG and HTML outputs open in the listed viewers and browsers.

#### T35.15.01 — Compatibility corpus

- Status: done
- Estimate: M
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09
- Spec: NFR-NFR-247
- Files: corpus/compat/manifest.json, tools/PowerSharp.CorpusGen/CompatFixtures.cs
- Done when: One fixture per feature family is generated by PowerSharp in PPTX, PPT and ODP and registered with expected viewer behaviour.
- Tests: Manifest validation test.

#### T35.15.02 — PowerPoint open checks

- Status: todo
- Estimate: M
- Depends on: T35.15.01
- Spec: NFR-NFR-240, NFR-NFR-243, TR-NFR-006
- Files: tools/CompatRunner/PowerPointOpenCheck.cs, docs/compat/powerpoint-matrix.md
- Done when: On the Windows reference runner (D-010), each fixture is opened in each installed PowerPoint version with repair detection; versions not installable are covered by the manual checklist.
- Tests: Runner results attached to the release candidate.

#### T35.15.03 — LibreOffice open checks

- Status: todo
- Estimate: S
- Depends on: T35.15.01
- Spec: NFR-NFR-241
- Files: tools/CompatRunner/LibreOfficeOpenCheck.cs
- Done when: LibreOffice headless converts each fixture to PDF without errors for the current and previous stable releases.
- Tests: The check in the nightly job.

#### T35.15.04 — Fallback-content audit

- Status: done
- Estimate: S
- Depends on: S21.02
- Spec: NFR-NFR-242
- Files: tests/PowerSharp.Conformance/Compat/AlternateContentAuditTests.cs
- Done when: Every element written in a namespace newer than Office 2007 is inside `mc:AlternateContent` with a fallback or in an extension list.
- Tests: The audit over the compatibility corpus.

#### T35.15.05 — PDF viewer and browser checks

- Status: todo
- Estimate: M
- Depends on: T35.15.01, S27.01, S29.02, S30.17
- Spec: NFR-NFR-244, NFR-NFR-245
- Files: tools/CompatRunner/BrowserChecks.cs, docs/compat/viewer-matrix.md
- Done when: PDF outputs open in pdf.js and PDFium in headless browsers, SVG and HTML5 render in Chromium, Firefox and WebKit, and Acrobat Reader and Preview are covered by the manual checklist.
- Tests: Automated browser checks nightly; manual checklist per release.

#### T35.15.06 — Strict OOXML input

- Status: done
- Estimate: S
- Depends on: S21.01
- Spec: NFR-NFR-246
- Files: tests/PowerSharp.Conformance/Compat/StrictInputTests.cs
- Done when: Strict-namespace versions of corpus decks load with the same model as their transitional versions.
- Tests: The suite in CI.

### S35.16 — Documentation and observability

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S01.08, T02.03.02, T02.03.03
- Spec: NFR-NFR-260..265, NFR-NFR-270..274, TR-NFR-010
- Story: As a developer adopting PowerSharp, I want complete, tested documentation and documented telemetry, so that I can learn and operate the library without reading its source.
- Acceptance criteria:
  1. XML documentation coverage is 100% and snippets and samples compile in CI.
  2. Instrumentation overhead is within budget and the telemetry catalog is published.

#### T35.16.01 — XML documentation coverage gate

- Status: done
- Estimate: S
- Depends on: T01.03.01
- Spec: NFR-NFR-260
- Files: Directory.Build.props, tools/DocChecks/XmlDocCoverage.cs
- Done when: Missing XML documentation on public members fails library builds, and the coverage report lists guides per feature area.
- Tests: A probe public member without docs fails the build.

#### T35.16.02 — Samples job

- Status: review (first run of the samples step on GitHub with the new samples)
- Estimate: S
- Depends on: T02.03.02, T02.03.03
- Spec: NFR-NFR-261
- Files: .github/workflows/ci.yml, tests/PowerSharp.Samples.Tests/PersonaSampleTests.cs
- Done when: Every sample builds and runs in CI with expected-output checks, and each persona of [00] §4 has at least one sample.
- Tests: The samples job.

#### T35.16.03 — Snippet compilation

- Status: review (first run of the docs workflow with the snippets step)
- Estimate: M
- Depends on: none
- Spec: NFR-NFR-262
- Files: tools/DocChecks/SnippetExtractor.cs
- Done when: C# code blocks in `docs/guides` are extracted into a generated project and compiled in CI, with an opt-out marker for illustrative fragments.
- Tests: tools/DocChecks.Tests/SnippetExtractorTests.cs.

#### T35.16.04 — Documentation site pipeline

- Status: todo
- Estimate: M
- Depends on: T35.16.01
- Spec: NFR-NFR-263, NFR-NFR-265
- Files: .github/workflows/docs.yml, docs/site/config.md, CHANGELOG.md
- Done when: The site builds with link checking and version selection and is published per release with the changelog.
- Tests: The docs job; a broken link fixture fails it.

#### T35.16.05 — Code catalog pages

- Status: done
- Estimate: S
- Depends on: T38.10.05
- Spec: NFR-NFR-264
- Files: tools/DocChecks/CodeCatalogPages.cs
- Done when: Every diagnostic, operation-error and lint code has a generated docs page from the code catalog.
- Tests: Completeness check in the docs job.

#### T35.16.06 — Telemetry catalog and overhead

- Status: done
- Estimate: M
- Depends on: T01.08.03, T35.02.05
- Spec: NFR-NFR-270, NFR-NFR-271, TR-NFR-010
- Files: docs/telemetry/catalog.md, benchmarks/PowerSharp.Benchmarks/Telemetry/OverheadBenchmarks.cs
- Done when: The catalog lists every span, metric and attribute with units, and the overhead benchmark measures load and render with and without listeners.
- Tests: A test compares the catalog with the instruments registered at runtime; the benchmark gates the overhead.

#### T35.16.07 — Telemetry privacy and sink behaviour

- Status: done
- Estimate: S
- Depends on: T35.16.06
- Spec: NFR-NFR-272, NFR-NFR-273, NFR-NFR-274
- Files: tests/PowerSharp.Integration.Tests/Telemetry/TelemetryPrivacyTests.cs
- Done when: Captured telemetry contains no content or paths by default, the default sink holds no locks while calling user code, and native counters arrive through managed instruments.
- Tests: The tests in CI.

### S35.17 — Native-core enablement gate

- Status: todo
- Milestone: M7
- Priority: P0
- Depends on: S26.01, S36.07, T35.05.01
- Spec: NFR-NFR-280..282, TR-NFR-011
- Story: As the project owner, I want the native core on by default only where it is proven faster and equivalent, so that users get speed without risk.
- Acceptance criteria:
  1. The gate report lists every native RID with all criteria and the decision.
  2. A RID failing any criterion keeps the native core opt-in.

#### T35.17.01 — Gate evaluation job

- Status: todo
- Estimate: M
- Depends on: T35.05.01
- Spec: NFR-NFR-280, TR-NFR-011
- Files: .github/workflows/native-gate.yml, tools/PowerSharp.Bench/NativeGate.cs
- Done when: The procedure of spec §6.4 runs per native RID on release candidates and computes the geometric-mean speed-up.
- Tests: tools/PowerSharp.Bench.Tests/NativeGateTests.cs with synthetic results.

#### T35.17.02 — Evidence collection

- Status: todo
- Estimate: S
- Depends on: T35.17.01
- Spec: NFR-NFR-280
- Files: tools/PowerSharp.Bench/NativeGateEvidence.cs
- Done when: Parity results, sanitizer runs, fuzzing history, binary size and the fallback test are collected into the gate input.
- Tests: Unit tests for missing-evidence handling (missing evidence fails the gate).

#### T35.17.03 — Gate report and default switch

- Status: todo
- Estimate: S
- Depends on: T35.17.02
- Spec: NFR-NFR-281, NFR-NFR-282
- Files: docs/perf/native-gate.md, src/PowerSharp.Rendering.Native/NativeDefaults.g.cs
- Done when: The report is generated per release, and the per-RID default-enabled table is generated from it, switching RIDs below 1.3 back to opt-in.
- Tests: Snapshot test of the generated table for fixture gate results.

### S35.18 — Performance lint and accessibility report

- Status: todo
- Milestone: M7
- Priority: P2
- Depends on: S38.04
- Spec: FR-NFR-300..302, NFR-NFR-218, TR-NFR-015
- Story: As an AI agent, I want lint findings about expensive slides, oversized pictures and large decks, and a deck accessibility report, so that I can keep generated decks fast, shareable and accessible.
- Acceptance criteria:
  1. PSL3501–PSL3503 fire on their fixtures with measured values.
  2. The accessibility report maps findings to WCAG 2.2 and EN 301 549 clauses.

#### T35.18.01 — PSL3501 render cost

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-NFR-300, TR-NFR-015
- Files: src/PowerSharp/Agent/Lint/Rules/RenderCostRule.cs
- Done when: Shape count, path points and effect count are computed per slide and compared with the thresholds.
- Tests: tests/PowerSharp.Tests/Agent/Lint/RenderCostRuleTests.cs with positive and negative fixtures.

#### T35.18.02 — PSL3502 oversized pictures

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-NFR-301, TR-NFR-015
- Files: src/PowerSharp/Agent/Lint/Rules/OversizedPictureRule.cs
- Done when: Effective resolution is computed from pixel size, crop and displayed size, reporting the picture ref and DPI.
- Tests: tests/PowerSharp.Tests/Agent/Lint/OversizedPictureRuleTests.cs.

#### T35.18.03 — PSL3503 deck size

- Status: done
- Estimate: S
- Depends on: T38.04.01
- Spec: FR-NFR-302, TR-NFR-015
- Files: src/PowerSharp/Agent/Lint/Rules/DeckSizeRule.cs
- Done when: The saved size is estimated from part and blob sizes without saving and compared with the thresholds.
- Tests: tests/PowerSharp.Tests/Agent/Lint/DeckSizeRuleTests.cs compares the estimate with actual saved sizes within 5%.

#### T35.18.04 — Deck accessibility report

- Status: done
- Estimate: M
- Depends on: T38.04.03
- Spec: NFR-NFR-218
- Files: src/PowerSharp/Accessibility/AccessibilityReport.cs
- Done when: A report groups accessibility findings by WCAG 2.2 criterion and EN 301 549 clause with suggested operations, as JSON with a schema, for the lint API and an agent tool.
- Tests: tests/PowerSharp.Tests/Accessibility/AccessibilityReporterTests.cs snapshots the report for a fixture deck.

### S35.19 — Optional comparison suite with Aspose.Slides

- Status: todo
- Milestone: M7
- Priority: P3
- Depends on: S00.02
- Spec: FR-NFR-090..094
- Story: As the project owner, I want an internal, legally cleared performance comparison, so that I can judge competitiveness without compromising the clean-room process.
- Acceptance criteria:
  1. No work starts before the owner and counsel record approval.
  2. Only aggregate ratios leave the private pipeline.

#### T35.19.01 — Decision record and legal gate

- Status: todo
- Estimate: XS
- Depends on: T00.02.03
- Spec: FR-NFR-090
- Files: docs/decisions.md
- Done when: A decision entry records the EULA assessment and counsel's answer; the remaining tasks are marked `blocked` until it is approved.
- Tests: Manual review by the owner.

#### T35.19.02 — Private pipeline design

- Status: todo
- Estimate: S
- Depends on: T35.19.01
- Spec: FR-NFR-091, FR-NFR-094
- Files: docs/perf/comparison-suite-design.md
- Done when: The design places the suite in a private repository and pipeline operated by non-implementers, with no Aspose binaries in public storage.
- Tests: Owner review.

#### T35.19.03 — Black-box runner

- Status: todo
- Estimate: M
- Depends on: T35.19.02
- Spec: FR-NFR-092
- Files: (private repository) runner project
- Done when: The runner calls the competitor library's public API in a separate process on the shared inputs and measures time, peak memory and output size only.
- Tests: A private dry run on two inputs.

#### T35.19.04 — Aggregate-only report

- Status: todo
- Estimate: S
- Depends on: T35.19.03
- Spec: FR-NFR-093
- Files: (private repository) report generator
- Done when: The only output shared with the PowerSharp team is a table of per-benchmark ratios with confidence intervals.
- Tests: Owner review of the first report.

