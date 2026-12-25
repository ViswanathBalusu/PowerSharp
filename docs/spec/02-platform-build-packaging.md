# 02. Platform, dependencies, build, packaging and CI

Status: Draft 0.1 · Area code: PLT · Epic: [E02](../backlog/E02-build-packaging-ci.md) · Depends on: [00](00-overview.md), [01](01-architecture.md)

## 1. Scope

Which platforms PowerSharp supports and how, which dependencies are allowed, repository layout, build configuration, native (Rust) build, NuGet packaging, versioning and continuous integration.

## 2. Dependency policy

### 2.1 Runtime (shipped) dependencies

Library packages MAY depend only on:

| Dependency | Source | Used for |
|---|---|---|
| .NET 10 shared framework (`Microsoft.NETCore.App`) | Inbox | Everything: `System.IO.Compression` (Deflate, ZLib, Brotli, `ZipArchive` incl. Zip64), `System.Xml`, `System.Text.Json`, `System.Security.Cryptography`, `System.Formats.Asn1`, `System.Text.Encoding.CodePages`, `System.Numerics`, `System.Runtime.Intrinsics`, `System.Globalization`, `TimeProvider`, `System.Diagnostics` |
| `System.Security.Cryptography.Xml` | Microsoft (dotnet/runtime) | XML digital signatures for OPC ([32](32-security.md)) |
| `System.Security.Cryptography.Pkcs` | Microsoft (dotnet/runtime) | CMS/PKCS#7 for VBA and PDF signatures |
| `System.IO.Hashing` | Microsoft (dotnet/runtime) | CRC-32 (PNG, ZIP verification), XxHash for cache keys |
| `System.Numerics.Tensors` | Microsoft (dotnet/runtime) | `TensorPrimitives` SIMD kernels in imaging and raster |

Package-scoped additions (only the named package may reference the dependency; a project that references the named package inherits what it brings in):

