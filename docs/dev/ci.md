# Continuous integration

The workflows are in `.github/workflows/`. Each file says at its top what its jobs do. [Spec 02 section 8](../spec/02-platform-build-packaging.md#8-continuous-integration) has the requirements.

Every job calls `tools/Build/Build.cs` ([building.md](building.md)), so each job can be reproduced locally with the same command.

## Workflows

| Workflow | When | What | Reproduce with |
|---|---|---|---|
| `ci` | Pull requests, pushes to `main`, weekly without the package cache | `format`, `build` (and the samples), `test`, `layering`, `public-api`, `aot-smoke`, `spec`, `generated`, `dependency-audit` | `Build.cs format`, `build`, `test`, `layering`, `aot`, `spec`, `audit`; the other steps are single commands in `ci.yml` |
| `web` | Pull requests, pushes to `main`, nightly | The web app: checks, unit tests, end-to-end tests in three browsers, protocol clients | The `npm` scripts of `apps/web` |
| `docs` | Pull requests, pushes to `main` | The XML documentation gate with the guides of each feature area, one page per code, and the C# blocks of the guides compiled | `dotnet run --project tools/DocChecks -c Release -- xml-docs`, `code-pages` and `snippets`, then `dotnet build artifacts/docs/snippets` |
| `native` | Changes under `native/`, nightly | The Rust core: lints, tests, reproducible builds, parity with the managed renderer, [sanitizers and Miri](../../native/docs/sanitizers.md), licenses | `cargo xtask test` in `native/`, `powersharp-eng native-double-build` |
| `nightly` | Nightly | Tier 2 systems, short fuzzing runs, veraPDF, benchmarks, dashboard | `Build.cs test` and `aot` on the system |
| `perf-nightly` | Nightly, once the reference computer R1 exists | The benchmarks of the harness on R1 | [r1-runbook.md](../perf/r1-runbook.md) |
| `fuzz-nightly` | Nightly | The fuzzing campaign | [fuzzing.md](../testing/fuzzing.md) |
| `culture-matrix`, `weekly` | Schedule | Cultures; browser, time zone and determinism runs | The commands in the files |

A merge needs the aggregate checks `ci-success` and `web-success`.

## Parts of the test run

One runner needs too long for all test projects, so the `test` jobs run them in parts, each on a runner of its own. A part is a solution filter `eng/test-parts/<part>.slnf`. Every test project of the solution is in exactly one of them; `TestPartsTests` fails when a new one is missing. Run a part with:

```bash
dotnet run tools/Build/Build.cs -- test --part core
```

## Why a run failed

Logs and artifacts need a sign-in on GitHub; annotations do not. So the failed tests of a leg are annotations (`powersharp-eng summarize-trx --annotate`), and the steps run their command through `eng/ci/annotate.sh`, which repeats the error lines of a failed command as an annotation. Read them with:

```bash
curl https://api.github.com/repos/<owner>/<repository>/check-runs/<job id>/annotations
```

The steps of the fuzzing jobs do not do this, because a finding is private until it is fixed.

## Artifacts and retention

- `ci` publishes test results (TRX), Cobertura coverage and crash or hang dumps as artifacts, and a run summary that lists the failed tests (FR-PLT-053). The `build` job uploads the binlog at `artifacts/logs/build.binlog`. The `aot-smoke` job uploads the binary size of each RID.
- `retention-days` of each upload step says how long an artifact is kept.

## Failure issues

- A failing `ci` run blocks the merge. No issue is opened.
- A failing scheduled job (`nightly`, `weekly`, `scorecard`) opens or updates **one issue per job**, with the run link and the first failure. The issue closes automatically when the job passes again (FR-PLT-055).
- A lower Scorecard score than the previous run opens an issue (FR-PLT-057).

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
