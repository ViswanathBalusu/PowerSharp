// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>T02.01.05: nuget.config clears inherited sources, uses nuget.org only and maps every package to it (FR-PLT-024).</summary>
[TestClass]
public sealed class NuGetConfigTests
{
    private static XElement Configuration()
    {
        return XDocument.Load(RepoPaths.Combine("nuget.config")).Root!;
    }

    [TestMethod]
    public void PackageSources_AreClearedAndHoldOnlyNuGetOrg()
    {
        XElement sources = Configuration().Element("packageSources")!;
        List<XElement> children = [.. sources.Elements()];

        Assert.AreEqual("clear", children[0].Name.LocalName, "<clear /> must be the first child of <packageSources>");
        List<XElement> adds = [.. children.Where(static element => element.Name.LocalName == "add")];
        Assert.HasCount(1, adds, "nuget.org is the only source");
        Assert.AreEqual("nuget.org", adds[0].Attribute("key")?.Value);
        Assert.AreEqual("https://api.nuget.org/v3/index.json", adds[0].Attribute("value")?.Value);
        Assert.HasCount(2, children, "no other element belongs in <packageSources>");
    }

    [TestMethod]
    public void DisabledSources_AreCleared()
    {
        XElement disabled = Configuration().Element("disabledPackageSources")!;
        Assert.AreEqual("clear", disabled.Elements().First().Name.LocalName);
    }

    [TestMethod]
    public void Credentials_AreNotConfiguredInTheRepository()
    {
        XElement configuration = Configuration();
        foreach (XElement credentials in configuration.Elements("packageSourceCredentials"))
        {
            Assert.AreEqual("clear", credentials.Elements().First().Name.LocalName, "packageSourceCredentials may only clear inherited credentials");
            Assert.HasCount(1, credentials.Elements(), "the repository must not carry credentials");
        }

        Assert.IsFalse(Regex.IsMatch(File.ReadAllText(RepoPaths.Combine("nuget.config")), "(?i)ClearTextPassword|<Password"), "no passwords in nuget.config");
    }

    [TestMethod]
    public void GlobalPackagesFolder_IsLeftAtTheDefault()
    {
        foreach (XElement add in Configuration().Descendants("add"))
        {
            Assert.AreNotEqual("globalPackagesFolder", add.Attribute("key")?.Value, "globalPackagesFolder must stay at the default");
        }
    }

    [TestMethod]
    public void PackageSourceMapping_MapsEveryPatternToNuGetOrg()
    {
        XElement mapping = Configuration().Element("packageSourceMapping")!;
        Assert.AreEqual("clear", mapping.Elements().First().Name.LocalName, "<clear /> must be the first child of <packageSourceMapping>");

        List<XElement> mappedSources = [.. mapping.Elements("packageSource")];
        Assert.HasCount(1, mappedSources);
        Assert.AreEqual("nuget.org", mappedSources[0].Attribute("key")?.Value, "the mapping names the one declared source");

        List<string?> patterns = [.. mappedSources[0].Elements("package").Select(static element => element.Attribute("pattern")?.Value)];
        Assert.IsNotEmpty(patterns);
        CollectionAssert.Contains(patterns, "*", "the catch-all pattern covers every package ID");
    }

    [TestMethod]
    public void NuGetListSource_ShowsOnlyNuGetOrgDespiteUserLevelFeeds()
    {
        ProcessResult result = ProcessRunner.Dotnet(["nuget", "list", "source"], RepoPaths.Root);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);

        List<string> numbered = [.. result.StandardOutput.Split('\n').Select(static line => line.Trim()).Where(static line => Regex.IsMatch(line, @"^\d+\."))];
        Assert.HasCount(1, numbered, "only the source of nuget.config is active in the repository:" + Environment.NewLine + result.StandardOutput);
        StringAssert.Contains(numbered[0], "nuget.org", StringComparison.Ordinal);
        StringAssert.Contains(result.StandardOutput, "https://api.nuget.org/v3/index.json", StringComparison.Ordinal);
    }
}
