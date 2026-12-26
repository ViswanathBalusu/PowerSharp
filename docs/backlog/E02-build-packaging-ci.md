# E02 — Build, packaging and CI

- Status: todo
- Milestones: M0, M1, M2, M3
- Priority: P0
- Spec: [02-platform-build-packaging.md](../spec/02-platform-build-packaging.md)
- Depends on: E00
- Goal: Every contributor and agent builds, tests and packs PowerSharp the same way locally and in CI; the dependency allow-list, AOT compatibility and platform reach are enforced automatically; native assets, packages, NativeAOT MCP binaries and releases are produced reproducibly with SBOMs and provenance.

## Scope

SDK and MSBuild baseline, central package management, code style, NuGet source policy, versioning, the dependency allow-list audit, the `ci`, `nightly`, `weekly`, `native` and `release` workflows, the NativeAOT smoke app and the Tier 3 smoke hosts, the parallelism policy that keeps library code working without threads, NuGet packaging (metadata, SourceLink, symbols, SBOMs, package validation, tool, analyzer and meta-package shapes), the Rust build pipeline around the Cargo workspace (crate code itself is E26), build-time and size budgets, and developer documentation for all of it.

Out of scope: project creation and layering rules (E01), test harnesses and corpora (E36), benchmark suites (E35), the native crate's C ABI and rendering code (E26), the release legal gate (E00 S00.05), and the Node.js toolchain, the `web` workflow and the agent server's release archive (FR-PLT-080 to FR-PLT-086, implemented by E41 in S41.09 and T41.17.05).

## Exit criteria

1. `dotnet run tools/Build/Build.cs -- all` builds, tests, packs and runs the AOT smoke app on every Tier 1 RID with zero warnings, using the same steps as CI.
2. The `ci` workflow runs format, build, Tier 1 tests, layering, public API, dependency audit, AOT smoke, pack verification and spec/backlog validation on every pull request, and its aggregate check gates merge.
3. The dependency audit fails on any package outside the allow-list, a package used outside its scope, a forbidden framework reference or a license that is not MIT-compatible.
4. Nightly runs Tier 2 RIDs and the quality jobs; weekly runs Tier 3 smoke on Android, iOS simulator, MacCatalyst, browser-wasm without threads, wasi-wasm and the emulated RISC-V and LoongArch RIDs; failures open issues automatically.
5. The AOT smoke scenario covers load, edit and save (M1), the agent interface (M1), render (M2) and PDF (M3) with zero AOT warnings, and `powersharp-mcp` runs as a NativeAOT binary.
6. Every package carries the MIT license expression, README, icon, SourceLink, a symbol package and SBOMs, and passes the package verifier; `PowerSharp.All` restores the full set.
7. The native pipeline builds reproducible assets for every P0/P1 RID, passes `cargo-deny`, AddressSanitizer and Miri, and packs the assets into `PowerSharp.Rendering.Native`.
8. A dry run of the release workflow on a preview tag performs every stage; a real release publishes packages, tools, NativeAOT binaries, checksums, SBOMs, provenance attestations and docs.
9. Build-time and size budgets (NFR-PLT-001..005) are measured on every nightly run and enforced as specified.

## Stories

### S02.01 — SDK and MSBuild baseline

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T00.01.01
- Spec: FR-PLT-020, FR-PLT-022..029, TR-PLT-005
- Story: As an implementer, I want one pinned SDK, one set of MSBuild settings, central package versions and enforced code style, so that every project builds identically on every machine and agent.
- Acceptance criteria:
  1. `dotnet --version` in the repository root resolves the pinned SDK band of decision D-112 (SDK 11.0, building `net10.0`); `dotnet test` uses Microsoft.Testing.Platform.
  2. A new project under `src/` inherits every setting of spec 02 §5 without adding a property.
  3. A package version in a project file, a floating version or a lock-file mismatch fails restore or build.
  4. `dotnet format --verify-no-changes` passes on a clean tree and fails on a style violation.
  5. Restore uses nuget.org only, and every package ID is covered by source mapping.

#### T02.01.01 — global.json SDK pin and roll-forward policy

- Status: done
- Estimate: XS
- Depends on: none
- Spec: FR-PLT-022
- Files: global.json
- Done when: `global.json` pins `sdk.version` to the SDK band of decision D-112 (the newest .NET 11 SDK patch available when the task is done; projects still target `net10.0`), with `rollForward: latestFeature` and `allowPrerelease: false`; `test.runner` is `Microsoft.Testing.Platform`; `msbuild-sdks` pins `MSTest.Sdk` to one version; `dotnet --version` in the repository root prints an 11.0 SDK.
- Tests: tests/PowerSharp.Eng.Tests/Repository/GlobalJsonTests.cs (added in T02.01.06) asserts SDK major 11 (D-112), the roll-forward and prerelease settings, the test runner and the MSTest.Sdk pin; `dotnet --info` output pasted into the PR.

#### T02.01.02 — Directory.Build.props and Directory.Build.targets

- Status: done
- Estimate: M
- Depends on: T02.01.01, T02.01.03
- Spec: FR-PLT-020, FR-PLT-026
- Files: Directory.Build.props, Directory.Build.targets, src/Directory.Build.props, tests/Directory.Build.props
- Done when: Every property of spec 02 §5 is set: `TargetFramework=net10.0`, `LangVersion=14`, `Nullable=enable`, `ImplicitUsings=disable` for libraries, `TreatWarningsAsErrors=true`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild=true`, `IsAotCompatible=true` and `IsTrimmable=true` and `GenerateDocumentationFile=true` for library projects only, `Deterministic` and `ContinuousIntegrationBuild` when `CI=true`, `InvariantGlobalization=true` for test and smoke projects, `ManagePackageVersionsCentrally=true`, `RestorePackagesWithLockFile=true` and `RestoreLockedMode=true` when `CI=true`; projects are classified as library, test, smoke, tool or sample by folder; `Directory.Build.targets` fails with an error naming the project when `AllowUnsafeBlocks` is set outside `PowerSharp.Graphics`, `PowerSharp.Imaging`, `PowerSharp.Rendering` and `PowerSharp.Rendering.Native`, when `IsPackable=true` is set on a project not listed in spec 02 §7, or when a library sets `IsAotCompatible=false`.
- Tests: tests/PowerSharp.Eng.Tests/Repository/MSBuildPolicyTests.cs (added in T02.01.06) evaluates one project of each class with `dotnet msbuild -getProperty` and asserts every value; fixture projects under tests/PowerSharp.Eng.Tests/Fixtures/BadUnsafe/ and BadPackable/ fail with the expected error text.

#### T02.01.03 — Directory.Packages.props central package management and lock files

- Status: done
- Estimate: S
- Depends on: T02.01.05
- Spec: FR-PLT-025, FR-PLT-001
- Files: Directory.Packages.props, eng/LockedRestore.targets
- Done when: `Directory.Packages.props` enables central package management with `CentralPackageTransitivePinningEnabled=true` and declares one `PackageVersion` per allowed package of spec 02 §2.1 and §2.2 (runtime packages, analyzers, SourceLink, SBOM targets, Microsoft.Testing extensions); `eng/LockedRestore.targets` fails the build when a `PackageReference` carries `Version` or `VersionOverride`, or a version contains `*`; every project's `packages.lock.json` is committed by the task that creates the project; CI restores with `--locked-mode`.
- Tests: tests/PowerSharp.Eng.Tests/Repository/PackageManagementTests.cs (added in T02.01.06) scans all project files for `Version=`/`VersionOverride=` attributes and asserts a lock file next to every project; a fixture project with `VersionOverride` fails with the expected error.

#### T02.01.04 — .editorconfig code-style rules

- Status: done
- Estimate: S
- Depends on: T02.01.01
- Spec: FR-PLT-023
- Files: .editorconfig, src/.editorconfig, tests/.editorconfig
- Done when: Root `.editorconfig` sets `root = true`, UTF-8 without BOM, LF line endings, final newline, trimmed trailing whitespace, 4-space indentation for C#, 2-space for JSON/YAML/XML/MSBuild files; C# rules at `warning` severity: file-scoped namespaces, `using` directives outside namespaces with `System` first, braces always, `var` only when the type is apparent, expression-bodied members for single-line properties only, naming rules (PascalCase types and members, `I` prefix for interfaces, `_camelCase` private fields, `s_camelCase` private static fields, PascalCase constants, `T` prefix for type parameters); `tests/.editorconfig` relaxes documentation and naming of test methods; `dotnet format --verify-no-changes` passes on the tree.
- Tests: A fixture file tests/PowerSharp.Eng.Tests/Fixtures/Style/Violations.cs with one violation per rule makes `dotnet format --verify-no-changes --include` report each rule ID; asserted by tests/PowerSharp.Eng.Tests/Repository/EditorConfigTests.cs (added in T02.01.06).

#### T02.01.05 — nuget.config with package source mapping

- Status: done
- Estimate: XS
- Depends on: T02.01.01
- Spec: FR-PLT-024
- Files: nuget.config
- Done when: `nuget.config` has `<clear />` for package sources and credentials, nuget.org as the only source, `globalPackagesFolder` left at the default, and `packageSourceMapping` mapping `*` to nuget.org; restore from a machine with extra user-level feeds still uses only nuget.org (verified with `dotnet nuget locals all --list` and the restore log).
- Tests: tests/PowerSharp.Eng.Tests/Repository/NuGetConfigTests.cs (added in T02.01.06) parses the file and asserts the clear elements, the single source and that every pattern maps to it.

#### T02.01.06 — Engineering tool project and repository policy tests

- Status: done
- Estimate: M
- Depends on: T02.01.02, T02.01.04
- Spec: FR-PLT-020, FR-PLT-022..025
- Files: tools/PowerSharp.Eng/PowerSharp.Eng.csproj, tools/PowerSharp.Eng/Program.cs, tests/PowerSharp.Eng.Tests/PowerSharp.Eng.Tests.csproj, tests/PowerSharp.Eng.Tests/Repository/*.cs
- Done when: `tools/PowerSharp.Eng` is a non-packable console app (`powersharp-eng`) with a subcommand dispatcher used by later E02 tasks (`check-sources`, `audit-deps`, `verify-packages`, `lint-workflows`, `compare-packages`, `sbom-convert`, `measure`); `tests/PowerSharp.Eng.Tests` is an MSTest.Sdk project containing the repository policy tests named in T02.01.01–T02.01.05, all passing on the current tree.
- Tests: tests/PowerSharp.Eng.Tests/Repository/GlobalJsonTests.cs, MSBuildPolicyTests.cs, PackageManagementTests.cs, EditorConfigTests.cs, NuGetConfigTests.cs as described in the tasks they verify.

#### T02.01.07 — Source-policy check for unsafe code and OS branches

- Status: done
- Estimate: S
- Depends on: T02.01.06
- Spec: FR-PLT-013, FR-PLT-027, TR-PLT-005
- Files: tools/PowerSharp.Eng/SourcePolicy/SourcePolicyChecker.cs, eng/source-policy.json, tests/PowerSharp.Eng.Tests/SourcePolicy/SourcePolicyTests.cs
- Done when: `powersharp-eng check-sources src` parses every library `.cs` file with a lexer that skips strings and comments, reports `file:line: unsafe block without // SAFETY: comment` for any `unsafe` block or member not immediately preceded by a `// SAFETY:` line, and `file:line: OS branch outside allowed files` for `OperatingSystem.Is*`, `RuntimeInformation.IsOSPlatform` and `RuntimeInformation.OSDescription` uses outside the file list in `eng/source-policy.json` (font discovery defaults, temporary-directory defaults, `ParallelismPolicy`); exit code 1 on findings.
- Tests: tests/PowerSharp.Eng.Tests/SourcePolicy/SourcePolicyTests.cs with fixtures for: unsafe with and without SAFETY comment, unsafe inside a string literal (no finding), OS call in an allowed and in a disallowed file.

