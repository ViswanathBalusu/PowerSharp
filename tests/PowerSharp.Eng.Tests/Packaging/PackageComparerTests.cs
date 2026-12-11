// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.02 (FR-PLT-043): <c>powersharp-eng compare-packages</c> compares entry lists and per-entry SHA-256 of two pack
/// runs and ignores only the OPC core-properties entry name and its relationship ID. The fixture packages are zip files
/// written here, so each rule is tested on its own; the real pack of a fixture project is compared in
/// <see cref="PackageContentsTests"/>.
/// </summary>
[TestClass]
public sealed class PackageComparerTests
{
    private const string Dll = "lib/net10.0/Fixture.dll";

    [TestMethod]
    public void IdenticalPackages_AreIdenticalEvenWithAnotherEntryOrderAndAnotherTimeStamp()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard().Reverse(), new DateTimeOffset(2031, 5, 6, 7, 8, 10, TimeSpan.Zero));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        Assert.IsTrue(result.AreIdentical, string.Join(Environment.NewLine, result.Differences));
        Assert.AreEqual(1, result.PackagesCompared);
    }

    [TestMethod]
    public void PackagesThatDifferInOneDll_ReportThatEntryOnly()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard().Select(e => e.Name == Dll ? e with { Content = "different assembly"u8.ToArray() } : e));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        PackageDifference difference = Assert.ContainsSingle(result.Differences);
        Assert.AreEqual("Fixture.1.0.0.nupkg", difference.Package);
        Assert.AreEqual(Dll, difference.Entry);
        Assert.AreEqual(PackageDifferenceKind.ContentDiffers, difference.Kind);
        Assert.Contains("SHA-256", difference.Detail);
    }

    [TestMethod]
    public void PackagesThatDifferOnlyInTheCorePropertiesNameAndItsRelationshipId_AreEqual()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard(corePropertiesName: "0123456789abcdef0123456789abcdef", corePropertiesId: "R0123456789ABCDEF"));
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard(corePropertiesName: "fedcba9876543210fedcba9876543210", corePropertiesId: "RFEDCBA9876543210"));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        Assert.IsTrue(result.AreIdentical, string.Join(Environment.NewLine, result.Differences));
    }

    [TestMethod]
    public void TheContentOfTheCorePropertiesEntry_IsStillCompared()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard(corePropertiesName: "one", corePropertiesContent: "<coreProperties>1</coreProperties>"));
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard(corePropertiesName: "two", corePropertiesContent: "<coreProperties>2</coreProperties>"));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        PackageDifference difference = Assert.ContainsSingle(result.Differences);
        Assert.AreEqual("package/services/metadata/core-properties/<core-properties>.psmdcp", difference.Entry);
    }

    [TestMethod]
    public void ARelationshipThatIsNotTheCorePropertiesOne_IsCompared()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard(manifestId: "RAAAA"));
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard(manifestId: "RBBBB"));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        PackageDifference difference = Assert.ContainsSingle(result.Differences);
        Assert.AreEqual("_rels/.rels", difference.Entry);
    }

    [TestMethod]
    public void AnEntryThatExistsInOnePackageOnly_IsReported()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard().Append(new FixturePackage.Entry("lib/net10.0/Extra.dll", [1, 2, 3])));
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard().Append(new FixturePackage.Entry("README.md", "readme"u8.ToArray())));

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        Assert.HasCount(2, result.Differences);
        Assert.AreEqual(("README.md", PackageDifferenceKind.EntryMissingInFirst), (result.Differences[0].Entry, result.Differences[0].Kind));
        Assert.AreEqual(("lib/net10.0/Extra.dll", PackageDifferenceKind.EntryMissingInSecond), (result.Differences[1].Entry, result.Differences[1].Kind));
    }

    [TestMethod]
    public void APackageThatExistsInOneFolderOnly_IsReportedAndSymbolPackagesAreCompared()
    {
        using TempFolder folder = new();
        string a = folder.Combine("a");
        string b = folder.Combine("b");
        FixturePackage.Write(a, "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(b, "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(a, "Fixture.1.0.0.snupkg", FixturePackage.Standard().Append(new FixturePackage.Entry("lib/net10.0/Fixture.pdb", [1])));
        FixturePackage.Write(b, "Fixture.1.0.0.snupkg", FixturePackage.Standard().Append(new FixturePackage.Entry("lib/net10.0/Fixture.pdb", [2])));
        FixturePackage.Write(b, "Other.1.0.0.nupkg", FixturePackage.Standard());
        File.WriteAllText(Path.Combine(a, "notes.txt"), "not a package");

        PackageComparison result = PackageComparer.CompareFolders(a, b);

        Assert.AreEqual(2, result.PackagesCompared);
        Assert.HasCount(2, result.Differences);
        Assert.AreEqual(("Fixture.1.0.0.snupkg", "lib/net10.0/Fixture.pdb", PackageDifferenceKind.ContentDiffers), (result.Differences[0].Package, result.Differences[0].Entry, result.Differences[0].Kind));
        Assert.AreEqual(("Other.1.0.0.nupkg", PackageDifferenceKind.PackageMissingInFirst), (result.Differences[1].Package, result.Differences[1].Kind));
    }

    [TestMethod]
    public void TheCommand_ExitsWithZeroForIdenticalFolders()
    {
        using TempFolder folder = new();
        FixturePackage.Write(folder.Combine("a"), "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(folder.Combine("b"), "Fixture.1.0.0.nupkg", FixturePackage.Standard());

        (int exitCode, string output, string error) = Run(folder.Combine("a"), folder.Combine("b"));

        Assert.AreEqual(0, exitCode, error);
        Assert.AreEqual("compare-packages: 1 package identical" + Environment.NewLine, output);
    }

    [TestMethod]
    public void TheCommand_ExitsWithOneAndNamesTheDifferingEntry()
    {
        using TempFolder folder = new();
        FixturePackage.Write(folder.Combine("a"), "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(folder.Combine("b"), "Fixture.1.0.0.nupkg", FixturePackage.Standard().Select(e => e.Name == Dll ? e with { Content = [9] } : e));

        (int exitCode, string output, _) = Run(folder.Combine("a"), folder.Combine("b"));

        Assert.AreEqual(1, exitCode);
        Assert.Contains("Fixture.1.0.0.nupkg: " + Dll + ": content differs (SHA-256 ", output);
        Assert.Contains("compare-packages: 1 difference in 1 compared package", output);
    }

    [TestMethod]
    public void TheCommand_ComparesTwoPackageFiles()
    {
        using TempFolder folder = new();
        FixturePackage.Write(folder.Combine("a"), "Fixture.1.0.0.nupkg", FixturePackage.Standard());
        FixturePackage.Write(folder.Combine("b"), "Fixture.1.0.0.nupkg", FixturePackage.Standard());

        (int exitCode, _, string error) = Run(folder.Combine("a", "Fixture.1.0.0.nupkg"), folder.Combine("b", "Fixture.1.0.0.nupkg"));

        Assert.AreEqual(0, exitCode, error);
    }

    [TestMethod]
    public void TheCommand_RejectsWrongUsageAndFoldersWithoutPackages()
    {
        using TempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("a"));
        Directory.CreateDirectory(folder.Combine("b"));

        Assert.AreEqual(2, Run(folder.Combine("a")).ExitCode, "one argument");
        Assert.AreEqual(2, Run("--frobnicate").ExitCode, "unknown option");
        Assert.AreEqual(2, Run(folder.Combine("a"), folder.Combine("missing")).ExitCode, "folder not found");
        (int exitCode, _, string error) = Run(folder.Combine("a"), folder.Combine("b"));
        Assert.AreEqual(2, exitCode, "no packages to compare");
        Assert.Contains("no .nupkg or .snupkg files", error);
    }

    private static (int ExitCode, string Output, string Error) Run(params string[] arguments)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new ComparePackagesCommand().Run(arguments, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }

    /// <summary>Writes fixture packages: zip files with the entries of a NuGet package and a chosen core-properties name.</summary>
    private static class FixturePackage
    {
        public static IEnumerable<Entry> Standard(string corePropertiesName = "nuget", string corePropertiesId = "RCORE0001", string manifestId = "RMANIFEST1", string corePropertiesContent = "<coreProperties>fixture</coreProperties>")
        {
            string rels = "<?xml version=\"1.0\" encoding=\"utf-8\"?>"
                + "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">"
                + $"<Relationship Type=\"http://schemas.microsoft.com/packaging/2010/07/manifest\" Target=\"/Fixture.nuspec\" Id=\"{manifestId}\" />"
                + $"<Relationship Type=\"http://schemas.openxmlformats.org/package/2006/relationships/metadata/core-properties\" Target=\"/package/services/metadata/core-properties/{corePropertiesName}.psmdcp\" Id=\"{corePropertiesId}\" />"
                + "</Relationships>";
            return
            [
                new Entry("_rels/.rels", Encoding.UTF8.GetBytes(rels)),
                new Entry("Fixture.nuspec", "<package />"u8.ToArray()),
                new Entry(Dll, [0x4D, 0x5A, 0x90, 0x00]),
                new Entry("[Content_Types].xml", "<Types />"u8.ToArray()),
                new Entry($"package/services/metadata/core-properties/{corePropertiesName}.psmdcp", Encoding.UTF8.GetBytes(corePropertiesContent)),
            ];
        }

        public static void Write(string folder, string fileName, IEnumerable<Entry> entries, DateTimeOffset? timeStamp = null)
        {
            Directory.CreateDirectory(folder);
            using FileStream stream = File.Create(Path.Combine(folder, fileName));
            using ZipArchive archive = new(stream, ZipArchiveMode.Create);
            foreach (Entry entry in entries)
            {
                ZipArchiveEntry zipEntry = archive.CreateEntry(entry.Name, CompressionLevel.Optimal);
                zipEntry.LastWriteTime = timeStamp ?? new DateTimeOffset(2026, 1, 2, 3, 4, 6, TimeSpan.Zero);
                using Stream content = zipEntry.Open();
                content.Write(entry.Content);
            }
        }

        public sealed record Entry(string Name, byte[] Content);
    }
}
