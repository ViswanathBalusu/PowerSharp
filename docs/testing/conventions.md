# Test conventions

Rules for every test in the repository. They implement spec 36 section 4.1 (FR-TST-001 to FR-TST-012) and are enforced by the build, by analyzers or by review as noted. The shared helpers are in `tests/PowerSharp.TestUtilities` (namespace `PowerSharp.Testing`); the settings every test project inherits are in `tests/Directory.Build.props` and `tests/testconfig.json`.

## Projects

| Kind | Where | Notes |
|---|---|---|
| Unit tests of one assembly | `tests/<Assembly>.Tests` | `<Project Sdk="MSTest.Sdk">` with no version (it is pinned in `global.json`), Microsoft.Testing.Platform (FR-TST-001, ADR-0004) |
| Cross-assembly, corpus, agent tests | `tests/PowerSharp.Integration.Tests`, `PowerSharp.Conformance`, `PowerSharp.Agent.Scenarios`, `PowerSharp.Agent.Tests` | see spec 36 section 3.1 (FR-TST-002) |
| Visual and parity tests | the test project of the assembly that draws, with the harnesses of `PowerSharp.TestUtilities` (`Visual`) and `PowerSharp.Graphics.Testing` (`Parity`) | categories `Visual` and `Parity` |
| Fuzz targets | `fuzz/PowerSharp.Fuzz` | |
| Shared helpers | `tests/PowerSharp.TestUtilities` | an MSTest.Sdk class library with `IsTestApplication=false`; references only the BCL and MSTest (FR-TST-025) |

A new test project needs a `.csproj` with the SDK line and a `RootNamespace`, a `ProjectReference` to the assembly under test (and to `PowerSharp.TestUtilities` when it uses the helpers), a committed `packages.lock.json`, and an entry in `PowerSharp.slnx`. It does not set `TargetFramework`, `Nullable`, analyzers or `InvariantGlobalization`; those come from the repository.

Packages: only those of the test list in spec 02 section 2.2, referenced without `Version` (central package management). The test utilities add none.

## Naming

- Test class: `<Subject>Tests`, one `[TestClass]` per subject, `sealed`, in the namespace `<RootNamespace>` of the project, in a file of the same name (FR-TST-004).
- Test method: `Method_Condition_Expectation`, for example `Dispose_FileStillOpenOnUnix_DeletesTheDirectory`. `Method` is the member or scenario under test, `Condition` the input or state, `Expectation` the observable result. The underscore rule CA1707 is off for tests.
- Data-driven tests use `[DataRow]` (with `DisplayName` when the arguments do not read well) or `[DynamicData]` with a display-name method. Never `[DataRow]` with an unreadable `object[]` blob; never loops over cases inside one test method, because the first failure hides the rest.
- Test files that belong to one chapter group are named after the type, for example `TestRandomTests.cs`; helper types used by one test class stay in that file.

## Categories

Every test class (or method) carries one of the `TestCategory` values of spec 36 section 3.1. Use the constants, never the strings:

```csharp
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class WidgetTests { ... }
```

| Constant | Use for | Runs |
|---|---|---|
| `Unit` | tests of one assembly | every PR |
| `Integration` | cross-assembly tests | every PR |
| `RoundTrip`, `Schema` | corpus round trips and schema validation | fast subset per PR, all nightly |
| `Visual`, `Parity` | rendering regression and managed/native parity | nightly |
| `Determinism` | byte-identical output, also across runtime identifiers | nightly |
| `Fuzz` | fuzz targets and their regression inputs | smoke per PR, campaign nightly |
| `External` | cross-checks with external tools in containers | nightly |
| `ReferenceRunner` | Windows reference renders | on demand and nightly |
| `Agent` | agent scenarios | every PR (operation level), nightly above |
| `Slow` | any test that may take longer than 10 seconds | nightly |

CI selects suites by category (FR-TST-003). `TestCategories.All` lists the values for tooling.

### Portable tests

The nightly workflow runs some projects on `linux-arm` under QEMU as well (FR-PLT-016). Such a project sets `<PowerSharpPortableTests>true</PowerSharpPortableTests>`, and `tests/Directory.Build.props` gives the whole assembly the second category `Portable`. Set it when the tests need no native asset and no corpus and do not start `dotnet`: the container has the built assemblies, but emulation takes 10 to 20 times as long, so each test has 4 minutes there (`tests/testconfig.emulated.json`). Tests with the category `Slow` are left out.

