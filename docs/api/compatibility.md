# API compatibility baseline

Status: in force · Task: [T02.06.05](../backlog/E02-build-packaging-ci.md) · Spec: [02 §7](../spec/02-platform-build-packaging.md#7-packaging) (package rules), FR-PLT-041 · Related: [API review guide](review-guide.md) (API10, `PublicAPI.Shipped.txt`)

Two checks keep the public API of a release stable. `PublicApiAnalyzers` compares the source with `PublicAPI.Shipped.txt` while you write code ([review guide](review-guide.md)). Package validation compares the **packed** library with the package of the previous public release. This page describes the second check, the baseline it compares against, and the approval a suppression needs.

## 1. What package validation checks

Every library project (project kind `library` of `Directory.Build.props`, packable) sets `EnablePackageValidation=true` in `eng/Packaging.props`. Pack runs the validators of the .NET SDK (the ApiCompat engine, package `Microsoft.DotNet.ApiCompat.Task`, which the SDK carries):

- Against the baseline package: a removed or changed public member, type or assembly attribute is a `CPxxxx` error. `CP0002` is "member exists in the baseline but not in the new package", `CP0001` a missing type, `CP0008` a changed base type, and so on.
- Within the package: every target framework of the package must be compatible with the others, and the lib assets must match the runtime assets.

The meta-package `PowerSharp.All` (no assemblies) switches validation off in its project file. Analyzer packages (project kind `analyzer`) are not validated: they have no lib assets for consumers to compile against. The SDK switches validation off by itself for .NET tool packages (`PackAsTool`, `PowerSharp.Cli` and `PowerSharp.Mcp.Tool`): a tool has no API that other code compiles against.

## 2. The baseline

`eng/ReleaseBaseline.props` holds one property, `PowerSharpReleaseBaselineVersion`. `eng/Packaging.props` copies it to `PackageValidationBaselineVersion` when it is not empty, and the SDK then restores the package with the same ID and that version and compares against it.

| State | Value | Effect |
|---|---|---|
| Before 1.0 (now) | empty | Package validation runs without a baseline: only the checks of the package itself. There is no previous release to protect. |
| After a release | the version just published, for example `1.0.0` | Every library package is compared with `<id> 1.0.0` on nuget.org. A breaking change fails the pack. |

Rules:

1. The value is the **previous stable release**, never a prerelease. The release workflow ([S02.08](../backlog/E02-build-packaging-ci.md)) writes it in the commit that opens the next release line; nobody edits it by hand.
2. A package that has not been released yet has no baseline package. Its project file sets `<PackageValidationBaselineVersion></PackageValidationBaselineVersion>` (empty) until its first release, which removes that one package from the comparison. The release workflow removes the line when it records the release.
3. A pull request can try a baseline without editing the file: `dotnet pack -p:PowerSharpReleaseBaselineVersion=1.0.0`.
4. The tests of the mechanism are `tests/PowerSharp.Eng.Tests/Packaging/PackageValidationTests.cs`: the baseline file is empty, a baseline version reaches `PackageValidationBaselineVersion`, and a library packed against a baseline package that has one more public method fails with `CP0002`.

## 3. Suppressions need an API-review approval

A `CompatibilitySuppressions.xml` next to a project file (or the file named by `ApiCompatSuppressionFile`) turns a `CPxxxx` error into an accepted break. That is a decision about the public API, so it is made in an API review ([review guide](review-guide.md), step 4: a deviation needs a spec change or an ADR plus a decision entry) and recorded here.

`eng/Packaging.targets` fails every build of a project that has a suppression file with `PSPACK003` unless the table below has a row that starts with `| <project name> |`. The file is not generated with `-p:ApiCompatGenerateSuppressionFile=true` in a change that is not an API review.

| Project | Diagnostic | Member | API review (PR or decision) | Reason |
|---|---|---|---|---|

The table is empty: no suppression has been approved. To add a row, the reviewer who signs the API review in the PR (review guide, section 7) adds it together with the suppression file, in the same change.

## 4. Where this is wired

| What | File |
|---|---|
| Baseline version | `eng/ReleaseBaseline.props` |
| `EnablePackageValidation`, baseline property | `eng/Packaging.props` |
| `PSPACK003` check | `eng/Packaging.targets` (target `PowerSharpCheckCompatibilitySuppressions`) |
| Tests | `tests/PowerSharp.Eng.Tests/Packaging/PackageValidationTests.cs` |
