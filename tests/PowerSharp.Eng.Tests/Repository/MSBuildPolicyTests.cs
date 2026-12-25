// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>
/// T02.01.02: Directory.Build.props sets the properties of spec 02 section 5 for every project kind and
/// Directory.Build.targets turns the rules of FR-PLT-026 into build errors that name the project.
/// Kinds are checked in a synthetic copy of the build infrastructure (folders src, tests, tools, ...); the
/// error rules run against the fixture projects under Fixtures/.
/// </summary>
[TestClass]
public sealed class MSBuildPolicyTests
{
    private static readonly string[] s_properties =
    [
        "PowerSharpProjectKind", "TargetFramework", "LangVersion", "Nullable", "ImplicitUsings", "TreatWarningsAsErrors",
        "AnalysisLevel", "EnforceCodeStyleInBuild", "IsAotCompatible", "IsTrimmable", "GenerateDocumentationFile",
        "Deterministic", "ContinuousIntegrationBuild", "InvariantGlobalization", "ManagePackageVersionsCentrally",
        "RestorePackagesWithLockFile", "RestoreLockedMode", "IsPackable", "EnforceExtendedAnalyzerRules",
    ];

    private static SyntheticRepository? s_repository;

    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        s_repository = new SyntheticRepository();
    }

    [ClassCleanup]
    public static void ClassCleanup()
    {
        s_repository?.Dispose();
    }

    private static string FixtureProject(string name)
    {
        return Path.Combine(RepoPaths.Fixtures, name, name + ".csproj");
    }

    private static SyntheticRepository Repository => s_repository ?? throw new InvalidOperationException("ClassInitialize did not run");

    private static Dictionary<string, string> Evaluate(string folder, string name, string body = "", IReadOnlyDictionary<string, string?>? environment = null)
    {
        string project = Repository.AddProject(folder, name, body);
        return MSBuildRunner.GetProperties(project, s_properties, environment: environment);
    }

    private static void AssertSettingsOfEveryProject(Dictionary<string, string> p, string expectedKind)
    {
        Assert.AreEqual(expectedKind, p["PowerSharpProjectKind"]);
        Assert.AreEqual("14", p["LangVersion"]);
        Assert.AreEqual("enable", p["Nullable"]);
        Assert.AreEqual("true", p["TreatWarningsAsErrors"]);
        Assert.AreEqual("latest-recommended", p["AnalysisLevel"]);
        Assert.AreEqual("true", p["EnforceCodeStyleInBuild"]);
        Assert.AreEqual("true", p["Deterministic"]);
        Assert.AreEqual("true", p["ManagePackageVersionsCentrally"]);
        Assert.AreEqual("true", p["RestorePackagesWithLockFile"]);
    }

    [TestMethod]
    [DataRow("src", "PowerSharp.Text", true)]
    [DataRow("src", "PowerSharp.Primitives", true)]
    [DataRow("src", "PowerSharp.Rendering.Native", true)]
    [DataRow("src", "PowerSharp.NotAPackage", false)]
    public void Library_GetsAotTrimDocsAndStrictSettings(string folder, string name, bool packable)
    {
        Dictionary<string, string> p = Evaluate(folder, name);

        AssertSettingsOfEveryProject(p, "library");
        Assert.AreEqual("net10.0", p["TargetFramework"]);
        Assert.AreEqual("disable", p["ImplicitUsings"], "libraries do not use implicit usings");
        Assert.AreEqual("true", p["IsAotCompatible"]);
        Assert.AreEqual("true", p["IsTrimmable"]);
        Assert.AreEqual("true", p["GenerateDocumentationFile"]);
        Assert.AreNotEqual("true", p["InvariantGlobalization"]);
        Assert.AreEqual(packable ? "true" : "false", p["IsPackable"], "only the packages of spec 02 section 7 are packable");
    }

    [TestMethod]
    [DataRow("PowerSharp.Generators", true)]
    [DataRow("PowerSharp.Migration.Analyzers", true)]
    public void Analyzer_TargetsNetStandard2WithoutLibrarySettings(string name, bool packable)
    {
        Dictionary<string, string> p = Evaluate("src", name);

        AssertSettingsOfEveryProject(p, "analyzer");
        Assert.AreEqual("netstandard2.0", p["TargetFramework"], "ADR-0005");
        Assert.AreEqual("true", p["EnforceExtendedAnalyzerRules"]);
        Assert.AreEqual("disable", p["ImplicitUsings"]);
        Assert.AreNotEqual("true", p["IsAotCompatible"]);
        Assert.AreNotEqual("true", p["IsTrimmable"]);
        Assert.AreEqual(packable ? "true" : "false", p["IsPackable"]);
    }

    [TestMethod]
    [DataRow("PowerSharp.Text.Tests")]
    [DataRow("PowerSharp.Smoke.Tests")]
    [DataRow("PowerSharp.Eng.Tests")]
    public void TestProject_GetsInvariantGlobalizationAndImplicitUsingsOnly(string name)
    {
        Dictionary<string, string> p = Evaluate("tests", name);

        AssertSettingsOfEveryProject(p, "test");
        Assert.AreEqual("net10.0", p["TargetFramework"]);
        Assert.AreEqual("enable", p["ImplicitUsings"]);
        Assert.AreEqual("true", p["InvariantGlobalization"], "tests prove that no code depends on the machine culture");
        Assert.AreNotEqual("true", p["IsAotCompatible"]);
        Assert.AreNotEqual("true", p["IsTrimmable"]);
        Assert.AreNotEqual("true", p["GenerateDocumentationFile"]);
        Assert.AreEqual("false", p["IsPackable"]);
    }

    [TestMethod]
    [DataRow("PowerSharp.Aot.Smoke")]
    [DataRow("PowerSharp.Mcp.Smoke")]
    [DataRow("PowerSharp.AgentServer.Smoke")]
    [DataRow("PowerSharp.Smoke.Android")]
    [DataRow("PowerSharp.Smoke.Wasm")]
    public void SmokeProject_IsClassifiedByNameAndUsesInvariantGlobalization(string name)
    {
        Dictionary<string, string> p = Evaluate("tests", name);

        AssertSettingsOfEveryProject(p, "smoke");
        Assert.AreEqual("true", p["InvariantGlobalization"]);
        Assert.AreEqual("enable", p["ImplicitUsings"]);
        Assert.AreNotEqual("true", p["IsAotCompatible"]);
        Assert.AreEqual("false", p["IsPackable"]);
    }

    [TestMethod]
    [DataRow("tools", "PowerSharp.Eng", "tool")]
    [DataRow("tools", "PowerSharp.SpecTool", "tool")]
    [DataRow("benchmarks", "PowerSharp.Benchmarks", "tool")]
    [DataRow("fuzz", "PowerSharp.Fuzz", "tool")]
    [DataRow("samples", "PowerSharp.Samples.Hello", "sample")]
    [DataRow("apps", "PowerSharp.AgentServer", "app")]
    [DataRow("build", "Something", "other")]
    public void ToolSampleAppAndOtherProjects_AreClassifiedByFolderWithoutLibrarySettings(string folder, string name, string kind)
    {
        Dictionary<string, string> p = Evaluate(folder, name);

        AssertSettingsOfEveryProject(p, kind);
        Assert.AreEqual("net10.0", p["TargetFramework"]);
        Assert.AreEqual("enable", p["ImplicitUsings"]);
        Assert.AreNotEqual("true", p["InvariantGlobalization"]);
        Assert.AreNotEqual("true", p["IsAotCompatible"]);
        Assert.AreNotEqual("true", p["IsTrimmable"]);
        Assert.AreNotEqual("true", p["GenerateDocumentationFile"]);
        Assert.AreEqual("false", p["IsPackable"], kind + " projects are never packable unless they are on the list of spec 02 section 7 and a library");
    }

    [TestMethod]
    public void NestedFolderOfSrc_StillCountsAsLibrary()
    {
        Dictionary<string, string> p = Evaluate(Path.Combine("src", "Group"), "PowerSharp.Nested");
        Assert.AreEqual("library", p["PowerSharpProjectKind"]);
    }

    [TestMethod]
    public void RealToolAndTestProject_AreClassifiedByFolder()
    {
        Dictionary<string, string> tool = MSBuildRunner.GetProperties(RepoPaths.Combine("tools", "PowerSharp.Eng", "PowerSharp.Eng.csproj"), s_properties);
        AssertSettingsOfEveryProject(tool, "tool");
        Assert.AreEqual("false", tool["IsPackable"], "powersharp-eng is never packed");
        Assert.AreNotEqual("true", tool["IsAotCompatible"]);

        Dictionary<string, string> tests = MSBuildRunner.GetProperties(RepoPaths.Combine("tests", "PowerSharp.Eng.Tests", "PowerSharp.Eng.Tests.csproj"), s_properties);
        AssertSettingsOfEveryProject(tests, "test");
        Assert.AreEqual("true", tests["InvariantGlobalization"]);
    }

    [TestMethod]
    public void ContinuousIntegration_SwitchesOnDeterministicBuildsAndLockedRestore()
    {
        Dictionary<string, string> ci = Evaluate("src", "PowerSharp.Text", environment: new Dictionary<string, string?> { ["CI"] = "true" });
        Assert.AreEqual("true", ci["ContinuousIntegrationBuild"]);
        Assert.AreEqual("true", ci["Deterministic"]);
        Assert.AreEqual("true", ci["RestorePackagesWithLockFile"]);
        Assert.AreEqual("true", ci["RestoreLockedMode"]);

        Dictionary<string, string> local = Evaluate("src", "PowerSharp.Text");
        Assert.AreNotEqual("true", local["ContinuousIntegrationBuild"]);
        Assert.AreNotEqual("true", local["RestoreLockedMode"]);
    }

    [TestMethod]
    public void ForcedKind_OverridesTheFolderForPolicyFixtures()
    {
        ProcessResult result = MSBuildRunner.Evaluate(FixtureProject("GoodPackage"), s_properties, ["-p:PowerSharpProjectKind=test"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Dictionary<string, string> p = MSBuildRunner.ParseProperties(result.StandardOutput);
        Assert.AreEqual("test", p["PowerSharpProjectKind"]);
        Assert.AreEqual("true", p["InvariantGlobalization"]);

        Dictionary<string, string> library = MSBuildRunner.GetProperties(FixtureProject("GoodPackage"), s_properties);
        Assert.AreEqual("library", library["PowerSharpProjectKind"], "fixtures behave like libraries by default");
        Assert.AreEqual("false", library["RestorePackagesWithLockFile"], "fixtures keep no lock files");
    }

    [TestMethod]
    public void UnsafeBlocks_AreAnErrorOutsideTheFourUnsafeAssemblies()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("BadUnsafe"), ["-t:PowerSharpCheckProjectPolicy"]);

        Assert.AreNotEqual(0, result.ExitCode, "BadUnsafe must fail");
        StringAssert.Contains(result.AllOutput, "error PSBLD001", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'BadUnsafe' sets AllowUnsafeBlocks=true", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "PowerSharp.Graphics, PowerSharp.Imaging, PowerSharp.Rendering and PowerSharp.Rendering.Native", StringComparison.Ordinal);
    }

    [TestMethod]
    [DataRow("PowerSharp.Graphics")]
    [DataRow("PowerSharp.Imaging")]
    [DataRow("PowerSharp.Rendering")]
    [DataRow("PowerSharp.Rendering.Native")]
    public void UnsafeBlocks_AreAllowedInTheFourUnsafeAssemblies(string name)
    {
        string project = Repository.AddProject("src", name, "<PropertyGroup><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup>");
        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckProjectPolicy"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
    }

    [TestMethod]
    public void IsPackable_IsAnErrorForProjectsThatAreNotOnTheListOfSpec02Section7()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("BadPackable"), ["-t:PowerSharpCheckProjectPolicy"]);

        Assert.AreNotEqual(0, result.ExitCode, "BadPackable must fail");
        StringAssert.Contains(result.AllOutput, "error PSBLD002", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'BadPackable' sets IsPackable=true", StringComparison.Ordinal);
    }

    [TestMethod]
    public void IsPackable_IsAllowedForAListedPackage()
    {
        string project = Repository.AddProject("src", "PowerSharp.Conversion", "<PropertyGroup><IsPackable>true</IsPackable></PropertyGroup>");
        ProcessResult result = MSBuildRunner.Run(project, ["-t:PowerSharpCheckProjectPolicy"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
    }

    [TestMethod]
    public void Library_CannotTurnOffAotAnalysis()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("BadAotCompatible"), ["-t:PowerSharpCheckProjectPolicy"]);

        Assert.AreNotEqual(0, result.ExitCode, "BadAotCompatible must fail");
        StringAssert.Contains(result.AllOutput, "error PSBLD003", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'BadAotCompatible' is a library but sets IsAotCompatible='false'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Library_CannotTurnOffTrimAnalysis()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("GoodPackage"), ["-t:PowerSharpCheckProjectPolicy", "-p:IsTrimmable=false"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "error PSBLD004", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'GoodPackage' is a library but sets IsTrimmable='false'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void LibraryOnlySettings_AreAnErrorOnTestProjects()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("GoodPackage"), ["-t:PowerSharpCheckProjectPolicy", "-p:PowerSharpProjectKind=test", "-p:IsAotCompatible=true"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "error PSBLD005", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'GoodPackage' (kind 'test')", StringComparison.Ordinal);
    }

    [TestMethod]
    public void GoodFixture_PassesEveryPolicyCheck()
    {
        ProcessResult result = MSBuildRunner.Run(FixtureProject("GoodPackage"), ["-t:PowerSharpCheckProjectPolicy;PowerSharpCheckPackageReferences"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.DoesNotContain("PSBLD", result.AllOutput);
        Assert.DoesNotContain("PSPKG", result.AllOutput);
    }
}