```bash
dotnet test --project tests/PowerSharp.Packaging.Tests -c Release -- --filter "TestCategory=Portable&TestCategory!=Slow"
```

## Timeouts

Every test has 10 seconds (FR-TST-007): `tests/testconfig.json` sets `mstest:timeout:test` to 10000 ms for every test project and a test that runs longer fails with `timed out after 10000ms`. MSTest cannot read a category, so a test that may take longer is marked twice, with the category (CI selection) and with its own limit (`TestTimeouts.Slow`, 4 minutes):

```csharp
[TestMethod]
[TestCategory(TestCategories.Slow)]
[Timeout(TestTimeouts.Slow)]
public void Convert_LargeCorpusFile_Finishes() { ... }
```

A `Slow` test without `[Timeout]` is still held to 10 seconds. Do not raise the default for a project; split the test or mark it `Slow`. Setup methods (`[TestInitialize]`, `[ClassInitialize]`) are not covered by this default.

## Requirements

A test that verifies a requirement names it (FR-TST-012):

```csharp
[TestMethod]
[Requirement("FR-TST-006")]
public void Create_SeedOverride_ReplaysTheSequenceOfThatSeed() { ... }
```

`[Requirement]` can be repeated and can sit on a class when every method verifies the same requirement. The constructor rejects anything that is not `KIND-AREA-NNN` with KIND one of `FR`, `NFR`, `IR`, `SR`, `RR`, `TR`. The ID is also exported as the test property `Requirement` in TRX reports. Cite the requirement the test proves, not the one of the area it merely touches.

## Determinism and isolation

Tests are deterministic, independent of each other, and independent of the machine (FR-TST-005):

- **No wall clock.** Use `TestClock` (T36.01.02) and pass it as a `TimeProvider`. `DateTime.Now`, `DateTime.UtcNow` and `Thread.Sleep` as synchronization are not allowed; wait on events or tasks with a timeout.
- **No network, user profile, system fonts or current directory.** Files go into a `TestTempDirectory`; fonts come from the bundled test fonts.
- **Random input comes from `TestRandom`** (FR-TST-006). `TestRandom.Create()` prints `POWERSHARP_TEST_SEED=<n>` to the test output, which MSTest keeps with the failing test. Replay it:

  ```powershell
  $env:POWERSHARP_TEST_SEED = "1234567890"
  dotnet test --project tests/PowerSharp.Text.Tests
  ```

  With the variable set, every `Create` call uses that base seed; the test name is mixed in so two tests still draw different sequences. With it unset, each call draws a fresh seed, so runs keep exploring. Never use `new Random()`, `Random.Shared` or `Guid.NewGuid()` for test data.
- **Temporary files** use `TestTempDirectory` in a `using`; it deletes the tree on dispose (on Windows an open file is reported as an `IOException` instead of leaking). Do not write beside the test assembly.
- **Culture.** Test projects run with `InvariantGlobalization` on (FR-TST-008), which proves that the library does not read the machine culture. The culture matrix of chapter 04 also runs with it off: build and run the same projects in the `InvariantGlobalizationOff` configuration (`dotnet test --project tests/PowerSharp.Text.Tests -c InvariantGlobalizationOff`; for a whole solution, which has no such configuration, use `-p:InvariantGlobalizationOff=true`; output goes to `bin/InvariantGlobalizationOff`). A test that needs culture data starts with `TestGlobalization.RequireCultureData()` (it is inconclusive in the invariant run) and says so in its class comment; `TestGlobalization.IsInvariant` tells which mode runs. The ICU libraries must be installed on Linux for the off configuration. The culture matrix of the codecs (`tests/PowerSharp.Primitives.Tests/Values/CultureMatrixTests.cs`, T04.06.05) needs no switch: `tests/PowerSharp.Primitives.Tests` runs it with `InvariantGlobalization` on (invariant culture) and `tests/PowerSharp.Primitives.Tests.InvariantOff` compiles the same files and always runs with it off (tr-TR, ar-SA, fa-IR, de-DE, hi-IN and invariant), so a plain `dotnet test PowerSharp.slnx`, and with it CI on every Tier 1 RID, covers both modes against one golden text. Never change `CultureInfo.CurrentCulture` without restoring it, and never in a parallel class.
- **Environment variables and other process-wide state** (current directory, `Console` redirection, static caches) make the class `[DoNotParallelize]` and are restored in `finally`.