#### T02.01.08 — Version computation

- Status: done
- Estimate: S
- Depends on: T02.01.02
- Spec: FR-PLT-029
- Files: eng/Version.props, eng/Versioning.targets, Directory.Build.props
- Done when: `eng/Version.props` holds `VersionPrefix` (start `0.1.0`); `Versioning.targets` sets `Version` from `PowerSharpReleaseTag` when given (`v1.2.3-preview.4` → `1.2.3-preview.4`, invalid tags fail the build), otherwise `VersionPrefix` plus `-ci.<PowerSharpRunNumber>` when `CI=true` or `-dev` locally; `AssemblyVersion=MAJOR.0.0.0`, `FileVersion=MAJOR.MINOR.PATCH.<run or 0>`, `InformationalVersion` ends with `+<commit SHA>` from SourceLink's `SourceRevisionId`.
- Tests: tests/PowerSharp.Eng.Tests/Repository/VersioningTests.cs evaluates a fixture project with `-getProperty` for a release tag, a prerelease tag, an invalid tag, a CI run and a local build, asserting `Version`, `AssemblyVersion`, `FileVersion` and `InformationalVersion`.

### S02.02 — Dependency allow-list audit

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T02.01.06
- Spec: FR-PLT-001, FR-PLT-002, FR-PLT-004..009, TR-PLT-001, TR-PLT-002
- Story: As the project owner, I want every library's runtime dependency closure checked against a reviewed allow-list on every change, so that PowerSharp keeps depending only on .NET and approved Microsoft packages.
- Acceptance criteria:
  1. Adding a third-party package to any library fails CI with the project, package, version and reference chain.
  2. A package allowed only for `PowerSharp.Ai` fails when referenced from `PowerSharp`.
  3. A build-time package leaking into a runtime closure, a forbidden framework reference or a license outside MIT, Apache-2.0, BSD-2-Clause and BSD-3-Clause fails the audit.
  4. The audit publishes a closure report per library as a CI artifact.

