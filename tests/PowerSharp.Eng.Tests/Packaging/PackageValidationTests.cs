// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.05 (FR-PLT-041): library packages set <c>EnablePackageValidation</c>; the baseline version comes from
/// eng/ReleaseBaseline.props (empty until 1.0); a library packed against a baseline package with one more public method fails
/// with CP0002; and a <c>CompatibilitySuppressions.xml</c> needs an approval row in docs/api/compatibility.md (PSPACK003).
/// The baseline package is a fixture that the test packs itself and hands to the validator by path, so the tests need no
/// network and leave nothing in the global package folder.
/// </summary>
[TestClass]
public sealed class PackageValidationTests
{
    // A library-kind project of the packable list; the versions of its public API are those of GreeterLibrary.
    private const string Name = SharedPacks.LibraryName;
    private const string Suppressions = "<?xml version=\"1.0\" encoding=\"utf-8\"?><Suppressions xmlns:xsi=\"http://www.w3.org/2001/XMLSchema-instance\" xmlns:xsd=\"http://www.w3.org/2001/XMLSchema\"><Suppression><DiagnosticId>CP0002</DiagnosticId><Target>M:Fixture.Greeter.B</Target><Left>lib/net10.0/" + Name + ".dll</Left><Right>lib/net10.0/" + Name + ".dll</Right></Suppression></Suppressions>";

    [TestMethod]
    public void TheBaselineFile_IsEmptyUntilTheFirstRelease()
    {
        var document = XDocument.Load(RepoPaths.Combine("eng", "ReleaseBaseline.props"));

        XElement baseline = document.Descendants("PowerSharpReleaseBaselineVersion").Single();

        Assert.AreEqual(string.Empty, baseline.Value.Trim(), "there is no release to compare with before 1.0 (FR-PLT-041)");
    }