## Parallelism

Tests run in parallel at class level (FR-TST-009): different classes run at the same time, the methods of one class run one after another. `tests/testconfig.json` requests this for every test project (`mstest:parallelism`, scope `class`, workers = processor count); the build copies it next to the assembly as `<AssemblyName>.testconfig.json`. `tests/PowerSharp.TestUtilities.Tests/ParallelizationTests.cs` fails when the setting stops working.

Consequences for test code:

- Share nothing mutable between classes. Static fields are for immutable data and for `Lazy<T>` caches that are safe to build twice.
- A class that needs exclusive access to a process-wide resource carries `[DoNotParallelize]` with a comment that names the resource.
- A project that has a good reason for another scope writes an assembly-level `[assembly: Parallelize(...)]` (it takes precedence over the config file) and says why in a comment; a project with its own `testconfig.json` sets `PowerSharpTestConfig=false` and repeats the parallelism block.

## Access to internals

Tests reach library internals only through `InternalsVisibleTo` granted to the library's own test project (FR-TST-010). The root `Directory.Build.targets` grants it by convention to `<Assembly>.Tests` for every library and analyzer project, so a project file needs no entry; never grant it in a source file or to another assembly.

Prefer the public API; use the grant for helpers that exist only to be testable (an `internal` overload that takes the environment or a writer, as `TestRandom.Create(string?, string?, TextWriter)` does) and for exhaustive tests of internal algorithms. Do not make a member `public` for a test. Integration, conformance and visual projects have no grant: they test the public surface. The test utilities grant `PowerSharp.TestUtilities.Tests` only.

## Assertions

- Use the MSTest `Assert` class (`Assert.AreEqual`, `Assert.Throws<T>`, `Assert.Contains`, `Assert.IsEmpty`, `CollectionAssert`); do not add an assertion library.
- Give a message when the assertion alone does not explain a failure (`Assert.IsTrue(File.Exists(file), file)`).
- One behavior per test method; arrange, act and assert in that order, with a blank line between them.
- Exceptions are asserted with `Assert.Throws<T>` (exact type) and the message is checked for the facts a user needs (the offending value, the variable name), not for the full text.
- `Assert.Inconclusive` is for tests that cannot run on this platform or machine, with the reason; it is never a way to park a failing test.

## Running

```powershell
dotnet test --project tests/PowerSharp.TestUtilities.Tests            # one project
dotnet test --solution PowerSharp.slnx                                # everything
dotnet test --project tests/PowerSharp.TestUtilities.Tests -- --filter "TestCategory=Unit"
```

The `--filter` syntax is that of Microsoft.Testing.Platform for MSTest (`TestCategory=<value>`); CI uses it to select the suites of the table above.

## Reports and dumps

The Microsoft.Testing.Platform extensions for TRX reports, code coverage, crash dumps and hang dumps are enabled for every test project by `tests/Directory.Build.props` (FR-TST-011; MSTest.Sdk supplies the packages and their versions). `dotnet test` runs every project with these default arguments, which land in the `TestResults` folder of the working directory of the run (`--results-directory` changes it):

| Argument | Result |
|---|---|
| `--report-trx` | `<Assembly>_<tfm>_<arch>.trx` |
| `--crashdump` | `<Assembly>_<pid>_crash.dmp` when the test host crashes |
| `--hangdump --hangdump-timeout 5m` | `<Assembly>_<pid>_hang.dmp` when one test runs for 5 minutes, then the test host is stopped |

The hang timeout is per test, so it is also the upper bound of a `Slow` test. `-p:PowerSharpHangDumpTimeout=30s` changes it for a run. Code coverage costs time and is added in CI (`CI=true`) or with `-p:PowerSharpCoverage=true`: Cobertura XML next to them (FR-TST-440). Arguments after `--` are appended. Running the test executable directly applies none of the defaults; pass `--report-trx`, `--coverage`, `--crashdump` or `--hangdump` yourself (`--help` lists them).
