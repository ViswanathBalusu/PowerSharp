# Continuous integration

The workflows are in `.github/workflows/`. Each file says at its top what its jobs do. [Spec 02 section 8](../spec/02-platform-build-packaging.md#8-continuous-integration) has the requirements.

Every job calls `tools/Build/Build.cs` ([building.md](building.md)), so each job can be reproduced locally with the same command.

## Workflows

| Workflow | When | What | Reproduce with |
|---|---|---|---|
| `ci` | Pull requests, pushes to `main`, weekly without the package cache | `format`, `build` (and the samples), `test`, `layering`, `public-api`, `pack`, `aot-smoke`, `spec`, `generated`, `dependency-audit` | `Build.cs format`, `build`, `test`, `layering`, `package`, `aot`, `spec`, `audit`; the other steps are single commands in `ci.yml` |
| `perf-pr` | Pull requests | The speed gate: [quick benchmarks](../perf/methodology.md#the-gate-of-pull-requests) of the changed areas, before and after the change on the same runner | `bash eng/ci/perf-gate.sh` |
| `web` | Pull requests, pushes to `main`, nightly | The web app: checks, unit tests, end-to-end tests in three browsers, protocol clients | The `npm` scripts of `apps/web` |
| `docs` | Pull requests, pushes to `main` | The XML documentation gate with the guides of each feature area, one page per code, and the C# blocks of the guides compiled | `dotnet run --project tools/DocChecks -c Release -- xml-docs`, `code-pages` and `snippets`, then `dotnet build artifacts/docs/snippets` |
| `native` | Changes under `native/`, nightly | The Rust core: lints, tests, the library of each system and the package, reproducible builds, parity with the managed renderer, [sanitizers and Miri](../../native/docs/sanitizers.md), licenses. At night the fuzz targets, every week the tests on Android and iOS | `cargo xtask test`, `build` and `fuzz` in `native/` ([native.md](native.md)), `powersharp-eng native-double-build` |
| `nightly` | Nightly | Tier 2 systems, [linux-arm under QEMU](#platform-hosts-of-the-smoke-scenario), short fuzzing runs, veraPDF, benchmarks, the time of a clean build ([budgets](../../eng/build-budgets.json)), the [trend store](../perf/methodology.md#trend-store), dashboard | `Build.cs test` and `aot` on the system |
| `perf-nightly` | Called by `nightly`, once the reference computer R1 exists | The benchmarks of the harness on R1 | [r1-runbook.md](../perf/r1-runbook.md) |
| `fuzz-nightly` | Nightly | The fuzzing campaign | [fuzzing.md](../testing/fuzzing.md) |
| `culture-matrix`, `weekly` | Schedule | Cultures; [Tier 3 platforms](#platform-hosts-of-the-smoke-scenario), time zone and determinism runs | The commands in the files |

A merge needs the aggregate checks `ci-success` and `web-success`.

## Parts of the test run

One runner needs too long for all test projects, so the `test` jobs run them in parts, each on a runner of its own. A part is a solution filter `eng/test-parts/<part>.slnf`. Every test project of the solution is in exactly one of them; `TestPartsTests` fails when a new one is missing. Run a part with:

```bash
dotnet run tools/Build/Build.cs -- test --part core
```

A leg builds only its part and what that refers to; the jobs `build` and `layering` build the whole solution. A test that starts another program of the repository therefore needs a `ProjectReference` to it, with `ReferenceOutputAssembly="false"` when it does not use its types. Without one the program is not there.

No part should need more than about 20 minutes on Windows, the slowest system. The artifact `test-summary-<rid>-<part>` lists the slowest tests. Split a part that has grown: add the filter, its name in `BuildPlan.TestParts` and in the `part` list of `ci.yml` and `nightly.yml`; tests compare all of them.

GitHub has few arm64 Macs, and it cancels a job that gets none within about 50 minutes. So a push starts only three jobs on them: two of `test`, which run three parts one after the other, and one of `aot-smoke`, which does all its parts. They run everything that the legs of the other systems run. Give a new part to one of them in the `include` list of `ci.yml`.

## Why a run failed

Logs and artifacts need a sign-in on GitHub; annotations do not. So the failed tests of a leg are annotations (`powersharp-eng summarize-trx --annotate`), and the steps run their command through `eng/ci/annotate.sh`, which repeats the error lines of a failed command as an annotation. Read them with:

```bash
curl https://api.github.com/repos/<owner>/<repository>/check-runs/<job id>/annotations
```

The steps of the fuzzing jobs do not do this, because a finding is private until it is fixed.

## Artifacts and retention

- `ci` publishes test results (TRX), Cobertura coverage and crash or hang dumps as artifacts, and a run summary that lists the failed tests (FR-PLT-053). The `build` job uploads the binlog at `artifacts/logs/build.binlog`. The `aot-smoke` job uploads the sizes of its programs on each RID. The `pack` job uploads the packages and their SBOMs for 7 days.
- `retention-days` of each upload step says how long an artifact is kept.

## NativeAOT programs

`aot-smoke` has three parts on each Tier 1 RID. Each has a job of its own, except on the Mac, where one job does all three:

| Part | What | Reproduce with |
|---|---|---|
| `library` | `tests/PowerSharp.Aot.Smoke`, which uses every library | `dotnet run tools/Build/Build.cs -- aot` |
| `servers` | The agent server and `powersharp-mcp`, each started and asked by a client | The commands below, for `powersharp-mcp` |
| `pdf-size` | What the PDF export adds to the size of an app | `dotnet run tools/aot/PdfSize.cs` |

```bash
dotnet msbuild src/PowerSharp.Mcp.Tool -t:PublishMcpBinary -p:Configuration=Release
dotnet run --project tests/PowerSharp.Mcp.Smoke -c Release -- --binary artifacts/mcp-binaries/<rid>/powersharp-mcp
```

Without an argument `tests/PowerSharp.Mcp.Smoke` runs its unit tests: the client against a recorded conversation.

## Platform hosts of the smoke scenario

Every platform runs the steps of `tests/PowerSharp.Smoke.Scenarios` and prints one `SMOKE` line for each. `eng/ci/smoke-report.sh` copies the lines into the summary of the job and fails unless the log has `SMOKE DONE PASS`. Nothing here runs for pull requests: Macs are few and emulators are slow.

| Platform | Workflow, job | How |
|---|---|---|
| `linux-arm` | `nightly`, `test-arm` | The runner builds `tests/PowerSharp.Aot.Smoke` and the test projects with `PowerSharpPortableTests`; a container for 32-bit ARM runs them under QEMU |
| `linux-riscv64`, `linux-loongarch64` | `weekly`, `emulated` | Best effort: published with the runtime, run by `qemu-riscv64` and `qemu-loongarch64` |
| Android | `weekly`, `android` | `tests/PowerSharp.Smoke.Android`: an APK for each of the four ABIs, `eng/ci/android-smoke.sh` runs the one for x64 on an emulator |
| iOS, tvOS, Mac Catalyst | `weekly`, `apple` | `tests/PowerSharp.Smoke.Apple`: runs in a simulator of iOS and as an app of Mac Catalyst; the builds for devices are only built |
| Browser | `weekly`, `browser-wasm` | `tests/PowerSharp.Smoke.Browser` in headless Chromium |
| WASI | `weekly`, `wasi` | Best effort: `tests/PowerSharp.Smoke.Wasi` under wasmtime |

A best-effort job never fails the workflow; look at its summary. The Tier 3 hosts reference `tests/PowerSharp.Smoke.Scenarios.NoServer`, the scenario without the three libraries that need ASP.NET Core.

The hosts of Android, Apple and WASI need a workload, so they are not part of `PowerSharp.slnx`, and their lock files are not enforced. With the workload installed (`dotnet workload install android --skip-manifest-update`), build one with:

```bash
dotnet build tests/PowerSharp.Smoke.Android -c Release
dotnet build tests/PowerSharp.Smoke.Apple -c Release -p:SmokeRid=iossimulator-arm64
```

## Failure issues

- A failing `ci` run blocks the merge. No issue is opened.
- A failing scheduled job (`nightly`, `weekly`) opens **one issue per job**, `[nightly] test failing` with the label `ci-failure`. It has the run link, the legs that failed and the first error annotation. Each later failure adds a comment. The issue closes automatically when the job passes again (FR-PLT-055).
- The job `report-failures` at the end of the two workflows does this with `eng/ci/report-failures.sh`. It is the only one with that permission and runs only for the schedule. A new job must be in its `needs`; `ScheduledFailureWorkflowTests` checks that.
- A lower Scorecard score than the previous run opens an issue (FR-PLT-057).

## Flaky tests

`ci` and `nightly` run a failed test once more. A test that passes then is **flaky**: the run passes and reports it. Every night the workflow `nightly` applies the rules of [spec 36, section 6.8](../spec/36-testing-conformance.md#68-flaky-test-detection) to the last 20 runs of each test (one run for each system, of `ci` on `main` and of `nightly`):

| When | What happens |
|---|---|
| A test was flaky in 2 of its last 20 runs | The job `quarantine-proposal` opens an issue with the label `flaky-test`, and a pull request that adds the test to `tests/quarantine.json` |
| A test is in `tests/quarantine.json` | The test step of `ci` and `nightly` leaves it out and names it in its summary. The job `quarantined-tests` runs it on Linux, Windows and macOS; its failure is recorded and fails nothing |
| It passed 10 nights in a row on every system, or does not exist any more | The pull request takes it off the list |
| It is on the list for more than 14 days, or no system ran it | The job `quarantine` fails, which opens its failure issue |

GitHub starts no checks for a pull request of a workflow: close and reopen it to run them. The repository setting "Allow GitHub Actions to create and approve pull requests" has to be on. By hand: `dotnet run --project tools/flaky -- help`.

## Re-running and dispatching

- **Re-run a failed `ci` run:** use the re-run button on the run page in GitHub Actions. If the failure looks environmental, reproduce it locally first with the command in the table above.
- **Run a scheduled workflow by hand:** dispatch it from the Actions tab with `workflow_dispatch`.

## Local reproduction

Start with the command the failing job runs. The local run uses the same plan and settings:

```bash
dotnet run tools/Build/Build.cs -- format --ci
dotnet run tools/Build/Build.cs -- aot --rid linux-x64 --ci
```

`--ci` gives the locked restore and `CI=true` that CI uses. See [building.md](building.md) for every command and option.