    [TestMethod]
    public void LibraryProject_EnablesPackageValidationWithoutABaselineBeforeTheFirstRelease()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["EnablePackageValidation", "PackageValidationBaselineVersion", "PowerSharpReleaseBaselineVersion"]);

        Assert.AreEqual("true", p["EnablePackageValidation"]);
        Assert.AreEqual(string.Empty, p["PowerSharpReleaseBaselineVersion"]);
        Assert.AreEqual(string.Empty, p["PackageValidationBaselineVersion"]);
    }

    [TestMethod]
    public void TheBaselineVersion_ReachesPackageValidationBaselineVersion()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["PackageValidationBaselineVersion"], ["-p:PowerSharpReleaseBaselineVersion=1.2.3"]);

        Assert.AreEqual("1.2.3", p["PackageValidationBaselineVersion"]);
    }

    [TestMethod]
    public void AProjectThatHasNoReleaseYet_CanLeaveItsBaselineEmpty()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name, extraProperties: "<PackageValidationBaselineVersion></PackageValidationBaselineVersion>");

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["PackageValidationBaselineVersion"], ["-p:PowerSharpReleaseBaselineVersion=1.2.3"]);

        Assert.AreEqual(string.Empty, p["PackageValidationBaselineVersion"]);
    }

    [TestMethod]
    [Timeout(240_000)] // The limit of a Slow test (spec 36 FR-TST-007): it evaluates every project of the solution.
    public void RealProjects_ValidateLibrariesAndSkipTheMetaPackageToolsAndAnalyzers()
    {
        foreach ((string project, string expected) in new[] { ("PowerSharp", "true"), ("PowerSharp.Cli", "false"), ("PowerSharp.All", "false"), ("PowerSharp.Generators", string.Empty) })
        {
            Dictionary<string, string> p = MSBuildRunner.GetProperties(RepoPaths.Combine("src", project, project + ".csproj"), ["EnablePackageValidation"]);

            Assert.AreEqual(expected, p["EnablePackageValidation"], project);
        }
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_AgainstABaselineWithOneMorePublicMethod_FailsWithCp0002()
    {
        ProcessResult result = SharedPacks.Rejected.Result;

        Assert.AreNotEqual(0, result.ExitCode, "a removed public method must fail the pack" + Environment.NewLine + result.AllOutput);
        Assert.Contains("error CP0002", result.AllOutput);
        Assert.Contains("Fixture.Greeter.B()", result.AllOutput);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_AgainstTheSameApiOrAnAddedMethod_Passes()
    {
        Assert.IsTrue(File.Exists(Path.Combine(SharedPacks.Good.PackedFolder(SharedPacks.SameApi), Name + ".1.0.1.nupkg")));
        Assert.IsTrue(File.Exists(Path.Combine(SharedPacks.Good.PackedFolder(SharedPacks.AddedMethod), Name + ".1.1.0.nupkg")));
        Assert.DoesNotContain("CP0", SharedPacks.Good.Result.AllOutput);
    }

    [TestMethod]
    public void ASuppressionFileWithoutAnApprovalRow_FailsWithPspack003()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "CompatibilitySuppressions.xml"), Suppressions);

        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckCompatibilitySuppressions"]);

        Assert.AreNotEqual(0, result.ExitCode, result.AllOutput);
        Assert.Contains("error PSPACK003: " + Name + ": ", result.AllOutput);
        Assert.Contains("docs/api/compatibility.md has no approval row that starts with '| " + Name + " |'", result.AllOutput);
    }

    [TestMethod]
    public void ASuppressionFileWithAnApprovalRow_PassesTheCheck()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "CompatibilitySuppressions.xml"), Suppressions);
        WriteApprovals(repository, "| " + Name + " | CP0002 | M:Greeter.B | PR 1, API review 2027-01-01 | removed before the release |");

        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckCompatibilitySuppressions"]);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.DoesNotContain("PSPACK003", result.AllOutput);
    }

    [TestMethod]
    public void AnApprovalForAnotherProject_DoesNotCover()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "CompatibilitySuppressions.xml"), Suppressions);
        WriteApprovals(repository, "| " + Name + ".Other | CP0002 | M:Greeter.B | PR 1 | reason |");

        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckCompatibilitySuppressions"]);

        Assert.AreNotEqual(0, result.ExitCode, result.AllOutput);
        Assert.Contains("PSPACK003", result.AllOutput);
    }

    [TestMethod]
    public void AProjectWithoutASuppressionFile_IsNotChecked()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: Name);

        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckCompatibilitySuppressions"]);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
    }

    [TestMethod]
    public void EverySuppressionFileOfTheRepository_HasAnApprovalRow()
    {
        string document = File.ReadAllText(RepoPaths.Combine("docs", "api", "compatibility.md"));
        string[] files = [.. Directory.EnumerateFiles(RepoPaths.Combine("src"), "CompatibilitySuppressions.xml", SearchOption.AllDirectories)];

        foreach (string file in files)
        {
            string project = Path.GetFileName(Path.GetDirectoryName(file))!;
            Assert.Contains("\n| " + project + " |", document, file + " needs an approval row in docs/api/compatibility.md (FR-PLT-041)");
        }
    }

    [TestMethod]
    public void TheCompatibilityDocument_DescribesTheBaselineAndTheApprovalTable()
    {
        string document = File.ReadAllText(RepoPaths.Combine("docs", "api", "compatibility.md"));

        Assert.Contains("eng/ReleaseBaseline.props", document);
        Assert.Contains("PowerSharpReleaseBaselineVersion", document);
        Assert.Contains("CompatibilitySuppressions.xml", document);
        Assert.Contains("PSPACK003", document);
        Assert.Contains("| Project | Diagnostic | Member | API review (PR or decision) | Reason |", document);
    }

    private static void WriteApprovals(PackableRepository repository, string row)
    {
        string file = Path.Combine(repository.Root, "docs", "api", "compatibility.md");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, "# Compatibility\n\n| Project | Diagnostic | Member | API review (PR or decision) | Reason |\n|---|---|---|---|---|\n" + row + "\n");
    }
}
