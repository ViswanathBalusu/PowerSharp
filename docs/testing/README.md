# Testing guide

This guide is the entry point for writing and running tests in PowerSharp. The detailed rules (naming, assertions, determinism, parallelism) are in [conventions.md](conventions.md); the strategy and requirements are in [spec 36](../spec/36-testing-conformance.md). Read this page first, then the convention that applies to what you are writing.

## Projects

Every library has a unit test project `tests/<Assembly>.Tests` on MSTest.Sdk, run by Microsoft.Testing.Platform (FR-TST-001). Examples that exist today: `tests/PowerSharp.Text.Tests`, `tests/PowerSharp.Imaging.Tests`, `tests/PowerSharp.Agents.Tests`.

Other kinds:

| Project | Purpose | Status |
|---|---|---|
| `tests/PowerSharp.Integration.Tests` | cross-assembly tests | exists |
| `tests/PowerSharp.TestUtilities` | shared helpers (namespace `PowerSharp.Testing`); a library, not a test runner | exists |
| `tests/PowerSharp.TestUtilities.Tests` | tests of the helpers | exists |
| `tests/PowerSharp.Aot.Smoke`, `tests/PowerSharp.Smoke.*` | NativeAOT and platform smoke apps | exist (smoke kind, not packed) |
| `tests/PowerSharp.Conformance` | corpus-driven tests | exists |
| `tests/PowerSharp.Graphics.Testing` | the scene library, the reference materializer and the parity harness | exists |
| `tests/PowerSharp.Agent.Scenarios` | JSON scripts of agent work against decks, without a model ([format](../../tests/PowerSharp.Agent.Scenarios/ScenarioFormat.md)) | exists |
| `tests/PowerSharp.Agent.Tests` | agent task suite: goals with scripts and checks ([format](../../tests/PowerSharp.Agent.Tests/Scenarios/ScenarioFormat.md)) | the format exists |
| `fuzz/PowerSharp.Fuzz` | fuzz targets ([guide](fuzzing.md)) | exists |

Guides of the harnesses: [round trips](round-trip.md), [visual tests](visual.md) and [their triage](visual-triage.md), [fuzzing](fuzzing.md) and the triage of [scene](fuzz-triage-scene.md) and [raster](raster-fuzzing.md) findings.

Shared settings live in [tests/Directory.Build.props](../../tests/Directory.Build.props). A test project does not set its target framework, analyzers or `InvariantGlobalization`; it references packages without a version (central package management). New test projects need an entry in `PowerSharp.slnx`.

## Categories

Every test class or method carries one `TestCategory` from `TestCategories` (never a string literal):

| Category | Typical run |
|---|---|
| `Unit`, `Integration`, `Agent` | every pull request |
| `RoundTrip`, `Schema` | fast subset per pull request, full set nightly |
| `Visual`, `Parity`, `Determinism`, `External`, `ReferenceRunner`, `Slow` | nightly (`ReferenceRunner` also on demand) |
| `Fuzz` | smoke per pull request, campaign nightly |

The full table is in spec 36 section 3.1. CI selects suites by category (FR-TST-003), and locally you filter the same way:

```powershell
dotnet test --project tests/PowerSharp.TestUtilities.Tests -- --filter "TestCategory=Unit"
```

## Conventions at a glance

- Test classes are `sealed`, named `<Subject>Tests`, one per subject; methods are named `Method_Condition_Expectation`.
- Use `[DataRow]` or `[DynamicData]` with readable display names; do not loop over cases inside one test.
- Use MSTest `Assert`; one behavior per test.
- A test that verifies a requirement carries `[Requirement("FR-…")]` (FR-TST-012). The attribute can repeat and can sit on a class. The constructor rejects IDs that are not `KIND-AREA-NNN` with KIND one of `FR`, `NFR`, `IR`, `SR`, `RR`, `TR`, and the ID is exported as the TRX property `Requirement`.
- Each test has a 10-second limit (`tests/testconfig.json`, FR-TST-007). A test that may run longer is `Slow` and also carries `[Timeout(TestTimeouts.Slow)]` (4 minutes).
- Tests reach library internals only through `InternalsVisibleTo` for their own test project (FR-TST-010); prefer the public API.

Details and examples: [conventions.md](conventions.md).

## Determinism rules

Tests must be deterministic, isolated and independent of the machine (FR-TST-005, FR-TST-006, FR-TST-008):

- No wall clock: use `TestClock` as a `TimeProvider`. No `Thread.Sleep` for synchronization.
- No network, user profile, system fonts or current directory. Use `TestTempDirectory` for files and the bundled test fonts.
- Random data comes from `TestRandom.Create()`, never `new Random()`, `Random.Shared` or `Guid.NewGuid()`. The seed is printed as `POWERSHARP_TEST_SEED=<n>`; set that variable to replay a failure.
- Test projects run with `InvariantGlobalization` on. Culture-dependent tests call `TestGlobalization.RequireCultureData()` and also run in the `InvariantGlobalizationOff` configuration.
- Parallelism is per class (`tests/testconfig.json`). Classes that touch process-wide state (environment variables, `Console`, culture, static caches) are `[DoNotParallelize]` and restore state in `finally`.