| Dependency | Package | Used for |
|---|---|---|
| `Microsoft.Extensions.AI.Abstractions` | `PowerSharp.Ai`, `PowerSharp.Agents` | `IChatClient`, `IEmbeddingGenerator`, `AIFunction` ([39](39-ai-services-mcp.md)); the deck agent loop ([41](41-agent-host-web-app.md)) |
| `Microsoft.ML.Tokenizers` | `PowerSharp.Ai.Tokenizers` | Exact token counts for budgeting |
| ASP.NET Core shared framework | `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A` | Streamable HTTP transport; the AG-UI and A2A endpoints, written in-house on this framework ([41](41-agent-host-web-app.md); the extension to the two adapter packages is pending owner decision D-108) |
| `ModelContextProtocol` 2.x (official MCP C# SDK, maintained by the MCP project with Microsoft, Apache-2.0) | `PowerSharp.Mcp` | Pending owner decision D-012; the 2.x line implements MCP revision 2026-07-28; otherwise an in-house MCP implementation |
| `ModelContextProtocol.AspNetCore` and `ModelContextProtocol.Extensions.Tasks`, same version as `ModelContextProtocol` (same source and license) | none today; only `PowerSharp.Mcp` may reference them | Approved by [ADR-0012](adr/0012-mcp-http-and-tasks-packages.md) as the alternative to the in-house HTTP endpoint and task store of [39](39-ai-services-mcp.md) §7; they enter `eng/dependency-allowlist.json` only when they are referenced |
| `System.Formats.Cbor` | `PowerSharp.Provenance` | CBOR/COSE for C2PA manifests ([40](40-enhancements.md)); pending owner decision D-016 |
| `Microsoft.CodeAnalysis.CSharp` (build-time analyzer reference) | `PowerSharp.Generators` | Source generator; never a runtime dependency of user apps |

Adding anything else needs an ADR approved by the project owner. Third-party packages (SkiaSharp, ImageSharp, HarfBuzzSharp, BouncyCastle, Open XML SDK and so on) are not allowed at runtime. The Open XML SDK exclusion is recorded in ADR-0002.

Not on the list, by decision: the `AGUI.*` and `A2A*` protocol packages, which are not published by Microsoft (the alternative of D-108, [ADR-0010](adr/0010-agent-host-and-web-app.md)), and every vendor model SDK (D-110).

Applications under `/apps` are not library packages and are never packed for NuGet. `PowerSharp.AgentServer` references the library packages and the ASP.NET Core shared framework, otherwise follows this allow-list and is audited like a library (FR-PLT-005); the web app follows section 2.4.

### 2.2 Build-time and test-time dependencies

Not shipped and not referenced by library assemblies at runtime:

| Dependency | Use | Status |
|---|---|---|
| `Microsoft.CodeAnalysis.PublicApiAnalyzers` | Public API baselines | Allowed |
| `Microsoft.SourceLink.GitHub` (or the host's SourceLink) | Source link | Allowed |
| `Microsoft.Sbom.Targets` | SBOM generation | Allowed |
| `MSTest.Sdk`, `Microsoft.Testing.Platform` and Microsoft.Testing extensions (coverage, TRX, crash/hang dumps) | Tests | Allowed (ADR-0004) |
| `Microsoft.DotNet.ApiCompat.Task` / package validation | Breaking-change checks | Allowed |
| `Microsoft.CodeAnalysis.BannedApiAnalyzers` | Banned-API enforcement ([01](01-architecture.md) FR-ARC-080) | Allowed |
| `Microsoft.CodeAnalysis.CSharp` and the Roslyn analyzer and source-generator testing packages | PowerSharp analyzers ([01](01-architecture.md)) and `PowerSharp.Generators` tests ([40](40-enhancements.md)) | Allowed |
| `BenchmarkDotNet` | Benchmarks | Owner decision (ADR-0004 lists the in-house alternative) |
| `SharpFuzz` + libFuzzer | Coverage-guided fuzzing | Owner decision; fallback is the in-house mutation fuzzer ([36](36-testing-conformance.md)) |

External tools used by CI (not packages): Rust toolchain and cross-compilers, veraPDF (PDF/A and PDF/UA validation), LibreOffice (cross-check), optional Microsoft PowerPoint on a Windows runner for reference renders.

### 2.3 Rust dependencies

The Rust core ([26](26-native-core.md)) may use crates under MIT, Apache-2.0, BSD-2/3-Clause, Zlib, ISC or Unicode-3.0 licenses, vetted with `cargo-deny`. It must not use crates that do file or network I/O, spawn threads outside its own pool, or link system libraries beyond the C runtime.

### 2.4 Web app (npm) dependencies

The web app and the MCP Apps deck viewer of [41](41-agent-host-web-app.md) are built with the Node.js toolchain. That toolchain is confined to `/apps/web` and governed like the Rust one: an allow-list, a lock file and automated checks. The policy is pending owner decision D-109.

Shipped to a browser (the production closure):

| Package | Used for | Status |
|---|---|---|
| `svelte` | The web app's and the viewer's UI framework (D-104) | Allowed |
| `@ag-ui/client` and its dependency closure | The official AG-UI client behind the web app's transport interface ([41](41-agent-host-web-app.md) FR-AGT-402) | Allowed while its closure passes the checks below; otherwise the transport written in the repository is used and the package stays a development dependency for the interoperability test |
| `@a2ui/lit`, `@a2ui/web_core` and their closure | The official A2UI renderer, loaded only as the fallback of [41](41-agent-host-web-app.md) FR-AGT-435 | Optional (P2); same condition |

Development only, never shipped: `typescript`, `vite`, `@sveltejs/vite-plugin-svelte`, `svelte-check`, `eslint` with its Svelte and TypeScript plugins, `vitest`, `@playwright/test`, `@axe-core/playwright`, `vite-plugin-singlefile`, an official A2A client SDK for the interoperability test ([41](41-agent-host-web-app.md) TR-AGT-006), a CycloneDX SBOM generator and a license checker. External tools used by the `web` workflow (not packages): a Node.js LTS release and the browsers that Playwright downloads.

Rules:

- Licenses: MIT, Apache-2.0, BSD-2-Clause, BSD-3-Clause, ISC or 0BSD, for the production and the development closure.
- `package-lock.json` is committed, versions are exact, the only registry is registry.npmjs.org, and CI installs with `npm ci --ignore-scripts`. A package that needs an install script is not allowed.
- Adding a package to the production closure needs the same approval as a NuGet package (an ADR approved by the owner).
- No .NET project runs npm. Nothing from npm reaches a NuGet package except one generated file: the deck viewer document embedded in `PowerSharp.Mcp` ([41](41-agent-host-web-app.md) section 6.9). It contains compiled Svelte code (MIT), is reproducible from the lock file, and is listed in that package's third-party notices.

## 3. Platform matrix

PowerSharp library code (managed) MUST run on every RID .NET 10 supports. Tiers say how much CI covers each RID.

| RID | Tier | Managed | Native core | CI |
|---|---|---|---|---|
| `win-x64` | 1 | Yes | P0 (M7) | Every PR: build, unit, integration, AOT smoke |
| `linux-x64` (glibc ≥ 2.17) | 1 | Yes | P0 | Every PR + visual regression nightly |
| `linux-arm64` | 1 | Yes | P0 | Every PR |
| `osx-arm64` | 1 | Yes | P0 | Every PR |
| `win-x86` | 2 | Yes | P1 | Nightly |
| `win-arm64` | 2 | Yes | P1 | Nightly |
| `linux-musl-x64` | 2 | Yes | P1 | Nightly (Alpine container) |
| `linux-musl-arm64` | 2 | Yes | P1 | Nightly |
| `linux-arm` | 2 | Yes | P1 | Nightly (emulated) |
| `osx-x64` | 2 | Yes | P1 | Nightly |
| `android-arm64`, `android-x64`, `android-arm`, `android-x86` | 3 | Yes | P2 (static `.so` per ABI) | Weekly build + emulator smoke |
| `ios-arm64`, `iossimulator-arm64/x64`, `tvos-*`, `maccatalyst-*` | 3 | Yes | P2 (static library, `DllImport("__Internal")`) | Weekly build + simulator smoke |
| `browser-wasm` | 3 | Yes (no threads assumed) | P3 (emscripten static lib) | Weekly build + headless browser smoke |
| `wasi-wasm` | 3 | Best effort | No | Weekly build |
| `linux-riscv64`, `linux-loongarch64` | 3 | Best effort | P3 | Weekly build (emulated) |

Platform rules:

- No library code branches on OS except font discovery defaults ([12](12-fonts-text-layout.md)) and temporary-directory defaults. Both are overridable.
- No library code assumes threads exist (WASM). Parallel APIs fall back to sequential when `!Thread.IsThreadPoolThread` support is absent (`RuntimeFeature`/`OperatingSystem.IsBrowser()` check).
- File paths are handled with `Path` APIs only; nothing assumes `\` or drive letters.

## 4. Repository layout

```
/AGENTS.md                      handoff and rules for agents
/README.md
/global.json                    SDK 11.0.x (builds net10.0), rollForward latestFeature
/Directory.Build.props          shared MSBuild settings (section 5)
/Directory.Build.targets
/Directory.Packages.props       central package management
/.editorconfig
/nuget.config                   nuget.org only, package source mapping
/PowerSharp.slnx
/src/<Assembly>/                one folder per assembly in 01 §3
/apps/agent-server/             ASP.NET Core agent server (41); in the solution, never packed
/apps/web/                      Svelte web app and deck viewer source (41); npm toolchain, not in the solution
/native/                        Cargo workspace for the Rust core
/tests/<Assembly>.Tests/        unit tests per assembly
/tests/PowerSharp.Integration.Tests/
/tests/PowerSharp.Conformance/  corpus-driven round-trip and validator tests
/tests/PowerSharp.Aot.Smoke/    NativeAOT smoke app
/tests/PowerSharp.Smoke.*/      smoke scenario library and platform smoke hosts (ADR-0005 exceptions)
/tests/scenes/                  display-list conformance scenes (03)
/tests/fixtures/                golden files shared by managed and native tests (for example psdl/)
/benchmarks/PowerSharp.Benchmarks/
/fuzz/                          fuzz harnesses and seed corpora
/corpus/                        licensed test documents (see 36)
/samples/                       runnable samples per feature area, built and run in CI
/eng/                           shared MSBuild targets, packaging and release scripts
/tools/                         build and backlog tooling (C# file-based apps)
/docs/                          spec, backlog, research, ADRs, user docs
```

The `Aspose.Slides/` folder and any other third-party binaries MUST NOT be committed (`.gitignore`).

## 5. Build configuration

`Directory.Build.props` MUST set for every project:

| Property | Value |
|---|---|
| `TargetFramework` | `net10.0` (exceptions in [ADR-0005](adr/0005-single-target-net10.md): `netstandard2.0` for generators and analyzers, platform TFMs for smoke hosts) |
| `LangVersion` | `14` (or `latest` once C# 14 is the SDK default) |
| `Nullable` | `enable` |
| `ImplicitUsings` | `disable` for libraries |
| `TreatWarningsAsErrors` | `true` |
| `AnalysisLevel` | `latest-recommended` |
| `EnforceCodeStyleInBuild` | `true` |
| `IsAotCompatible` | `true` (libraries) |
| `IsTrimmable` | `true` (libraries) |
| `Deterministic`, `ContinuousIntegrationBuild` | `true` in CI |
| `GenerateDocumentationFile` | `true` (libraries) |
| `InvariantGlobalization` | `true` for test and AOT smoke apps, to prove no culture dependency |
| `ManagePackageVersionsCentrally` | `true` |
| `RestorePackagesWithLockFile` | `true`; CI uses locked mode |

Unsafe code is allowed only in `PowerSharp.Graphics`, `PowerSharp.Imaging`, `PowerSharp.Rendering` and `PowerSharp.Rendering.Native`, and every `unsafe` block needs a comment stating its bounds argument.

## 6. Native (Rust) build

- Cargo workspace at `/native` with crate `powersharp-render` (C ABI, `cdylib` + `staticlib`).
- Pinned toolchain via `rust-toolchain.toml`; `panic = "abort"`, `lto = "fat"`, `codegen-units = 1`, `strip = "symbols"` in release; separate symbol files published as CI artifacts.
- Reproducible builds: `--remap-path-prefix`, `SOURCE_DATE_EPOCH`, locked `Cargo.lock`.
- Cross-compilation: Windows MSVC targets on Windows runners; Linux glibc targets built against glibc 2.17 (manylinux2014 container or `cargo-zigbuild`); musl targets statically linked; Apple targets on macOS runners (universal binaries are not used; one asset per RID); Android via NDK; iOS/tvOS/MacCatalyst as static libraries.
- Each build runs the native test suite and the C ABI conformance tests ([26](26-native-core.md)).

## 7. Packaging

| Package | Contents |
|---|---|
| `PowerSharp.Primitives`, `PowerSharp.Graphics`, `PowerSharp.Packaging`, `PowerSharp.Text`, `PowerSharp.Imaging`, `PowerSharp`, `PowerSharp.Rendering` | One assembly each |
| `PowerSharp.Rendering.Native` | Binding assembly + `runtimes/<rid>/native/` assets for every RID with a native build; iOS/tvOS/MacCatalyst static libraries via `buildTransitive` targets that add `NativeReference` items |
| `PowerSharp.Export.Pdf`, `.Xps`, `.Svg`, `.Web`, `PowerSharp.Import.Pdf`, `.Html`, `PowerSharp.Conversion` | One assembly each |
| `PowerSharp.Ai`, `PowerSharp.Ai.Tokenizers` | AI features and tool functions ([39](39-ai-services-mcp.md)) |
| `PowerSharp.Import.Markdown`, `PowerSharp.Provenance` | Markdown-to-deck and C2PA provenance ([40](40-enhancements.md)) |
| `PowerSharp.Generators` | Analyzer package (source generator for typed templates), `DevelopmentDependency=true` |
| `PowerSharp.Mcp` | MCP server library; `powersharp-mcp` .NET tool; NativeAOT single-file binaries per Tier 1/2 RID as release assets |
| `PowerSharp.Agents`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A` | Agent host and the AG-UI and A2A adapters ([41](41-agent-host-web-app.md)), one assembly each |
| `PowerSharp.All` | Meta-package (includes `PowerSharp.Ai` and `PowerSharp.Agents`; excludes `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`, which need the ASP.NET Core shared framework) |
| Agent server (not a NuGet package) | Release archive with `PowerSharp.AgentServer` and the built web app ([41](41-agent-host-web-app.md) FR-AGT-367) |
| `PowerSharp.Cli` | .NET tool (`powersharp`) |
| `PowerSharp.SpecTool` (repository tool, never published) | .NET tool (`powersharp-spec`) packed only into the local tool feed so `dotnet tool run powersharp-spec` works in the repository ([00](00-overview.md) FR-GEN-004, E00 T00.03.01) |

Package rules:

- SemVer 2. All packages in a release share one version.
- Package validation on (`EnablePackageValidation`) with the previous release as baseline after 1.0.
- Symbols as `.snupkg`; SourceLink; SBOM; README and license expression in every package.
- Native packages carry a `THIRD-PARTY-NOTICES.txt` generated from `cargo-deny`/`cargo about` output.

## 8. Continuous integration

| Workflow | Trigger | Jobs |
|---|---|---|
| `ci` | PR, push to main | Format check; build; unit and integration tests on Tier 1 RIDs; layering test; public API check; AOT smoke publish+run on Tier 1 |
| `nightly` | Schedule | Tier 2 tests; visual regression; conformance corpus; veraPDF; performance suite with trend storage; fuzzing (time-boxed) |
| `native` | Changes under `/native` or nightly | Cargo build and test for every native RID; ABI conformance; parity tests against the managed backend; sanitizers (ASan/UBSan on Linux x64) |
| `weekly` | Schedule | Tier 3 builds and smoke tests (Android, iOS, WASM, RISC-V) |
| `web` | Changes under `/apps` or in the agent packages, and nightly | `npm ci --ignore-scripts`; type check, lint and unit tests; build with size budgets; license, advisory and allow-list checks; SBOM; end-to-end, accessibility and protocol interoperability tests against the agent server; deck viewer staleness check ([41](41-agent-host-web-app.md)) |
| `release` | Tag | Pack, sign, validate, publish packages and tool; publish docs |

CI results that gate merge: everything in `ci`. Nightly regressions open issues automatically.

## 9. Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PLT-001 | Library packages MUST depend only on the shared framework and the allow-list in section 2.1. | P0 | M0 | C |
| FR-PLT-002 | CI MUST fail if a library's resolved runtime dependency closure contains a package outside the allow-list. | P0 | M0 | C |
| FR-PLT-003 | `Aspose.Slides/` and other third-party binaries MUST be ignored by version control. | P0 | M0 | M |
| FR-PLT-010 | All library code MUST run on every RID in section 3 using the managed backend only. | P0 | M0–M7 | C |
| FR-PLT-011 | Tier 1 RIDs MUST run the full test suite on every PR; Tier 2 nightly; Tier 3 weekly smoke. | P0 | M0 | C |
| FR-PLT-012 | Library code MUST NOT assume multithreading is available (browser-wasm). | P0 | M2 | U |
| FR-PLT-020 | Every project MUST use the settings in section 5. | P0 | M0 | C |
| FR-PLT-021 | An AOT smoke app MUST publish with `PublishAot=true` and run load → edit → save → render → PDF on each Tier 1 RID with zero AOT warnings. | P0 | M3 | C |
| FR-PLT-030 | The native build MUST produce reproducible binaries for each RID marked P0/P1 in section 3. | P1 | M7 | C |
| FR-PLT-031 | The Rust dependency tree MUST pass `cargo-deny` license and advisory checks. | P0 | M7 | C |
| FR-PLT-040 | Packages MUST follow section 7, including SBOM, symbols and SourceLink. | P0 | M7 | C |
| FR-PLT-041 | Package validation MUST run against the previous public release after 1.0. | P1 | M7 | C |
| FR-PLT-050 | CI workflows MUST exist as in section 8. | P0 | M0 | M |
| NFR-PLT-001 | A clean build of all managed projects MUST finish in under 4 minutes on a 4-core CI runner. | P2 | M2 | B |
| NFR-PLT-002 | The `PowerSharp` core assembly MUST NOT exceed 12 MB; a trimmed NativeAOT app that loads and saves PPTX MUST stay under 25 MB on linux-x64. | P2 | M7 | B |
| TR-PLT-001 | A dependency-audit test MUST list every package in each library's runtime closure and compare it with section 2.1. | P0 | M0 | U |

### 9.1 Detailed requirements

Added with the E02 backlog so each task cites a precise rule. They refine the rows above and do not change their meaning.

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-PLT-004 | The allow-list MUST be kept in machine-readable form in `eng/dependency-allowlist.json` with, per entry: package or framework ID, the PowerSharp packages allowed to use it (`*` for every library package), scope (`runtime` or `build`), expected license expression and the ADR or chapter section that approves it. | P0 | M0 | C |
| FR-PLT-005 | The dependency audit MUST compute the runtime closure of each packable project, and of each application under `/apps`, from its `project.assets.json` (every target and RID), excluding `PrivateAssets="all"`, analyzer-only and `DevelopmentDependency` packages, and MUST report each violation with project, package, version and the reference chain that brought it in. | P0 | M0 | C |
| FR-PLT-006 | Framework references MUST be audited like packages: `Microsoft.NETCore.App` for every library, `Microsoft.AspNetCore.App` only for `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A` and the application `PowerSharp.AgentServer`, and no other shared framework. | P0 | M0 | C |
| FR-PLT-007 | Build- and test-time packages (section 2.2) MUST be listed with scope `build` and MUST NOT appear in any library's runtime closure or in a packed `.nuspec` dependency group. | P0 | M0 | C |
| FR-PLT-008 | Every runtime dependency MUST declare an MIT-compatible license expression (MIT, Apache-2.0, BSD-2-Clause or BSD-3-Clause) in its `.nuspec` (ADR-0009); the audit MUST fail on any other expression and on packages that declare only a license URL unless the allow-list entry records a reviewed exception. | P0 | M0 | C |
| FR-PLT-009 | Every allow-list entry MUST cite an approved ADR or chapter section, and the audit MUST fail on entries without one. | P1 | M0 | C |
| FR-PLT-013 | Library code MUST NOT call `OperatingSystem.Is*`, `RuntimeInformation.IsOSPlatform` or `RuntimeInformation.OSDescription` outside the font-discovery defaults, the temporary-directory defaults, the parallelism policy the final path of an opened file in the sandbox of the MCP server (S39.07), and the path comparison of the directory export output (whose case sensitivity follows the operating system's default file system, so that a path differing only in case cannot escape the output root; added for T27.02.03), and the check whether a save goes to the source file that is still open, for the same reason (added for T21.22.01), and the library probing of the native core, whose file name, portable RID and static linking depend on the operating system ([26] section 4.4; added for T26.04.02); a source-policy check in CI MUST enforce the list of allowed files. | P1 | M0 | C |
| FR-PLT-014 | One parallelism policy in `PowerSharp.Primitives` MUST decide whether library work may run in parallel; it MUST choose sequential execution on browser-wasm and wasi-wasm and when the AppContext switch `PowerSharp.Threading.ForceSequential` is set, and every parallel library API MUST consult it. | P0 | M2 | U |
| FR-PLT-015 | A shared smoke scenario MUST run on every Tier 3 host (Android emulator `android-x64`, iOS simulator, MacCatalyst, browser-wasm in a headless browser, wasi-wasm under a WASI runtime) with the same steps as the AOT smoke app at the current milestone. | P1 | M0 | C |
| FR-PLT-016 | Emulated RIDs (`linux-arm` nightly; `linux-riscv64` and `linux-loongarch64` weekly) MUST run the smoke scenario and the unit tests tagged `Portable` under QEMU user-mode emulation; results for best-effort RIDs MUST be reported but MUST NOT fail the workflow. | P2 | M0 | C |
| FR-PLT-017 | Tests that exercise file paths MUST run on Windows and on a case-sensitive Linux file system, and library code MUST build and split paths only with `Path` APIs. | P1 | M0 | U |
| FR-PLT-022 | `global.json` MUST pin the .NET SDK version chosen by decision D-112 (an SDK 11.0 feature band that builds the `net10.0` target) with `rollForward: latestFeature` and `allowPrerelease: false`, and MUST select Microsoft.Testing.Platform as the `dotnet test` runner. | P0 | M0 | C |
| FR-PLT-023 | `.editorconfig` MUST define formatting and code-style rules (indentation, LF line endings, UTF-8 without BOM, final newline, file-scoped namespaces, `using` directives outside namespaces, braces, `var` preferences, naming rules for types, members, fields, constants and type parameters) with severities, and `dotnet format --verify-no-changes` MUST pass in CI. | P0 | M0 | C |
| FR-PLT-024 | `nuget.config` MUST clear inherited sources and credentials, declare nuget.org as the only source, and enable package source mapping with patterns that cover every package ID used. | P0 | M0 | C |
| FR-PLT-025 | Every package version MUST be declared once in `Directory.Packages.props`; floating versions, `VersionOverride` and project-level versions MUST fail the build; each project's `packages.lock.json` MUST be committed and CI MUST restore in locked mode. | P0 | M0 | C |
| FR-PLT-026 | `Directory.Build.targets` MUST enforce per-project policy: `AllowUnsafeBlocks` only in the four assemblies named in section 5, `IsPackable` only for the packages in section 7, library-only settings (AOT and trim analysis, documentation file) only on library projects, with a build error naming the project when a rule is broken. | P0 | M0 | C |
| FR-PLT-027 | Every `unsafe` block or member MUST be immediately preceded by a `// SAFETY:` comment stating its bounds argument; a source-policy check in CI MUST report violations with file and line. | P1 | M0 | C |
| FR-PLT-028 | A single build entry point (`tools/Build/Build.cs`, a C# file-based app) MUST run restore, build, test, pack and the AOT smoke app locally with the same steps and settings as CI. | P1 | M0 | M |
| FR-PLT-029 | Package versions MUST come from the release tag (`vMAJOR.MINOR.PATCH[-PRERELEASE]`); untagged builds MUST use the version in `eng/Version.props` with a `-ci.<run>` (CI) or `-dev` (local) suffix; `AssemblyVersion` MUST be `MAJOR.0.0.0`, `FileVersion` `MAJOR.MINOR.PATCH.<run>`, and `InformationalVersion` MUST include the commit SHA. | P0 | M0 | C |
| FR-PLT-032 | `native/rust-toolchain.toml` MUST pin an exact stable toolchain with the components and targets used by CI; crates MUST use Rust edition 2024; the release profile MUST set `panic = "abort"`, `lto = "fat"`, `codegen-units = 1` and `strip = "symbols"`. | P1 | M3 | C |
| FR-PLT-033 | CI MUST verify native reproducibility by building each P0/P1 RID twice from different checkout paths and comparing the SHA-256 of the outputs. | P1 | M3 | C |
| FR-PLT-034 | The native build MUST produce one asset per RID: Windows MSVC DLLs, Linux glibc shared objects linked against glibc 2.17, statically linked musl shared objects, macOS dylibs per architecture (no universal binaries), Android shared objects per ABI built with the NDK, iOS/tvOS/MacCatalyst static libraries, and a browser-wasm static library (P3). | P1 | M3 | C |
| FR-PLT-035 | Native debug symbols (PDB, split DWARF, dSYM) MUST be published as CI artifacts and release assets and MUST match the stripped binaries by build ID. | P2 | M3 | M |
| FR-PLT-036 | `native/deny.toml` MUST allow only the licenses in section 2.3, deny crates with RustSec advisories, deny git and non-workspace path sources, and warn on duplicate crate versions. | P0 | M3 | C |
| FR-PLT-037 | `native/THIRD-PARTY-NOTICES.txt` MUST be generated from the locked crate graph, and CI MUST fail when the committed file is stale. | P1 | M3 | C |
| FR-PLT-038 | The `native` workflow MUST run the native test suite under AddressSanitizer and under Miri (undefined-behaviour checks for `unsafe` code) on linux-x64 with a pinned nightly toolchain. | P1 | M3 | C |
| FR-PLT-039 | The `native` workflow MUST run the C ABI conformance tests and the rasterizer parity suite ([03](03-display-list.md) section 7) against the managed backend on every RID that can execute in CI. | P1 | M3 | C |
| FR-PLT-042 | Every package MUST set `PackageId`, `Authors`, `Description`, `PackageTags`, `PackageProjectUrl`, `RepositoryUrl`, `PackageLicenseExpression` = `MIT`, `PackageReadmeFile` and `PackageIcon`, and MUST include `LICENSE` and `THIRD-PARTY-NOTICES.md`; pack MUST fail when any is missing. | P0 | M0 | C |
| FR-PLT-043 | Every package MUST carry SourceLink metadata and embedded untracked sources and MUST have a `.snupkg` with portable PDBs; packing the same commit twice MUST produce identical entry lists with identical per-entry SHA-256. | P0 | M0 | C |
| FR-PLT-044 | Every release MUST include an SPDX SBOM per package and per release binary (SPDX 3.0 once the Microsoft SBOM tooling emits it, otherwise its newest supported version) and a CycloneDX 1.6 SBOM derived from it, both validated against their published JSON schemas, so at least one SBOM meets the ADR-0008 baseline. | P0 | M0 | C |
| FR-PLT-045 | `PowerSharp.All` MUST reference every library package except `PowerSharp.Mcp`, `PowerSharp.Agents.AgUi`, `PowerSharp.Agents.A2A`, `PowerSharp.Cli`, `PowerSharp.Generators` and `PowerSharp.Compat.AsposeSlides`, all at the release version, and MUST contain no assemblies. | P0 | M0 | C |
| FR-PLT-046 | `PowerSharp.Generators` MUST pack as an analyzer (`analyzers/dotnet/cs/`) with `DevelopmentDependency=true` and no `lib/` assets, and the props that make its settings visible under `buildTransitive/`; `PowerSharp.Cli` MUST pack as a .NET tool with command `powersharp`; the MCP server MUST pack as a .NET tool with command `powersharp-mcp` in a package separate from the `PowerSharp.Mcp` library. | P0 | M0 | C |
| FR-PLT-047 | `PowerSharp.Rendering.Native` MUST place native assets at `runtimes/<rid>/native/` for each RID with a native build and add `NativeReference` items for iOS, tvOS and MacCatalyst static libraries (and `NativeFileReference` for browser-wasm) through `buildTransitive` targets; on a RID without a native asset the managed backend MUST be used (ADR-0003). | P1 | M3 | C |
| FR-PLT-048 | After pack, a verifier MUST check each package against the expected layout for its kind (library, analyzer, tool, native, meta-package: lib, analyzers, tools, runtimes, buildTransitive, README, icon, license, notices), reject unexpected files, and compare `.nuspec` dependencies with the allow-list. | P0 | M0 | C |
| FR-PLT-051 | The `ci` workflow MUST run on pull requests and pushes to `main`, cancel superseded runs of the same branch, and expose one aggregate check that branch protection requires. | P0 | M0 | C |
| FR-PLT-052 | Workflows MUST declare least-privilege `permissions`, pin every third-party action to a full commit SHA, and MUST NOT expose secrets to runs triggered by pull requests from forks; a workflow lint in CI MUST enforce the first two rules. | P0 | M0 | C |
| FR-PLT-053 | CI MUST publish test results (TRX), code coverage (Cobertura) and crash or hang dumps as artifacts, plus a run summary listing failed tests. | P1 | M0 | C |
| FR-PLT-054 | CI MUST cache NuGet packages keyed by the lock-file hashes and Cargo builds keyed by `Cargo.lock`, and a scheduled run with caches disabled MUST pass. | P2 | M0 | C |
| FR-PLT-055 | A failing scheduled job MUST open or update one issue per job with the run link and the first failure, and MUST close that issue automatically when the job passes again. | P1 | M0 | C |
| FR-PLT-056 | The nightly workflow MUST run visual regression, the conformance corpus, veraPDF validation, the performance suite with stored trend data, and time-boxed fuzzing, each as a separate job with artifacts. | P0 | M2 | C |
| FR-PLT-057 | An OpenSSF Scorecard workflow MUST run weekly and publish its results; a lower score than the previous run MUST open an issue. | P2 | M3 | C |
| FR-PLT-058 | Automated dependency-update pull requests MUST be configured weekly for GitHub Actions, NuGet, Cargo and npm, and MUST pass the dependency audit of their ecosystem before merge. | P2 | M0 | M |
| FR-PLT-060 | The AOT smoke scenario MUST grow with the milestones: M0 create a presentation and exercise primitives and options; M1 load an embedded PPTX, edit, save and reload; M2 render a slide to PNG; M3 export PDF; each step MUST verify its output (reload, PNG signature and dimensions, PDF header and page count). | P0 | M0–M3 | C |
| FR-PLT-061 | The AOT smoke app MUST publish with `PublishAot=true`, `InvariantGlobalization=true` and full trimming, MUST fail on any IL2xxx or IL3xxx warning, and MUST record its binary size per RID as a CI artifact. | P0 | M0 | C |
| FR-PLT-062 | The AOT smoke scenario MUST exercise the agent interface (`Describe`, `Apply`, structural lint and schema export) so source-generated JSON is proven under NativeAOT. | P0 | M1 | C |
| FR-PLT-063 | `powersharp-mcp` MUST publish as a NativeAOT single-file binary on each Tier 1 RID in CI and answer MCP `server/discover` and `tools/list` over stdio. | P1 | M3 | C |
| FR-PLT-070 | The `release` workflow MUST run only for tags matching `v*`, rebuild the tagged commit with locked restore, then pack, sign, validate and publish every package at one version, and MUST publish nothing when any stage fails. | P0 | M3 | C |
| FR-PLT-071 | A release MUST publish the NuGet and symbol packages, the `powersharp` and `powersharp-mcp` tool packages, and a GitHub release with NativeAOT single-file `powersharp-mcp` binaries for every Tier 1 and Tier 2 RID, SHA-256 checksums and the SBOMs. | P0 | M3 | C |
| FR-PLT-072 | Every release artifact (packages, binaries, SBOMs) MUST carry a SLSA build-provenance attestation produced by the CI host and verifiable with the host's attestation tooling. | P1 | M3 | C |
| FR-PLT-073 | When the signing certificate of D-005 is available, packages MUST be author-signed and native and NativeAOT binaries code-signed (Authenticode on Windows, codesign and notarization on macOS); without it the release notes MUST state that artifacts are unsigned. | P1 | M3 | C |
| FR-PLT-074 | The release workflow MUST publish the documentation site for the released version: user docs, API reference generated from XML documentation, `llms.txt` and `llms-full.txt`, and the JSON schemas ([38](38-ai-agent-interface.md) section 11). | P1 | M3 | C |
| FR-PLT-075 | Release notes MUST be generated from merged pull requests grouped by epic and MUST list breaking changes reported by API baselines and package validation. | P2 | M3 | M |
| FR-PLT-076 | The release workflow MUST offer a dry-run mode that performs every stage except publishing, and prerelease tags (`-preview.N`, `-rc.N`) MUST publish as NuGet prereleases. | P1 | M3 | C |
| FR-PLT-077 | NuGet publishing MUST use short-lived credentials (trusted publishing with OIDC) where the feed supports it, otherwise an API key scoped to the `PowerSharp.*` package IDs held in a protected environment with required reviewers. | P1 | M3 | C |
| FR-PLT-078 | After publishing, the release workflow MUST restore `PowerSharp.All` from the feed into a fresh project, install both tools, run `powersharp --version`, and run MCP `server/discover` against a downloaded NativeAOT binary. | P1 | M3 | C |
| FR-PLT-080 | The Node.js toolchain MUST be confined to `/apps/web`: no .NET project MAY run npm or Node.js during restore, build, test or pack, and building, testing and packing `PowerSharp.slnx` MUST succeed on a machine without Node.js. | P0 | M3 | C |
| FR-PLT-081 | `apps/web` MUST pin its Node.js version (an LTS release), commit `package-lock.json`, declare exact versions, resolve only from registry.npmjs.org, and CI MUST install with `npm ci --ignore-scripts`. | P0 | M3 | C |
| FR-PLT-082 | The `web` workflow MUST fail when the resolved production closure of `apps/web` contains a package outside the allow-list of section 2.4, a license outside its license list, or a known vulnerability of high or critical severity. | P0 | M3 | C |
| FR-PLT-083 | Development-time npm packages MUST be the tools named in section 2.4 and their transitive closure, MUST pass the same license and advisory checks, and MUST NOT be imported by code that ships. | P0 | M3 | C |
| FR-PLT-084 | The web build MUST be reproducible (the same sources, lock file and Node.js version give byte-identical output) and MUST write a CycloneDX SBOM of the production closure and a third-party notices file into its output. | P1 | M3 | C |
| FR-PLT-085 | A `web` workflow MUST exist as in section 8 and gate merges of pull requests that touch `/apps` or the agent packages. | P0 | M3 | C |
| FR-PLT-086 | The `release` workflow MUST build the web app from its lock file, bundle it with the agent server archive, and attach SBOMs for the .NET and the npm closure ([41](41-agent-host-web-app.md) FR-AGT-367). | P1 | M7 | C |
| NFR-PLT-003 | A no-change incremental build of the solution MUST rebuild no project and finish in under 30 seconds on a 4-core CI runner. | P2 | M2 | B |
| NFR-PLT-004 | NativeAOT smoke binaries on linux-x64 MUST stay within initial budgets of 25 MB for load/save (NFR-PLT-002), 35 MB with rendering and 40 MB with PDF export, tracked per commit on `main` ([35](35-nfr-performance.md) may tighten them). | P2 | M7 | B |
| NFR-PLT-005 | The `ci` workflow MUST finish in under 25 minutes wall-clock for a typical pull request. | P2 | M2 | B |
| TR-PLT-002 | Dependency-audit tests MUST use fixture assets files containing a forbidden transitive package, a package outside its allowed scope, a forbidden framework reference and a non-MIT-compatible license, and MUST assert exactly one finding for each. | P0 | M0 | U |
| TR-PLT-003 | The package verifier MUST be tested with fixture packages missing the README, the icon, the license expression and the symbol package, and with an unexpected file. | P1 | M0 | U |
| TR-PLT-004 | Workflow lint MUST be tested with fixture workflows containing an unpinned action, a missing `permissions` block and a `pull_request_target` job that checks out the pull-request head. | P1 | M0 | U |
| TR-PLT-005 | Source-policy checks (SAFETY comments, OS branches) MUST be tested with fixture sources for each rule and each allowed exception. | P1 | M0 | U |
| TR-PLT-006 | The smoke scenario MUST report each step's name, duration and result in a machine-readable line format (`SMOKE <step> PASS <ms>`) that every host's CI job parses. | P1 | M0 | U |

## 10. Open questions

1. ~~PowerSharp license~~ Decided: MIT ([ADR-0009](adr/0009-mit-license.md)). Every package sets `PackageLicenseExpression` to `MIT`.
2. CI host (GitHub Actions assumed). Owner confirms. Tracked as D-002.
3. BenchmarkDotNet and SharpFuzz as dev-only exceptions (ADR-0004). Owner decides. Tracked as D-003 and D-004.
4. Code signing certificate for packages and native binaries. Owner provides. Tracked as D-005.
5. Package ID of the `powersharp-mcp` tool, which cannot share a package with the `PowerSharp.Mcp` library (FR-PLT-046). Default: `PowerSharp.Mcp.Tool` built from `src/PowerSharp.Mcp.Tool/`. API review (E01) decides.
6. API reference generator for the documentation site (FR-PLT-074). Default: docfx (dotnet/docfx, .NET Foundation, MIT) as an external build-time tool; fallback is an in-house generator over the XML documentation files. Owner decides. Tracked as D-020.
7. The npm dependency policy and allow-list for `apps/web` (section 2.4), including the compiled Svelte code inside the deck viewer file that `PowerSharp.Mcp` embeds. Default: as section 2.4 says. Owner decides. Tracked as D-109.
8. Extending the ASP.NET Core shared-framework allowance to `PowerSharp.Agents.AgUi` and `PowerSharp.Agents.A2A`, with the adapters written in-house, instead of adopting the `AGUI.*` and `A2A*` packages. Default: in-house. Owner decides. Tracked as D-108.
9. ~~SDK band~~ Decided: the build uses the .NET 11 SDK while every project still targets `net10.0` and runs on the .NET 10 runtime; the development machines have the .NET 11 SDK and the .NET 10 runtime, and an SDK 11 build of `net10.0` produces the same assemblies contract. Tracked as D-112.
10. Secret scanning and log masking for the repository and CI (threat model gap G-15). NFR-NFR-176 covers library output only; no requirement asks for secret scanning, push protection or log masking in CI. Proposed: add an `FR-PLT` row that requires secret scanning and push protection on the repository, masking of secrets in workflow logs, and a documented rotation step when a secret is found. Owner decides. Tracked as D-146.
11. Verification of downloaded toolchains (threat model gap G-16). The Rust and Node.js toolchains, the Playwright browsers and the scanners that CI downloads have no checksum or signature verification requirement (FR-PLT-032, FR-PLT-081). Proposed: require a pinned digest or a verified signature for every tool that a workflow downloads, checked by the workflow lint of T02.03.03. Lead decides. Tracked as D-147.
12. Determinism, found by T36.16.03: CI has no corpus, so the comparison across systems covers only the minimal deck; the workflow was not run and nothing ran on Linux or macOS.
