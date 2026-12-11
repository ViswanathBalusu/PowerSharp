# E01 — Architecture skeleton and API conventions

- Status: todo
- Milestones: M0, M1
- Priority: P0
- Spec: [01-architecture.md](../spec/01-architecture.md)
- Depends on: E00
- Goal: Every assembly in the module map exists with enforced layering, and the cross-cutting foundations (model node ownership, IDs, versioning, preservation, effective values, blob store, options, exceptions, observability, format interfaces) are in place for feature epics to build on.

## Scope

Projects and references, layering and banned-API enforcement, public API baselines and review, model infrastructure shared by all model types, the blob store, options and exception conventions, observability, and format/exporter interfaces with `Presentation` entry points. Actual formats (E21+), the model types themselves (E07+), and the operations engine (E38) are out of scope.

## Exit criteria

1. `dotnet build` of the solution succeeds with all 24 library projects and their test projects; the layering test passes.
2. Banned APIs (`System.Reflection.Emit`, `Process.Start`, `System.Drawing`, registry, `HttpClient`, `ModuleInitializer` in libraries) fail the build when used.
3. Model base types, ID allocators, version stamps, preservation types, effective-value framework and blob store have unit tests at ≥ 90% line coverage.
4. `Presentation.Create()` returns an empty model; `Load`/`Save` dispatch to registered readers/writers (stubs until E21).

## Stories

### S01.01 — Solution and project skeleton

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S02.01
- Spec: IR-ARC-001
- Story: As an implementer, I want every assembly from the module map to exist with the right references, so that feature work lands in the right place from day one.
- Acceptance criteria:
  1. `PowerSharp.slnx` contains every library assembly in spec 01 §3 and a test project per library (the application `PowerSharp.AgentServer` joins the solution in T41.08.01).
  2. Each project references exactly the assemblies its layer allows.
  3. A trivial public type per assembly proves the build, packaging and test pipeline end to end.

#### T01.01.01 — Create the solution and library projects

- Status: done
- Estimate: M
- Depends on: T02.01.02
- Spec: IR-ARC-001
- Files: PowerSharp.slnx, src/PowerSharp.Primitives/PowerSharp.Primitives.csproj, src/PowerSharp.Graphics/PowerSharp.Graphics.csproj, src/PowerSharp.Packaging/PowerSharp.Packaging.csproj, src/PowerSharp.Text/PowerSharp.Text.csproj, src/PowerSharp.Imaging/PowerSharp.Imaging.csproj, src/PowerSharp/PowerSharp.csproj, src/PowerSharp.Rendering/PowerSharp.Rendering.csproj, src/PowerSharp.Rendering.Native/PowerSharp.Rendering.Native.csproj, src/PowerSharp.Export.Pdf/…, src/PowerSharp.Export.Xps/…, src/PowerSharp.Export.Svg/…, src/PowerSharp.Export.Web/…, src/PowerSharp.Import.Pdf/…, src/PowerSharp.Import.Html/…, src/PowerSharp.Import.Markdown/…, src/PowerSharp.Provenance/…, src/PowerSharp.Ai/…, src/PowerSharp.Ai.Tokenizers/…, src/PowerSharp.Conversion/…, src/PowerSharp.Mcp/…, src/PowerSharp.Mcp.Tool/…, src/PowerSharp.Agents/…, src/PowerSharp.Agents.AgUi/…, src/PowerSharp.Agents.A2A/…, src/PowerSharp.Cli/…, src/PowerSharp.Generators/… (netstandard2.0), src/PowerSharp.Migration.Analyzers/… (netstandard2.0), src/PowerSharp.All/PowerSharp.All.csproj (meta-package, no code)
- Done when: All library projects of spec 01 §3 exist (the optional `PowerSharp.Extensions.Logging` and `PowerSharp.Compat.AsposeSlides` wait for D-007 and D-011; the application `PowerSharp.AgentServer` is created by T41.08.01), inherit settings from `Directory.Build.props`, target `net10.0` except the two `netstandard2.0` Roslyn projects (ADR-0005), contain one `internal static class AssemblyMarker`, and build in Release with zero warnings.
- Tests: `dotnet build -c Release` on Tier 1 CI legs; output recorded in the PR.

