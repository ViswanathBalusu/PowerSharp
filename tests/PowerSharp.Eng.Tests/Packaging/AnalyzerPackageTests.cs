// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.03 (FR-PLT-046): PowerSharp.Generators packs as an analyzer: its assembly under <c>analyzers/dotnet/cs/</c>, no
/// <c>lib/</c> assets, no dependencies, a development dependency, targeting netstandard2.0 with the extended analyzer rules. The
/// pack runs the content of the real project file in a synthetic copy of the build infrastructure.
/// </summary>
[TestClass]
public sealed class AnalyzerPackageTests
{
    private const string Name = "PowerSharp.Generators";

    [TestMethod]
    public void TheRealGeneratorsProject_HasTheAnalyzerPackageSettings()
    {
        Dictionary<string, string> p = MSBuildRunner.GetProperties(
            RepoPaths.Combine("src", Name, Name + ".csproj"),
            ["TargetFramework", "IncludeBuildOutput", "DevelopmentDependency", "EnforceExtendedAnalyzerRules", "SuppressDependenciesWhenPacking", "PowerSharpProjectKind", "IsPackable", "IncludeSymbols", "DebugType"]);

        Assert.AreEqual("netstandard2.0", p["TargetFramework"]);
        Assert.AreEqual("false", p["IncludeBuildOutput"]);
        Assert.AreEqual("true", p["DevelopmentDependency"]);
        Assert.AreEqual("true", p["EnforceExtendedAnalyzerRules"]);
        Assert.AreEqual("true", p["SuppressDependenciesWhenPacking"]);
        Assert.AreEqual("analyzer", p["PowerSharpProjectKind"]);
        Assert.AreEqual("true", p["IsPackable"]);
        Assert.AreEqual("false", p["IncludeSymbols"], "NuGet cannot build a snupkg without build output");
        Assert.AreEqual("embedded", p["DebugType"]);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_OfTheRealGeneratorsProject_HasTheAnalyzerLayout()
    {
        using var repository = new PackableRepository();
        string project = repository.AddRealProject(RepoPaths.Combine("src", Name, Name + ".csproj"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Marker.cs"), "namespace PowerSharp.Generators { internal static class Marker { } }");

        ProcessResult result = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        string[] packages = Directory.GetFiles(repository.PackageFolder);
        Assert.HasCount(1, packages, "the nupkg only: " + string.Join(", ", packages));
        using ZipArchive archive = ZipFile.OpenRead(packages[0]);
        string[] entries = [.. archive.Entries.Select(static e => e.FullName).Where(static e => !e.StartsWith("package/", StringComparison.Ordinal) && !e.StartsWith("_rels/", StringComparison.Ordinal))];

        CollectionAssert.AreEquivalent(
            new[] { "analyzers/dotnet/cs/" + Name + ".dll", "buildTransitive/" + Name + ".props", Name + ".nuspec", "[Content_Types].xml", "README.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "package-icon.png", "_manifest/spdx_2.2/manifest.spdx.json", "_manifest/spdx_2.2/manifest.spdx.json.sha256" },
            entries);

        using var reader = new StreamReader(archive.GetEntry(Name + ".nuspec")!.Open());
        XElement metadata = XDocument.Parse(reader.ReadToEnd()).Root!.Elements().Single(static e => e.Name.LocalName == "metadata");
        Assert.AreEqual("true", metadata.Elements().Single(static e => e.Name.LocalName == "developmentDependency").Value);
        Assert.IsFalse(metadata.Elements().Any(static e => e.Name.LocalName == "dependencies"), "no dependency group, not even the netstandard2.0 one");
        Assert.IsFalse(metadata.Elements().Any(static e => e.Name.LocalName == "packageTypes"), "a plain package type: NuGet adds analyzers/ assets by folder");
    }
}
