// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>T02.01.08: Version, AssemblyVersion, FileVersion and InformationalVersion follow FR-PLT-029.</summary>
[TestClass]
public sealed class VersioningTests
{
    private const int SlowTimeout = 240_000;

    private static readonly string[] s_properties =
    [
        "Version", "VersionPrefix", "VersionSuffix", "AssemblyVersion", "FileVersion", "InformationalVersion",
    ];

    private static string Project => Path.Combine(RepoPaths.Fixtures, "Versioning", "Versioning.csproj");

    private static Dictionary<string, string> Evaluate(IEnumerable<string> arguments, IReadOnlyDictionary<string, string?>? environment = null)
    {
        return MSBuildRunner.GetProperties(Project, s_properties, arguments, environment);
    }

    private static Dictionary<string, string?> Ci(string? runNumberVariable = null)
    {
        return new Dictionary<string, string?> { ["CI"] = "true", ["GITHUB_RUN_NUMBER"] = runNumberVariable };
    }

    [TestMethod]
    [Timeout(SlowTimeout)] // It runs MSBuild in processes of their own, which takes most of the default limit on a busy machine.
    public void VersionPrefix_StartsAt010()
    {
        Dictionary<string, string> p = Evaluate([]);
        Assert.AreEqual("0.1.0", p["VersionPrefix"]);
    }

    [TestMethod]
    [DataRow("v1.2.3", "1.2.3", "1.0.0.0", "1.2.3.0")]
    [DataRow("v1.2.3-preview.4", "1.2.3-preview.4", "1.0.0.0", "1.2.3.0")]
    [DataRow("v2.0.0-rc.1", "2.0.0-rc.1", "2.0.0.0", "2.0.0.0")]
    [DataRow("v10.20.30", "10.20.30", "10.0.0.0", "10.20.30.0")]
    [DataRow("v0.9.0-alpha-1.x", "0.9.0-alpha-1.x", "0.0.0.0", "0.9.0.0")]
    public void ReleaseTag_DecidesTheVersion(string tag, string version, string assemblyVersion, string fileVersion)
    {
        Dictionary<string, string> p = Evaluate(["-p:PowerSharpReleaseTag=" + tag]);

        Assert.AreEqual(version, p["Version"]);
        Assert.AreEqual(assemblyVersion, p["AssemblyVersion"]);
        Assert.AreEqual(fileVersion, p["FileVersion"]);
        Assert.AreEqual(version, p["InformationalVersion"], "the commit SHA is appended when the project is built");
    }

    [TestMethod]
    [Timeout(SlowTimeout)] // It runs MSBuild in processes of their own, which takes most of the default limit on a busy machine.
    public void ReleaseTag_SplitsPrefixAndSuffix()
    {
        Dictionary<string, string> preview = Evaluate(["-p:PowerSharpReleaseTag=v1.2.3-preview.4"]);
        Assert.AreEqual("1.2.3", preview["VersionPrefix"]);
        Assert.AreEqual("preview.4", preview["VersionSuffix"]);

        Dictionary<string, string> stable = Evaluate(["-p:PowerSharpReleaseTag=v1.2.3"]);
        Assert.AreEqual("1.2.3", stable["VersionPrefix"]);
        Assert.AreEqual(string.Empty, stable["VersionSuffix"]);
    }

    [TestMethod]
    public void ReleaseTag_WinsOverCiAndTakesTheRunNumberIntoTheFileVersion()
    {
        Dictionary<string, string> p = Evaluate(["-p:PowerSharpReleaseTag=v1.2.3-rc.1", "-p:PowerSharpRunNumber=42"], Ci());

        Assert.AreEqual("1.2.3-rc.1", p["Version"]);
        Assert.AreEqual("1.0.0.0", p["AssemblyVersion"]);
        Assert.AreEqual("1.2.3.42", p["FileVersion"]);
    }

    [TestMethod]
    [DataRow("1.2.3")]
    [DataRow("V1.2.3")]
    [DataRow("v1.2")]
    [DataRow("v1.2.3.4")]
    [DataRow("v01.2.3")]
    [DataRow("v1.2.3+build.5")]
    [DataRow("v1.2.3-")]
    [DataRow("v1.2.3-01")]
    [DataRow("vx.y.z")]
    public void InvalidReleaseTag_FailsTheEvaluationWithPSVER001(string tag)
    {
        ProcessResult result = MSBuildRunner.Evaluate(Project, s_properties, ["-p:PowerSharpReleaseTag=" + tag]);

        Assert.AreNotEqual(0, result.ExitCode, "tag '" + tag + "' must be rejected");
        StringAssert.Contains(result.AllOutput, "PSVER001", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "is not a release tag", StringComparison.Ordinal);
    }

