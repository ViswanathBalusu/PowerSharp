# E05 — Diagnostics, limits, cancellation, resource loading

- Status: todo
- Milestones: M0, M1, M2, M3, M6
- Priority: P0
- Spec: [05-diagnostics-limits-resources.md](../spec/05-diagnostics-limits-resources.md)
- Depends on: E01, E04, E36
- Goal: Every operation reports problems through one diagnostics pipeline with registered codes, stays within configurable resource limits, stops promptly on cancellation, reports monotonic progress, and fetches external content only through a sandboxed, default-deny resolver.

## Scope

Diagnostic types, sinks, reporter, options and telemetry; the code registry for all chapters with its generator, CI checks and published catalogs; codes on exceptions; the limit catalog, presets, budgets, buffer pool, time budget, depth guards and monitored streams; cancellation checkpoints, cleanup, atomic path saves and progress reporting; resource resolution with the file-system sandbox; source and stream access; the AI surface (operation errors, `DeckView` diagnostics, external-link lint); the optional logging bridge; hardening, performance and documentation. Enforcement of individual limits inside parsers belongs to the epics listed in spec 05 §8.1; the blob store is S01.07.

## Exit criteria

1. Every operation entry point in E01, E04 and E06 uses the reporter, budget, checkpoints and progress reporter.
2. The registry holds every code of chapters 01, 04, 05, 06 and 38; CI enforces FR-DIA-086; the human and agent catalogs are generated.
3. The bomb corpus passes under all three presets within the memory and time bounds of NFR-DIA-008 and NFR-DIA-009.
4. The cancellation test kit passes for PPTX load and save.
5. The file-system resolver passes the sandbox tests on Windows, Linux and macOS.

## Stories

### S05.01 — Diagnostics sink and code registry

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: FR-DIA-001..046, FR-DIA-048, FR-DIA-049, FR-DIA-060..090, SR-DIA-001..004
- Story: As an implementer of any reader, writer or renderer, I want one way to report problems with stable codes, so that callers, tools and agents can filter, count and act on them.
- Acceptance criteria:
  1. `Diagnostic`, `DiagnosticCode`, severities, categories, locations and `IDiagnosticsSink` exist as in spec 05 §3.1.
  2. The reporter applies the pipeline of §6.1 and every built-in sink works.
  3. The registry holds the codes of chapters 01, 04, 05, 06 and 38, generated descriptors compile, and CI rejects every failure condition of FR-DIA-086.

#### T05.01.01 — Diagnostic record, severity, codes, sink interface and seed registry

- Status: done
- Estimate: M
- Depends on: T01.01.02, T01.01.03
- Spec: FR-DIA-001..009, FR-DIA-020, FR-DIA-080..082, SR-DIA-001, SR-DIA-003
- Files: src/PowerSharp.Primitives/Diagnostics/Diagnostic.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticCode.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticSeverity.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticCategory.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticLocation.cs, src/PowerSharp.Primitives/Diagnostics/IDiagnosticsSink.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptor.cs, src/PowerSharp.Primitives/Diagnostics/MessageText.cs, eng/diagnostics/registry.json, eng/diagnostics/registry.schema.json
- Done when: The types of spec 05 §3.1 exist; `DiagnosticCode` parses and validates the three code kinds; `MessageText` truncates document-derived values to 64 characters and escapes control and bidi characters; the registry and its JSON Schema exist, seeded with block ownership and with every code already defined in the spec, including PS0101 and PS0102 (chapter 01), PS0301, PS0302 and PS0304 (chapter 03), PS0902 (chapter 09), PSA3801–PSA3806 and PSL3801–PSL3829 (chapter 38), PS4001 and PS4020–PS4024 (chapter 40), PSA4101–PSA4114 (chapter 41), and every code of chapters 04, 05 and 06; T05.01.08 keeps the registry complete afterwards.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/DiagnosticCodeTests.cs (valid and invalid codes, "PS0400" rejected), tests/PowerSharp.Primitives.Tests/Diagnostics/MessageTextTests.cs (truncation, U+202E escaping), and a schema check of the seed registry.

#### T05.01.02 — Built-in sinks

- Status: done
- Estimate: M
- Depends on: T05.01.01
- Spec: FR-DIA-021..025, SR-DIA-006
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsSinks.cs, src/PowerSharp.Primitives/Diagnostics/CollectingDiagnosticsSink.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticSummary.cs, src/PowerSharp.Primitives/Diagnostics/TextWriterDiagnosticsSink.cs
- Done when: `Null`, `Callback`, `Filter`, `Composite`, `Escalating`, `TextWriter` and `CollectingDiagnosticsSink` (thread-safe, bounded, with `Summarize`) behave as specified, and `Null` reports every severity disabled.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/SinkTests.cs covers each sink, composite abort propagation, capacity overflow counting, the text line format with and without location, and zero allocations for the null path.

#### T05.01.03 — Diagnostics reporter pipeline

- Status: done
- Estimate: L
- Depends on: T05.01.02
- Spec: FR-DIA-040..046, FR-DIA-048, FR-DIA-049, FR-DIA-112
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsReporter.cs, src/PowerSharp.Primitives/Diagnostics/DeduplicationKey.cs
- Done when: The reporter implements steps 1 to 8 of spec 05 §6.1 (suppression, override, minimum severity, de-duplication with raise-site keys, per-code and total caps with PS0501/PS0502, sink isolation with PS0503, abort flag), exposes `IsEnabled(code, severity)` for raise sites, a `ReportAndThrow` helper that delivers before throwing, and the frozen summary at operation end.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/ReporterPipelineTests.cs covers every combination of TR-DIA-001 with a table-driven fixture, a throwing sink, `AbortAt`, and the end-of-operation summaries.

#### T05.01.04 — DiagnosticsOptions

- Status: done
- Estimate: S
- Depends on: T05.01.03, T01.08.01
- Spec: FR-DIA-060..063
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsOptions.cs, src/PowerSharp/LoadOptions.cs, src/PowerSharp/SaveOptions.cs
- Done when: `DiagnosticsOptions` is a sealed record with the members of spec 05 §3.1, `Validate`, and the `Strict` preset, composed as `Diagnostics` into the load and save options from T01.08.01.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/DiagnosticsOptionsTests.cs (defaults, validation errors, `with` copies, override precedence under suppression).

#### T05.01.05 — Registry tool: descriptors and catalogs

- Status: done
- Estimate: L
- Depends on: T05.01.01
- Spec: FR-DIA-083..085, SR-DIA-002, SR-DIA-004
- Files: tools/CodeRegistry/CodeRegistry.cs, src/PowerSharp.Primitives/Diagnostics/DiagnosticDescriptors.g.cs, docs/reference/codes.md, src/PowerSharp/Agent/Catalog/codes.json
- Done when: The C# file-based tool canonicalizes the registry, generates one internal `DiagnosticDescriptors` class per assembly from the block-to-assembly table, the human catalog with anchors, and the agent catalog; running it twice produces no changes.
- Tests: tests/PowerSharp.Tools.Tests/CodeRegistryTests.cs generates from a fixture registry and compares with golden outputs; idempotence check.

#### T05.01.06 — Registry validation in CI