## Test utilities

Namespace `PowerSharp.Testing`, project `tests/PowerSharp.TestUtilities` (spec 36 section 3.2):

| Type | Use |
|---|---|
| `TestCategories` | the category constants and `All` |
| `RequirementAttribute` | `[Requirement("FR-…")]`, see above |
| `TestClock` | a controllable `TimeProvider`: `Advance`, `SetUtcNow`, time zone, timers |
| `TestRandom` | seeded random source; `Create()` and `CreateWithSeed(int)` |
| `TestTempDirectory` | a temporary folder deleted on `Dispose` (use in `using`) |
| `TestStreams` | stream wrappers for failure cases: non-seekable, slow reads, failing after N bytes, length changes |
| `Diagnostics/RecordingDiagnosticsSink` | an `IDiagnosticsSink` that records and asserts exact codes (`AssertCodes`, `AssertCodesInAnyOrder`), counts (`AssertCount`), absence (`AssertNone(severity)`), severities, locations (`AssertLocation`, `AssertPart`) and template arguments; failures list everything recorded |
| `Diagnostics/StrictDiagnosticsScope` | strict mode: `using var strict = sink.Strict(allowedCodes)` fails the test at the end of the scope on an unexpected warning or error; `StrictDiagnosticsScope.Run` keeps the body's own exception |
| `RetainedMemory` | `Read()`: the bytes of all objects in use after a full collection, for memory budgets; not `GC.GetTotalMemory`, which counts objects twice on .NET 10 for macOS. Needs `[DoNotParallelize]` |
| `TestTimeouts` | `Default` (10 s) and `Slow` (4 min) for `[Timeout]` |
| `TestGlobalization` | `IsInvariant` and `RequireCultureData()` |
| `Conformance/SchemaAssert` | `SchemaAssert.Valid(stream)` fails with part, line, column and path when a written package is not valid against the ECMA-376 schemas; inconclusive until `dotnet run tools/suites/FetchSuites.cs` has fetched them (T36.05.04) |
| `Conformance/SchemaValidator` | the validation behind it, with findings instead of a failure and with other schemas or content types |
| `Imaging/ImageComparer`, `Ssim`, `PixelMetrics`, `Heatmap`, `TestPng` | comparison of two images by the metrics of spec 36 section 6.3; no other SSIM is needed in a test project |
| `Visual/VisualHarness` | pages against approved pictures, see [visual-triage.md](visual-triage.md) |
| `PowerSharp.Graphics.Testing`, `Parity/ParityHarness` | a display list drawn by two rasterizers, by the criteria of spec 03 section 7; names the first command that draws differently (T36.07) |
| `Builders/ZipBuilder` | builds ZIP containers with controlled entries, layout and corrupt parts |
| `Builders/CfbBuilder` | builds Compound File Binary (OLE2) containers with controlled sectors and headers, for PPT-style inputs |

Use the builders to make malformed or unusual container files instead of checking in binary fixtures.

## Running suites

Local, from the repository root:

```powershell
dotnet test PowerSharp.slnx                                   # everything
dotnet test --project tests/PowerSharp.Text.Tests -c Release  # one project
dotnet test --project tests/PowerSharp.Text.Tests -c Release -- --filter "TestCategory=Unit"
dotnet test --project tests/PowerSharp.Text.Tests -c Release -p:PowerSharpCoverage=true   # Cobertura output
dotnet test PowerSharp.slnx -p:InvariantGlobalizationOff=true # culture matrix (ICU or NLS data needed)
```

Each run writes TRX reports, crash dumps and hang dumps (5-minute hang timeout) to `TestResults`. Code coverage is added when `CI=true` or `-p:PowerSharpCoverage=true` is given (FR-TST-011, FR-TST-440). Running a test executable directly applies none of these defaults.

Backlog checks, which the test suites do not cover:

```powershell
dotnet run --project tools/PowerSharp.SpecTool -c Release -- backlog validate
```

The published schemas are not in the repository. Fetch them once, with hash checks, into `docs/standards/cache/suites`:

```powershell
dotnet run tools/suites/FetchSuites.cs
```

## CI

CI is not wired yet: no workflow file exists in the repository. When it is added, it will run the same steps as the commands above, through the build entry point `tools/Build/Build.cs`, selecting suites by category as in the table above.

## Related

- [conventions.md](conventions.md): the rules every test follows
- [spec 36](../spec/36-testing-conformance.md): strategy, harnesses and requirements
- [backlog E36](../backlog/E36-testing-conformance.md): the testing epic