    [TestMethod]
    public void InvalidReleaseTag_FailsABuildTargetToo()
    {
        ProcessResult result = MSBuildRunner.Run(Project, ["-t:GetAssemblyAttributes", "-p:PowerSharpReleaseTag=1.2.3"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "PSVER001", StringComparison.Ordinal);
    }

    [TestMethod]
    public void InvalidReleaseTag_NamesTheProject()
    {
        string project = Path.Combine(RepoPaths.Fixtures, "BadVersion", "BadVersion.csproj");
        ProcessResult result = MSBuildRunner.Evaluate(project, s_properties, ["-p:PowerSharpReleaseTag=oops"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "PSVER001 project BadVersion", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LocalBuild_UsesThePrefixWithDevSuffix()
    {
        Dictionary<string, string> p = Evaluate([]);

        Assert.AreEqual("0.1.0-dev", p["Version"]);
        Assert.AreEqual("dev", p["VersionSuffix"]);
        Assert.AreEqual("0.0.0.0", p["AssemblyVersion"]);
        Assert.AreEqual("0.1.0.0", p["FileVersion"]);
        Assert.AreEqual("0.1.0-dev", p["InformationalVersion"]);
    }

    [TestMethod]
    public void CiBuild_UsesThePrefixWithTheRunNumber()
    {
        Dictionary<string, string> p = Evaluate(["-p:PowerSharpRunNumber=17"], Ci());

        Assert.AreEqual("0.1.0-ci.17", p["Version"]);
        Assert.AreEqual("ci.17", p["VersionSuffix"]);
        Assert.AreEqual("0.0.0.0", p["AssemblyVersion"]);
        Assert.AreEqual("0.1.0.17", p["FileVersion"]);
        Assert.AreEqual("0.1.0-ci.17", p["InformationalVersion"]);
    }

    [TestMethod]
    public void CiBuild_ReadsTheRunNumberFromGitHubWhenNoPropertyIsGiven()
    {
        Dictionary<string, string> p = Evaluate([], Ci("23"));

        Assert.AreEqual("0.1.0-ci.23", p["Version"]);
        Assert.AreEqual("0.1.0.23", p["FileVersion"]);
    }

    [TestMethod]
    public void RunNumberProperty_WinsOverTheGitHubVariable()
    {
        Dictionary<string, string> p = Evaluate(["-p:PowerSharpRunNumber=5"], Ci("23"));
        Assert.AreEqual("0.1.0-ci.5", p["Version"]);
    }

    [TestMethod]
    public void CiBuildWithoutRunNumber_UsesRunZero()
    {
        Dictionary<string, string> p = Evaluate([], Ci());

        Assert.AreEqual("0.1.0-ci.0", p["Version"]);
        Assert.AreEqual("0.1.0.0", p["FileVersion"]);
    }

    [TestMethod]
    public void FileVersion_WrapsTheRunNumberToSixteenBits()
    {
        Dictionary<string, string> p = Evaluate(["-p:PowerSharpRunNumber=70000"], Ci());

        Assert.AreEqual("0.1.0-ci.70000", p["Version"], "the package version keeps the real run number");
        Assert.AreEqual("0.1.0.4464", p["FileVersion"], "70000 modulo 65536");
    }

    [TestMethod]
    [DataRow("abc")]
    [DataRow("-1")]
    [DataRow("1234567890")]
    [DataRow("1.5")]
    public void InvalidRunNumber_FailsTheEvaluationWithPSVER002(string runNumber)
    {
        ProcessResult result = MSBuildRunner.Evaluate(Project, s_properties, ["-p:PowerSharpRunNumber=" + runNumber]);

        Assert.AreNotEqual(0, result.ExitCode, "run number '" + runNumber + "' must be rejected");
        StringAssert.Contains(result.AllOutput, "PSVER002", StringComparison.Ordinal);
    }

    [TestMethod]
    public void InformationalVersion_EndsWithTheCommitShaWhenBuilt()
    {
        // SourceLink sets SourceRevisionId during a real build; the SDK target then appends +<sha>.
        ProcessResult result = MSBuildRunner.Evaluate(
            Project,
            s_properties,
            ["-t:AddSourceRevisionToInformationalVersion", "-p:SourceRevisionId=0123abc", "-p:PowerSharpReleaseTag=v1.2.3-preview.4"]);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Dictionary<string, string> p = MSBuildRunner.ParseProperties(result.StandardOutput);
        Assert.AreEqual("1.2.3-preview.4+0123abc", p["InformationalVersion"]);
        Assert.AreEqual("1.2.3-preview.4", p["Version"], "the SHA is build metadata and stays out of Version");
    }

    [TestMethod]
    public void InformationalVersion_OfLocalBuildAlsoGetsTheSha()
    {
        ProcessResult result = MSBuildRunner.Evaluate(Project, s_properties, ["-t:AddSourceRevisionToInformationalVersion", "-p:SourceRevisionId=deadbeef"]);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.AreEqual("0.1.0-dev+deadbeef", MSBuildRunner.ParseProperties(result.StandardOutput)["InformationalVersion"]);
    }
}
