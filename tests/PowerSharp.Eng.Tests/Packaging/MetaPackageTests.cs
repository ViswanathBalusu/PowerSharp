// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.03 (FR-PLT-045): <c>PowerSharp.All</c> has no assemblies and depends on every library package except the ones that
/// FR-PLT-045 excludes. The expected set is computed from the list of packable projects in Directory.Build.props, so a new library
/// package that is not added to the meta-package fails here. The package is packed together with stub libraries of the same IDs in a
/// synthetic repository and restored from the local package folder by a sample project, whose assets file is checked.
/// </summary>
[TestClass]
public sealed class MetaPackageTests
{
    private const string MetaPackage = "PowerSharp.All";

    // FR-PLT-045: the library packages that the meta-package does not reference.
    private static readonly string[] s_excludedByRequirement =
    [
        "PowerSharp.Mcp", "PowerSharp.Agents.AgUi", "PowerSharp.Agents.A2A", "PowerSharp.Cli", "PowerSharp.Generators", "PowerSharp.Compat.AsposeSlides",
        // The optional logging bridge (ADR-0011) is not part of the meta-package either; FR-PLT-045 names it once D-007 is reflected in spec 02.
        "PowerSharp.Extensions.Logging",
    ];

    private static readonly string[] s_mustBeIncluded = ["PowerSharp.Ai", "PowerSharp.Agents"];

    // Packable projects that are not library packages: tool packages (FR-PLT-046), analyzers, the repository tool and the meta-package itself.
    private static readonly string[] s_notLibraries =
    [
        MetaPackage, "PowerSharp.Mcp.Tool", "PowerSharp.SpecTool", "PowerSharp.Migration.Analyzers",
    ];

    [TestMethod]
    public void TheRealProject_ReferencesExactlyTheLibraryPackagesOfFrPlt045()
    {
        string[] expected = ExpectedPackages();
        string[] actual = ReferencedProjects(RepoPaths.Combine("src", MetaPackage, MetaPackage + ".csproj"));

        CollectionAssert.AreEqual(expected, actual, "ProjectReference items of " + MetaPackage + ".csproj");
        CollectionAssert.IsSubsetOf(s_mustBeIncluded, actual, "PowerSharp.Ai and PowerSharp.Agents are among them");
        foreach (string excluded in s_excludedByRequirement)
        {
            CollectionAssert.DoesNotContain(actual, excluded);
        }
    }