#### T02.02.01 — Machine-readable allow-list and schema

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-004, FR-PLT-007, FR-PLT-009
- Files: eng/dependency-allowlist.json, eng/schemas/dependency-allowlist.schema.json, tools/PowerSharp.Eng/Dependencies/AllowList.cs
- Done when: The allow-list has one entry per package and framework of spec 02 §2.1 (scope `runtime`, `allowedIn: ["*"]`), the package-scoped additions (`Microsoft.Extensions.AI.Abstractions` → `PowerSharp.Ai` and `PowerSharp.Agents`, `Microsoft.ML.Tokenizers` → `PowerSharp.Ai.Tokenizers`, `ModelContextProtocol` → `PowerSharp.Mcp` and the MCP tool package, `Microsoft.AspNetCore.App` → `PowerSharp.Mcp`, the MCP tool package, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A` and the application `PowerSharp.AgentServer`, `System.Formats.Cbor` → `PowerSharp.Provenance`, `Microsoft.CodeAnalysis.CSharp` → `PowerSharp.Generators` with scope `build`), and the build-time packages of §2.2 (scope `build`); each entry has `license`, `approval` (ADR or section anchor) and an optional `decision` (`D-012`, `D-016`, `D-108`) that prints a warning while the decision is pending; the loader rejects schema violations, duplicate IDs and entries without `approval`.
- Tests: tests/PowerSharp.Eng.Tests/Dependencies/AllowListTests.cs loads the real file and fixtures with a duplicate, a missing approval and a pending decision (warning text asserted).

#### T02.02.02 — Runtime closure reader for project.assets.json

- Status: done
- Estimate: M
- Depends on: T02.02.01
- Spec: FR-PLT-005, TR-PLT-001
- Files: tools/PowerSharp.Eng/Dependencies/AssetsFileReader.cs, tools/PowerSharp.Eng/Dependencies/RuntimeClosure.cs
- Done when: For each packable project, and each application under `/apps`, the reader loads `obj/project.assets.json`, walks every target (`net10.0` and `net10.0/<rid>`), follows package and project dependencies, excludes direct dependencies with `suppressParent: All` and everything reachable only through them, records for every package in the closure the shortest chain from the project (`PowerSharp.Ai → Microsoft.Extensions.AI.Abstractions 10.x → …`), and returns framework references separately.
- Tests: tests/PowerSharp.Eng.Tests/Dependencies/RuntimeClosureTests.cs with fixture assets files: direct package, transitive package with chain text, private analyzer excluded, package reachable both privately and publicly (included), project-reference closure included, RID-specific target included, an application project included.

#### T02.02.03 — Scope rules, findings and closure report

- Status: done
- Estimate: S
- Depends on: T02.02.02
- Spec: FR-PLT-001, FR-PLT-002, FR-PLT-007, TR-PLT-002
- Files: tools/PowerSharp.Eng/Dependencies/DependencyAudit.cs, tools/PowerSharp.Eng/Commands/AuditDependenciesCommand.cs
- Done when: `powersharp-eng audit-deps` evaluates each closure: runtime entries with `*` pass everywhere, package-scoped entries pass only in their named packages and in projects that reach the dependency through one of them, `build` entries fail in any runtime closure, unknown packages fail; output is one line per violation (`PowerSharp.Rendering: Foo 1.2.3 not allowed (not in allow-list); chain: PowerSharp.Rendering → Foo 1.2.3`) and exit code 1; `artifacts/audit/dependencies.md` lists each library's closure with versions and licenses.
- Tests: tests/PowerSharp.Eng.Tests/Dependencies/DependencyAuditTests.cs asserts exactly one finding for each fixture of TR-PLT-002 (forbidden transitive package, package outside its scope, build package in runtime closure), none for a fixture that reaches a scoped package through its named package, and none for the real repository snapshot.

#### T02.02.04 — Framework reference audit

- Status: done
- Estimate: XS
- Depends on: T02.02.03
- Spec: FR-PLT-006
- Files: tools/PowerSharp.Eng/Dependencies/FrameworkReferenceAudit.cs
- Done when: Framework references from the assets file are checked: `Microsoft.NETCore.App` is accepted everywhere, `Microsoft.AspNetCore.App` only in `PowerSharp.Mcp`, the MCP tool package, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A` and the application `PowerSharp.AgentServer`, any other (`Microsoft.WindowsDesktop.App`, …) fails with the project name.
- Tests: tests/PowerSharp.Eng.Tests/Dependencies/FrameworkReferenceAuditTests.cs: ASP.NET Core in a `PowerSharp.Rendering` fixture and in a `PowerSharp.Agents` fixture fails, in a `PowerSharp.Mcp`, a `PowerSharp.Agents.AgUi` and a `PowerSharp.AgentServer` fixture passes, Windows Desktop fails everywhere.

#### T02.02.05 — License expression check

- Status: done
- Estimate: S
- Depends on: T02.02.03
- Spec: FR-PLT-008
- Files: tools/PowerSharp.Eng/Dependencies/LicenseCheck.cs, tools/PowerSharp.Eng/Dependencies/SpdxExpression.cs
- Done when: For every package in a runtime closure the check reads `<license type="expression">` from the `.nuspec` in the global packages folder, parses SPDX expressions with `AND`, `OR`, `WITH` and parentheses, accepts an expression when one `OR` branch consists only of MIT, Apache-2.0, BSD-2-Clause and BSD-3-Clause, fails on anything else, fails on `licenseUrl`-only packages unless the entry has `licenseException` with reviewer and date, and fails when the actual expression differs from the entry's `license` (catching license changes on update).
- Tests: tests/PowerSharp.Eng.Tests/Dependencies/LicenseCheckTests.cs with fixture nuspecs: `MIT`, `Apache-2.0`, `MIT OR GPL-3.0-only` (accepted), `GPL-3.0-only` (rejected), `(MIT AND LGPL-2.1-only)` (rejected), URL-only with and without exception, expression mismatch.

#### T02.02.06 — Dependency audit CI gate

- Status: done
- Estimate: XS
- Depends on: T02.02.04, T02.02.05, T02.03.01
- Spec: FR-PLT-002
- Files: .github/workflows/ci.yml, tools/Build/Build.cs
- Done when: The `ci` workflow has a `dependency-audit` job that restores in locked mode, runs `powersharp-eng audit-deps` through `Build.cs audit`, uploads `artifacts/audit/` and is part of the aggregate check.
- Tests: A draft PR adding `Newtonsoft.Json` to `PowerSharp` fails the job with the expected line (link recorded in the PR); the job is green on `main`.

### S02.03 — CI workflow

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: S02.01, T01.01.03
- Spec: FR-PLT-011, FR-PLT-028, FR-PLT-050..054, FR-PLT-058, FR-GEN-004
- Story: As a maintainer, I want every pull request checked by one hardened workflow that runs the same steps as the local build script, so that nothing merges that breaks the build, tests, architecture rules, AOT compatibility or the spec.
- Acceptance criteria:
  1. A pull request runs format, build, Tier 1 tests (win-x64, linux-x64, linux-arm64, osx-arm64), layering, public API, AOT smoke and spec/backlog validation jobs.
  2. One aggregate check gates merge; superseded runs are cancelled.
  3. Test results, coverage and crash or hang dumps are available as artifacts with a failure summary.
  4. Workflows use least-privilege permissions and SHA-pinned actions, enforced by a lint.
  5. Every CI step can be reproduced locally with `tools/Build/Build.cs`.

#### T02.03.01 — CI workflow file

- Status: done
- Estimate: M
- Depends on: T01.02.01, T01.03.01, T02.04.01, T02.03.06
- Spec: FR-PLT-011, FR-PLT-050, FR-GEN-004, IR-ARC-002, IR-ARC-004, FR-PLT-061
- Files: .github/workflows/ci.yml
- Done when: `.github/workflows/ci.yml` defines jobs `format` (`dotnet format --verify-no-changes` and `powersharp-eng check-sources`), `build` (Release, locked restore, warnings as errors, binlog artifact), `test` (matrix win-x64, linux-x64, linux-arm64, osx-arm64 running every unit and integration test project), `layering` (runs `tests/PowerSharp.Architecture.Tests`), `public-api` (fails on RS0016/RS0017 and fails a PR that changes any `PublicAPI.Unshipped.txt` unless it carries the `api-approved` label), `aot-smoke` (publishes `tests/PowerSharp.Aot.Smoke` with `PublishAot=true` on each Tier 1 RID, fails on IL2xxx/IL3xxx warnings, runs it, parses `SMOKE` lines and uploads binary sizes), and `spec` (`SpecTool spec validate` and `backlog validate`); every job calls `tools/Build/Build.cs`.
- Tests: A green run on a PR; branches with a format violation, a failing test, a forbidden project reference, an undeclared public method and an AOT-unsafe `Type.GetType(string)` call each fail exactly the expected job (run links recorded in the PR).

#### T02.03.02 — Triggers, concurrency and the aggregate check

- Status: done
- Estimate: XS
- Depends on: T02.03.01
- Spec: FR-PLT-051
- Files: .github/workflows/ci.yml
- Done when: The workflow triggers on `pull_request`, `push` to `main` and `workflow_dispatch`; `concurrency` uses group `ci-${{ github.ref }}` with `cancel-in-progress` for pull requests only; a `ci-success` job `needs` every other job, runs with `if: always()` and fails when any needed job failed or was cancelled; `ci-success` is the only check branch protection requires.
- Tests: Two quick pushes to one PR show the first run cancelled; a PR with one failing test job shows `ci-success` failed (run links recorded).

#### T02.03.03 — Workflow hardening and workflow lint

- Status: done
- Estimate: S
- Depends on: T02.03.01
- Spec: FR-PLT-052, TR-PLT-004
- Files: tools/PowerSharp.Eng/Workflows/WorkflowLint.cs, .github/workflows/*.yml, tests/PowerSharp.Eng.Tests/Workflows/WorkflowLintTests.cs
- Done when: Every workflow sets top-level `permissions: contents: read` and elevates per job only where needed; every `uses:` of a non-local action is pinned to a 40-hex commit SHA with a version comment; no workflow uses `pull_request_target` with a checkout of the pull-request head; `powersharp-eng lint-workflows .github/workflows` enforces these rules line by line (no YAML library) and runs in the `format` job.
- Tests: tests/PowerSharp.Eng.Tests/Workflows/WorkflowLintTests.cs with fixture workflows: unpinned action, tag-pinned action, local action (allowed), missing `permissions`, `pull_request_target` checking out `github.event.pull_request.head.sha`.

#### T02.03.04 — Test results, coverage and dumps

- Status: review (hang-dump artifact from a deliberately hanging test on a branch, after the first GitHub run)
- Estimate: S
- Depends on: T02.03.01, T36.01.01
- Spec: FR-PLT-053
- Files: tests/Directory.Build.props, Directory.Packages.props, .github/workflows/ci.yml, tools/PowerSharp.Eng/Reporting/TrxSummary.cs
- Done when: Test projects enable the Microsoft.Testing.Platform TRX report, code coverage (Cobertura output), crash dump and hang dump (5-minute timeout, FR-TST-011 and T36.01.04) extensions; the `test` job uploads TRX, coverage and dumps per RID; `powersharp-eng summarize-trx` writes failed tests (class, method, first message line) to `$GITHUB_STEP_SUMMARY`.
- Tests: tests/PowerSharp.Eng.Tests/Reporting/TrxSummaryTests.cs parses a fixture TRX with passed, failed and skipped tests; a branch with a deliberately hanging test produces a hang-dump artifact (run link recorded).

#### T02.03.05 — NuGet caching and cold-cache run

- Status: review (first weekly cold-cache run, Monday 2026-12-28 at 03:30 UTC)
- Estimate: XS
- Depends on: T02.03.01
- Spec: FR-PLT-054
- Files: .github/workflows/ci.yml
- Done when: Jobs cache `~/.nuget/packages` keyed by OS and `hashFiles('**/packages.lock.json')`; a weekly scheduled `ci` run with input `cold-cache: true` skips the cache and passes.
- Tests: Run logs show a cache hit on the second run and a green cold-cache scheduled run (links recorded).

#### T02.03.06 — Local build entry point mirroring CI

- Status: done
- Estimate: M
- Depends on: T02.01.06, T02.01.08
- Spec: FR-PLT-028
- Files: tools/Build/Build.cs, tools/PowerSharp.Eng/Build/BuildPlan.cs, tests/PowerSharp.Eng.Tests/Build/BuildPlanTests.cs
- Done when: `dotnet run tools/Build/Build.cs -- <restore|format|build|test|audit|pack|aot|all> [--rid <rid>] [--configuration <c>] [--dry-run]` builds a step plan from `BuildPlan` (referenced through `#:project`) and runs it, printing each command; exit codes propagate; CI jobs call it so local and CI steps cannot drift; `--dry-run` prints the plan without running.
- Tests: tests/PowerSharp.Eng.Tests/Build/BuildPlanTests.cs snapshots the plan for `all` on linux-x64 and for `aot --rid osx-arm64`.

#### T02.03.07 — Automated dependency updates

- Status: review (pull requests 1 to 3 of the update service exist, their ci runs failed; a green one is missing)
- Estimate: XS
- Depends on: T02.02.06
- Spec: FR-PLT-058
- Files: .github/dependabot.yml
- Done when: Weekly update jobs exist for `github-actions` (keeping SHA pins with version comments), `nuget` (root, grouped by Microsoft package families) and `cargo` (`/native`); the `npm` job for `/apps/web` is added by T41.09.05 once that folder exists; pull requests are labelled `dependencies` and run the full `ci` workflow including `dependency-audit`.
- Tests: The first update pull request runs and passes `ci` (link recorded).

### S02.04 — NativeAOT smoke app

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T01.01.01, T02.01.02
- Spec: FR-PLT-021, FR-PLT-060..063, TR-PLT-006, NFR-ARC-001
- Story: As a server and mobile developer, I want a NativeAOT app that exercises real PowerSharp workloads on every Tier 1 RID, so that trimming and AOT regressions are caught the day they are introduced; the scenario grows with the milestones (M1 load and save, M2 render, M3 PDF).
- Acceptance criteria:
  1. The smoke app publishes with `PublishAot=true`, `InvariantGlobalization=true` and full trimming with zero IL2xxx/IL3xxx warnings on every Tier 1 RID.
  2. Each scenario step prints `SMOKE <step> PASS <ms>` or `SMOKE <step> FAIL <reason>`, and CI fails on any failure.
  3. From M1 the scenario loads, edits, saves and reloads a PPTX and drives the agent interface; from M2 it renders to PNG; from M3 it exports PDF.
  4. `powersharp-mcp` publishes as a NativeAOT binary and answers `server/discover` and `tools/list`.

#### T02.04.01 — Smoke scenario library and AOT host skeleton

- Status: done (assemblies rooted via TrimmerRootAssembly; markers stay internal per T01.01.01)
- Estimate: M
- Depends on: none
- Spec: FR-PLT-060, FR-PLT-061, TR-PLT-006
- Files: tests/PowerSharp.Smoke.Scenarios/PowerSharp.Smoke.Scenarios.csproj, tests/PowerSharp.Smoke.Scenarios/SmokeScenario.cs, tests/PowerSharp.Smoke.Scenarios/SmokeStep.cs, tests/PowerSharp.Smoke.Scenarios/ISmokeHost.cs, tests/PowerSharp.Aot.Smoke/PowerSharp.Aot.Smoke.csproj, tests/PowerSharp.Aot.Smoke/Program.cs
- Done when: The scenario library runs an ordered list of named steps against an `ISmokeHost` (output sink, embedded-asset access, temporary directory) and prints `SMOKE <step> PASS <ms>`, `SMOKE <step> FAIL <reason>` and a final `SMOKE DONE PASS|FAIL`; the M0 step `assemblies` touches the public marker type of every library assembly so all are rooted in the AOT image; the AOT host publishes with `PublishAot=true`, `InvariantGlobalization=true`, `TrimMode=full`, `IlcTreatWarningsAsErrors=true`, and returns exit code 1 on any failed step.
- Tests: tests/PowerSharp.Eng.Tests/Smoke/SmokeOutputTests.cs runs the scenario in-process with a recording host and asserts the line format; `dotnet publish tests/PowerSharp.Aot.Smoke -r linux-x64` locally produces a binary that prints `SMOKE DONE PASS`.

#### T02.04.02 — M0 core steps: create and units

- Status: done
- Estimate: S
- Depends on: T02.04.01, T01.09.02, S04.01
- Spec: FR-PLT-060
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/CoreSteps.cs
- Done when: Step `create` calls `Presentation.Create()`, reads `Version`, and disposes; step `units` round-trips `Length`, `Angle` and `Ratio` through invariant formatting and parsing and checks `Length.FromPoints(12).Emu == 152400`.
- Tests: The steps run in the in-process scenario test and in the CI `aot-smoke` job on all Tier 1 RIDs.

#### T02.04.03 — M1 load, edit, save and reload steps

- Status: done
- Milestone: M1
- Estimate: M
- Depends on: T02.04.02, S21.04, S11.02, S13.01, S14.01, T07.29.01, T13.19.01
- Spec: FR-PLT-060, FR-PLT-021
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/DocumentSteps.cs, tests/PowerSharp.Smoke.Scenarios/Assets/smoke.png, tests/PowerSharp.Smoke.Scenarios/Assets/LICENSE.md
- Done when: Step `load` builds a one-slide deck, saves it to memory and loads it (decks are never stored in git); `edit` adds a slide from the second layout with a title, two body paragraphs, a 2×2 table and the embedded PNG; `save` writes PPTX to a memory stream; `reload` loads the saved bytes and verifies slide count, title text, table cell text and the picture's blob SHA-256.
- Tests: The steps pass in the in-process scenario test and in the CI `aot-smoke` job with zero AOT warnings.

#### T02.04.04 — M1 agent-interface steps

- Status: todo
- Milestone: M1
- Estimate: S
- Depends on: T02.04.03, T38.02.05, T38.02.08, S38.03, S38.04, S38.10, T38.16.01
- Spec: FR-PLT-062, NFR-AIX-003
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/AgentSteps.cs
- Done when: Step `describe` produces `DeckView` JSON at `Content` level and checks that every slide node has a `ref`; `apply` applies a two-operation batch (`setText`, `addShape`) and checks `ApplyResult.status == applied` and the created ref; `lint` runs structural lint and checks the finding count of the edited deck; `schemas` exports the `DeckOperation` JSON schema and checks its `$id`.
- Tests: The steps pass in the in-process scenario test and in the CI `aot-smoke` job with zero AOT warnings.

#### T02.04.05 — M2 render-to-PNG step

- Status: review (passes on osx-arm64; the other platforms need a run of aot-smoke)
- Milestone: M2
- Estimate: S
- Depends on: T02.04.03, S24.01, S25.07, S12.05
- Spec: FR-PLT-060, FR-PLT-021
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/RenderSteps.cs, tests/PowerSharp.Smoke.Scenarios/Assets/Fonts/
- Done when: Step `render` renders slide 1 at 960 px width to PNG with a font provider that uses only an embedded OFL-licensed font (so no system fonts are needed), then checks the PNG signature, IHDR width 960 and the expected height, and that at least 1% of pixels differ from the background color.
- Tests: The step passes in the in-process scenario test and in the CI `aot-smoke` job on all Tier 1 RIDs.

#### T02.04.06 — M3 PDF export step

- Status: review (passes on osx-arm64; the other platforms need a run of aot-smoke)
- Milestone: M3
- Estimate: S
- Depends on: T02.04.05, S27.01
- Spec: FR-PLT-060, FR-PLT-021
- Files: tests/PowerSharp.Smoke.Scenarios/Steps/PdfSteps.cs
- Done when: Step `pdf` exports the edited deck to PDF in memory and checks the `%PDF-` header and version, the trailing `%%EOF`, the page count (by scanning the page tree objects) equal to the slide count, and at least one embedded font program.
- Tests: The step passes in the in-process scenario test and in the CI `aot-smoke` job; FR-PLT-021 is satisfied on every Tier 1 RID.

#### T02.04.07 — NativeAOT MCP server smoke

- Status: review (passes on osx-arm64; the other platforms need a run of aot-smoke)
- Milestone: M3
- Estimate: S
- Depends on: T02.03.01, T39.08.02
- Spec: FR-PLT-063, FR-AIS-093
- Files: tests/PowerSharp.Mcp.Smoke/PowerSharp.Mcp.Smoke.csproj, tests/PowerSharp.Mcp.Smoke/StdioMcpClient.cs, .github/workflows/ci.yml
- Done when: The `aot-smoke` job also publishes the MCP tool project with `PublishAot=true` and single-file output on each Tier 1 RID, starts it with `--allow-root <temp dir>`, and the smoke client sends `server/discover` and `tools/list` over stdio (each request carrying the protocol version and client capabilities in `_meta`), asserting that revision 2026-07-28 is among the supported versions, the server name and that `describe_presentation` and `apply_operations` are listed; the binary size is recorded.
- Tests: tests/PowerSharp.Mcp.Smoke/StdioMcpClient.cs is exercised by the CI job; a unit test in the same project checks JSON-RPC framing against a recorded transcript.

### S02.05 — Nightly and weekly workflows

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T02.03.01, T02.04.01
- Spec: FR-PLT-010..017
- Story: As the project owner, I want every RID in the platform matrix exercised on a schedule, including emulated and browser targets without threads, so that PowerSharp really runs everywhere .NET 10 runs.
- Acceptance criteria:
  1. Nightly runs the full test suite on win-x86, win-arm64, osx-x64, linux-musl-x64 and linux-musl-arm64 (Alpine) and the portable subset on linux-arm under QEMU.
  2. Weekly runs the smoke scenario on Android emulator, iOS simulator, MacCatalyst, browser-wasm (headless, no threads) and wasi-wasm, and best-effort builds for linux-riscv64 and linux-loongarch64.
  3. Library parallelism falls back to sequential execution where threads are unavailable, proven in the browser job.
  4. A failing scheduled job opens or updates an issue and closes it when green again.

#### T02.05.01 — Nightly Tier 2 test matrix

- Status: review (nightly run 2 got to the tests on all legs of the matrix, most failed; needs a green run and a planted musl failure)
- Estimate: M
- Depends on: none
- Spec: FR-PLT-011, FR-PLT-010
- Files: .github/workflows/nightly.yml
- Done when: `nightly.yml` runs at 02:00 UTC and on `workflow_dispatch`; legs: win-x86 (x86 runtime on an x64 runner), win-arm64, osx-x64, linux-musl-x64 (`mcr.microsoft.com/dotnet/sdk:10.0-alpine` container), linux-musl-arm64 (arm64 runner with the Alpine container); each leg runs `Build.cs test` and the AOT smoke app for its RID, and uploads results like `ci`.
- Tests: A dispatched run is green on all legs (link recorded); a test that fails only on musl (fixture branch) fails only those legs.

#### T02.05.02 — QEMU-emulated RIDs

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: M
- Depends on: T02.04.01, T36.01.01
- Spec: FR-PLT-016
- Files: .github/workflows/nightly.yml, .github/workflows/weekly.yml, tests/Directory.Build.props, tests/testconfig.emulated.json, eng/ci/smoke-report.sh, docs/testing/conventions.md
- Done when: Test projects that need no native assets or large corpora set `PowerSharpPortableTests`, which gives the assembly the category `Portable` (docs/testing/conventions.md): Primitives, Graphics and Packaging; nightly runs the portable subset and the smoke scenario for linux-arm in an arm32v7 SDK container under QEMU user-mode emulation; weekly cross-publishes the smoke scenario self-contained for linux-riscv64 and linux-loongarch64 and runs it under `qemu-riscv64`/`qemu-loongarch64`, with `continue-on-error: true` and results written to the job summary.
- Tests: Dispatched nightly and weekly runs show the emulated legs with `SMOKE DONE PASS` (links recorded).

#### T02.05.03 — Parallelism policy and no-thread fallback

- Status: done
- Estimate: M
- Depends on: none
- Spec: FR-PLT-012, FR-PLT-014
- Files: src/PowerSharp.Primitives/Threading/ParallelismPolicy.cs, src/PowerSharp.Primitives/PublicAPI.Unshipped.txt, tests/PowerSharp.Primitives.Tests/Threading/ParallelismPolicyTests.cs
- Done when: `ParallelismPolicy` (public, `[EditorBrowsable(Advanced)]`) exposes `IsParallelismSupported`, `EffectiveDegree(int? requested)` and `ForEach<T>(IReadOnlyList<T>, int? maxDegree, Action<T, int>, CancellationToken)`; it runs inline in index order on the calling thread when `OperatingSystem.IsBrowser()` or `OperatingSystem.IsWasi()` is true or the AppContext switch `PowerSharp.Threading.ForceSequential` is set; the file is listed in `eng/source-policy.json`.
- Tests: tests/PowerSharp.Primitives.Tests/Threading/ParallelismPolicyTests.cs: with the switch set, every callback runs on the test thread in order; without it, degree is clamped to `Environment.ProcessorCount`; cancellation stops before the next item in both modes.

#### T02.05.04 — Android build and emulator smoke

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: M
- Depends on: T02.04.01
- Spec: FR-PLT-015
- Files: tests/PowerSharp.Smoke.Android/PowerSharp.Smoke.Android.csproj, tests/PowerSharp.Smoke.Android/MainActivity.cs, .github/workflows/weekly.yml
- Done when: The host app (platform TFM `net10.0-android`; libraries stay `net10.0`) runs the shared scenario on launch and logs `SMOKE` lines to logcat; `weekly.yml` builds APKs for android-arm64, android-arm, android-x64 and android-x86, boots an x64 emulator with KVM on a Linux runner, installs and launches the app and fails unless logcat shows `SMOKE DONE PASS` within 5 minutes.
- Tests: A dispatched weekly run shows the Android job green (link recorded).

#### T02.05.05 — Apple platform builds and simulator smoke

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: M
- Depends on: T02.04.01
- Spec: FR-PLT-015
- Files: tests/PowerSharp.Smoke.Apple/PowerSharp.Smoke.Apple.csproj, tests/PowerSharp.Smoke.Apple/SmokeApp.cs, .github/workflows/weekly.yml
- Done when: The host app builds for ios-arm64, iossimulator-arm64, tvos-arm64 and maccatalyst-arm64 on a macOS runner; it runs in an iOS simulator through `xcrun simctl launch --console` and as a MacCatalyst app directly, each required to print `SMOKE DONE PASS`; tvOS is build-only.
- Tests: A dispatched weekly run shows the simulator and MacCatalyst jobs green (link recorded).

#### T02.05.06 — Browser WebAssembly smoke without threads

- Status: review (first weekly run, Sunday 2026-12-27 at 04:00 UTC; passes locally in headless Chromium)
- Estimate: M
- Depends on: T02.05.03
- Spec: FR-PLT-015, FR-PLT-012, FR-PLT-014
- Files: tests/PowerSharp.Smoke.Browser/PowerSharp.Smoke.Browser.csproj, tests/PowerSharp.Smoke.Browser/Program.cs, tests/PowerSharp.Smoke.Browser/wwwroot/main.js, tests/PowerSharp.Smoke.Browser/run-headless.mjs, .github/workflows/weekly.yml
- Done when: The browser-wasm host (`Microsoft.NET.Sdk.WebAssembly`, `WasmEnableThreads=false`) runs the shared scenario plus a `no-threads` step that calls `ParallelismPolicy.ForEach` with degree 8 and checks every callback ran on the main thread without `PlatformNotSupportedException`; the weekly job serves the published app and runs it in headless Chromium, failing unless the console shows `SMOKE DONE PASS`.
- Tests: A dispatched weekly run shows the browser job green (link recorded); a fixture branch that starts a `Thread` in library code fails the job.

#### T02.05.07 — WASI smoke (best effort)

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: S
- Depends on: T02.04.01
- Spec: FR-PLT-015, FR-PLT-016
- Files: tests/PowerSharp.Smoke.Wasi/PowerSharp.Smoke.Wasi.csproj, tests/PowerSharp.Smoke.Wasi/Program.cs, .github/workflows/weekly.yml
- Done when: The host builds for `wasi-wasm` with the experimental WASI workload and runs under `wasmtime` with a preopened temporary directory; the job is `continue-on-error: true` and writes the `SMOKE` lines to the job summary.
- Tests: A dispatched weekly run shows the job and its summary (link recorded).

#### T02.05.08 — Scheduled-failure issue automation

- Status: in-progress (written and checked on a Mac as far as that goes; must be seen in a run on GitHub)
- Estimate: S
- Depends on: none
- Spec: FR-PLT-055
- Files: eng/ci/report-failures.sh, .github/workflows/nightly.yml, .github/workflows/weekly.yml
- Done when: A job `report-failures`, the only one with `issues: write` for this, runs after all jobs of a scheduled run on the default branch, opens an issue titled `[<workflow>] <job> failing` labelled `ci-failure` (or comments on the open one) with the run URL, the legs that failed and the first error annotation, and closes the open issue when the job passes. A composite action in each job would give every job that builds and tests the permission to write issues.
- Tests: A scheduled run with a failing job opens the issue; the next green one closes it (links recorded).

### S02.06 — Packaging

- Status: todo
- Milestone: M0
- Priority: P0
- Depends on: T01.01.01, T02.01.08
- Spec: FR-PLT-040, FR-PLT-041, FR-PLT-042..046, FR-PLT-048, TR-PLT-003
- Story: As a package consumer, I want every PowerSharp package to carry complete metadata, the MIT license, symbols, source links and an SBOM, in the right shape for libraries, analyzers, tools and the meta-package, so that packages are trustworthy, debuggable and easy to adopt.
- Acceptance criteria:
  1. Every packable project (all packages of spec 02 §7, including `PowerSharp.Ai`, `PowerSharp.Ai.Tokenizers`, `PowerSharp.Mcp`, the `powersharp-mcp` tool package, `PowerSharp.Agents`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A`, `PowerSharp.Import.Markdown`, `PowerSharp.Provenance` and `PowerSharp.Generators`) packs with the MIT license expression, README, icon, LICENSE and THIRD-PARTY-NOTICES.
  2. Packages have SourceLink and `.snupkg` symbols, and packing the same commit twice gives identical contents.
  3. SPDX and CycloneDX SBOMs exist for every package and validate against their schemas.
  4. `powersharp` and `powersharp-mcp` install as .NET tools; `PowerSharp.Generators` installs as an analyzer; `PowerSharp.All` restores the library packages of FR-PLT-045.
  5. The package verifier passes on every CI pack and fails on fixture packages with defects.

#### T02.06.01 — Package metadata, README, icon, license and notices

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-042, FR-PLT-040
- Files: eng/Packaging.props, eng/Packaging.targets, eng/package-icon.png, THIRD-PARTY-NOTICES.md, src/*/README.md
- Done when: Packable projects import `eng/Packaging.props` with shared `Authors`, `PackageProjectUrl`, `RepositoryUrl`, `PackageLicenseExpression=MIT`, `PackageIcon` (team-authored 128×128 PNG) and `PackageReadmeFile`; each project sets `Description` and `PackageTags` and has a README with purpose, install line and a minimal sample; `LICENSE` and `THIRD-PARTY-NOTICES.md` (seeded with the Unicode, ECMA-376 preset-definition and HTML-entity notices required by ADR-0009) pack at the package root; a target before `GenerateNuspec` fails with `PSPACK001 <project>: missing <property>` for any empty required property.
- Tests: tests/PowerSharp.Eng.Tests/Packaging/PackageMetadataTests.cs packs a fixture project without `Description` and asserts `PSPACK001`; real packages are checked by the verifier of T02.06.06.

#### T02.06.02 — SourceLink, symbol packages and deterministic contents

- Status: done
- Estimate: S
- Depends on: T02.06.01
- Spec: FR-PLT-043
- Files: eng/Packaging.props, Directory.Packages.props, tools/PowerSharp.Eng/Packaging/PackageComparer.cs, tests/PowerSharp.Eng.Tests/Packaging/PackageComparerTests.cs
- Done when: `Microsoft.SourceLink.GitHub` is referenced with `PrivateAssets=all`; `PublishRepositoryUrl`, `EmbedUntrackedSources`, `IncludeSymbols`, `SymbolPackageFormat=snupkg` and `DebugType=portable` are set; `powersharp-eng compare-packages <dirA> <dirB>` compares entry lists and per-entry SHA-256, ignoring only the OPC core-properties entry name and its relationship ID, and reports differing entries.
- Tests: tests/PowerSharp.Eng.Tests/Packaging/PackageComparerTests.cs with fixture packages that are identical, differ in one DLL, and differ only in the core-properties name (treated as equal).

#### T02.06.03 — Tool, analyzer and meta-package shapes

- Status: done
- Estimate: M
- Depends on: T02.06.01
- Spec: FR-PLT-045, FR-PLT-046
- Files: eng/ToolPackage.props, src/PowerSharp.Cli/PowerSharp.Cli.csproj, src/PowerSharp.Generators/PowerSharp.Generators.csproj, src/PowerSharp.All/PowerSharp.All.csproj
- Done when: `eng/ToolPackage.props` holds the shared .NET tool packaging settings (`PackAsTool=true`, `RollForward=Major`, tool README); `PowerSharp.Cli` imports it with `ToolCommandName=powersharp`; the `PowerSharp.Mcp.Tool` project created by E39 (T39.08.02, package ID per spec 02 open question 5) imports the same file with `ToolCommandName=powersharp-mcp`; `PowerSharp.Generators` packs its DLL into `analyzers/dotnet/cs/` with `IncludeBuildOutput=false`, `DevelopmentDependency=true` and `EnforceExtendedAnalyzerRules=true`, targeting `netstandard2.0` as Roslyn hosts require (exception to ADR-0005, recorded in the ADR); `PowerSharp.All` has no assemblies and depends on exactly the packages listed in FR-PLT-045 (`PowerSharp.Ai` and `PowerSharp.Agents` are among them; the three packages that need the ASP.NET Core shared framework are not).
- Tests: CI installs the `powersharp` tool from the local package folder and runs `powersharp --version`; tests/PowerSharp.Eng.Tests/Packaging/MetaPackageTests.cs restores a sample project referencing `PowerSharp.All` from the local folder and asserts the package set in its assets file.

#### T02.06.04 — SPDX and CycloneDX SBOMs

- Status: done
- Milestone: M1
- Estimate: M
- Depends on: T02.06.01, S36.05
- Spec: FR-PLT-044, NFR-NFR-200, NFR-NFR-205
- Files: Directory.Packages.props, eng/Packaging.targets, eng/EmbedSbomTask.cs, tools/PowerSharp.Eng/Sbom/SpdxToCycloneDx.cs, eng/schemas/README.md, tests/PowerSharp.Eng.Tests/Sbom/SpdxToCycloneDxTests.cs
- Done when: `Microsoft.Sbom.Targets` embeds an SPDX manifest in every package (the newest SPDX version the tool supports; the version is printed in the pack log); `powersharp-eng sbom-convert` writes a CycloneDX 1.6 JSON SBOM per package with components (`pkg:nuget` purls), licenses, hashes and the dependency graph; both documents validate against their official JSON schemas through the JSON Schema validator of powersharp-eng (schema copies and their licenses recorded in `eng/schemas/README.md`).
- Tests: tests/PowerSharp.Eng.Tests/Sbom/SpdxToCycloneDxTests.cs converts a fixture SPDX document and asserts components, purls, dependency edges and schema validity.

#### T02.06.05 — Package validation and API compatibility baseline

- Status: done
- Estimate: S
- Depends on: T02.06.01
- Spec: FR-PLT-041
- Files: eng/Packaging.props, eng/ReleaseBaseline.props, docs/api/compatibility.md
- Done when: Library projects set `EnablePackageValidation=true`; `PackageValidationBaselineVersion` comes from `eng/ReleaseBaseline.props` (empty until 1.0, updated by the release workflow of S02.08); `CompatibilitySuppressions.xml` files are allowed only with an API-review approval noted in `docs/api/compatibility.md`.
- Tests: tests/PowerSharp.Eng.Tests/Packaging/PackageValidationTests.cs packs a fixture library against a fixture baseline package that has one more public method and asserts the CP0002 error.

#### T02.06.06 — Package content verifier

- Status: done
- Estimate: M
- Depends on: T02.06.03, T02.02.03
- Spec: FR-PLT-048, TR-PLT-003
- Files: tools/PowerSharp.Eng/Packaging/PackageVerifier.cs, eng/package-layouts.json, tests/PowerSharp.Eng.Tests/Packaging/PackageVerifierTests.cs
- Done when: `powersharp-eng verify-packages artifacts/packages` checks every `.nupkg` against the layout for its kind in `eng/package-layouts.json` (library: `lib/net10.0/<id>.dll` with XML docs; analyzer: `analyzers/dotnet/cs/` only; tool: `tools/net10.0/any/`; native: `runtimes/<rid>/native/` and `buildTransitive/`; meta: no assemblies), requires README, icon, `LICENSE`, `THIRD-PARTY-NOTICES.md`, license expression `MIT` and a matching `.snupkg` for libraries, rejects files not in the layout, and compares `.nuspec` dependencies with the allow-list loader of T02.02.01.
- Tests: tests/PowerSharp.Eng.Tests/Packaging/PackageVerifierTests.cs with fixture packages missing the README, the icon, the license expression and the symbol package, with an unexpected file, and with a non-allowed dependency; each yields exactly one finding.

#### T02.06.07 — Pack job in CI

- Status: review (the job pack is green in ci runs 23 to 26; missing is a branch that deletes the README of a package and must fail)
- Milestone: M1
- Estimate: S
- Depends on: T02.06.02, T02.06.04, T02.06.06, T02.03.01
- Spec: FR-PLT-040, FR-PLT-029
- Files: .github/workflows/ci.yml, tools/PowerSharp.Eng/Build/BuildPlan.cs
- Done when: A `pack` job on linux-x64 packs all packages with the CI version, packs a second time into another folder and runs `compare-packages`, runs `verify-packages` and SBOM validation, installs every .NET tool package in the output folder and runs its `--version`, uploads packages and SBOMs as artifacts (7-day retention), and is part of `ci-success`.
- Tests: Green run on a PR; a branch that deletes one package README fails the job (link recorded).

### S02.07 — Native build pipeline

- Status: todo
- Milestone: M3
- Priority: P1
- Depends on: T02.03.01
- Spec: FR-PLT-030..039, FR-PLT-047
- Story: As a performance-focused user, I want the optional Rust core built reproducibly for every supported RID, license-checked, sanitizer-tested and packaged next to the managed backend, so that the native accelerator is safe to enable and never required.
- Acceptance criteria:
  1. The Cargo workspace builds with the pinned toolchain; E26 develops the crate inside it without changing the build contract.
  2. Every P0/P1 RID produces one native asset; two builds from different paths are bit-identical.
  3. `cargo-deny` passes with only MIT-compatible licenses, and the native notices file is current.
  4. The `native` workflow runs tests, ABI conformance, AddressSanitizer, Miri and the parity suite.
  5. `PowerSharp.Rendering.Native` contains `runtimes/<rid>/native/` assets and the Apple static libraries, and the managed backend is used where no asset exists.

#### T02.07.01 — Workspace build contract, toolchain pin and placeholder crate

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-032
- Files: native/Cargo.toml, native/rust-toolchain.toml, native/.cargo/config.toml, native/crates/powersharp-render/Cargo.toml, native/crates/powersharp-render/src/lib.rs, native/README.md
- Done when: The workspace root declares `members = ["crates/*"]`, edition 2024, `[workspace.lints]` denying `unsafe_op_in_unsafe_fn` and warnings, and the release profile `panic = "abort"`, `lto = "fat"`, `codegen-units = 1`, `strip = "symbols"`; `rust-toolchain.toml` pins an exact stable version with `rustfmt`, `clippy` and every target of spec 02 §3; `powersharp-render` (`cdylib` + `staticlib`) exports only `psr_abi_version() -> u32`; `native/README.md` records the hand-off: S26.01 replaces the placeholder crate's contents with the C ABI skeleton and owns crate code from then on, while workspace-level files stay with this story.
- Tests: `cargo build --release --locked` and `cargo test --locked` pass on linux-x64; tests/PowerSharp.Rendering.Native.Tests/AbiVersionTests.cs loads the built library and reads the version.

#### T02.07.02 — Reproducible builds and the double-build check

- Status: done
- Estimate: S
- Depends on: T02.07.01
- Spec: FR-PLT-030, FR-PLT-033, NFR-NFR-203
- Files: native/.cargo/config.toml, tools/PowerSharp.Eng/Native/NativeBuild.cs, .github/workflows/native.yml
- Done when: Builds use `--locked`, `--remap-path-prefix` for the workspace, cargo home and rustup home, `SOURCE_DATE_EPOCH` from the commit time, and a build-ID linker flag where the platform supports it; `powersharp-eng native-build --rid <rid> --out <dir>` wraps the build; a `reproducibility` job builds linux-x64, linux-arm64, win-x64 and osx-arm64 twice from different checkout paths and compares SHA-256.
- Tests: The job is green on a dispatched run; a fixture branch that embeds an unremapped `file!()` path makes it fail (links recorded).

#### T02.07.03 — cargo-deny policy and native third-party notices

- Status: review (cargo-deny and cargo-about are green since native run 7; missing is a branch with a GPL crate that must fail)
- Estimate: S
- Depends on: T02.07.01
- Spec: FR-PLT-031, FR-PLT-036, FR-PLT-037
- Files: native/deny.toml, native/about.toml, native/about.hbs, native/THIRD-PARTY-NOTICES.txt, .github/workflows/native.yml
- Done when: `deny.toml` allows only MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, Zlib, ISC and Unicode-3.0, denies RustSec advisories, git sources and path dependencies outside the workspace, and warns on duplicate versions; `cargo about generate` renders `THIRD-PARTY-NOTICES.txt` from the locked graph; the `native` workflow fails on deny findings and when regenerating the notices changes the committed file.
- Tests: Dispatched run green; a fixture branch adding a GPL-licensed crate fails `cargo deny check licenses` (link recorded).

#### T02.07.04 — Desktop and server cross-compile matrix

- Status: todo
- Estimate: M
- Depends on: T02.07.01
- Spec: FR-PLT-034
- Files: .github/workflows/native.yml, tools/PowerSharp.Eng/Native/RidTargets.cs, tests/PowerSharp.Eng.Tests/Native/RidTargetsTests.cs
- Done when: `RidTargets` maps each RID to its Rust target and output name; the matrix builds win-x64, win-x86 and win-arm64 (MSVC on Windows runners), linux-x64, linux-arm64 and linux-arm against glibc 2.17 (`cargo-zigbuild` or a manylinux2014 container), linux-musl-x64 and linux-musl-arm64 (static CRT), osx-arm64 and osx-x64 (separate dylibs); a symbol-version check fails if any Linux glibc asset needs a symbol newer than `GLIBC_2.17`; assets and symbol files upload as `native-<rid>` artifacts.
- Tests: tests/PowerSharp.Eng.Tests/Native/RidTargetsTests.cs asserts the mapping; a dispatched run produces every artifact; `objdump -T` output for linux-x64 recorded in the PR.

#### T02.07.05 — Mobile and WebAssembly native builds

- Status: todo
- Estimate: M
- Depends on: T02.07.04
- Spec: FR-PLT-034
- Files: .github/workflows/native.yml, native/.cargo/config.toml, tools/PowerSharp.Eng/Native/RidTargets.cs
- Done when: Android shared objects build with the NDK for android-arm64, android-arm, android-x64 and android-x86 with 16 KB page alignment; iOS (device and simulator), tvOS and MacCatalyst build as static `.a` libraries; browser-wasm builds an emscripten static library (P3, `continue-on-error`); each uploads as `native-<rid>`.
- Tests: A dispatched run produces every artifact; `llvm-readelf -l` on the android-arm64 asset shows 16 KB alignment (output recorded).

#### T02.07.06 — Native assets in PowerSharp.Rendering.Native

- Status: todo
- Estimate: M
- Depends on: T02.07.05, T02.06.06
- Spec: FR-PLT-047
- Files: src/PowerSharp.Rendering.Native/PowerSharp.Rendering.Native.csproj, src/PowerSharp.Rendering.Native/buildTransitive/PowerSharp.Rendering.Native.targets, eng/package-layouts.json
- Done when: Pack collects downloaded `native-<rid>` artifacts into `runtimes/<rid>/native/`; `buildTransitive` targets add `NativeReference` items (static library, `Kind=Static`, `ForceLoad=true`) for the ios, iossimulator, tvos and maccatalyst RIDs and `NativeFileReference` for browser-wasm; a pack without artifacts fails unless `-p:AllowManagedOnlyNativePackage=true` is passed (local builds), which marks the package description `managed-only`; the verifier layout lists the expected RIDs.
- Tests: tests/PowerSharp.Eng.Tests/Packaging/NativePackageLayoutTests.cs checks fixture packages with and without assets; the AOT smoke app referencing the package uses the native asset on linux-x64 and the managed backend on emulated linux-riscv64 (logs recorded).

#### T02.07.07 — Native workflow: tests, ABI conformance, sanitizers and symbols

- Status: todo
- Estimate: M
- Depends on: T02.07.04, T02.05.08
- Spec: FR-PLT-038, FR-PLT-039, FR-PLT-035
- Files: .github/workflows/native.yml
- Done when: `native.yml` triggers on changes under `native/**`, on the nightly schedule and on dispatch; it runs `cargo fmt --check`, `cargo clippy -- -D warnings`, `cargo test --locked` on each RID that can execute on its runner, the C ABI conformance suite of E26 S26.17 (crate `ps-abi-tests` through `cargo test`, plus the C harness in `native/tests/c-harness` built with gcc, clang or MSVC for the RID and given the golden-file paths of `tests/fixtures/psdl`; until S26.17 lands the harness step builds an empty case table), AddressSanitizer (`-Zsanitizer=address` with a pinned nightly) and `cargo miri test` on linux-x64; symbol files (PDB, split DWARF, dSYM) upload with the build ID in their names; failures use the report-failure action of T02.05.08.
- Tests: Dispatched run green; a fixture branch with an out-of-bounds write in a test fails the AddressSanitizer job (link recorded).

#### T02.07.08 — Rasterizer parity job

- Status: review (green on all four RIDs with the report as artifact in native runs 10 and 11; the runners have no parity corpus, so its pages are inconclusive there)
- Estimate: S
- Depends on: T02.07.07, S36.07, S03.12
- Spec: FR-PLT-039, RR-DLS-002
- Files: .github/workflows/native.yml
- Done when: A `parity` job on win-x64, linux-x64, linux-arm64 and osx-arm64 builds the native asset, runs the parity harness of S36.07 over the conformance scenes of S03.12 and the parity corpus, uploads diff images for failing pages, and fails when the tolerance of spec 03 §7 is exceeded.
- Tests: Dispatched run produces the parity report artifact (link recorded).

### S02.08 — Release workflow

- Status: todo
- Milestone: M3
- Priority: P0
- Depends on: T02.06.02, T02.06.04, T02.06.05, T02.06.06
- Spec: FR-PLT-070..078, FR-AIS-093
- Story: As the project owner, I want a tag to produce a complete, verifiable release (packages, tools, NativeAOT MCP binaries, SBOMs, provenance, docs) or nothing at all, so that every published artifact is traceable to a reviewed commit.
- Acceptance criteria:
  1. A dry run on a `v0.3.0-preview.1` tag performs every stage without publishing; without dry run it publishes NuGet prereleases.
  2. A release contains all packages and symbol packages, both tools, NativeAOT `powersharp-mcp` binaries for Tier 1 and Tier 2 RIDs with SHA-256 checksums, SBOMs and provenance attestations.
  3. Any failing stage publishes nothing.
  4. After publishing, the workflow installs and runs the released packages, tools and one binary from the feeds.
  5. The documentation site for the version is published.

#### T02.08.01 — Tag-driven release workflow

- Status: todo
- Estimate: L
- Depends on: T02.08.02, T02.08.03, T02.08.04, T02.08.05, T02.08.06, T02.08.07, T02.08.08
- Spec: FR-PLT-070, FR-PLT-071, FR-PLT-072, FR-PLT-073, FR-PLT-074
- Files: .github/workflows/release.yml, docs/dev/release.md
- Done when: `release.yml` triggers on tags `v*` and on `workflow_dispatch` (tag and `dry-run` inputs); it checks out the tag, restores in locked mode and runs, as dependent jobs: build and Tier 1 tests, native assets (calling `native.yml`), NativeAOT MCP binaries (T02.08.04), pack with the tag version (T02.08.02), sign per D-005 (T02.08.03), validate (package verifier, package validation, SBOM validation, deterministic-pack comparison), attest (T02.08.05), publish NuGet packages, symbol packages and tools in the protected `release` environment (T02.08.06), create the GitHub release with binaries, checksums, SBOMs and generated notes, publish docs (T02.08.07), and verify the release (T02.08.08); publish jobs run only when every earlier job succeeded and dry run is off; `docs/dev/release.md` documents the procedure, hotfix branches and unlisting a bad release.
- Tests: A dry run on `v0.0.1-preview.1` completes every non-publishing stage; a dry run with a forced validation failure skips all publish jobs (links recorded).

#### T02.08.02 — Release versioning and baseline update

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-029, FR-PLT-041, FR-PLT-076
- Files: tools/PowerSharp.Eng/Release/ReleaseVersion.cs, .github/workflows/_release-version.yml, tests/PowerSharp.Eng.Tests/Release/ReleaseVersionTests.cs
- Done when: `powersharp-eng release-version <tag>` validates SemVer 2 tags (`v1.2.3`, `v1.2.3-preview.4`, `v1.2.3-rc.1`), rejects tags whose commit is not on `main` or a `release/*` branch, and outputs version, prerelease flag and NuGet channel; after a stable release the workflow opens a pull request setting `eng/ReleaseBaseline.props` to the released version.
- Tests: tests/PowerSharp.Eng.Tests/Release/ReleaseVersionTests.cs covers stable, preview, rc, build-metadata and invalid tags.

#### T02.08.03 — Signing stage

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-PLT-073, NFR-NFR-204
- Files: .github/workflows/_sign.yml, tools/PowerSharp.Eng/Release/SigningPlan.cs
- Done when: A called workflow signs packages with `dotnet nuget sign` (author signature with an RFC 3161 timestamp), Windows native DLLs and NativeAOT `.exe` files with Authenticode, and macOS dylibs and binaries with `codesign` plus notarization, using certificates from the protected environment; when D-005 is undecided or the secrets are absent it signs nothing, marks the run `unsigned`, and the release notes say so; `dotnet nuget verify --all` runs on signed packages.
- Tests: A dry run without secrets reports `unsigned` and passes; a run in a fork with a test certificate passes `dotnet nuget verify` (links recorded).

#### T02.08.04 — NativeAOT MCP binaries and checksums

- Status: todo
- Estimate: M
- Depends on: T39.08.03, T02.04.07
- Spec: FR-PLT-071, FR-AIS-093
- Files: .github/workflows/_aot-binaries.yml
- Done when: A called workflow runs the NativeAOT publish defined by E39 (`eng/McpBinaries.targets`, T39.08.03) to build `powersharp-mcp` as a single file for win-x64, linux-x64, linux-arm64 and osx-arm64 (Tier 1) and win-x86, win-arm64, linux-musl-x64, linux-musl-arm64, linux-arm and osx-x64 (Tier 2) on matching runners or containers, archives each as `powersharp-mcp-<version>-<rid>.zip` (Windows) or `.tar.gz`, runs the MCP smoke client of T02.04.07 against every binary its runner can execute, and writes `SHA256SUMS`.
- Tests: A dry run produces all archives and `SHA256SUMS`; `sha256sum -c` passes in the verify stage (link recorded).

#### T02.08.05 — Build provenance attestations

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-PLT-072, NFR-NFR-201
- Files: .github/workflows/_attest.yml, docs/dev/release.md
- Done when: A called workflow with `id-token: write` and `attestations: write` creates SLSA build-provenance attestations for every package, symbol package, binary archive and SBOM using the CI host's attestation action; `docs/dev/release.md` shows how users verify an artifact (`gh attestation verify <file> --repo <owner>/<repo>`).
- Tests: The verify stage of T02.08.08 runs `gh attestation verify` on one package and one binary (link recorded).

#### T02.08.06 — NuGet publishing with short-lived credentials

- Status: todo
- Estimate: S
- Depends on: none
- Spec: FR-PLT-077, FR-PLT-071, NFR-NFR-204
- Files: .github/workflows/_publish-nuget.yml, docs/dev/release.md
- Done when: Publishing runs in environment `release` with required reviewers, exchanges a GitHub OIDC token for a short-lived nuget.org API key through trusted publishing (fallback: an API-key secret scoped to `PowerSharp.*` with push-new-version rights only), pushes `.nupkg` and `.snupkg` with `--skip-duplicate`, and pushes nothing in dry run.
- Tests: A dry run logs the packages it would push; the first real prerelease shows every package on nuget.org (links recorded).

#### T02.08.07 — Documentation site publishing

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-PLT-074, FR-AIX-092
- Files: .github/workflows/_docs.yml, docs/site/README.md, docs/site/config/
- Done when: A called workflow builds the site from `docs/` (user docs, ADRs, spec), an API reference generated from the XML documentation files with the generator chosen in spec 02 open question 6, `llms.txt`/`llms-full.txt` and the JSON schemas from the packages, into a versioned folder (`/v<major.minor>/` plus a `latest` alias), and deploys it to the project's pages site; a dry run uploads the built site as an artifact only.
- Tests: A dry-run step lists required paths in the artifact (`index.html`, the API page for `PowerSharp.Presentation`, `llms.txt`, `schemas/deck-operation.schema.json`) and fails if one is missing.

#### T02.08.08 — Release notes, dry run and post-release verification

- Status: todo
- Estimate: M
- Depends on: none
- Spec: FR-PLT-075, FR-PLT-076, FR-PLT-078
- Files: tools/PowerSharp.Eng/Release/ReleaseNotes.cs, .github/workflows/_verify-release.yml, tests/PowerSharp.Eng.Tests/Release/ReleaseNotesTests.cs
- Done when: `powersharp-eng release-notes <from-tag> <to-tag>` groups merged pull requests by the epic of the task ID in their titles (`T13.01.02:` → E13), lists breaking changes from `PublicAPI.Shipped.txt` diffs and package-validation suppressions, and states signing status; the verify job creates a fresh project, restores `PowerSharp.All` at the released version from nuget.org, installs both tools, runs `powersharp --version`, downloads one binary archive, checks it against `SHA256SUMS`, runs MCP `server/discover`, and runs `gh attestation verify` on one package.
- Tests: tests/PowerSharp.Eng.Tests/Release/ReleaseNotesTests.cs with a fixture pull-request list and API diff; the verify job runs after the first prerelease (link recorded).

### S02.09 — Build-time and size budgets

- Status: todo
- Milestone: M2
- Priority: P2
- Depends on: T02.04.01
- Spec: NFR-PLT-001..005
- Story: As a maintainer, I want build time, CI duration and the size of assemblies and NativeAOT apps measured continuously against budgets, so that the build stays fast and apps that use PowerSharp stay small.
- Acceptance criteria:
  1. Nightly records clean-build time, no-op incremental build time, CI duration, library assembly sizes and the NativeAOT smoke sizes per profile in the E35 trend store.
  2. Build-time budgets fail when exceeded; size budgets are gated by the E35 size check (T35.08.05) from these measurements.
  3. A size increase over 2% comes with a report of the largest contributors.

#### T02.09.01 — Build-time budgets and measurement records

- Status: done
- Estimate: S
- Depends on: T35.02.04
- Spec: NFR-PLT-001, NFR-PLT-003, NFR-PLT-005
- Files: eng/build-budgets.json, tools/PowerSharp.Eng/Budgets/BuildBudgets.cs, tools/PowerSharp.Eng/Budgets/MeasurementWriter.cs, tests/PowerSharp.Eng.Tests/Budgets/BuildBudgetTests.cs
- Done when: `eng/build-budgets.json` lists clean build 240 s, no-op build 30 s and CI duration 25 min, each with its requirement ID and an `enforced` flag; `powersharp-eng measure` writes measurements in the benchmark-result schema of T35.02.04 so the E35 trend store and reports ingest them; evaluation returns pass, warn at ≥ 90%, or fail when enforced and over.
- Tests: tests/PowerSharp.Eng.Tests/Budgets/BuildBudgetTests.cs covers pass, warn, fail, unenforced overrun (warn) and malformed budget files.

#### T02.09.02 — Clean-build timing job

- Status: review (first night of the job clean-build)
- Estimate: S
- Depends on: T02.09.01, T35.09.06
- Spec: NFR-PLT-001
- Files: .github/workflows/nightly.yml
- Done when: A nightly job on a 4-core linux-x64 runner does a fresh clone with a warm NuGet cache, `dotnet build-server shutdown`, then a timed Release build with a binary log; the measurement goes to the E35 trend store and is evaluated against its budget; the binlog uploads as an artifact.
- Tests: A dispatched nightly shows the measurement in the job summary and the trend store (link recorded).

#### T02.09.03 — No-op incremental build check

- Status: todo
- Estimate: S
- Depends on: T02.09.02
- Spec: NFR-PLT-003
- Files: tools/PowerSharp.Eng/Budgets/IncrementalCheck.cs, .github/workflows/nightly.yml, tests/PowerSharp.Eng.Tests/Budgets/IncrementalCheckTests.cs
- Done when: After the timed build a second build with a binary log runs; `powersharp-eng check-incremental <binlog>` fails if any `CoreCompile` or `GenerateNuspec` target executed, listing the projects and the input that triggered it, and records the duration against the 30 s budget.
- Tests: tests/PowerSharp.Eng.Tests/Budgets/IncrementalCheckTests.cs with fixture binlogs (one clean no-op, one with a recompiled project).

#### T02.09.04 — NativeAOT size profiles and assembly sizes

- Status: todo
- Milestone: M3
- Estimate: M
- Depends on: T02.09.01, T02.04.06
- Spec: NFR-PLT-002, NFR-PLT-004
- Files: tests/PowerSharp.Aot.Smoke/PowerSharp.Aot.Smoke.csproj, tests/PowerSharp.Aot.Smoke/Profiles.props, .github/workflows/nightly.yml
- Done when: Three AOT profiles of the smoke app (load/save only, plus render, plus PDF, selected by a `SmokeProfile` property that removes unused steps) publish on linux-x64 with `IlcGenerateMstatFile=true`; the job records each binary size (budgets 25, 35 and 40 MB) and every library assembly size (`PowerSharp.dll` budget 12 MB) as measurements that the size check of T35.08.05 gates; mstat files upload as artifacts.
- Tests: A dispatched nightly shows all sizes in the job summary and the trend store (link recorded).

#### T02.09.05 — Build-time gates and CI duration warning

- Status: todo
- Estimate: S
- Depends on: T02.09.03
- Spec: NFR-PLT-001, NFR-PLT-003, NFR-PLT-005
- Files: .github/workflows/nightly.yml, .github/workflows/ci.yml
- Done when: Nightly fails on enforced build-time overruns with the budget name and values; the `ci-success` job records the workflow's duration as a measurement and writes a warning to the run summary above 25 minutes.
- Tests: A dispatched nightly with a temporarily lowered budget fails with the expected message (link recorded).

#### T02.09.06 — Size regression report

- Status: todo
- Milestone: M3
- Estimate: M
- Depends on: T02.09.04
- Spec: NFR-PLT-002, NFR-PLT-004
- Files: tools/PowerSharp.Eng/Budgets/MstatReader.cs, tools/PowerSharp.Eng/Budgets/SizeDiff.cs, tests/PowerSharp.Eng.Tests/Budgets/SizeDiffTests.cs
- Done when: `powersharp-eng size-diff <base.mstat> <head.mstat>` reads mstat files with `System.Reflection.Metadata`, aggregates code and data size by assembly, namespace and type, and prints the 20 largest increases; nightly runs it against the previous night when any size grew by more than 2% and attaches the report to the job summary and failure issue.
- Tests: tests/PowerSharp.Eng.Tests/Budgets/SizeDiffTests.cs with two fixture mstat files and the expected top entries.

### S02.10 — Nightly quality jobs

- Status: todo
- Milestone: M2
- Priority: P0
- Depends on: T02.03.01
- Spec: FR-PLT-056
- Story: As a maintainer, I want the slow quality checks (visual regression, conformance corpus, veraPDF, performance, fuzzing) to run every night with artifacts and automatic issues, so that regressions surface within a day without slowing pull requests.
- Acceptance criteria:
  1. Each quality check runs as its own nightly job with downloadable artifacts.
  2. A regression in any job opens or updates its issue through the report-failure action.
  3. The E35 performance suite runs in the same nightly window and its status appears in the nightly summary.

#### T02.10.01 — Visual regression job

- Status: todo
- Estimate: S
- Depends on: S36.04
- Spec: FR-PLT-056
- Files: .github/workflows/nightly.yml
- Done when: A `visual` job on linux-x64 runs the visual regression harness of S36.04 over the visual corpus, uploads the HTML report with expected, actual and diff images for failing pages, and fails on threshold violations.
- Tests: A dispatched run produces the report artifact; a fixture branch changing the miter limit default fails the job (links recorded).

#### T02.10.02 — Conformance corpus job

- Status: todo
- Estimate: S
- Depends on: T36.02.04, T36.02.06, T36.02.07, T36.02.09, S36.03
- Spec: FR-PLT-056
- Files: .github/workflows/nightly.yml
- Done when: A `conformance` job restores the corpus through the pipeline of S36.02 (license manifest checked first), runs the round-trip harness of S36.03 over the full corpus, uploads per-file results and XML diffs, and fails on failures that are not in the stored baseline.
- Tests: A dispatched run produces the results artifact (link recorded).

#### T02.10.03 — veraPDF validation job

- Status: todo
- Milestone: M3
- Estimate: S
- Depends on: S27.01, S36.05
- Spec: FR-PLT-056
- Files: .github/workflows/nightly.yml, tests/PowerSharp.Conformance/pdf-profiles.json
- Done when: A `verapdf` job installs a pinned veraPDF release, exports the PDF conformance fixtures, validates each output with the profile recorded for it in `pdf-profiles.json` (PDF/A-4 and PDF/UA-2 first, older profiles as E27 adds them), uploads the machine-readable reports and fails on any rule failure; outputs without a profile are counted and skipped.
- Tests: A dispatched run produces the reports (link recorded).

#### T02.10.04 — Performance suite in the nightly status

- Status: review (first night that calls perf-nightly.yml)
- Estimate: XS
- Depends on: T35.09.06
- Spec: FR-PLT-056
- Files: .github/workflows/nightly.yml, .github/workflows/perf-nightly.yml
- Done when: `nightly.yml` calls the E35 nightly performance workflow as a reusable workflow so its result appears in the nightly run and summary; regression detection and issues stay with T35.09.03.
- Tests: A dispatched nightly shows the performance job and its trend-store update (link recorded).

#### T02.10.05 — Time-boxed fuzzing job

- Status: todo
- Estimate: S
- Depends on: S36.06
- Spec: FR-PLT-056
- Files: .github/workflows/nightly.yml
- Done when: A `fuzz` job runs every harness of S36.06 for a fixed time each (default 10 minutes, total under 60 minutes), uploads crashing and timeout inputs minimized by the harness, and opens one issue per new unique crash signature.
- Tests: A dispatched run produces the corpus and crash artifacts (link recorded).

### S02.11 — Developer documentation and environment

- Status: todo
- Milestone: M0
- Priority: P1
- Depends on: T02.03.06
- Spec: FR-PLT-028, FR-PLT-010, FR-PLT-050
- Story: As a new contributor or coding agent, I want build, CI and platform documentation and a ready-made development container, so that I can build, test and debug PowerSharp within minutes on any machine.
- Acceptance criteria:
  1. Following `docs/dev/building.md` on a clean machine builds and tests the solution.
  2. `docs/dev/ci.md` explains every workflow, required check and artifact.
  3. `docs/platforms.md` states the support tier, CI coverage and native-core status of every RID.
  4. Opening the repository in the dev container gives a working SDK, Rust toolchain and restored solution.

#### T02.11.01 — Building guide

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-028
- Files: docs/dev/building.md
- Done when: The guide covers prerequisites (pinned SDK, optional workloads for the Android, Apple and WASM hosts, the Rust toolchain for `native/`), every `Build.cs` command with examples, running one test project or one test, publishing the AOT smoke app, packing locally, and troubleshooting locked-restore and format failures.
- Tests: Manual: a reviewer follows the guide on clean Windows and Linux machines and records the result in the PR.

#### T02.11.02 — CI guide

- Status: done (describe the ci jobs once T02.03.01 lands)
- Estimate: S
- Depends on: none
- Spec: FR-PLT-050, FR-PLT-051, FR-PLT-055
- Files: docs/dev/ci.md
- Done when: The guide lists each workflow (`ci`, `nightly`, `weekly`, `native`, `release`, `scorecard`) with triggers, jobs, the required check, artifacts and retention, how to reproduce each job with `Build.cs`, how failure issues work, and how to re-run or dispatch a workflow.
- Tests: A step in the `format` job checks that every job ID in `.github/workflows/*.yml` appears in `docs/dev/ci.md`.

#### T02.11.03 — Platform support matrix for users

- Status: done
- Estimate: S
- Depends on: none
- Spec: FR-PLT-010, FR-PLT-011
- Files: docs/platforms.md
- Done when: The page lists every RID of spec 02 §3 with tier, CI coverage, native-core availability and known limitations (browser-wasm without threads, WASI best effort, emulated RIDs), and explains how PowerSharp falls back to the managed backend.
- Tests: Manual review against spec 02 §3.

#### T02.11.04 — Development container

- Status: review (container not yet run: Build.cs test inside it unverified)
- Estimate: S
- Depends on: none
- Spec: FR-PLT-028
- Files: .devcontainer/devcontainer.json, .devcontainer/post-create.sh
- Done when: The container uses a Microsoft .NET 10 dev container image, installs the Rust toolchain pinned in `native/rust-toolchain.toml`, sets `DOTNET_CLI_TELEMETRY_OPTOUT=1`, and `post-create.sh` runs `Build.cs restore`; `Build.cs test` passes inside it.
- Tests: Manual: open the repository in a dev container host and run `dotnet run tools/Build/Build.cs -- test` (output recorded in the PR).