- Status: done
- Estimate: M
- Depends on: T05.01.05
- Spec: FR-DIA-080..082, FR-DIA-086, FR-DIA-087, TR-DIA-004
- Files: tools/CodeRegistry/Validate.cs, .github/workflows/ci.yml
- Done when: `CodeRegistry validate` fails on malformed or duplicate codes, duplicate names, codes outside their chapter's blocks, removed codes (compared with the previous registry on the main branch), stale generated files, spec code tables that differ from the registry, raise sites using unregistered codes, and raise sites whose arguments differ from the template placeholders; CI runs it on every PR.
- Tests: One fixture per failure condition in tests/PowerSharp.Tools.Tests/CodeRegistryValidationTests.cs.

#### T05.01.07 — Diagnostics telemetry

- Status: done
- Estimate: S
- Depends on: T05.01.03, T01.08.03
- Spec: FR-DIA-070..073
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsTelemetry.cs
- Done when: Delivered diagnostics become `powersharp.diagnostic` span events on recorded activities and increment the `powersharp.diagnostics` counter, messages only with `IncludeMessagesInTelemetry`, exceptions follow the `exception` event conventions, and nothing is computed without listeners.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/DiagnosticsTelemetryTests.cs with `ActivityListener` and `MeterListener` (attributes present, message absent by default, no events when unsampled).

#### T05.01.08 — Spec-wide code completeness test

- Status: done
- Estimate: S
- Depends on: T05.01.06
- Spec: FR-DIA-090, FR-DIA-086
- Files: tools/CodeRegistry/SpecScan.cs, tests/PowerSharp.Tools.Tests/CodeRegistrySpecScanTests.cs
- Done when: `CodeRegistry validate` scans every `docs/spec/*.md` file for codes matching `PS\d{4}`, `PSA\d{4}` and `PSL\d{4}` (ignoring placeholders such as PS04xx), and fails listing each code that is missing from the registry, registered twice, or registered for a chapter other than the owner of its block; CI runs it with the registry validation.
- Tests: The scan test with fixture chapters containing a missing code, a duplicate registration, a code in another chapter's block, and placeholder text that must be ignored; plus a run over the real spec folder.

### S05.02 — Resource limits

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.01
- Spec: FR-DIA-130..139, FR-DIA-160..167, SR-DIA-007
- Story: As a server operator, I want every parser bounded by named, configurable limits with safe presets, so that hostile or broken files cannot exhaust memory, CPU or disk.
- Acceptance criteria:
  1. `ResourceLimits` has every limit of spec 05 §8.1 and the three presets, generated from one source with the documentation.
  2. Budgets check, charge and release limits atomically and fail with `ResourceLimitExceededException` carrying the limit details.
  3. Buffer pool, depth guards, monitored streams and time budgets work and are tested.

#### T05.02.01 — Limit catalog source and generated ResourceLimits

- Status: done
- Estimate: M
- Depends on: T05.01.01
- Spec: FR-DIA-130, FR-DIA-133, FR-DIA-134, FR-DIA-136, SR-DIA-007
- Files: eng/limits/limits.json, tools/CodeGen/Limits.cs, src/PowerSharp.Primitives/Limits/ResourceLimits.g.cs, src/PowerSharp.Primitives/Limits/ResourceLimits.cs, src/PowerSharp.Primitives/Limits/LimitId.cs, src/PowerSharp.Primitives/Limits/LimitIds.g.cs
- Done when: The JSON source lists every limit of §8.1, including the limits registered by chapters 07, 08, 21 and 34, with unit, description, preset values, allowed actions, default action and owning or enforcing chapter; the generator emits the `init` properties, `LimitIds` constants and `Get(LimitId)`; `Validate` implements FR-DIA-133.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/ResourceLimitsTests.cs (every limit accessible by id, validation failures, `with` customization) and a golden test for the generator.

#### T05.02.02 — Limit presets

- Status: done
- Estimate: S
- Depends on: T05.02.01
- Spec: FR-DIA-131, FR-DIA-135
- Files: src/PowerSharp.Primitives/Limits/ResourceLimits.Presets.g.cs, src/PowerSharp.Primitives/Limits/LimitAction.cs
- Done when: `Untrusted`, `Server` and `TrustedDesktop` carry the §8.1 values, `Server` is the default instance, and `ActionOverrides` rejects actions not allowed for a limit.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/PresetTests.cs asserts preset ordering (Untrusted ≤ Server ≤ TrustedDesktop for every limit), default identity, and override validation.

#### T05.02.03 — ResourceBudget checks and charges

- Status: done
- Estimate: M
- Depends on: T05.02.02, T05.01.03, T01.08.02
- Spec: FR-DIA-160, FR-DIA-161, FR-DIA-167
- Files: src/PowerSharp.Primitives/Limits/ResourceBudget.cs, src/PowerSharp.Primitives/Limits/LimitDecision.cs
- Done when: `Check`, `Charge` and `Release` follow spec 05 §6.2 with PS0510/PS0511 and `ResourceLimitExceededException`; cumulative totals use compare-exchange loops; nested operations can reuse an outer budget.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/ResourceBudgetTests.cs (boundary at limit and limit + 1, clamp versus fail, failed charge leaves total unchanged, 16-thread charge stress test).

#### T05.02.04 — Depth guards

- Status: done
- Estimate: S
- Depends on: T05.02.03
- Spec: FR-DIA-162
- Files: src/PowerSharp.Primitives/Limits/DepthScope.cs
- Done when: `EnterDepth` returns a disposable struct scope backed by per-thread counters per limit, failing at limit + 1, and supports explicit depth hand-over to worker threads.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/DepthScopeTests.cs (recursion to the limit, failure one deeper, counters restored after exceptions, independent threads).

#### T05.02.05 — Limit-checked streams

- Status: done
- Estimate: M
- Depends on: T05.02.03
- Spec: FR-DIA-164, FR-DIA-165
- Files: src/PowerSharp.Primitives/Limits/LimitedReadStream.cs, src/PowerSharp.Primitives/Limits/DecompressionMonitorStream.cs, src/PowerSharp.Primitives/IO/CountingStream.cs
- Done when: `LimitedReadStream` never returns bytes beyond its limit and fails instead; `DecompressionMonitorStream` implements spec 05 §6.3 including the 1 MiB grace and charging of the cumulative total; both support sync, async and span reads.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/MonitoredStreamTests.cs with a 1 KB deflate stream expanding to 1 GB (ratio failure), an entry larger than its limit, exact-limit reads, and async cancellation.

#### T05.02.06 — Budgeted buffer pool

- Status: done
- Estimate: M
- Depends on: T05.02.03
- Spec: FR-DIA-163
- Files: src/PowerSharp.Primitives/Limits/BudgetedBufferPool.cs, src/PowerSharp.Primitives/Limits/RentedBuffer.cs
- Done when: Rent and return charge and release `MemoryBudgetBytes`, a disposable `RentedBuffer<T>` returns automatically, and debug builds track outstanding rentals with their allocation stack at operation end.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/BufferPoolTests.cs (budget exhaustion, release on dispose, leak report in debug, concurrent rentals).

#### T05.02.07 — Time budget

