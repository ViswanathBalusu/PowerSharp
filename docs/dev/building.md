# Building PowerSharp

This guide covers the local build. CI runs the same steps through `tools/Build/Build.cs`, so a local run and a CI job use the same commands ([ci.md](ci.md), FR-PLT-028). Run every command from the repository root.

## Prerequisites

- **.NET SDK 11.0.101.** `global.json` pins the SDK with `rollForward: latestFeature` and prereleases off. The projects target `net10.0` (D-112), so the output runs on the .NET 10 runtime. Check with `dotnet --version`.
- **Optional workloads.** Only the Tier 3 smoke scenarios need the .NET workloads for the Android, Apple (iOS, tvOS, Mac Catalyst) and WASM hosts. The normal build and tests do not. List the IDs with `dotnet workload search` and install with `dotnet workload install <id>`.
- **NativeAOT toolchain.** The `aot` and `smoke` commands publish with NativeAOT, which needs its platform C/C++ linker. On Windows, install the Visual Studio C++ build tools. `Build.cs` adds the Visual Studio Installer folder (for `vswhere.exe`) to `PATH` when the linker needs it.
- **Rust toolchain for `native/`.** The `native/` folder does not exist yet, so nothing needs Rust today. When it lands, its `rust-toolchain.toml` pins the toolchain ([spec 02 section 6](../spec/02-platform-build-packaging.md#6-native-rust-build)).

## The build entry point

```text
dotnet run tools/Build/Build.cs -- <command> [--rid <rid>] [--configuration <c>] [--part <part>] [--coverage] [--ci] [--dry-run]
```

Help: `dotnet run tools/Build/Build.cs -- help`.

| Command | Steps, in order |
|---|---|
| `restore` | `dotnet restore PowerSharp.slnx` (locked with `--ci`) |
| `format` | restore, `dotnet format PowerSharp.slnx --verify-no-changes`, `check-sources` (unsafe code and OS branches), `lint-workflows` (permissions and pinned actions of `.github/workflows`) |
| `build` | restore, `dotnet build PowerSharp.slnx`, binlog at `artifacts/logs/build.binlog` |
| `test` | restore, build, run every test project (TRX, crash and hang dumps, coverage with `--coverage`). With `--ci` the run goes through `powersharp-flaky` (failed tests run once more; results in `artifacts/test-results`) |
| `layering` | restore, build, run `tests/PowerSharp.Architecture.Tests` |
| `spec` | validate `docs/spec` and `docs/backlog` (`powersharp-spec spec validate` and `backlog validate`) |
| `audit` | restore, audit the runtime dependency closure against the allow-list |
| `pack` | restore, build, pack into `artifacts/packages` |
| `aot` (alias `smoke`) | restore, publish `tests/PowerSharp.Aot.Smoke` for `--rid`, run it |
| `all` | format, spec, build, test, audit, pack and the AOT smoke app: everything CI runs |

Known vulnerabilities fail the restore itself (NuGet audit). CI also runs `dotnet list PowerSharp.slnx package --vulnerable --include-transitive --format json` and `powersharp-eng audit-vulnerabilities <report>`, which fails on a high or critical one that `eng/vulnerability-allowlist.json` does not accept.

Options:

| Option | Meaning |
|---|---|
| `--rid <rid>` | Runtime identifier of the AOT smoke app. Default: this machine, for example `win-x64` or `linux-x64`. |
| `--configuration <c>`, `-c <c>` | Build configuration. Default `Release`. |
| `--part <part>` | Run only one part of the test projects in the `test` step: `conformance`, `core`, `export`, `rendering` or `tools` ([ci.md](ci.md#parts-of-the-test-run)). Default: all. |
| `--coverage` | Collect Cobertura coverage in the `test` step. Always on with `--ci`. |
| `--ci` | Run as CI does: locked restore and `CI=true`. Also on when `CI=true` is set. |
| `--dry-run` | Print the plan (commands, environment, expected output) and run nothing. |

Exit codes: `0` success, `2` usage error, otherwise the exit code of the first failing step (`1` when the step has none).

### Examples

```bash
dotnet run tools/Build/Build.cs -- format
dotnet run tools/Build/Build.cs -- test --coverage
dotnet run tools/Build/Build.cs -- aot --rid linux-x64
dotnet run tools/Build/Build.cs -- all --ci --dry-run   # print the plan of the full CI run
```

## Running tests

```bash
dotnet test PowerSharp.slnx                                  # every test project
dotnet test --project tests/PowerSharp.Text.Tests -c Release # one project
dotnet test --project tests/PowerSharp.Text.Tests -c Release -- --filter "TestCategory=Unit"
dotnet test --project tests/PowerSharp.Text.Tests -c Release -p:PowerSharpCoverage=true  # Cobertura output
dotnet test PowerSharp.slnx -p:InvariantGlobalizationOff=true                           # culture matrix
```

The `--filter` argument goes after `--` and uses the Microsoft.Testing.Platform syntax. The category form above is the one the repository documents ([testing/README.md](../testing/README.md)). Filtering by a single test name uses the same option; check the syntax against that guide before you rely on it.

## Publishing the AOT smoke app

`aot` restores, publishes and runs the app for one RID:

```bash
dotnet run tools/Build/Build.cs -- aot --rid linux-x64
```

The published app goes to `artifacts/aot/<rid>/`. The run succeeds only when the output contains the line `SMOKE DONE PASS`. To publish by hand:

```bash
dotnet restore tests/PowerSharp.Aot.Smoke -r linux-x64
dotnet publish tests/PowerSharp.Aot.Smoke -c Release -r linux-x64 --no-restore -o artifacts/aot/linux-x64
```

NativeAOT links for the machine it runs on. A `--rid` for another OS or architecture links only when that toolchain is installed; `Build.cs` prints a note when the RID is not the host's.

## Running the samples

Every sample is a project at `samples/<Area>/<Name>/<Name>.csproj` with a `Program.cs` and a transcript, `<Name>.expected.txt`, next to it: the exact standard output of the sample. `run-samples` discovers every `samples/**/*.csproj`, runs it and compares its standard output with the transcript:

```bash
dotnet run --project tools/PowerSharp.Eng -c Release -- run-samples                 # build each sample, then run it
dotnet run --project tools/PowerSharp.Eng -c Release -- run-samples --no-build      # run what the solution build produced (as CI does)
```

Options: `--configuration <c>` (default `Release`), `--no-build` (`dotnet run --no-build`; without it each sample is built first, with `dotnet build`), `--samples <dir>` (default `samples/`), `--timeout <seconds>` (per build or run, default 300).

- A sample runs with its project folder as the working directory, without a launch profile and without standard input. Only standard output is compared; standard error is shown only when the sample fails.
- Line endings (`\r\n`, `\r`) and whitespace at the end of the whole text do not count. Everything else does, including spaces at the end of a line.
- The first difference is printed as a unified-style hunk: the two file labels, a `@@ line N` line, up to three lines of context, then the expected line (`-`) and the actual line (`+`).
- The run exits with `1` when a sample differs, exits with a code other than `0`, fails to build, runs out of time or has no `<Name>.expected.txt`, and with `2` for a usage error. It always runs the remaining samples.
- To change a transcript after you changed a sample on purpose, run the sample (`dotnet run --project samples/<Area>/<Name> -c Release`), check the output and save it as `<Name>.expected.txt`. Output that contains a date, a path, a random value or a machine name does not belong in a sample.

The `build` job of CI runs `run-samples --no-build` after the solution build. The chart samples are also published with NativeAOT in the `aot-smoke` job (`dotnet publish -c Release -r <rid> -p:PowerSharpSampleAot=true`).

A guide under `docs/guides` may hold only C# that compiles: `powersharp-doc-checks snippets` writes its blocks into a project that the `docs` job builds. A hidden `<!-- snippet-context ... -->` comment of the guide declares what the blocks assume, and `<!-- snippet: fragment -->` on the line before a block leaves it out.

## Packing locally

```bash
dotnet run tools/Build/Build.cs -- pack
```

The packages land in `artifacts/packages`. The `pack` step builds first, so it needs no separate `build`.

## Workflow lint rules

`lint-workflows` (the `format` step) checks every file of `.github/workflows` line by line, without a YAML library. A finding is `file:line: CODE: message`.

| Code | Rule |
|---|---|
| `WF001`, `WF002` | The file has a top-level `permissions:` block, and it is exactly `contents: read`. |
| `WF003`, `WF004` | A job names its scopes (no `read-all` or `write-all`), and a scope raised to `write` has a comment that says why. |
| `WF010`, `WF011` | A non-local `uses:` is pinned to a 40-character commit SHA (a Docker image to `@sha256:`), with a `# vX.Y.Z` comment. |
| `WF020` | A `pull_request_target` workflow does not check out the pull request code. |
| `WF030` | A job that fetches hostile corpus files or fuzz findings must not have the `secrets` context (FR-TST-500). |
| `WF031` | A job that fetches them must run without network access (FR-TST-500). |
| `WF032` | Hostile corpus files and fuzz findings are never published to a public place (FR-TST-500, FR-TST-483). |
| `WF033` | They are never staged or committed with `git add` or `git commit` (FR-TST-500, FR-TST-040). |

### Hostile corpus files and fuzz findings (WF030 to WF033)

Hostile corpus files (the `hostile` source group) and fuzz findings live only in the private artifact store. A workflow may fetch them only in a job that has no network access and no secrets, and may never publish them. The rules are syntactic: they read the commands and `with:` inputs of the steps and do not look inside an image or a program.

- **Fetching hostile files** is any of:
  - a `powersharp-corpus` (or `tools/corpus`) `fetch` command that names `hostile` anywhere in its arguments (`--group hostile`, `--subset hostile-smoke`, a tag query with `hostile`). A negation (`not hostile`, `--exclude-group hostile`) does not count;
  - a `fetch` with no selection option (`--group`, `--subset`, `--tag`, `--query`, `--filter`, `--only`), because it downloads every manifest entry, the `hostile` group included. Today `fetch` has no selection option, so a workflow that needs only the M1 files has to wait for `--subset`;
  - an `actions/download-artifact` step, or a `gh run download` or `gh release download` command, whose name or pattern is `hostile`, `fuzz-findings` (also `fuzz/findings`, `fuzz_findings`) or `minimized.bin` (SR-TST-006).

  A fetch with another tool (`curl`, `azcopy`) is not recognised, so it is not an allowed way to get these files.
- **No network** means one of:
  - the job has a `container:` whose `options` end with `--network none` (`--net none` and `--network=none` also count). Every step then runs in it;
  - the command that fetches is a `docker run` (also `docker container run`, `podman run`, `nerdctl run`) whose last `--network` option is `none`. Then every other command of the job must be such a `docker run` too, or an inert shell command (`echo`, `printf`, `mkdir`, `cd`, `pwd`, `ls`, `test`, `[`, `true`, `false`, `exit`, `set`, `export`, `unset`). Actions that the runner runs (`actions/checkout`) are fine.

  Without network, the store has to be a directory that the container mounts read-only: `docker run --network none -v "$STORE:/store:ro" ... fetch --store /store --group hostile`. An `actions/download-artifact` of findings is only accepted in a job with the `container:` form, because the action itself needs the network; fuzz findings do not belong in GitHub artifacts, which every reader of a public repository can download.
- **No secrets** means that no line of the job, and no line outside `jobs:` (a top-level `env:`), has `${{ secrets.NAME }}` (also `secrets[...]`, `toJSON(secrets)`) or `${{ github.token }}` in an expression, and that the job has no `secrets:` key.
- **Public** (`WF032`) is an `actions/upload-artifact` or `softprops/action-gh-release` step, or a `gh issue`, `gh pr`, `gh release` or `gh gist` command, that names hostile content in `name`, `path`, `files` or its arguments: `hostile`, `fuzz-findings`, `minimized.bin`, or `corpus/.cache` (the cache holds every fetched file). Reports refer to such files by corpus ID only.
- The repository tests also check that nothing under `corpus/` except manifests, subset lists and the corpus tool files is committed, and that `.gitignore` ignores `corpus/.cache/` and `fuzz/findings/`. A fixed finding becomes a minimized regression input under `fuzz/regressions/<target>/` (FR-TST-215); a finding that is not fixed yet, and every hostile file, stays private (FR-TST-503).

## Troubleshooting

- **Locked restore fails (NU1004, or a lock-file mismatch under `--ci`).** CI restores with `--locked-mode`. The error means a project's package references changed and `packages.lock.json` did not. Restore without the lock to update it, then commit the lock file change:
  ```bash
  dotnet restore PowerSharp.slnx --force-evaluate
  ```
  Do not turn off locked mode in CI. Do not pass `--ci` locally unless you want the CI behaviour.
- **`format` fails.** `dotnet format --verify-no-changes` reports the files it would change. Apply the fixes, then review the diff:
  ```bash
  dotnet format PowerSharp.slnx --no-restore
  ```
- **`format` fails in `check-sources`.** Every `unsafe` block needs a `// SAFETY:` comment that states its bounds argument. OS-branch APIs are allowed only in the files listed in `eng/source-policy.json`.
- **`CS0246` for `Span<>` or `ReadOnlySpan<>`.** Library projects turn off implicit usings. Add the `using System;` directive to the file.
- **`aot` fails with "the output has no line 'SMOKE DONE PASS'".** The app started but did not finish. Run `artifacts/aot/<rid>/PowerSharp.Aot.Smoke` by hand and read its output.
- **A build failure needs analysis.** Open `artifacts/logs/build.binlog` with the MSBuild Structured Log Viewer.
