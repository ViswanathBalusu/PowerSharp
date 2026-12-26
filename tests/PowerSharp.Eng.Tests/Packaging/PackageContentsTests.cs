// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.02 (FR-PLT-043): library packages carry SourceLink metadata, embedded untracked sources and a snupkg with
/// portable PDBs, and packing the same commit twice gives identical contents. The packages are built from fixture projects in a
/// synthetic copy of the build infrastructure; it is a git repository with a remote,
/// as SourceLink reads the commit and the remote from git.
/// </summary>
[TestClass]
public sealed class PackageContentsTests
{
    // A library-kind project (net10.0, AOT and trim analysis, banned-API and public-API analyzers) of the packable list.
    private const string LibraryName = SharedPacks.LibraryName;

    [TestMethod]
    public void LibraryProject_SetsTheSourceLinkAndSymbolProperties()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: LibraryName);

        Dictionary<string, string> p = MSBuildRunner.GetProperties(
            project,
            ["PublishRepositoryUrl", "EmbedUntrackedSources", "IncludeSymbols", "SymbolPackageFormat", "DebugType", "DebugSymbols", "Deterministic", "SuppressImplicitGitSourceLink"]);

        Assert.AreEqual("true", p["PublishRepositoryUrl"]);
        Assert.AreEqual("true", p["EmbedUntrackedSources"]);
        Assert.AreEqual("true", p["IncludeSymbols"]);
        Assert.AreEqual("snupkg", p["SymbolPackageFormat"]);
        Assert.AreEqual("portable", p["DebugType"]);
        Assert.AreEqual("true", p["DebugSymbols"]);
        Assert.AreEqual("true", p["Deterministic"]);
        Assert.AreEqual(string.Empty, p["SuppressImplicitGitSourceLink"], "the SDK's own SourceLink stays on: no Microsoft.SourceLink package is referenced");
    }

    [TestMethod]
    public void AnalyzerProject_EmbedsItsDebugInformationBecauseItHasNoBuildOutputPackage()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["IncludeSymbols", "SymbolPackageFormat", "DebugType", "PublishRepositoryUrl", "EmbedUntrackedSources"]);

        Assert.AreEqual("false", p["IncludeSymbols"]);
        Assert.AreEqual("embedded", p["DebugType"]);
        Assert.AreEqual("true", p["PublishRepositoryUrl"]);
        Assert.AreEqual("true", p["EmbedUntrackedSources"]);
    }

    [TestMethod]
    public void RealPackableProjects_UseTheSdkSourceLinkAndReferenceNoSourceLinkPackage()
    {
        string[] projects = [.. RepoProjects.ProjectFiles().Where(static p => Path.GetFileName(p).StartsWith("PowerSharp.", StringComparison.Ordinal) && p.Contains(Path.DirectorySeparatorChar + "src" + Path.DirectorySeparatorChar, StringComparison.Ordinal))];
        Assert.IsNotEmpty(projects);

        foreach (string project in projects)
        {
            string text = File.ReadAllText(project);
            Assert.DoesNotContain("SourceLink", text, project + " references SourceLink; the SDK's built-in SourceLink is used (spec 02 section 2.2)");
        }

        // The pinned PackageVersion stays for the day the SDK drops the built-in.
        Assert.Contains("Microsoft.SourceLink.GitHub", File.ReadAllText(RepoPaths.Combine("Directory.Packages.props")));
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_OfALibraryInAGitRepository_WritesSourceLinkAndAPortableSymbolPackage()
    {
        string folder = SharedPacks.Good.PackedFolder(SharedPacks.Library);
        string commit = SharedPacks.GoodCommit;
        ProcessResult result = SharedPacks.Good.Result;
        string nupkg = Path.Combine(folder, LibraryName + ".0.1.0-dev.nupkg");
        string snupkg = Path.Combine(folder, LibraryName + ".0.1.0-dev.snupkg");
        Assert.IsTrue(File.Exists(nupkg), result.AllOutput);
        Assert.IsTrue(File.Exists(snupkg), "the symbol package of the library: " + result.AllOutput);

        using (ZipArchive package = ZipFile.OpenRead(nupkg))
        {
            Assert.IsNotNull(package.GetEntry("lib/net10.0/" + LibraryName + ".dll"));
            Assert.IsNull(package.GetEntry("lib/net10.0/" + LibraryName + ".pdb"), "symbols are in the snupkg, not in the nupkg");
            XElement repositoryElement = ReadMetadata(package).Elements().Single(static e => e.Name.LocalName == "repository");
            Assert.AreEqual("git", repositoryElement.Attribute("type")?.Value);
            Assert.AreEqual(commit, repositoryElement.Attribute("commit")?.Value, "the nuspec carries the commit that was packed");
        }

        using ZipArchive symbols = ZipFile.OpenRead(snupkg);
        ZipArchiveEntry pdb = symbols.GetEntry("lib/net10.0/" + LibraryName + ".pdb") ?? throw new AssertFailedException("the snupkg has no PDB");
        byte[] bytes = ReadAll(pdb);
        Assert.AreEqual("BSJB", Encoding.ASCII.GetString(bytes, 0, 4), "a portable PDB starts with the metadata signature");
        string text = Encoding.UTF8.GetString(bytes);
        Assert.Contains("https://raw.githubusercontent.com/example-owner/example-repo/" + commit + "/*", text, "the SourceLink document of the PDB maps the repository files to the commit");
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_TwiceOfTheSameCommit_GivesIdenticalPackages()
    {
        PackageComparison comparison = CompareRepeated(SharedPacks.Unchanged);

        Assert.AreEqual(2, comparison.PackagesCompared, "the nupkg and the snupkg");
        Assert.IsTrue(comparison.AreIdentical, string.Join(Environment.NewLine, comparison.Differences));
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_AfterASourceChange_IsReportedByTheComparerAsADifferentAssembly()
    {
        PackageComparison comparison = CompareRepeated(SharedPacks.Changed);

        Assert.IsFalse(comparison.AreIdentical);
        string[] entries = [.. comparison.Differences.Select(static d => d.Package + ":" + d.Entry)];
        CollectionAssert.Contains(entries, LibraryName + ".0.1.0-dev.nupkg:lib/net10.0/" + LibraryName + ".dll");
        CollectionAssert.Contains(entries, LibraryName + ".0.1.0-dev.snupkg:lib/net10.0/" + LibraryName + ".pdb");
    }

    private static PackageComparison CompareRepeated(string package)
    {
        (SharedPack first, SharedPack second) = SharedPacks.Repeated;
        return PackageComparer.CompareFolders(first.PackedFolder("1/" + package), second.PackedFolder("2/" + package));
    }

    private static XElement ReadMetadata(ZipArchive archive)
    {
        ZipArchiveEntry nuspec = archive.Entries.Single(static e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal) && !e.FullName.Contains('/', StringComparison.Ordinal));
        using Stream stream = nuspec.Open();
        return XDocument.Load(stream).Root!.Elements().Single(static e => e.Name.LocalName == "metadata");
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