- Status: done
- Estimate: S
- Depends on: T05.02.03, T05.03.03
- Spec: FR-DIA-166
- Files: src/PowerSharp.Primitives/Limits/TimeBudget.cs
- Done when: `MaxDuration` creates a `TimeProvider` timer linked into the budget token, checkpoints translate its signal into `ResourceLimitExceededException` with PS0512, and the caller's own cancellation still yields `OperationCanceledException`.
- Tests: tests/PowerSharp.Primitives.Tests/Limits/TimeBudgetTests.cs with `FakeTimeProvider`-style test clock (from the shared test utilities) for expiry, caller cancellation first, and no timer when unset.

#### T05.02.08 — Limits reference documentation

- Status: done
- Estimate: S
- Depends on: T05.02.02
- Spec: FR-DIA-137, FR-DIA-138, FR-DIA-139
- Files: tools/CodeGen/Limits.cs, tools/CodeGen/LimitSpecScan.cs, docs/reference/limits.md
- Done when: The generator also writes the limits reference page with unit, description, preset values, actions and enforcing chapter; CI fails when the page is stale or a limit lacks an enforcing chapter; and a scan of every `docs/spec/*.md` chapter reads its limit tables (tables whose first header cell is `Limit`) and fails when a named limit is missing from `eng/limits/limits.json`, registered twice, or registered with a `Server` value different from the owning chapter's default.
- Tests: Golden-file test of the page generator in tests/PowerSharp.Tools.Tests/LimitsDocTests.cs, and tests/PowerSharp.Tools.Tests/LimitSpecScanTests.cs with fixture chapters (missing limit, duplicate, different default) plus a run over the real spec folder.

### S05.03 — Cancellation and progress

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.01
- Spec: FR-DIA-190..198, FR-DIA-210..216
- Story: As an application developer, I want long operations to stop promptly when I cancel them and to report smooth progress, so that I can build responsive tools and services.
- Acceptance criteria:
  1. Checkpoints, cleanup and atomic path saves follow spec 05 §6.4, §6.7 and §6.8.
  2. Progress is monotonic, throttled and weighted as specified.
  3. A reusable cancellation test kit lets every epic test its operations.

#### T05.03.01 — Progress types

- Status: done
- Estimate: S
- Depends on: T05.01.01
- Spec: FR-DIA-210, FR-DIA-215
- Files: src/PowerSharp.Primitives/Progress/ProgressInfo.cs, src/PowerSharp.Primitives/Progress/ProgressPhase.cs, src/PowerSharp.Primitives/Progress/ProgressUnit.cs
- Done when: `ProgressInfo`, `ProgressPhase` and `ProgressUnit` exist as in spec 05 §3.4, with XML docs stating that `CurrentItem` never carries document text.
- Tests: tests/PowerSharp.Primitives.Tests/Progress/ProgressInfoTests.cs (value equality, JSON contract round-trip).

#### T05.03.02 — ProgressReporter

- Status: done
- Estimate: M
- Depends on: T05.03.01
- Spec: FR-DIA-211..214
- Files: src/PowerSharp.Primitives/Progress/ProgressReporter.cs, src/PowerSharp.Primitives/Progress/ProgressScope.cs
- Done when: Weighted nested phases, unknown-total stepping capped at 90%, throttling by fraction delta and elapsed time from the `TimeProvider`, first report 0 and final report 1, and synchronous delivery with exception propagation follow spec 05 §6.5.
- Tests: tests/PowerSharp.Primitives.Tests/Progress/ProgressReporterTests.cs with a test clock: monotonic sequences, throttling counts, weights of three nested phases, handler exception propagation.

#### T05.03.03 — CancellationCheckpoint

