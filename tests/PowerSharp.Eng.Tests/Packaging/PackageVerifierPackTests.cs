// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.06 (FR-PLT-048): what the real build produces passes <c>powersharp-eng verify-packages</c>. Fixture projects with the
/// names and the project files of the real packages (the real files of PowerSharp.Generators and
/// PowerSharp.Migration.Analyzers, a library, a tool and the meta-package) are packed in a synthetic copy of the build
/// infrastructure (<see cref="SharedPacks"/>) and the folder of each is verified with the real eng/package-layouts.json and eng/dependency-allowlist.json. A project
/// without the analyzer pack shape, which is how PowerSharp.Migration.Analyzers was packed before this task, is rejected.
/// </summary>
[TestClass]
public sealed class PackageVerifierPackTests
{
    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void ALibraryAndTheMetaPackage_PassTheVerifier()
    {
        (int exitCode, string output) = Verify(SharedPacks.Library);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 2 packages verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    [DataRow(SharedPacks.Generators)]
    [DataRow(SharedPacks.MigrationAnalyzers)]
    public void TheRealAnalyzerProjects_PassTheVerifier(string package)
    {
        (int exitCode, string output) = Verify(package);

        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 1 package verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AnAnalyzerProjectWithoutThePackShape_IsRejected()
    {
        // PowerSharp.Migration.Analyzers had only a description and tags: its assembly went under lib/netstandard2.0.
        (int exitCode, string output) = Verify(SharedPacks.ShapelessAnalyzer);

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("missing-file: required file 'analyzers/dotnet/cs/PowerSharp.Migration.Analyzers.dll' is missing", output);
        Assert.Contains("unexpected-file: unexpected file 'lib/netstandard2.0/PowerSharp.Migration.Analyzers.dll'", output);
        Assert.Contains("metadata: a package of kind 'analyzer' must be a development dependency", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackage_PassesTheVerifierWithItsCommand()
    {
        (int exitCode, string output) = Verify(SharedPacks.Tool);

        Assert.AreEqual(0, exitCode, output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackageWithAnotherCommandName_IsRejected()
    {
        (int exitCode, string output) = Verify(SharedPacks.MisnamedTool);

        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("tool: the tool command must be 'powersharp'", output);
    }

    private static (int ExitCode, string Output) Verify(string package)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new VerifyPackagesCommand().Run(
            [SharedPacks.Good.PackedFolder(package), "--layouts", RepoPaths.Combine("eng", "package-layouts.json"), "--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json")],
            output,
            error);
        return (exitCode, output + error.ToString());
    }
}
