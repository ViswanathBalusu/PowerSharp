# Building PowerSharp

This guide covers the local build. CI runs the same steps through `tools/Build/Build.cs`, so a local run and a CI job use the same commands ([ci.md](ci.md), FR-PLT-028). Run every command from the repository root.

## Prerequisites

- **.NET SDK 11.0.101.** `global.json` pins the SDK with `rollForward: latestFeature` and prereleases off. The projects target `net10.0` (D-112), so the output runs on the .NET 10 runtime. Check with `dotnet --version`.
- **Optional workloads.** Only the Tier 3 smoke scenarios need the .NET workloads for the Android, Apple (iOS, tvOS, Mac Catalyst) and WASM hosts. The normal build and tests do not. List the IDs with `dotnet workload search` and install with `dotnet workload install <id>`.
- **NativeAOT toolchain.** The `aot` and `smoke` commands publish with NativeAOT, which needs its platform C/C++ linker. On Windows, install the Visual Studio C++ build tools. `Build.cs` adds the Visual Studio Installer folder (for `vswhere.exe`) to `PATH` when the linker needs it.
- **Rust toolchain for `native/`.** The `native/` folder does not exist yet, so nothing needs Rust today. When it lands, its `rust-toolchain.toml` pins the toolchain ([spec 02 section 6](../spec/02-platform-build-packaging.md#6-native-rust-build)).

## The build entry point

```text
dotnet run tools/Build/Build.cs -- <command> [--rid <rid>] [--configuration <c>] [--coverage] [--ci] [--dry-run]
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

Options:

| Option | Meaning |
|---|---|
| `--rid <rid>` | Runtime identifier of the AOT smoke app. Default: this machine, for example `win-x64` or `linux-x64`. |
| `--configuration <c>`, `-c <c>` | Build configuration. Default `Release`. |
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

## Packing locally

```bash
dotnet run tools/Build/Build.cs -- pack
```

The packages land in `artifacts/packages`. The `pack` step builds first, so it needs no separate `build`.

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