- Status: done
- Estimate: S
- Depends on: T05.01.03
- Spec: FR-DIA-190, FR-DIA-192, FR-DIA-198
- Files: src/PowerSharp.Primitives/Progress/CancellationCheckpoint.cs
- Done when: `Tick` checks the budget token every `interval` calls, `Check` checks immediately, and signals map to `OperationCanceledException` (caller token), `ResourceLimitExceededException` (time budget) or `DiagnosticAbortedException` (abort flag) per spec 05 §6.4.
- Tests: tests/PowerSharp.Primitives.Tests/Progress/CheckpointTests.cs (interval accounting, each signal kind, exception carries the caller's token).

#### T05.03.04 — Operation scope and cleanup

- Status: done
- Estimate: M
- Depends on: T05.03.03, T05.02.06
- Spec: FR-DIA-045, FR-DIA-193, FR-DIA-194
- Files: src/PowerSharp.Primitives/Operations/OperationScope.cs, src/PowerSharp.Primitives/Operations/TemporaryFileRegistry.cs
- Done when: An `OperationScope` bundles reporter, budget, checkpoint source and progress reporter for one operation, registers temporary files and disposables, and on failure, cancellation or abort runs the cleanup sequence of spec 05 §6.7 without throwing secondary exceptions.
- Tests: tests/PowerSharp.Primitives.Tests/Operations/OperationScopeTests.cs (temporary files deleted after cancellation, buffers returned, secondary exception recorded not thrown, nested scope shares the outer budget).

#### T05.03.05 — Atomic file writer

- Status: done
- Estimate: S
- Depends on: T05.03.04
- Spec: FR-DIA-195
- Files: src/PowerSharp.Primitives/IO/AtomicFileWriter.cs
- Done when: Saving to a path follows spec 05 §6.8 (deterministic temporary name, flush to disk, `File.Move` with overwrite, cleanup on failure) and the target stays unchanged on cancellation or failure.
- Tests: tests/PowerSharp.Primitives.Tests/IO/AtomicFileWriterTests.cs (cancel mid-write leaves the original bytes, failure deletes the temporary file, success replaces the target, read-only target directory reports the IO error).

#### T05.03.06 — Percentage progress adapter

- Status: done
- Estimate: XS
- Depends on: T05.03.02
- Spec: FR-DIA-216
- Files: src/PowerSharp.Primitives/Progress/ProgressAdapters.cs
- Done when: `ProgressAdapters.FromPercent` forwards monotonic percentages in [0, 100].
- Tests: tests/PowerSharp.Primitives.Tests/Progress/ProgressAdapterTests.cs.

#### T05.03.07 — Cancellation test kit

- Status: done
- Estimate: M
- Depends on: T05.03.04, T36.01.01
- Spec: TR-DIA-007, FR-DIA-191, FR-DIA-193
- Files: tests/PowerSharp.TestUtilities/Cancellation/CancellationSweep.cs, tests/PowerSharp.TestUtilities/Cancellation/CheckpointCounter.cs
- Done when: `CancellationSweep.Run(operation)` counts checkpoints in a first run, then cancels at each index (sampling at most 200 indices for long operations) and asserts the exception type, no remaining temporary files, no outstanding rentals and, for path saves, an unchanged target; other epics call it from their tests.
- Tests: tests/PowerSharp.TestUtilities.Tests/CancellationSweepTests.cs on a synthetic operation with 50 checkpoints and a deliberate leak that the sweep must detect.

### S05.04 — Resource resolution

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S05.02, S05.03
- Spec: FR-DIA-230..242, FR-DIA-244, FR-DIA-260..267
- Story: As a security-conscious developer, I want linked images, media and objects fetched only through a resolver I control, with safe defaults, so that opening a deck can never reach my file system or network unexpectedly.
- Acceptance criteria:
  1. The default denies every external resource, and loading never requests one.
  2. Built-in resolvers, data URIs, redirects, timeouts, size limits and caching follow spec 05 §6.6.
  3. The file-system resolver passes every sandbox test on Windows, Linux and macOS.

#### T05.04.01 — Resolver contracts

- Status: done
- Estimate: S
- Depends on: T05.01.01
- Spec: FR-DIA-230, FR-DIA-232
- Files: src/PowerSharp.Primitives/Resources/IResourceResolver.cs, src/PowerSharp.Primitives/Resources/ResourceRequest.cs, src/PowerSharp.Primitives/Resources/ResourceResolution.cs, src/PowerSharp.Primitives/Resources/ResourceContent.cs, src/PowerSharp.Primitives/Resources/ResourceResolutionOptions.cs
- Done when: The types of spec 05 §3.5 exist with XML docs on thread safety and ownership of returned streams.
- Tests: tests/PowerSharp.Primitives.Tests/Resources/ResolverContractTests.cs (record equality, `FromBytes` content, options defaults).

#### T05.04.02 — Built-in resolvers

- Status: done
- Estimate: S
- Depends on: T05.04.01
- Spec: FR-DIA-233..235
- Files: src/PowerSharp.Primitives/Resources/ResourceResolvers.cs
- Done when: `DenyAll`, `InMemory` (RFC 3986-normalized keys), `Callback` and `Chain` (first non-`UseDefault` result) exist.
- Tests: tests/PowerSharp.Primitives.Tests/Resources/BuiltInResolverTests.cs (chain order, normalization of `%7E` and case in scheme and host, deny-all result).

#### T05.04.03 — URI handling and data URIs

- Status: done
- Estimate: M
- Depends on: T05.04.01
- Spec: FR-DIA-236, FR-DIA-260
- Files: src/PowerSharp.Primitives/Resources/ResourceUris.cs, src/PowerSharp.Primitives/Resources/DataUri.cs
- Done when: Targets parse as URI references, relative ones resolve against the base URI, scheme policy denies disallowed and always-denied schemes with PS0535, and `data:` URIs (base64 and percent-encoded) decode within the byte limit, malformed ones giving PS0534.
- Tests: tests/PowerSharp.Primitives.Tests/Resources/ResourceUriTests.cs (relative resolution cases from RFC 3986 §5.4, `javascript:` denied, data URI with media type and charset, oversized data URI).

#### T05.04.04 — Resolution service

- Status: done
- Estimate: L
- Depends on: T05.04.02, T05.04.03, T05.02.05
- Spec: FR-DIA-231, FR-DIA-233, FR-DIA-237..242
- Files: src/PowerSharp/Resources/ResourceResolutionService.cs, src/PowerSharp/Resources/ResourceCache.cs
- Done when: The service implements spec 05 §6.6: quota (PS0540), cache with single-flight per key, per-resource timeout (PS0533), redirect limit (PS0537), limited reads (PS0532), media-type check, resolver exception isolation (PS0536), blob-store storage of results, one diagnostic per (target, kind) per operation, and a checkpoint before each request.
- Tests: tests/PowerSharp.Tests/Resources/ResolutionServiceTests.cs covers TR-DIA-009 with fake resolvers and a test clock, including 32 concurrent requests for one URI producing one resolver call.

#### T05.04.05 — File-system sandbox resolver

- Status: done
- Estimate: L
- Depends on: T05.04.02
- Spec: FR-DIA-261..265, TR-DIA-010
- Files: src/PowerSharp.Primitives/Resources/FileSystemResourceResolver.cs, src/PowerSharp.Primitives/Resources/FileSystemResolverOptions.cs, src/PowerSharp.Primitives/Resources/PathSafety.cs
- Done when: The resolver applies spec 05 §6.9: UNC, device, alternate-data-stream and control-character rejection; canonicalization; separator-boundary root checks with the platform's case rules; final-target link resolution; read-only shared open; length check.
- Tests: tests/PowerSharp.Primitives.Tests/Resources/FileSystemResolverTests.cs runs every case of TR-DIA-010 on Windows, Linux and macOS CI legs, creating links and junctions in a temporary directory (skipping link cases where the OS user lacks the privilege, and reporting the skip).

#### T05.04.06 — External resource inventory

- Status: done
- Estimate: S
- Depends on: T05.04.01, S07.01
- Spec: FR-DIA-244
- Files: src/PowerSharp/Resources/ExternalResourceInfo.cs, src/PowerSharp/Resources/IExternalResourceSource.cs, src/PowerSharp/Presentation.ExternalResources.cs
- Done when: `Presentation.GetExternalResources()` aggregates external targets from every model area that registers an `IExternalResourceSource` (pictures, media, OLE, charts), with kind, owner ref, target and relationship ID, without fetching.
- Tests: tests/PowerSharp.Tests/Resources/ExternalResourceInventoryTests.cs with a fake source and an empty presentation.

#### T05.04.07 — HTTP resolver sample with SSRF protections

- Status: done
- Estimate: S
- Depends on: T05.04.02
- Spec: FR-DIA-266
- Files: samples/Resources/HttpResolver/HttpResourceResolver.cs, samples/Resources/HttpResolver/HttpResolver.csproj, docs/articles/resources/http-resolver.md
- Done when: The sample (outside the library) resolves http and https with `HttpClient`, denies loopback, link-local, private and multicast addresses after DNS resolution (connect callback), limits redirects, sets timeouts and size caps and sends no credentials; a test asserts that library assemblies reference no `System.Net.Http` types.
- Tests: samples/Resources/HttpResolver.Tests/HttpResolverTests.cs against a local listener and blocked addresses; tests/PowerSharp.Architecture.Tests/NoHttpClientTests.cs.

#### T05.04.08 — Resource diagnostics carry no contents

- Status: done
- Estimate: S
- Depends on: T05.04.04, T05.04.05
- Spec: FR-DIA-267, FR-DIA-007
- Files: src/PowerSharp/Resources/ResourceDiagnostics.cs, src/PowerSharp/Resources/ResourceResolutionService.cs
- Done when: Every diagnostic that the resolution service and the built-in resolvers produce names the target as written, truncated per FR-DIA-007, and nothing else about the resource: no file contents, no resolver exception message (only the exception type name) and no resolved absolute path.
- Tests: tests/PowerSharp.Tests/Resources/ResourceDiagnosticsPrivacyTests.cs with a resolver that throws an exception whose message holds a marker and a file-system root that holds marker contents; the markers appear in no diagnostic, exception message or exception data, and a target over the truncation length is cut.

### S05.05 — Source and stream access

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.07, S05.03
- Spec: FR-DIA-290..296, TR-DIA-011
- Story: As a server developer, I want predictable file locking and stream ownership, so that I can load from any stream, delete or replace source files safely, and add media without surprises.
- Acceptance criteria:
  1. Each `SourceAccess` value behaves per the table in spec 05 §3.6 for paths, seekable and non-seekable streams.
  2. Changes to a source that PowerSharp still reads are detected and reported instead of producing mixed content.
  3. `StreamAccess` controls whether media streams are copied or read lazily.

#### T05.05.01 — SourceAccess behaviours

- Status: done
- Estimate: M
- Depends on: T01.07.03, T05.03.04
- Spec: FR-DIA-290, FR-DIA-292, FR-DIA-294
- Files: src/PowerSharp/Loading/SourceOpener.cs, src/PowerSharp/Loading/DocumentSource.cs
- Done when: `SourceOpener` turns a path or stream plus `SourceAccess` into a `DocumentSource` for the format readers: path `KeepOpen` with `FileShare.Read`, `CopyToTemp` releasing the original before return (PS0550), `LoadIntoMemory` within the blob budget; caller streams are never disposed.
- Tests: tests/PowerSharp.Tests/Loading/SourceOpenerTests.cs (file deletable after `CopyToTemp`, write attempt by another handle fails under `KeepOpen` on Windows, caller stream still open after dispose).

#### T05.05.02 — Spooling non-seekable sources

- Status: done
- Estimate: S
- Depends on: T05.05.01
- Spec: FR-DIA-291
- Files: src/PowerSharp/Loading/SourceSpooler.cs
- Done when: Non-seekable streams are copied to a registered temporary file when allowed, else into memory within `MaxInMemoryBytes` (PS0551), failing with PS0552 and `ResourceLimitExceededException` when neither fits; the copy honours checkpoints and `MaxInputBytes`.
- Tests: tests/PowerSharp.Tests/Loading/SourceSpoolerTests.cs with a forward-only stream wrapper, temporary files disallowed, and an over-budget input.

#### T05.05.03 — Source change detection

- Status: done
- Estimate: S
- Depends on: T05.05.01
- Spec: FR-DIA-293, FR-DIA-296
- Files: src/PowerSharp/Loading/SourceGuard.cs
- Done when: `KeepOpen` path sources and `KeepOpen` media streams record length (and last-write time for files) and verify them before each lazy read, failing with PS0553 and `CorruptDocumentException`.
- Tests: tests/PowerSharp.Tests/Loading/SourceGuardTests.cs appends to an open source file and truncates a kept media stream, then reads a lazy blob.

#### T05.05.04 — StreamAccess for media ingestion

- Status: done
- Estimate: S
- Depends on: T05.05.01
- Spec: FR-DIA-295
- Files: src/PowerSharp.Primitives/Resources/StreamAccess.cs, src/PowerSharp/Media/MediaIngestion.cs
- Done when: `StreamAccess` exists; `MediaIngestion.Ingest(stream, access)` copies into the blob store (`CopyAndRelease`) or registers a lazy blob over a seekable stream (`KeepOpen`, `ArgumentException` for non-seekable), for use by the media-adding APIs of E14 and E15.
- Tests: tests/PowerSharp.Tests/Media/MediaIngestionTests.cs (copy releases the stream, lazy read happens on save, non-seekable `KeepOpen` rejected).

#### T05.05.05 — Source-access test matrix

- Status: done
- Estimate: S
- Depends on: T05.05.02, T05.05.03, T05.05.04
- Spec: TR-DIA-011
- Files: tests/PowerSharp.Integration.Tests/Loading/SourceAccessMatrixTests.cs
- Done when: Every combination of `SourceAccess` and source kind (path, seekable stream, non-seekable stream) loads a corpus deck, saves it and disposes, asserting file handles, temporary files and stream states after each step.
- Tests: The matrix on Windows, Linux and macOS CI legs.

### S05.06 — Exceptions carry codes

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S05.01, S01.08
- Spec: FR-DIA-110..114
- Story: As an agent or tool developer, I want every failure to carry a stable code, so that I can handle errors by code rather than by message text.
- Acceptance criteria:
  1. Every `PowerSharpException` has a registered `Code`.
  2. Every throw site delivers the matching diagnostic first.

#### T05.06.01 — Code and location on exceptions

- Status: done
- Estimate: S
- Depends on: T01.08.02, T05.01.01
- Spec: FR-DIA-110, FR-DIA-114
- Files: src/PowerSharp.Primitives/Errors/PowerSharpException.cs, src/PowerSharp.Primitives/Errors/CorruptDocumentException.cs, src/PowerSharp.Primitives/Errors/UnsupportedFormatException.cs
- Done when: `PowerSharpException` and every derived type of spec 01 §10 require a `DiagnosticCode` and accept an optional `DiagnosticLocation`; messages go through `MessageText`.
- Tests: tests/PowerSharp.Primitives.Tests/Errors/ExceptionCodeTests.cs (each type carries its code, messages truncate and escape document text).

#### T05.06.02 — ResourceLimitExceededException details

- Status: done
- Estimate: XS
- Depends on: T05.06.01, T05.02.01
- Spec: FR-DIA-111
- Files: src/PowerSharp.Primitives/Errors/ResourceLimitExceededException.cs
- Done when: The exception exposes `LimitId`, `ConfiguredValue` and `ObservedValue`, with PS0511 or PS0512.
- Tests: tests/PowerSharp.Primitives.Tests/Errors/ResourceLimitExceededExceptionTests.cs.

#### T05.06.03 — Report-before-throw enforcement

- Status: done
- Estimate: S
- Depends on: T05.06.01, T05.01.03
- Spec: FR-DIA-112, FR-DIA-113
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsReporter.Throw.cs, tests/PowerSharp.Architecture.Tests/ThrowSiteTests.cs
- Done when: Library throw sites use `reporter.ReportAndThrow(...)`; an architecture test scans IL of shipped assemblies for `newobj` of `PowerSharpException`-derived types outside the helper and its allow-list, and fails with the offending methods.
- Tests: The architecture test plus a fixture assembly with a direct throw that the scan must flag.

### S05.07 — AI surface: diagnostics, operation errors and link lint

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S05.04
- Spec: FR-DIA-048, FR-DIA-310..313, TR-DIA-012, SR-DIA-008
- Story: As an AI agent, I want to see what was repaired at load, why an operation failed for resource reasons, and which external links a deck depends on, so that I can explain results and choose safe edits.
- Acceptance criteria:
  1. `ApplyResult` carries diagnostics raised during each operation.
  2. `DeckView` at `Full` level includes `loadDiagnostics`.
  3. PSA0501 to PSA0507 and PSL0501 to PSL0503 work with positive and negative fixtures.

#### T05.07.01 — Diagnostics in operation results

- Status: done
- Estimate: S
- Depends on: T05.01.03, T38.03.07
- Spec: FR-DIA-310
- Files: src/PowerSharp/Agent/Operations/OperationDiagnostics.cs
- Done when: The operations engine runs each operation inside an `OperationScope` whose reporter collects diagnostics into that operation's result entry with code, severity, message and ref. Validators and appliers can report warnings with a `PSA` code (such as PSA0907, PSA0911, PSA0912 and PSA0918) that land in the same entry and do not reject the operation.
- Tests: tests/PowerSharp.Tests/Agent/Operations/OperationDiagnosticsTests.cs (an operation that clamps a value reports PS0420 in its result; dry run reports the same).

#### T05.07.02 — Load diagnostics in DeckView

- Status: done
- Estimate: S
- Depends on: T05.01.03, T38.02.05
- Spec: FR-DIA-048, FR-DIA-311
- Files: src/PowerSharp/Presentation.LoadDiagnostics.cs, src/PowerSharp/Agent/Views/LoadDiagnosticsView.cs
- Done when: Load entry points attach the frozen `DiagnosticSummary` as `Presentation.LoadDiagnostics`, and `Describe` at `Full` level emits `loadDiagnostics` sorted by severity then code.
- Tests: tests/PowerSharp.Tests/Agent/Views/LoadDiagnosticsViewTests.cs snapshot for a deck with three repair kinds.

#### T05.07.03 — Operation error mapping

- Status: done
- Estimate: S
- Depends on: T05.07.01, T05.04.04
- Spec: FR-DIA-312, FR-DIA-196
- Files: src/PowerSharp/Agent/Operations/ResourceOperationErrors.cs
- Done when: `ResourceLimitExceededException`, cancellation, the time budget and resource resolution failures inside operations map to PSA0501 to PSA0507 with `expected`, `found` and `hint` per spec 05 §12.2.
- Tests: tests/PowerSharp.Tests/Agent/Operations/ResourceOperationErrorTests.cs (one case per code, including `addPicture` with a denied path).

#### T05.07.04 — External-link lint rules

- Status: done
- Estimate: M
- Depends on: T05.04.06, T38.04.01
- Spec: FR-DIA-313
- Files: src/PowerSharp/Agent/Lint/Rules/ExternalLinkRules.cs
- Done when: PSL0501 (only with `CheckExternalLinks`, using the resolver with purpose `Lint`), PSL0502 and PSL0503 run in the core linter with findings carrying refs and measured values.
- Tests: tests/PowerSharp.Tests/Agent/Lint/ExternalLinkRuleTests.cs with positive and negative fixtures for each rule.

#### T05.07.05 — JSON contracts of diagnostics, progress and resource requests

- Status: done
- Estimate: S
- Depends on: none
- Spec: SR-DIA-008
- Files: src/PowerSharp.Primitives/Diagnostics/DiagnosticsJsonContext.cs
- Done when: `Diagnostic`, `DiagnosticSummary`, `ProgressInfo` and `ResourceRequest` have source-generated contracts, and agent results use them.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/DiagnosticsJsonTests.cs round-trips each type without reflection.

### S05.08 — Logging bridge

- Status: todo
- Milestone: M3
- Priority: P2
- Depends on: S05.01
- Spec: IR-DIA-004, FR-DIA-020
- Story: As an ASP.NET Core developer, I want PowerSharp diagnostics in my application's logs, so that I can monitor document problems with the tools I already use.
- Acceptance criteria:
  1. Decision D-007 is recorded; if approved, `PowerSharp.Extensions.Logging` exists with an `ILogger`-backed sink.
  2. Core packages still reference no logging framework.

#### T05.08.01 — Package skeleton and dependency approval

- Status: done
- Estimate: S
- Depends on: T05.01.02
- Spec: IR-DIA-004
- Files: docs/decisions.md, docs/spec/adr/0011-logging-bridge.md, src/PowerSharp.Extensions.Logging/PowerSharp.Extensions.Logging.csproj
- Done when: D-007 is decided; when approved, an ADR adds `Microsoft.Extensions.Logging.Abstractions` to the allow-list for this package only and the project exists with the dependency audit updated.
- Tests: The dependency-audit test (TR-PLT-001) passes with the new package.

#### T05.08.02 — Logger sink

- Status: done
- Estimate: S
- Depends on: T05.08.01
- Spec: FR-DIA-020
- Files: src/PowerSharp.Extensions.Logging/LoggerDiagnosticsSink.cs
- Done when: The sink maps severities to `LogLevel` (Information, Warning, Error), uses the numeric part of the code as `EventId` with the code as name, logs location fields as structured state, and honours `IsEnabled` through `ILogger.IsEnabled`.
- Tests: tests/PowerSharp.Extensions.Logging.Tests/LoggerSinkTests.cs with a recording logger.

#### T05.08.03 — Logging bridge documentation

- Status: done
- Estimate: S
- Depends on: T05.08.02
- Spec: IR-DIA-004
- Files: docs/articles/diagnostics/logging.md, samples/Diagnostics/AspNetCoreLogging/Program.cs
- Done when: The article shows registration in a generic host and filtering by code; the sample runs in CI.
- Tests: CI runs the sample and checks its log output.

### S05.09 — Error-code catalog publication

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S05.01
- Spec: FR-DIA-084, FR-DIA-085, FR-DIA-088, FR-DIA-089, SR-DIA-004, SR-DIA-005, TR-DIA-013
- Story: As a developer or agent, I want a published catalog of every code with remediation, so that any message can be looked up and acted on.
- Acceptance criteria:
  1. The human catalog is part of the documentation site and the agent catalog ships in the package.
  2. Diagnostics export to valid SARIF 2.1.0.
  3. CI fails when an active PSA or PSL code lacks remediation text.

#### T05.09.01 — Human catalog in the documentation site

- Status: done
- Estimate: S
- Depends on: T05.01.05
- Spec: FR-DIA-084
- Files: docs/reference/codes.md, docs/toc.yml
- Done when: The generated catalog is linked from the documentation index and from every `HelpAnchor`, and links from spec code tables resolve.
- Tests: The docs link checker passes.

#### T05.09.02 — Agent catalog and CodeCatalog API

- Status: done
- Estimate: S
- Depends on: T05.01.05
- Spec: FR-DIA-085, FR-DIA-089, SR-DIA-004
- Files: src/PowerSharp/Diagnostics/CodeCatalog.cs, src/PowerSharp/PowerSharp.csproj
- Done when: `codes.json` is embedded, published next to the operation schemas, and readable through `CodeCatalog.TryGet` with a source-generated JSON contract.
- Tests: tests/PowerSharp.Tests/Diagnostics/CodeCatalogTests.cs (lookup of PS0411, PSA3801, PSL3801; unknown code).

#### T05.09.03 — SARIF mapping of diagnostics

- Status: done
- Estimate: M
- Depends on: T05.01.02
- Spec: SR-DIA-005, TR-DIA-013
- Files: src/PowerSharp/Diagnostics/Sarif/DiagnosticSarifMapper.cs, src/PowerSharp/Diagnostics/Sarif/SarifContracts.cs
- Done when: A mapper turns diagnostics and their registry entries into SARIF 2.1.0 `run` objects per SR-DIA-005 with source-generated contracts, for the CLI `validate` command and chapter 40's SARIF output.
- Tests: tests/PowerSharp.Tests/Diagnostics/SarifMapperTests.cs validates output against the SARIF 2.1.0 JSON schema stored under tests/fixtures/schemas.

#### T05.09.04 — Remediation completeness gate

- Status: done
- Estimate: S
- Depends on: T05.01.06
- Spec: FR-DIA-088
- Files: tools/CodeRegistry/Validate.cs
- Done when: Validation fails for any active PSA or PSL code whose remediation is empty or shorter than 40 characters, and warns for PS codes without remediation.
- Tests: Fixture registry with a missing remediation fails validation.

### S05.10 — Parallel operation support

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: S05.01, S05.03
- Spec: FR-DIA-047, FR-DIA-050, FR-DIA-199, FR-DIA-217, TR-DIA-002
- Story: As a server developer rendering pages in parallel, I want diagnostics and progress that stay correct and deterministic across threads, so that parallel runs produce the same reports as sequential ones.
- Acceptance criteria:
  1. Diagnostics from parallel pages are delivered in page order and are identical across runs.
  2. Progress from parallel workers is monotonic.
  3. Cancelling a parallel render leaves the presentation usable.

#### T05.10.01 — Page-ordered delivery

- Status: done
- Estimate: M
- Depends on: T05.01.03
- Spec: FR-DIA-047, FR-DIA-050, TR-DIA-002
- Files: src/PowerSharp.Primitives/Diagnostics/PageOrderedDelivery.cs
- Done when: Workers buffer diagnostics per page; the reporter delivers each page's buffer in page order once all earlier pages have finished, while caps and de-duplication stay global and deterministic.
- Tests: tests/PowerSharp.Primitives.Tests/Diagnostics/PageOrderedDeliveryTests.cs with 16 threads and random completion order, comparing with a sequential run.

#### T05.10.02 — Aggregated parallel progress

- Status: done
- Estimate: S
- Depends on: T05.03.02
- Spec: FR-DIA-217
- Files: src/PowerSharp.Primitives/Progress/ParallelProgress.cs
- Done when: Per-worker counters feed one reporter that publishes monotonic fractions under the throttling rules.
- Tests: tests/PowerSharp.Primitives.Tests/Progress/ParallelProgressTests.cs with 8 workers.

#### T05.10.03 — Cancellation safety of read-only operations

- Status: done
- Estimate: S
- Depends on: T05.03.07, T24.01.03
- Spec: FR-DIA-199
- Files: tests/PowerSharp.Integration.Tests/Cancellation/ReadOnlyCancellationTests.cs
- Done when: Cancelling render, export and describe at sampled checkpoints leaves the presentation state, caches and version unchanged, and a following render produces the same output as an uncancelled one.
- Tests: The integration test using the cancellation sweep.

### S05.11 — Linked resource embedding policy

- Status: todo
- Milestone: M6
- Priority: P2
- Depends on: S05.04, S21.02
- Spec: FR-DIA-243
- Story: As a user sharing decks, I want linked pictures and media embedded on save when I ask, so that the saved file is self-contained.
- Acceptance criteria:
  1. `LinkedResourceSavePolicy.EmbedResolved` embeds resolvable linked images and media as parts and replaces the links.
  2. Each conversion and each unresolvable link is reported.

#### T05.11.01 — Policy and options plumbing

- Status: done
- Estimate: S
- Depends on: T05.04.04
- Spec: FR-DIA-243
- Files: src/PowerSharp.Primitives/Resources/LinkedResourceSavePolicy.cs, src/PowerSharp/SaveOptions.cs
- Done when: The enum exists and save options expose it, defaulting to `KeepLinks`.
- Tests: tests/PowerSharp.Tests/Options/LinkedResourcePolicyOptionsTests.cs.

#### T05.11.02 — Embedding service

- Status: done
- Estimate: M
- Depends on: T05.11.01, T05.04.06
- Spec: FR-DIA-243
- Files: src/PowerSharp/Resources/LinkedResourceEmbedder.cs
- Done when: Before writing, the embedder resolves each external image and media target with purpose `Embed`, stores the content in the blob store, and asks the owning model area to switch from link to embedded content, reporting each conversion and failure.
- Tests: tests/PowerSharp.Tests/Resources/LinkedResourceEmbedderTests.cs with an in-memory resolver.

#### T05.11.03 — Embedding round-trip tests

- Status: done
- Estimate: S
- Depends on: T05.11.02, S36.03
- Spec: FR-DIA-243
- Files: tests/PowerSharp.Conformance/Resources/EmbedLinkedResourcesTests.cs
- Done when: Corpus decks with linked pictures and media saved with `EmbedResolved` contain embedded parts, no external relationships for resolved targets, and open without repair.
- Tests: The conformance test plus schema validation of the output.

### S05.12 — Agent host limit presets

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: S05.02, S39.01, S39.02
- Spec: FR-DIA-132, FR-DIA-314
- Story: As a host application developer, I want agent tool sessions and the MCP server to run under the untrusted limits by default, so that an agent cannot make PowerSharp exhaust my server.
- Acceptance criteria:
  1. Tool sessions and the MCP server default to `ResourceLimits.Untrusted` with a 60-second time budget.
  2. The host, not the agent, can change the preset, and the preset in effect is visible to the agent.

#### T05.12.01 — Untrusted preset for tool sessions

- Status: done
- Estimate: S
- Depends on: T05.02.07, S39.01
- Spec: FR-DIA-132, FR-DIA-314
- Files: src/PowerSharp.Ai/Tools/PresentationSession.Limits.cs
- Done when: `PresentationSession` applies `Untrusted` to every operation unless the host configures another preset, and session info reports the preset name.
- Tests: tests/PowerSharp.Ai.Tests/Tools/SessionLimitsTests.cs (default preset, host override, a tool call exceeding the time budget returns PSA0507).

#### T05.12.02 — MCP server default and configuration

- Status: done
- Estimate: S
- Depends on: T05.12.01, S39.02
- Spec: FR-DIA-132
- Files: src/PowerSharp.Mcp/Hosting/McpLimitsOptions.cs
- Done when: The MCP server uses `Untrusted` by default, accepts a `--limits` option (`untrusted`, `server`, `trusted-desktop`) from the host command line only, and reports the preset in server info.
- Tests: tests/PowerSharp.Mcp.Tests/LimitsOptionTests.cs.

#### T05.12.03 — Host preset end-to-end tests

- Status: done
- Estimate: S
- Depends on: T05.12.02
- Spec: FR-DIA-314
- Files: tests/PowerSharp.Mcp.Tests/LimitsEndToEndTests.cs
- Done when: An MCP client session opening a bomb-corpus file gets a limit error within the time budget, and a normal deck works.
- Tests: The end-to-end test.

### S05.13 — Hostile-input hardening

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S05.02, S36.06, S06.01
- Spec: TR-DIA-005, TR-DIA-006, NFR-DIA-008, NFR-DIA-009
- Story: As a server operator, I want evidence that the limits hold against known attack shapes, so that I can accept documents from untrusted users.
- Acceptance criteria:
  1. The bomb corpus exists with one file per attack shape and its expected limit.
  2. Every preset bounds memory and time on the bomb corpus.

#### T05.13.01 — Bomb corpus

- Status: done
- Estimate: M
- Depends on: T36.21.01
- Spec: TR-DIA-006
- Files: tools/bombs/GenerateBombs.cs, corpus/bombs/manifest.json
- Done when: A generator produces deterministic hostile files: high-ratio ZIP entry, overlapping ZIP entries, Zip64 with absurd counts, 10,000-level XML nesting, one million attributes on an element, an image header declaring 1,000,000 × 1,000,000 pixels, CFB FAT chain loop, CFB directory cycle, recursive SVG references, a timing tree with 10 million nodes, and an agile encryption header with spin count 2^31; the manifest records the expected limit or code for each.
- Tests: tests/PowerSharp.Conformance/Bombs/BombCorpusTests.cs checks generator determinism (hashes).

#### T05.13.02 — Preset matrix runs

- Status: done
- Estimate: M
- Depends on: T05.13.01, T05.02.05
- Spec: TR-DIA-006, NFR-DIA-008, NFR-DIA-009
- Files: tests/PowerSharp.Conformance/Bombs/BombPresetMatrixTests.cs
- Done when: Each bomb is loaded (and rendered when it loads) under the three presets in a child process with a memory watchdog; the expected limit or code fires, peak working set stays under 2 GiB for `Untrusted`, and every run ends within `MaxDuration` plus 1 second.
- Tests: The matrix in the nightly conformance run.

#### T05.13.03 — Limit test kit for enforcing epics

- Status: done
- Estimate: S
- Depends on: T05.02.03, T36.01.01
- Spec: TR-DIA-005
- Files: tests/PowerSharp.TestUtilities/Limits/LimitAssertions.cs
- Done when: `LimitAssertions.ExceedsBy(limitId, operation)` runs an operation with the limit set just below the observed need and asserts the action, code and exception properties; a report lists limits of spec 05 §8.1 without a test referencing them.
- Tests: tests/PowerSharp.TestUtilities.Tests/LimitAssertionsTests.cs with a synthetic operation.

### S05.14 — Performance

- Status: todo
- Milestone: M2
- Priority: P1
- Depends on: S05.02, S05.03, S05.04, T35.02.03, T35.02.05, T35.02.06, T35.02.07
- Spec: NFR-DIA-001..006, NFR-DIA-010, TR-DIA-014
- Story: As a server developer, I want diagnostics, limits, progress and resolution to cost almost nothing, so that safety does not slow conversions down.
- Acceptance criteria:
  1. Benchmarks cover NFR-DIA-001 to NFR-DIA-006 and NFR-DIA-010 and meet their budgets on the reference runner.
  2. Cancellation latency meets NFR-DIA-003 for load, render and PDF export.

#### T05.14.01 — Diagnostics and budget benchmarks

- Status: done
- Estimate: S
- Depends on: T05.02.03
- Spec: NFR-DIA-001, NFR-DIA-002
- Files: benchmarks/PowerSharp.Benchmarks/Diagnostics/DiagnosticsBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Limits/BudgetBenchmarks.cs
- Done when: Benchmarks measure disabled and enabled raises, collecting-sink delivery, and uncontended and 16-thread budget charges.
- Tests: Benchmark results stored as baselines and compared in CI.

#### T05.14.02 — Stream wrapper and progress overhead benchmarks

- Status: done
- Estimate: S
- Depends on: T05.02.05, T05.03.02
- Spec: NFR-DIA-004, NFR-DIA-005
- Files: benchmarks/PowerSharp.Benchmarks/Limits/MonitoredStreamBenchmarks.cs, benchmarks/PowerSharp.Benchmarks/Progress/ProgressBenchmarks.cs
- Done when: Benchmarks compare raw Deflate decompression with the monitored stack, and an operation with and without a no-op progress handler.
- Tests: Benchmark results stored as baselines.

#### T05.14.03 — Cancellation latency benchmarks

- Status: in-progress (200 of each are cancelled in time; the nightly job must be seen)
- Milestone: M3
- Estimate: M
- Depends on: T05.03.03, S21.01, S25.01, S27.01
- Spec: NFR-DIA-003
- Files: benchmarks/PowerSharp.Benchmarks/Cancellation/CancellationLatencyBenchmarks.cs
- Done when: The benchmark cancels a 500 MB package load, a 4K page render and a 200-page PDF export at random times 200 times each and reports the 99th-percentile latency.
- Tests: Benchmark results stored as baselines; the nightly job fails above 100 ms.

#### T05.14.04 — Resolution service and registry tool timing

- Status: done
- Estimate: S
- Depends on: T05.04.04, T05.01.05
- Spec: NFR-DIA-006, NFR-DIA-010
- Files: benchmarks/PowerSharp.Benchmarks/Resources/ResolutionBenchmarks.cs, tests/PowerSharp.Tools.Tests/CodeRegistryTimingTests.cs
- Done when: Service overhead per request with an in-memory resolver and registry processing of a synthetic 5,000-code registry are measured against their budgets.
- Tests: The benchmark and the timing test.

### S05.15 — Documentation and samples

- Status: todo
- Milestone: M1
- Priority: P1
- Depends on: S05.01, S05.02, S05.03, S05.04
- Spec: FR-DIA-266, IR-DIA-002, IR-DIA-003
- Story: As a developer integrating PowerSharp, I want guides for diagnostics, limits, cancellation and resource loading, so that I configure them correctly for my scenario.
- Acceptance criteria:
  1. One article per topic with runnable snippets.
  2. The resource-loading article explains the security model and links the HTTP resolver sample.

#### T05.15.01 — Diagnostics guide

- Status: done
- Estimate: S
- Depends on: T05.01.04
- Spec: IR-DIA-002
- Files: docs/articles/diagnostics/overview.md
- Done when: The article covers sinks, options, suppression and overrides, strict mode, telemetry and looking up codes.
- Tests: Snippets compiled by the docs build.

#### T05.15.02 — Limits guide

- Status: done
- Estimate: S
- Depends on: T05.02.08
- Spec: IR-DIA-002
- Files: docs/articles/limits/presets.md
- Done when: The article explains the three presets, when to use each, customizing with `with`, clamp versus fail, and links the generated limits reference.
- Tests: Snippets compiled by the docs build.

#### T05.15.03 — Resource loading and security guide

- Status: done
- Estimate: S
- Depends on: T05.04.05, T05.04.07
- Spec: FR-DIA-266
- Files: docs/articles/resources/resolving.md
- Done when: The article explains default deny, the file-system sandbox, data URIs, caching, the inventory API, UNC and SSRF risks, and links the HTTP resolver sample.
- Tests: Snippets compiled by the docs build.

#### T05.15.04 — Cancellation and progress guide

- Status: done
- Estimate: S
- Depends on: T05.03.05
- Spec: IR-DIA-003
- Files: docs/articles/operations/cancellation-progress.md
- Done when: The article covers tokens, time budgets, atomic path saves, stream state after cancellation, progress phases and the percentage adapter.
- Tests: Snippets compiled by the docs build.

### S05.16 — External resource sources of the model

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S05.01
- Spec: FR-DIA-244
- Story: As a security reviewer, I want every external target of a deck listed, so that I can trust an empty list.
- Acceptance criteria:
  1. A deck with a linked picture never reports an empty list.

#### T05.16.01 — Pictures, hyperlinks and preserved relationships

- Status: done
- Estimate: S
- Depends on: T05.04.06, T14.01.03, T07.07.04, T21.03.05
- Spec: FR-DIA-244
- Files: src/PowerSharp/Presentation.ExternalResources.cs, src/PowerSharp/Resources/ModelExternalResourceSources.cs
- Done when: Linked pictures and fills, external hyperlinks and external relationships of preserved content are listed with kind, owner, target and relationship ID. Media, OLE and charts add a source in their own tasks.
- Tests: tests/PowerSharp.Tests/Resources/ExternalResourceInventoryTests.cs has one deck for each kind and a resolver that fails when it is called.