    [TestMethod]
    public void TheRealProject_HasNoBuildOutputAndNoSymbols()
    {
        Dictionary<string, string> p = MSBuildRunner.GetProperties(
            RepoPaths.Combine("src", MetaPackage, MetaPackage + ".csproj"),
            ["IncludeBuildOutput", "IncludeSymbols", "EnablePackageValidation", "IsPackable", "DevelopmentDependency"]);

        Assert.AreEqual("false", p["IncludeBuildOutput"]);
        Assert.AreEqual("false", p["IncludeSymbols"]);
        Assert.AreEqual("false", p["EnablePackageValidation"]);
        Assert.AreEqual("true", p["IsPackable"]);
        Assert.AreNotEqual("true", p["DevelopmentDependency"], "the meta-package is a normal dependency");
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void MetaPackage_PacksWithoutAssembliesAndRestoresTheLibraryPackages()
    {
        string[] expected = ExpectedPackages();
        using var repository = new PackableRepository();
        string[] stubs = AddFixtureTree(repository);
        string solution = PackableRepository.WriteSolution(repository.Root, stubs);

        ProcessResult pack = PackableRepository.Pack(solution, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        string versionSuffix = "0.1.0-dev";

        // The meta-package: no assemblies, one dependency group of net10.0 with the expected packages at the version of the pack.
        string metaFile = Path.Combine(repository.PackageFolder, MetaPackage + "." + versionSuffix + ".nupkg");
        Assert.IsTrue(File.Exists(metaFile), pack.AllOutput);
        using (ZipArchive archive = ZipFile.OpenRead(metaFile))
        {
            string[] assemblies = [.. archive.Entries.Select(static e => e.FullName).Where(static e => e.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || e.StartsWith("lib/", StringComparison.Ordinal))];
            Assert.IsEmpty(assemblies, "FR-PLT-045: no assemblies in the meta-package");
            XElement nuspec = XDocument.Load(archive.GetEntry(MetaPackage + ".nuspec")!.Open()).Root!;
            XElement group = nuspec.Descendants().Single(static e => e.Name.LocalName == "group");
            Assert.AreEqual("net10.0", group.Attribute("targetFramework")?.Value);
            XElement[] dependencies = [.. group.Elements().Where(static e => e.Name.LocalName == "dependency")];
            CollectionAssert.AreEqual(expected, dependencies.Select(static d => d.Attribute("id")!.Value).Order(StringComparer.Ordinal).ToArray());
            Assert.IsTrue(dependencies.All(static d => d.Attribute("version")?.Value == "0.1.0-dev"), "every dependency is at the version of the release");
        }

        // A sample project restores the meta-package from the local folder only.
        using TempFolder sampleFolder = new();
        string[] restored = Restore(repository.PackageFolder, sampleFolder.Path, versionSuffix);
        string[] expectedRestored = [MetaPackage, .. expected];
        CollectionAssert.AreEqual(expectedRestored, restored);
    }

    private static string[] ExpectedPackages()
    {
        string props = File.ReadAllText(RepoPaths.Combine("Directory.Build.props"));
        const string Marker = "<PowerSharpPackableProjects>";
        int start = props.IndexOf(Marker, StringComparison.Ordinal) + Marker.Length;
        string list = props[start..props.IndexOf("</PowerSharpPackableProjects>", start, StringComparison.Ordinal)];
        return [.. list.Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Where(static id => !s_excludedByRequirement.Contains(id, StringComparer.Ordinal) && !s_notLibraries.Contains(id, StringComparer.Ordinal))
            .Order(StringComparer.Ordinal)];
    }

    private static string[] ReferencedProjects(string project)
    {
        return [.. XDocument.Load(project).Descendants("ProjectReference")
            .Select(static e => Path.GetFileNameWithoutExtension(((string?)e.Attribute("Include") ?? string.Empty).Replace('\\', '/')))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>Creates the real meta-package project and a stub library for every project that it references.</summary>
    private static string[] AddFixtureTree(PackableRepository repository)
    {
        string meta = repository.AddRealProject(RepoPaths.Combine("src", MetaPackage, MetaPackage + ".csproj"));
        List<string> projects = [meta];
        foreach (string id in ReferencedProjects(RepoPaths.Combine("src", MetaPackage, MetaPackage + ".csproj")))
        {
            string project = repository.AddPackage(name: id, folder: "src", extraProperties: "<RunAnalyzers>false</RunAnalyzers>");
            LeaveOutTheSbom(project);
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Marker.cs"), "namespace Fixture { internal static class Marker { } }");
            projects.Add(project);
        }

        return [.. projects];
    }

    // The manifest is the work of a program that starts for each package, and nothing here looks at the stubs' ones. The target comes after the import of
    // the SDK, so it replaces the one of eng/Packaging.targets.
    private static void LeaveOutTheSbom(string project)
    {
        var document = XDocument.Load(project);
        document.Root!.Attribute("Sdk")!.Remove();
        document.Root.AddFirst(new XElement("Import", new XAttribute("Project", "Sdk.props"), new XAttribute("Sdk", "Microsoft.NET.Sdk")));
        document.Root.Add(
            new XElement("Import", new XAttribute("Project", "Sdk.targets"), new XAttribute("Sdk", "Microsoft.NET.Sdk")),
            new XElement("Target", new XAttribute("Name", "PowerSharpGenerateSbom")));
        document.Save(project);
    }

    /// <summary>Restores a sample project outside the repository (no props of the repository apply) that references the meta-package and returns the IDs of the packages in its assets file.</summary>
    private static string[] Restore(string packageFolder, string sample, string version)
    {
        File.WriteAllText(
            Path.Combine(sample, "nuget.config"),
            "<configuration><packageSources><clear /><add key=\"local\" value=\"" + packageFolder + "\" /></packageSources></configuration>");
        File.WriteAllText(
            Path.Combine(sample, "Sample.csproj"),
            "<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup>"
            + "<ItemGroup><PackageReference Include=\"" + MetaPackage + "\" Version=\"" + version + "\" /></ItemGroup></Project>");

        ProcessResult restore = ProcessRunner.Dotnet(["restore", Path.Combine(sample, "Sample.csproj"), "-nologo", "-v:minimal", "--packages", Path.Combine(sample, "packages")], sample);
        Assert.AreEqual(0, restore.ExitCode, restore.AllOutput);

        using var assets = JsonDocument.Parse(File.ReadAllText(Path.Combine(sample, "obj", "project.assets.json")));
        JsonElement libraries = assets.RootElement.GetProperty("libraries");
        string[] packages = [.. libraries.EnumerateObject()
            .Where(static l => l.Value.GetProperty("type").GetString() == "package")
            .Select(static l => l.Name[..l.Name.IndexOf('/', StringComparison.Ordinal)])
            .Order(StringComparer.Ordinal)];
        foreach (JsonProperty library in libraries.EnumerateObject())
        {
            Assert.EndsWith("/" + version, library.Name, "every restored package is at the version of the pack");
        }

        // The meta-package is the only direct dependency of the sample.
        string[] direct = [.. assets.RootElement.GetProperty("project").GetProperty("frameworks").GetProperty("net10.0").GetProperty("dependencies").EnumerateObject().Select(static d => d.Name)];
        CollectionAssert.AreEqual(new[] { MetaPackage }, direct);
        return [.. packages.Where(static p => p != MetaPackage).Prepend(MetaPackage)];
    }
}
