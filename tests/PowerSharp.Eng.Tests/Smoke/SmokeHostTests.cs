// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Smoke;

/// <summary>The projects of the platform smoke hosts (T02.05.04, T02.05.05, T02.05.07). Most of them build only with a workload, so what can be checked without one is checked here.</summary>
[TestClass]
public sealed class SmokeHostTests
{
    private const string NoServer = "PowerSharp.Smoke.Scenarios.NoServer";

    private static readonly string[] s_serverPackages = ["PowerSharp.Agents.A2A", "PowerSharp.Agents.AgUi", "PowerSharp.Mcp"];

    /// <summary>A library that is missing here fails the "assemblies" step only in the app of a platform, where it was trimmed away.</summary>
    [TestMethod]
    public void NoServerScenario_ReferencesAndKeepsEveryLibraryOfTheScenario()
    {
        string[] libraries = [.. Libraries("PowerSharp.Smoke.Scenarios/PowerSharp.Smoke.Scenarios.csproj", "ProjectReference").Except(s_serverPackages, StringComparer.Ordinal)];

        CollectionAssert.AreEquivalent(libraries, Libraries($"{NoServer}/{NoServer}.csproj", "ProjectReference"));
        CollectionAssert.AreEquivalent(libraries, Libraries($"{NoServer}/SmokeHost.props", "TrimmerRootAssembly"));
    }

    /// <summary>An asset that is missing here fails the scenario only on the platforms.</summary>
    [TestMethod]
    public void NoServerScenario_HasEveryAssetOfTheScenario()
    {
        CollectionAssert.AreEquivalent(
            Items("PowerSharp.Smoke.Scenarios/PowerSharp.Smoke.Scenarios.csproj", "EmbeddedResource", "LogicalName"),
            Items($"{NoServer}/{NoServer}.csproj", "EmbeddedResource", "LogicalName"));
    }

    [TestMethod]
    [DataRow("Android")]
    [DataRow("Apple")]
    [DataRow("Browser")]
    [DataRow("Wasi")]
    public void Host_TakesTheScenarioFromTheSharedProject(string platform)
    {
        XDocument project = Load($"PowerSharp.Smoke.{platform}/PowerSharp.Smoke.{platform}.csproj");

        string[] imports = [.. project.Descendants("Import").Select(static import => import.Attribute("Project")!.Value)];

        CollectionAssert.AreEqual(new[] { $@"..\{NoServer}\SmokeHost.props" }, imports);
        Assert.IsEmpty(project.Descendants("ProjectReference"));
    }

    private static string[] Libraries(string file, string item)
    {
        return [.. Items(file, item, "Include").Select(static value => value.EndsWith(".csproj", StringComparison.Ordinal) ? value[(value.LastIndexOf('\\') + 1)..^".csproj".Length] : value)];
    }

    private static string[] Items(string file, string item, string attribute)
    {
        return [.. Load(file).Descendants(item).Select(element => element.Attribute(attribute)!.Value)];
    }

    private static XDocument Load(string file)
    {
        return XDocument.Load(RepoPaths.Combine(["tests", .. file.Split('/')]));
    }
}