#### T01.01.02 — Project references per layer

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: IR-ARC-001
- Files: src/*/*.csproj, eng/layering.json
- Done when: Each project references exactly the assemblies listed for it in spec 01 §3; `eng/layering.json` records the allowed references per assembly in machine-readable form for the layering test.
- Tests: Covered by T01.02.01.

#### T01.01.03 — Test project skeletons

- Status: done
- Estimate: S
- Depends on: T01.01.01, T36.01.01
- Spec: IR-ARC-001, TR-ARC-001
- Files: tests/<Assembly>.Tests/<Assembly>.Tests.csproj for every library, tests/PowerSharp.Integration.Tests/PowerSharp.Integration.Tests.csproj
- Done when: Each library has an MSTest project (MSTest.Sdk) with one passing smoke test; `InternalsVisibleTo` is granted only to its own test project via `Directory.Build.targets` convention.
- Tests: `dotnet test` runs every project and reports one passing test each.

#### T01.01.04 — Namespace table

- Status: done (owner sign-off 2026-12-11, D-006)
- Estimate: S
- Depends on: T00.02.01
- Spec: IR-ARC-003
- Files: docs/api/namespaces.md, docs/decisions.md
- Done when: A namespace table maps every planned public type family (from chapters 04–41) to a namespace and assembly, resolves decision D-006, and avoids collisions between assembly-owned prefixes and document-core namespaces.
- Tests: Manual API review sign-off recorded in docs/decisions.md.

### S01.02 — Layering and banned-API enforcement

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: IR-ARC-002, TR-ARC-001, FR-ARC-080, NFR-ARC-001
- Story: As a maintainer, I want the architecture rules enforced by the build, so that parallel agents cannot erode layering or AOT compatibility.
- Acceptance criteria:
  1. Adding a forbidden project reference fails CI with a message naming both assemblies.
  2. Using a banned API in a library project fails the build.
  3. AOT and trim analysis report zero warnings for every library.

#### T01.02.01 — Layering test

- Status: done
- Estimate: M
- Depends on: T01.01.02
- Spec: IR-ARC-002, TR-ARC-001
- Files: tests/PowerSharp.Architecture.Tests/LayeringTests.cs, eng/layering.json
- Done when: A test reads the compiled assemblies' `AssemblyRef` tables with `System.Reflection.Metadata` and compares them with `eng/layering.json`; it fails with "A → B is not allowed (A is L3, B is L4)" style messages and also detects cycles.
- Tests: The test itself, plus a negative test using a fixture manifest that forbids an existing reference.

#### T01.02.02 — Banned API analyzer configuration

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: FR-ARC-080
- Files: eng/BannedSymbols.txt, Directory.Build.props, Directory.Packages.props
- Done when: `Microsoft.CodeAnalysis.BannedApiAnalyzers` is enabled for library projects with entries for `System.Reflection.Emit`, `System.Diagnostics.Process.Start`, `System.Drawing.*` (except in an explicitly allowed interop package, none yet), `Microsoft.Win32.Registry`, `System.Net.Http.HttpClient`, `System.Runtime.CompilerServices.ModuleInitializerAttribute`, `System.Activator.CreateInstance(Type)`, `Type.GetType(string)`, `DateTime.Now`/`UtcNow`/`DateTimeOffset.Now`/`UtcNow` (use `TimeProvider`), `CultureInfo.CurrentCulture` formatting overloads where an invariant overload exists.
- Tests: A test project `tests/PowerSharp.Architecture.Tests/BannedApiProbe` compiles a snippet with each banned symbol and asserts the RS0030 diagnostic.

#### T01.02.03 — AOT and trim analysis gate

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: NFR-ARC-001
- Files: Directory.Build.props, .github/workflows/ci.yml
- Done when: `IsAotCompatible` and `IsTrimmable` are on for libraries; CI publishes `tests/PowerSharp.Aot.Smoke` with `PublishAot=true` and fails on any IL2xxx/IL3xxx warning.
- Tests: CI job output; a deliberately added `Type.GetType` call on a branch shows the failure.

### S01.03 — Public API baseline and review

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: IR-ARC-003, IR-ARC-004
- Story: As the project owner, I want every public API change visible and reviewed, so that the API stays coherent across many contributors.
- Acceptance criteria:
  1. Adding a public member without updating `PublicAPI.Unshipped.txt` fails the build.
  2. The API review checklist covers rules API1–API12.

#### T01.03.01 — PublicApiAnalyzers in every library

- Status: done
- Estimate: S
- Depends on: T01.01.01
- Spec: IR-ARC-004
- Files: src/*/PublicAPI.Shipped.txt, src/*/PublicAPI.Unshipped.txt, Directory.Packages.props, Directory.Build.props
- Done when: Every library project has both files and the analyzer reports RS0016/RS0017 as errors.
- Tests: Build fails on a branch that adds an undeclared public method; recorded in the PR.

#### T01.03.02 — API review guide and checklist

- Status: done
- Estimate: S
- Depends on: none
- Spec: IR-ARC-003
- Files: docs/api/review-guide.md, .github/pull_request_template.md
- Done when: The guide turns API1–API12 into a checklist with examples of right and wrong shapes (units as `Length`, sealed model classes, `IReadOnlyList` plus mutation methods, records for options, `[Experimental]` usage), and the PR template links it when `PublicAPI.Unshipped.txt` changes.
- Tests: Manual review.

#### T01.03.03 — PowerSharp API analyzers

- Status: done
- Estimate: L
- Depends on: T01.03.01
- Spec: IR-ARC-003
- Files: tools/PowerSharp.Analyzers/PowerSharp.Analyzers.csproj, tools/PowerSharp.Analyzers/*.cs, tests/PowerSharp.Analyzers.Tests/*.cs
- Done when: Roslyn analyzers (build-time only, Microsoft.CodeAnalysis packages) report (rule IDs use the `PSR` prefix for repository analyzers; `PSA` is reserved for operation errors): PSR001 public non-sealed model class without `[ModelHierarchy]` opt-in; PSR002 public settable collection property; PSR003 public member using `float`/`double` named like a length or angle (`Width`, `Left`, `Angle`, …) instead of `Length`/`Angle`; PSR004 `System.Drawing` type in public API; PSR005 public async method without `CancellationToken`.
- Tests: Analyzer unit tests with positive and negative cases for each rule.

### S01.04 — Model node infrastructure

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01, S04.01
- Spec: IR-ARC-010, IR-ARC-011, FR-ARC-031, FR-ARC-071
- Story: As a model implementer, I want shared base behaviour for ownership, IDs and change tracking, so that every model type behaves the same way.
- Acceptance criteria:
  1. Inserting a node that already has a parent throws; removing detaches it.
  2. IDs read from a file are preserved; allocated IDs never repeat within a presentation.
  3. Any mutation increments `Presentation.Version`.

#### T01.04.01 — ModelNode base and ownership

- Status: done
- Estimate: M
- Depends on: T01.01.02
- Spec: IR-ARC-010
- Files: src/PowerSharp/Model/ModelNode.cs, src/PowerSharp/Model/ModelCollection.cs
- Done when: `ModelNode` exposes `Parent` and `Presentation`; `ModelCollection<T>` implements `IReadOnlyList<T>` with internal attach/detach used by typed `Add…`/`Insert…`/`Remove…`/`Move…` methods; attaching a node owned elsewhere throws `InvalidOperationException` naming the current owner.
- Tests: tests/PowerSharp.Tests/Model/ModelNodeTests.cs (attach, detach, move, double-attach failure, presentation propagation through nested nodes).

#### T01.04.02 — Scoped ID allocators

- Status: done
- Estimate: S
- Depends on: T01.04.01
- Spec: IR-ARC-011
- Files: src/PowerSharp/Model/IdAllocator.cs
- Done when: Allocators exist for slide IDs (start 256, per ECMA-376 `ST_SlideId` range 256–2147483647), master/layout IDs (`ST_SlideMasterId`/`ST_SlideLayoutId` ≥ 2147483648), shape IDs per slide (≥ 1), comment IDs, section IDs (GUIDs derived deterministically from a seed); reserving a file ID marks it used; allocation skips used IDs and never reuses released ones.
- Tests: tests/PowerSharp.Tests/Model/IdAllocatorTests.cs (ranges, reservation, no reuse after delete, determinism with the same seed).

#### T01.04.03 — Version stamp and change notification

- Status: done
- Estimate: S
- Depends on: T01.04.01
- Spec: FR-ARC-031
- Files: src/PowerSharp/Model/PresentationVersion.cs, src/PowerSharp/Model/ModelNode.cs
- Done when: Every mutating member calls an internal `OnChanged(ChangeKind, node)`, which increments `Presentation.Version` (long, monotonic) and records the changed node for history and diffing (consumed by E38).
- Tests: tests/PowerSharp.Tests/Model/VersionTests.cs (each mutation path increments exactly once; reads do not).

#### T01.04.04 — Concurrent mutation detector

- Status: done
- Estimate: S
- Depends on: T01.04.03
- Spec: FR-ARC-071
- Files: src/PowerSharp/Model/MutationGuard.cs
- Done when: In Debug builds (and when `PowerSharpDebug.DetectConcurrentMutation` is set), simultaneous mutation from two threads raises `InvalidOperationException` with diagnostic `PS0101`; Release builds pay no cost.
- Tests: tests/PowerSharp.Tests/Model/MutationGuardTests.cs using two threads and a barrier.

### S01.05 — Preservation framework

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04
- Spec: FR-ARC-020, FR-ARC-021, TR-ARC-002
- Story: As a format implementer, I want one way to keep content the model does not understand, so that round-trips are lossless without every reader inventing its own mechanism.
- Acceptance criteria:
  1. Any model node can carry preserved payloads at each anchor kind.
  2. Cloning a node clones its payloads and remaps recorded relationship references.
  3. Saving to another format drops payloads and warns `PS0102` once per kind.

#### T01.05.01 — PreservedContent types

- Status: done
- Estimate: M
- Depends on: T01.04.01
- Spec: FR-ARC-020
- Files: src/PowerSharp/Model/Preservation/PreservedContent.cs, src/PowerSharp/Model/Preservation/PreservedPayload.cs, src/PowerSharp/Model/Preservation/Anchor.cs
- Done when: Payloads carry format (`Ooxml`, `Odf`, `Ppt`), anchor (`BeforeChild(index)`, `AfterChild(index)`, `Attributes`, `ExtensionList`, `PartLevel`), raw content (UTF-8 XML text or bytes), required namespace declarations, MCE context, and recorded relationship-reference locations; `ModelNode.Preserved` is lazily allocated.
- Tests: tests/PowerSharp.Tests/Model/PreservationTests.cs (add, enumerate by anchor, anchors shift correctly when known children are inserted or removed).

#### T01.05.02 — Relationship-reference remapping on clone

- Status: done
- Estimate: S
- Depends on: T01.05.01
- Spec: FR-ARC-020
- Files: src/PowerSharp/Model/Preservation/RelationshipReferenceRewriter.cs
- Done when: Given a mapping old relationship ID → new ID, payload text is rewritten only at recorded attribute locations (`r:id`, `r:embed`, `r:link`, `r:pict`, `r:href` and any other recorded), never by blind search-and-replace.
- Tests: Payload containing the same ID string in text content and in an attribute: only the attribute changes.

#### T01.05.03 — Cross-format drop policy

- Status: done
- Estimate: XS
- Depends on: T01.05.01, T05.01.01
- Spec: FR-ARC-021
- Files: src/PowerSharp/Model/Preservation/PreservationPolicy.cs
- Done when: Writers ask the policy which payloads to emit for their target format; others are dropped and `PS0102 ContentNotConvertible` is reported once per (payload kind, element name).
- Tests: Unit test with mixed-format payloads and a recording diagnostics sink.

### S01.06 — Effective-value framework

- Status: todo
- Milestone: M1
- Priority: P0
- Depends on: S01.04
- Spec: FR-ARC-030, FR-ARC-031, FR-ARC-070
- Story: As a model implementer, I want a single, cached, explainable inheritance mechanism, so that text, shape, table and chart formatting resolve consistently.
- Acceptance criteria:
  1. A chain of levels resolves the first declared value and reports its level.
  2. Cached results are reused until any mutation, then recomputed.
  3. Concurrent reads of the same unmodified presentation are safe and do not compute twice in steady state.

#### T01.06.01 — EffectiveValue and resolution chains

- Status: done
- Estimate: M
- Depends on: T01.04.03
- Spec: FR-ARC-030
- Files: src/PowerSharp/Model/Effective/EffectiveValue.cs, src/PowerSharp/Model/Effective/ResolutionChain.cs, src/PowerSharp/Model/Effective/SourceLevel.cs
- Done when: `EffectiveValue<T>` holds value and `SourceLevel` (`Declared`, `ListStyle`, `Placeholder`, `Layout`, `Master`, `MasterTextStyle`, `PresentationDefault`, `Theme`, `BuiltInDefault`) plus the contributing node; chains are composed of level providers declared by each area chapter.
- Tests: tests/PowerSharp.Tests/Model/EffectiveValueTests.cs with a synthetic three-level chain.

#### T01.06.02 — Version-stamped, thread-safe cache

- Status: done
- Estimate: M
- Depends on: T01.06.01
- Spec: FR-ARC-031, FR-ARC-070
- Files: src/PowerSharp/Model/Effective/EffectiveCache.cs
- Done when: Cache entries are keyed by (node, property group) and stamped with `Presentation.Version`; stale entries are recomputed; publication uses `Interlocked.CompareExchange` on immutable snapshots; memory is bounded (entries for detached nodes are dropped via `ConditionalWeakTable`).
- Tests: Unit tests for invalidation; a stress test with 8 reader threads on an unmodified model asserting consistent results.

#### T01.06.03 — Explain API

- Status: done
- Estimate: S
- Depends on: T01.06.01
- Spec: FR-ARC-030
- Files: src/PowerSharp/Model/Effective/EffectiveExplanation.cs
- Done when: `GetEffectiveExplained(property)` returns the full chain with the value at each level, used by diagnostics, the CLI and agent views.
- Tests: Unit test asserting the chain order and values for the synthetic chain.

### S01.07 — Blob store

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01, S05.02
- Spec: FR-ARC-040, FR-ARC-041, NFR-ARC-002
- Story: As a server developer, I want large media to stay out of memory, so that converting big decks uses predictable memory.
- Acceptance criteria:
  1. Blobs are addressed by SHA-256 and deduplicated.
  2. Memory use stays under `MaxInMemoryBytes`; excess spills to temporary files when allowed, otherwise the operation fails with `ResourceLimitExceededException`.
  3. Temporary files are deleted on dispose, including after exceptions.

#### T01.07.01 — BlobId and blob sources

- Status: done
- Estimate: S
- Depends on: T01.01.02
- Spec: FR-ARC-040
- Files: src/PowerSharp.Primitives/Blobs/BlobId.cs, src/PowerSharp.Primitives/Blobs/IBlobSource.cs
- Done when: `BlobId` is a SHA-256 value type with hex formatting and an 8-character short form (used by `image:` refs); `IBlobSource` exposes `Length`, `OpenRead()` and an optional `TryGetMemory`.
- Tests: tests/PowerSharp.Primitives.Tests/Blobs/BlobIdTests.cs.

#### T01.07.02 — BlobStore with budget and spill

- Status: done
- Estimate: M
- Depends on: T01.07.01
- Spec: FR-ARC-040, FR-ARC-041
- Files: src/PowerSharp.Primitives/Blobs/BlobStore.cs, src/PowerSharp.Primitives/Blobs/BlobStoreOptions.cs, src/PowerSharp/LoadOptions.cs
- Done when: Backings for package-range (lazy, reads from a source stream factory), memory and temp file; `MaxInMemoryBytes`, `AllowTemporaryFiles`, `TemporaryDirectory`; temp files created with `FileOptions.DeleteOnClose` where the OS supports it and explicitly deleted otherwise; thread-safe; `BlobStoreOptions` is composed as `LoadOptions.Blobs` (spec 07 §3.4).
- Tests: tests/PowerSharp.Primitives.Tests/Blobs/BlobStoreTests.cs (dedupe, budget, spill, failure when spill disallowed, cleanup after exception).

#### T01.07.03 — Source access modes

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T01.07.02
- Spec: FR-ARC-041
- Files: src/PowerSharp.Primitives/Blobs/SourceAccess.cs
- Done when: `KeepOpen` keeps the caller's stream or file open until dispose; `CopyToTemp` copies the source to a temp file and releases the original immediately; `LoadIntoMemory` buffers within the memory budget.
- Tests: Test that a file loaded with `CopyToTemp` can be deleted by the test while the presentation is still usable.

#### T01.07.04 — Payload read instrumentation

- Status: in-progress (claude, 2026-12-11)
- Estimate: S
- Depends on: T01.07.02
- Spec: NFR-ARC-002
- Files: src/PowerSharp.Primitives/Blobs/BlobStoreMetrics.cs
- Done when: The blob store counts bytes read per backing and exposes the counters to tests and the `Meter`, so E21 can assert that loading reads no media payloads.
- Tests: Unit test reading a blob and checking the counter.

### S01.08 — Options, exceptions and observability

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.01
- Spec: IR-ARC-005, IR-ARC-006, IR-ARC-009, FR-ARC-085
- Story: As an API consumer, I want consistent options, errors and telemetry across all packages, so that learning one part of PowerSharp teaches the rest.
- Acceptance criteria:
  1. All options types are sealed records that validate themselves.
  2. The exception hierarchy exists and is used by the stub entry points.
  3. Spans and metrics appear in an `ActivityListener`/`MeterListener` test.

#### T01.08.01 — Options conventions

- Status: done
- Estimate: S
- Depends on: T01.01.02
- Spec: IR-ARC-005, IR-ARC-009
- Files: src/PowerSharp.Primitives/Options/OptionsBase.cs, src/PowerSharp/LoadOptions.cs, src/PowerSharp/SaveOptions.cs, src/PowerSharp/CreateOptions.cs
- Done when: `TimeProvider` (default `TimeProvider.System`) and `IdSeed` are composed into `LoadOptions`/`SaveOptions`/`CreateOptions`, with the `CancellationToken` passed separately; `Validate()` throws `ArgumentException` with the property name; `SaveOptions.UpdateModifiedTime` defaults to false. The shared components `DiagnosticsOptions`, `BlobStoreOptions` and `FontOptions` are composed by the tasks that create them (T05.01.04, T01.07.02, T12.02.01), so this task does not wait on them.
- Tests: tests/PowerSharp.Tests/Options/OptionsTests.cs (validation, `with` copies, defaults).

#### T01.08.02 — Exception hierarchy

- Status: done
- Estimate: XS
- Depends on: T01.01.02
- Spec: IR-ARC-006
- Files: src/PowerSharp.Primitives/Errors/*.cs
- Done when: The exception types from spec 01 §10 exist with the documented properties (part name and offset for corrupt documents, limit name and value for resource limits) and serialization-free design.
- Tests: tests/PowerSharp.Primitives.Tests/Errors/ExceptionTests.cs.

#### T01.08.03 — ActivitySource and Meter

- Status: done
- Estimate: S
- Depends on: T01.01.02
- Spec: FR-ARC-085
- Files: src/PowerSharp.Primitives/Diagnostics/PowerSharpTelemetry.cs
- Done when: A shared `ActivitySource("PowerSharp")` and `Meter("PowerSharp")` exist with helper methods for the spans and instruments listed in spec 01 §11 and stable tag names; no overhead when no listener is attached.
- Tests: Test with `ActivityListener` and `MeterListener` capturing a span and a counter.

### S01.09 — Format interfaces and entry points

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S01.08
- Spec: IR-ARC-007, IR-ARC-008
- Story: As a format implementer, I want stable reader, writer and exporter interfaces, so that formats plug in without touching the entry points.
- Acceptance criteria:
  1. `Presentation.Create()` works; `Load`/`Save` route to the reader or writer for the detected or requested format.
  2. Unknown formats raise `UnsupportedFormatException`.
  3. Layout services are optional on `SaveOptions`.

#### T01.09.01 — Reader, writer and exporter interfaces

- Status: done
- Estimate: S
- Depends on: T01.08.01
- Spec: IR-ARC-007
- Files: src/PowerSharp/Formats/IPresentationReader.cs, src/PowerSharp/Formats/IPresentationWriter.cs, src/PowerSharp/Formats/DocumentFormat.cs, src/PowerSharp.Rendering/Export/IPageExporter.cs
- Done when: Interfaces exist as in spec 01 §5 with `[EditorBrowsable(Advanced)]`; `DocumentFormat` lists the native formats from spec 00 §5 with an `Unknown` member.
- Tests: Compile-only plus a fake reader/writer used by T01.09.02 tests.

#### T01.09.02 — Presentation entry points

- Status: done
- Estimate: M
- Depends on: T01.09.01, T01.04.01
- Spec: IR-ARC-007
- Files: src/PowerSharp/Presentation.cs, src/PowerSharp/Formats/FormatTable.cs
- Done when: `Create`, `Load` (path, stream, async), `Save` (path by extension, stream with format), `Inspect` and `Dispose`/`DisposeAsync` exist; the internal `FormatTable` is a static array of built-in readers/writers (no reflection); stubs throw `FeatureNotSupportedException` until E21 registers PPTX.
- Tests: tests/PowerSharp.Tests/PresentationEntryPointTests.cs with the fake reader/writer.

#### T01.09.03 — Save-time layout service interfaces

- Status: done
- Estimate: S
- Depends on: T01.09.01
- Spec: IR-ARC-008
- Files: src/PowerSharp/Formats/LayoutServices.cs
- Done when: `LayoutServices` exists on `SaveOptions.Layout` with one nullable property per save-time service of spec 01 §3.2 (`ITextFitService`, `ISmartArtLayoutService`, `IChartSnapshotService`, `IMathSnapshotService`, `IThumbnailService`, `IFontEmbeddingService`, `IImageProcessingService`); this task gives `ITextFitService` its members and declares the other interfaces empty, and the owning epics add their members as their chapters sketch them (E12 font embedding, E14 image processing, E17 per 17 §3.3, E18 per 18 §3.10, E19 math snapshots, E24 thumbnails), recording each addition in `PublicAPI.Unshipped.txt`; writers query for a service and get `null` when it is absent.
- Tests: Unit test that a writer stub records "stale" when a service is absent and calls it when present; a reflection test checks that `LayoutServices` has a property for every interface listed in spec 01 §3.2.
