# Continuous integration

Status: no workflow file exists yet (`.github/workflows/` is absent). Only `ci` is being written now. The other workflows are **planned**, and this page describes them from [spec 02 section 8](../spec/02-platform-build-packaging.md#8-continuous-integration) and the E02 backlog so that the intent is recorded.

Every job calls `tools/Build/Build.cs` ([building.md](building.md)), so each job can be reproduced locally with the same command.

## Workflows

| Workflow | Status | Trigger | Jobs (job IDs) | Reproduce a job with |
|---|---|---|---|---|
| `ci` | Planned (M0) | Pull requests and pushes to `main`; a new run cancels a superseded run of the same branch (FR-PLT-051) | `format`, `build`, `test`, `layering`, `public-api`, `aot-smoke`, `spec` | `format`: `Build.cs format`. `build`: `Build.cs build`. `test`: `Build.cs test`, run on each matrix host (win-x64, linux-x64, linux-arm64, osx-arm64; the test step takes no `--rid`). `layering`: `Build.cs layering`. `aot-smoke`: `Build.cs aot --rid <rid> --ci`. `spec`: `Build.cs spec`. `public-api`: no `Build.cs` step yet. |
| `nightly` | Planned (M2) | Schedule (nightly) | Tier 2 tests, visual regression, conformance corpus, veraPDF, performance suite with trend storage, time-boxed fuzzing (FR-PLT-056) | Tier 2 tests: `Build.cs test` on the Tier 2 host. The other jobs have no `Build.cs` step yet. |
| `weekly` | Planned (M0) | Schedule | Tier 3 builds and smoke tests: Android, iOS, WASM, RISC-V | No `Build.cs` step yet. Tier 3 needs the workloads in [building.md](building.md). |
| `native` | Planned (M7) | Changes under `/native`, and nightly | Cargo build and test for every native RID, ABI conformance, parity with the managed backend, sanitizers (ASan and UBSan on Linux x64) | No `Build.cs` step yet. `native/` does not exist. |
| `release` | Planned (M7) | Tag | Pack, sign, validate, publish packages and the tool, publish docs | `Build.cs pack`, then the release steps (not yet defined). |
| `scorecard` | Planned (M3) | Weekly schedule | OpenSSF Scorecard; publishes its result (FR-PLT-057) | Not run locally. |

The `ci` workflow is the only one that gates merges. The required check is one aggregate check that branch protection requires (FR-PLT-051). Its name is set when `ci.yml` lands.

## Artifacts and retention

- `ci` publishes test results (TRX), Cobertura coverage and crash or hang dumps as artifacts, and a run summary that lists the failed tests (FR-PLT-053). The `build` job uploads the binlog at `artifacts/logs/build.binlog`. The `aot-smoke` job uploads the binary size of each RID.
- The retention period of each artifact is not set yet.

## Failure issues

- A failing `ci` run blocks the merge. No issue is opened.
- A failing scheduled job (`nightly`, `weekly`, `scorecard`) opens or updates **one issue per job**, with the run link and the first failure. The issue closes automatically when the job passes again (FR-PLT-055).
- A lower Scorecard score than the previous run opens an issue (FR-PLT-057).

## Re-running and dispatching

- **Re-run a failed `ci` run:** use the re-run button on the run page in GitHub Actions. If the failure looks environmental, reproduce it locally first with the command in the table above.
- **Run a scheduled workflow by hand:** once the workflows exist, dispatch them from the Actions tab with `workflow_dispatch`. Until then, run the same steps locally with `Build.cs`.

## Local reproduction

Start with the command the failing job runs. The local run uses the same plan and settings:

```bash
dotnet run tools/Build/Build.cs -- format --ci
dotnet run tools/Build/Build.cs -- aot --rid linux-x64 --ci
```

`--ci` gives the locked restore and `CI=true` that CI uses. See [building.md](building.md) for every command and option.
