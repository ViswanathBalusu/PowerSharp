// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Packaging;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.06 (FR-PLT-048, TR-PLT-003): <c>powersharp-eng verify-packages</c> checks every package of a pack run against the
/// layout of its kind in eng/package-layouts.json. The fixture packages are zip files written by <see cref="PackageFixture"/>,
/// each damaged in one way that must give exactly one finding; the packs of fixture projects in
/// <see cref="PackageVerifierPackTests"/> show that what the real build produces passes.
/// </summary>
[TestClass]
public sealed class PackageVerifierTests
{
    private static readonly string[] s_kindNames = ["library", "analyzer", "tool", "native", "meta"];
    private static readonly string[] s_commonFiles = ["README.md", "package-icon.png", "LICENSE", "THIRD-PARTY-NOTICES.md", "_manifest/spdx_2.2/manifest.spdx.json", "_manifest/spdx_2.2/manifest.spdx.json.sha256"];

    // --- Packages that are correct -------------------------------------------------------------------------------------

    [TestMethod]
    public void CorrectPackagesOfEveryKind_HaveNoFindings()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        PackageFixture.Native().WriteTo(folder.Path);
        PackageFixture.Analyzer().WriteTo(folder.Path);
        PackageFixture.Tool().WriteTo(folder.Path);
        PackageFixture.Tool("PowerSharp.Mcp.Tool", "powersharp-mcp").WriteTo(folder.Path);
        PackageFixture.Meta().WriteTo(folder.Path);

        PackageVerification result = Verify(folder.Path);

        Assert.AreEqual(6, result.PackagesVerified);
        Assert.IsTrue(result.Passed, string.Join(Environment.NewLine, result.Findings));
    }

    [TestMethod]
    public void ARepositoryToolThatIsNeverPublished_IsSkippedAndNotCounted()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        PackageFixture.Tool("PowerSharp.SpecTool", "powersharp-spec").Without("README.md").WriteTo(folder.Path);

        PackageVerification result = Verify(folder.Path);

        Assert.IsTrue(result.Passed, string.Join(Environment.NewLine, result.Findings));
        Assert.AreEqual(1, result.PackagesVerified);
        Assert.AreEqual("PowerSharp.SpecTool.0.1.0-dev.nupkg", Assert.ContainsSingle(result.Skipped));
    }

    [TestMethod]
    public void EntriesWithPercentEncodedNames_AreMatchedByTheirPlainName()
    {
        using TempFolder folder = new();
        string nupkg = PackageFixture.Library().WriteTo(folder.Path);
        using (ZipArchive archive = ZipFile.Open(nupkg, ZipArchiveMode.Update))
        {
            ZipArchiveEntry plain = archive.GetEntry("lib/net10.0/PowerSharp.Primitives.xml")!;
            plain.Delete();
            archive.CreateEntry("lib/net10.0/PowerSharp.Primitives%2Exml").Open().Dispose();
        }

        PackageVerification result = Verify(folder.Path);

        Assert.IsTrue(result.Passed, string.Join(Environment.NewLine, result.Findings));
    }

    // --- Each defect of TR-PLT-003 yields exactly one finding --------------------------------------------------------------

    [TestMethod]
    public void AMissingReadme_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without("README.md").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
        Assert.Contains("'README.md'", finding.Message);
        Assert.AreEqual("PowerSharp.Primitives.0.1.0-dev.nupkg", finding.Package);
    }

    [TestMethod]
    public void AMissingIcon_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without("package-icon.png").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
        Assert.Contains("'package-icon.png'", finding.Message);
    }

    [TestMethod]
    public void AMissingLicenseExpression_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithLicenseElement(null).WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.License, finding.Kind);
        Assert.Contains("MIT", finding.Message);
        Assert.Contains("found none", finding.Message);
    }

    [TestMethod]
    public void AMissingSymbolPackage_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithoutSymbols().WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Symbols, finding.Kind);
        Assert.Contains("PowerSharp.Primitives.0.1.0-dev.snupkg", finding.Message);
    }

    [TestMethod]
    public void AnUnexpectedFile_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Add("lib/netstandard2.0/PowerSharp.Primitives.dll").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.UnexpectedFile, finding.Kind);
        Assert.Contains("'lib/netstandard2.0/PowerSharp.Primitives.dll'", finding.Message);
        Assert.Contains("kind 'library'", finding.Message);
    }

    [TestMethod]
    public void ANonAllowedDependency_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithDependency("Newtonsoft.Json", "[13.0.3, )").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Dependency, finding.Kind);
        Assert.Contains("Newtonsoft.Json [13.0.3, )", finding.Message);
        Assert.Contains("not in the allow-list", finding.Message);
    }

    // --- More defects, each exactly one finding ------------------------------------------------------------------------

    [TestMethod]
    [DataRow("LICENSE")]
    [DataRow("THIRD-PARTY-NOTICES.md")]
    [DataRow("_manifest/spdx_2.2/manifest.spdx.json")]
    [DataRow("lib/net10.0/PowerSharp.Primitives.dll")]
    [DataRow("lib/net10.0/PowerSharp.Primitives.xml")]
    public void AnyMissingRequiredFileOfALibrary_IsOneFinding(string entry)
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without(entry).WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
        Assert.Contains($"'{entry}'", finding.Message);
    }

    [TestMethod]
    public void ALicenseExpressionOtherThanMit_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithLicenseElement("<license type=\"expression\">Apache-2.0</license>").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.License, finding.Kind);
        Assert.Contains("expression 'Apache-2.0'", finding.Message);
    }

    [TestMethod]
    public void ALicenseFileInsteadOfTheExpression_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithLicenseElement("<license type=\"file\">LICENSE</license>").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.License, finding.Kind);
    }

    [TestMethod]
    public void ANuspecWithoutTheReadmeOrIconElement_IsOneFindingEach()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithReadmeElement(null).WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Graphics").WithIconElement(null).WriteTo(folder.Path);

        PackageFinding[] findings = [.. Verify(folder.Path).Findings];

        Assert.HasCount(2, findings);
        Assert.AreEqual(PackageFindingKind.Metadata, findings[0].Kind);
        Assert.Contains("<icon>", findings[0].Message);
        Assert.Contains("<readme>", findings[1].Message);
    }

    [TestMethod]
    public void ASymbolPackageWithoutThePdb_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithSymbols("lib/net10.0/Other.pdb").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Symbols, finding.Kind);
        Assert.Contains("'lib/net10.0/PowerSharp.Primitives.pdb'", finding.Message);
    }

    [TestMethod]
    public void ASymbolPackageWithoutItsPackage_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        File.Copy(Path.Combine(folder.Path, "PowerSharp.Primitives.0.1.0-dev.snupkg"), Path.Combine(folder.Path, "PowerSharp.Graphics.0.1.0-dev.snupkg"));

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual("PowerSharp.Graphics.0.1.0-dev.snupkg", finding.Package);
        Assert.AreEqual(PackageFindingKind.Symbols, finding.Kind);
    }

    [TestMethod]
    public void ASymbolPackageOfAnAnalyzer_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Analyzer().WithSymbols("analyzers/dotnet/cs/PowerSharp.Generators.pdb").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Symbols, finding.Kind);
        Assert.Contains("kind 'analyzer'", finding.Message);
    }

    [TestMethod]
    public void AnAnalyzerPackedUnderLib_IsRejected_AsItWasForPowerSharpMigrationAnalyzers()
    {
        // The shape that PowerSharp.Migration.Analyzers had before this task: the assembly under lib/netstandard2.0.
        using TempFolder folder = new();
        PackageFixture.Analyzer("PowerSharp.Migration.Analyzers")
            .Without("analyzers/dotnet/cs/PowerSharp.Migration.Analyzers.dll")
            .Add("lib/netstandard2.0/PowerSharp.Migration.Analyzers.dll")
            .WithDevelopmentDependency(false)
            .WriteTo(folder.Path);

        PackageFinding[] findings = [.. Verify(folder.Path).Findings];

        PackageFindingKind[] kinds = [.. findings.Select(static f => f.Kind)];
        CollectionAssert.AreEquivalent(new[] { PackageFindingKind.MissingFile, PackageFindingKind.UnexpectedFile, PackageFindingKind.Metadata }, kinds, string.Join(Environment.NewLine, findings));
        Assert.IsTrue(findings.Any(static f => f.Message.Contains("'analyzers/dotnet/cs/PowerSharp.Migration.Analyzers.dll' is missing", StringComparison.Ordinal)));
        Assert.IsTrue(findings.Any(static f => f.Message.Contains("'lib/netstandard2.0/PowerSharp.Migration.Analyzers.dll'", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void AnAnalyzerThatIsNotADevelopmentDependency_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Analyzer().WithDevelopmentDependency(false).WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Metadata, finding.Kind);
        Assert.Contains("development dependency", finding.Message);
    }

    [TestMethod]
    public void AnAnalyzerWithAdditionalAssembliesAndResources_StaysInItsLayout()
    {
        using TempFolder folder = new();
        PackageFixture.Analyzer().Add("analyzers/dotnet/cs/de/PowerSharp.Generators.resources.dll").Add("analyzers/dotnet/cs/Helper.dll").WriteTo(folder.Path);

        Assert.IsTrue(Verify(folder.Path).Passed);
    }

    [TestMethod]
    public void AToolWithAnotherCommandName_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Tool(command: "powersharp-cli").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Tool, finding.Kind);
        Assert.Contains("'powersharp'", finding.Message);
        Assert.Contains("'powersharp-cli'", finding.Message);
    }

    [TestMethod]
    public void AToolWhoseEntryPointIsMissing_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Tool().Without("tools/net10.0/any/PowerSharp.Cli.dll").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Tool, finding.Kind);
        Assert.Contains("PowerSharp.Cli.dll", finding.Message);
    }

    [TestMethod]
    public void AToolWithoutItsSettingsFile_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Tool().Without("tools/net10.0/any/DotnetToolSettings.xml").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.MissingFile, finding.Kind);
    }

    [TestMethod]
    public void AToolWithALibraryAssemblyOrWithoutThePackageType_IsRejected()
    {
        using TempFolder folder = new();
        PackageFixture.Tool().Add("lib/net10.0/PowerSharp.Cli.dll").WriteTo(folder.Path);
        PackageFixture.Tool("PowerSharp.Mcp.Tool", "powersharp-mcp").WriteTo(folder.Path);
        string untyped = Path.Combine(folder.Path, "untyped");
        PackageFixture.Library("PowerSharp.Imaging").WithPackageType("DotnetTool").WriteTo(untyped);

        PackageFinding unexpected = Assert.ContainsSingle(Verify(folder.Path).Findings);
        PackageFinding foreignType = Assert.ContainsSingle(Verify(untyped).Findings);

        Assert.AreEqual(PackageFindingKind.UnexpectedFile, unexpected.Kind);
        Assert.AreEqual(PackageFindingKind.Metadata, foreignType.Kind);
        Assert.Contains("DotnetTool", foreignType.Message);
    }

    [TestMethod]
    public void AMetaPackageWithAnAssembly_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Meta().Add("lib/net10.0/PowerSharp.All.dll").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.UnexpectedFile, finding.Kind);
        Assert.Contains("kind 'meta'", finding.Message);
    }

    [TestMethod]
    public void TheNativePackage_AllowsNativeAssetsAndTargetsAndRejectsOtherFolders()
    {
        using TempFolder folder = new();
        PackageFixture.Native().Add("runtimes/osx-arm64/native/libpowersharp_native.dylib").Add("buildTransitive/net10.0/PowerSharp.Rendering.Native.props").WriteTo(folder.Path);
        string bad = Path.Combine(folder.Path, "bad");
        PackageFixture.Native().Add("native/libpowersharp_native.so").Add("runtimes/linux-x64/libpowersharp_native.so").WriteTo(bad);

        Assert.IsTrue(Verify(folder.Path).Passed, string.Join(Environment.NewLine, Verify(folder.Path).Findings));
        PackageFinding[] findings = [.. Verify(bad).Findings];
        Assert.HasCount(2, findings);
        Assert.IsTrue(findings.All(static f => f.Kind == PackageFindingKind.UnexpectedFile));
    }

    /// <summary>T26.16.02, FR-NAT-214: the notices are always in the package, and the SBOM when there are libraries.</summary>
    [TestMethod]
    [DataRow(true, new[] { "THIRD-PARTY-NOTICES.txt", "native.spdx.json" })]
    [DataRow(false, new[] { "THIRD-PARTY-NOTICES.txt" })]
    public void TheNativePackage_NeedsTheNoticesAndTheSbomOfItsLibraries(bool hasLibrary, string[] missing)
    {
        using TempFolder folder = new();
        PackageFixture package = PackageFixture.Library("PowerSharp.Rendering.Native").Add("buildTransitive/PowerSharp.Rendering.Native.targets");
        if (hasLibrary)
        {
            package.Add("runtimes/linux-x64/native/libpowersharp_render.so");
        }

        package.WriteTo(folder.Path);

        PackageFinding[] findings = [.. Verify(folder.Path).Findings];

        Assert.HasCount(missing.Length, findings);
        foreach (string file in missing)
        {
            Assert.IsTrue(findings.Any(finding => finding.Kind == PackageFindingKind.MissingFile && finding.Message.Contains(file, StringComparison.Ordinal)), file);
        }
    }

    [TestMethod]
    public void ADependencyOnAnotherPowerSharpPackage_NeedsNoAllowListEntry()
    {
        using TempFolder folder = new();
        PackageFixture.Library("PowerSharp.Graphics").WithDependency("PowerSharp.Primitives", "[0.1.0-dev, )").WriteTo(folder.Path);
        PackageFixture.Library().WriteTo(folder.Path);

        Assert.IsTrue(Verify(folder.Path).Passed);
    }

    [TestMethod]
    public void ADependencyOnAPowerSharpPackageThatIsNeverPublished_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithDependency("PowerSharp.SpecTool", "[0.1.0-dev, )").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Dependency, finding.Kind);
        Assert.Contains("PowerSharp.SpecTool", finding.Message);
    }

    [TestMethod]
    public void AScopedDependency_IsAllowedInItsPackageAndRejectedInAnother()
    {
        using TempFolder folder = new();
        PackageFixture.Library("PowerSharp.Ai.Tokenizers").WithDependency("Microsoft.ML.Tokenizers", "[2.0.0, )").WithDependency("System.IO.Hashing", "[10.0.0, )").WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Imaging").WithDependency("Microsoft.ML.Tokenizers", "[2.0.0, )").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual("PowerSharp.Imaging.0.1.0-dev.nupkg", finding.Package);
        Assert.AreEqual(PackageFindingKind.Dependency, finding.Kind);
        Assert.Contains("allowed only in PowerSharp.Ai.Tokenizers", finding.Message);
    }

    [TestMethod]
    public void ATransitivelyPinnedDependency_IsAllowedInThePackagesThatReachTheAllowedPackage()
    {
        // With central transitive pinning NuGet writes the packages that the PowerSharp dependencies bring in into the nuspec too,
        // so PowerSharp.Conversion lists System.Formats.Cbor, which only PowerSharp.Provenance may use directly.
        using TempFolder folder = new();
        PackageFixture.Library("PowerSharp.Provenance").WithDependency("System.Formats.Cbor", "[11.0.1, )").WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Conversion").WithDependency("PowerSharp.Provenance", "[0.1.0-dev, )").WithDependency("System.Formats.Cbor", "[11.0.1, )").WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Agents").WithDependency("PowerSharp.Conversion", "[0.1.0-dev, )").WithDependency("System.Formats.Cbor", "[11.0.1, )").WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Imaging").WithDependency("System.Formats.Cbor", "[11.0.1, )").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual("PowerSharp.Imaging.0.1.0-dev.nupkg", finding.Package);
        Assert.Contains("System.Formats.Cbor [11.0.1, )", finding.Message);
        Assert.Contains("allowed only in PowerSharp.Provenance", finding.Message);
    }

    [TestMethod]
    public void ABuildTimePackageAsADependency_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WithDependency("Microsoft.CodeAnalysis.CSharp", "[5.0.0, )").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Dependency, finding.Kind);
        Assert.Contains("build-time package", finding.Message);
    }

    [TestMethod]
    public void ASharedFrameworkReference_IsAllowedOnlyWhereTheAllowListSaysSo()
    {
        using TempFolder folder = new();
        PackageFixture.Library("PowerSharp.Mcp").WithFrameworkReference("Microsoft.AspNetCore.App").WriteTo(folder.Path);
        PackageFixture.Library().WithFrameworkReference("Microsoft.AspNetCore.App").WriteTo(folder.Path);
        PackageFixture.Library("PowerSharp.Imaging").WithFrameworkReference("Microsoft.WindowsDesktop.App").WriteTo(folder.Path);

        PackageFinding[] findings = [.. Verify(folder.Path).Findings];

        Assert.HasCount(2, findings);
        Assert.AreEqual(("PowerSharp.Imaging.0.1.0-dev.nupkg", PackageFindingKind.Framework), (findings[0].Package, findings[0].Kind));
        Assert.Contains("not in the allow-list", findings[0].Message);
        Assert.AreEqual(("PowerSharp.Primitives.0.1.0-dev.nupkg", PackageFindingKind.Framework), (findings[1].Package, findings[1].Kind));
        Assert.Contains("allowed only in", findings[1].Message);
    }

    [TestMethod]
    public void AnUnknownPackageId_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library("PowerSharp.Unlisted").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.UnknownPackage, finding.Kind);
        Assert.Contains("package-layouts.json", finding.Message);
    }

    [TestMethod]
    public void AFileNameThatDoesNotMatchTheNuspec_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        File.Move(Path.Combine(folder.Path, "PowerSharp.Primitives.0.1.0-dev.nupkg"), Path.Combine(folder.Path, "PowerSharp.Primitives.9.9.9.nupkg"));
        File.Move(Path.Combine(folder.Path, "PowerSharp.Primitives.0.1.0-dev.snupkg"), Path.Combine(folder.Path, "PowerSharp.Primitives.9.9.9.snupkg"));

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.PackageName, finding.Kind);
        Assert.Contains("PowerSharp.Primitives.0.1.0-dev.nupkg", finding.Message);
    }

    [TestMethod]
    public void APackageThatIsNotAZipFile_IsOneFinding()
    {
        using TempFolder folder = new();
        folder.Write("Broken.1.0.0.nupkg", "this is not a zip file");

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual("Broken.1.0.0.nupkg", finding.Package);
        Assert.Contains("not a readable package", finding.Message);
    }

    [TestMethod]
    public void APackageWithoutANuspec_IsOneFinding()
    {
        using TempFolder folder = new();
        PackageFixture.WriteZip(folder.Combine("NoSpec.1.0.0.nupkg"), new Dictionary<string, byte[]> { ["README.md"] = [1] });

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual(PackageFindingKind.Metadata, finding.Kind);
        Assert.Contains("exactly one .nuspec", finding.Message);
    }

    [TestMethod]
    public void EveryFinding_NamesItsPackageAndPrintsAsOneLine()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without("README.md").WriteTo(folder.Path);

        PackageFinding finding = Assert.ContainsSingle(Verify(folder.Path).Findings);

        Assert.AreEqual("PowerSharp.Primitives.0.1.0-dev.nupkg: missing-file: required file 'README.md' is missing (layout of kind 'library')", finding.ToString());
    }

    // --- The layouts file ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheRealLayouts_LoadAndNameTheKindsOfSpec02()
    {
        PackageLayouts layouts = RealLayouts();

        CollectionAssert.AreEquivalent(s_kindNames, layouts.Kinds.Keys.ToArray());
        Assert.AreEqual("MIT", layouts.License);
        CollectionAssert.AreEquivalent(s_commonFiles, layouts.CommonRequired.ToArray());
        Assert.AreEqual("library", layouts.Find("PowerSharp.Text")!.Kind.Name);
        Assert.AreEqual("analyzer", layouts.Find("powersharp.generators")!.Kind.Name, "IDs are case-insensitive");
        Assert.AreEqual("meta", layouts.Find("PowerSharp.All")!.Kind.Name);
        Assert.AreEqual("native", layouts.Find("PowerSharp.Rendering.Native")!.Kind.Name);
        Assert.IsTrue(layouts.IsUnpublished("PowerSharp.SpecTool"));
    }

    [TestMethod]
    public void TheRealLayouts_CoverEveryPackableProjectOfDirectoryBuildProps()
    {
        string props = File.ReadAllText(RepoPaths.Combine("Directory.Build.props"));
        Match list = Regex.Match(props, "<PowerSharpPackableProjects>(?<list>[^<]*)</PowerSharpPackableProjects>");
        Assert.IsTrue(list.Success, "PowerSharpPackableProjects in Directory.Build.props");
        string[] packable = [.. list.Groups["list"].Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Order(StringComparer.OrdinalIgnoreCase)];
        PackageLayouts layouts = RealLayouts();

        string[] covered = [.. layouts.PackageIds.Concat(layouts.UnpublishedIds).Order(StringComparer.OrdinalIgnoreCase)];

        CollectionAssert.AreEqual(packable, covered, "eng/package-layouts.json lists every project of PowerSharpPackableProjects, as a package of a kind or as unpublished");
    }

    [TestMethod]
    public void TheToolCommandsOfTheRealLayouts_AreTheOnesOfTheToolProjects()
    {
        PackageLayouts layouts = RealLayouts();

        foreach (string id in layouts.PackageIds.Where(id => layouts.Find(id)!.Kind.PackageType == "DotnetTool"))
        {
            string project = RepoPaths.Combine("src", id, id + ".csproj");
            XElement command = XDocument.Load(project).Descendants("ToolCommandName").Single();
            Assert.AreEqual(layouts.Find(id)!.Command, command.Value, id);
        }

        Assert.AreEqual("powersharp", layouts.Find("PowerSharp.Cli")!.Command);
        Assert.AreEqual("powersharp-mcp", layouts.Find("PowerSharp.Mcp.Tool")!.Command);
    }

    [TestMethod]
    public void TheSymbolRequirementOfEachKind_FollowsSpec02()
    {
        PackageLayouts layouts = RealLayouts();

        Assert.AreEqual(SymbolRequirement.Required, layouts.Kinds["library"].Symbols);
        Assert.AreEqual(SymbolRequirement.Required, layouts.Kinds["native"].Symbols);
        Assert.AreEqual(SymbolRequirement.None, layouts.Kinds["analyzer"].Symbols);
        Assert.AreEqual(SymbolRequirement.None, layouts.Kinds["meta"].Symbols);
        Assert.AreEqual(SymbolRequirement.Optional, layouts.Kinds["tool"].Symbols);
    }

    [TestMethod]
    [DataRow("{ \"version\": 2 }", "\"version\" must be the number 1")]
    [DataRow("[]", "the top-level value must be an object")]
    [DataRow("{ not json", "not valid JSON")]
    public void ALayoutsFileThatIsNotValid_IsRejectedWithAMessage(string json, string message)
    {
        PackageLayoutException exception = Assert.ThrowsExactly<PackageLayoutException>(() => PackageLayouts.Parse(json, "layouts.json"));

        Assert.Contains(message, exception.Message);
        Assert.Contains("layouts.json", exception.Message);
    }

    [TestMethod]
    public void RulesOfTheLayoutsFile_AreEnforced()
    {
        const string Layouts = """
            {
              "version": 1,
              "license": "MIT",
              "common": { "required": ["README.md", "lib/*.dll"], "allowed": [], "extra": 1 },
              "kinds": {
                "library": { "summary": "x", "symbols": "sometimes", "required": [], "allowed": [] },
                "tool": { "summary": "x", "symbols": "none", "packageType": "DotnetTool", "required": [], "allowed": [] },
                "meta": { "summary": "x", "symbols": "none", "required": [], "allowed": [] },
                "native": { "summary": "x", "symbols": "required", "required": [], "allowed": [] }
              },
              "packages": {
                "A": { "kind": "oops" },
                "B": { "kind": "tool" },
                "C": { "kind": "meta", "command": "c" },
                "D": { "kind": "meta" },
                "d": { "kind": "meta" }
              },
              "unpublished": ["D", "E", "E"]
            }
            """;

        PackageLayoutException exception = Assert.ThrowsExactly<PackageLayoutException>(() => PackageLayouts.Parse(Layouts, "layouts.json"));

        string[] expected =
        [
            "common: unknown property \"extra\"",
            "\"required\" item 'lib/*.dll' must name one file, without wildcards",
            "\"symbols\" must be \"required\", \"optional\" or \"none\", not \"sometimes\"",
            "kinds.native: \"symbolFiles\" must list the files of the symbol package",
            "packages.A: kind 'oops' is not one of the kinds",
            "packages.B: a tool package needs \"command\"",
            "packages.C: \"command\" is only for tool packages",
            "duplicate package ID 'd'",
            "unpublished: 'D' is also listed in \"packages\"",
            "unpublished: 'E' is listed twice",
        ];
        foreach (string message in expected)
        {
            Assert.Contains(message, exception.Message);
        }
    }

    [TestMethod]
    public void Patterns_MatchTheIdAndWildcardsOnly()
    {
        Regex pattern = PackageLayouts.CompilePattern("lib/net10.0/{id}.dll", "PowerSharp.Text");
        Regex single = PackageLayouts.CompilePattern("runtimes/*/native/*", "X");
        Regex deep = PackageLayouts.CompilePattern("tools/net10.0/any/**", "X");

        Assert.IsTrue(pattern.IsMatch("lib/net10.0/PowerSharp.Text.dll"));
        Assert.IsFalse(pattern.IsMatch("lib/net10.0/PowerSharp.TextXdll"), "the dot is a dot");
        Assert.IsFalse(pattern.IsMatch("xlib/net10.0/PowerSharp.Text.dll"));
        Assert.IsFalse(pattern.IsMatch("lib/net10.0/powersharp.text.dll"), "entry names are compared as written");
        Assert.IsTrue(single.IsMatch("runtimes/linux-x64/native/libx.so"));
        Assert.IsFalse(single.IsMatch("runtimes/linux-x64/native/sub/libx.so"), "a single star does not cross a folder");
        Assert.IsTrue(deep.IsMatch("tools/net10.0/any/de/x.resources.dll"));
        Assert.IsFalse(deep.IsMatch("tools/net10.0/x.dll"));
    }

    // --- The command ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void TheCommand_ExitsWithZeroAndCountsTheVerifiedPackages()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        PackageFixture.Analyzer().WriteTo(folder.Path);

        (int exitCode, string output, string error) = RunCommand(folder.Path);

        Assert.AreEqual(0, exitCode, error);
        Assert.AreEqual("verify-packages: 2 packages verified, no findings" + Environment.NewLine, output);
    }

    [TestMethod]
    public void TheCommand_ExitsWithOneAndPrintsOneLinePerFinding()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without("README.md").WithoutSymbols().WriteTo(folder.Path);

        (int exitCode, string output, _) = RunCommand(folder.Path);

        Assert.AreEqual(1, exitCode);
        Assert.Contains("PowerSharp.Primitives.0.1.0-dev.nupkg: missing-file: required file 'README.md' is missing", output);
        Assert.Contains("PowerSharp.Primitives.0.1.0-dev.nupkg: symbols: no symbol package PowerSharp.Primitives.0.1.0-dev.snupkg", output);
        Assert.Contains("verify-packages: 2 findings in 1 verified package", output);
    }

    [TestMethod]
    public void TheCommand_NamesTheSkippedRepositoryTool()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        PackageFixture.Tool("PowerSharp.SpecTool", "powersharp-spec").WriteTo(folder.Path);

        (int exitCode, string output, _) = RunCommand(folder.Path);

        Assert.AreEqual(0, exitCode);
        Assert.Contains("note: PowerSharp.SpecTool.0.1.0-dev.nupkg is a repository tool that is never published, not verified", output);
    }

    [TestMethod]
    public void TheCommand_RejectsWrongUsageAndFoldersWithoutPackages()
    {
        using TempFolder folder = new();
        Directory.CreateDirectory(folder.Combine("empty"));

        Assert.AreEqual(2, RunCommand("--frobnicate").ExitCode, "unknown option");
        Assert.AreEqual(2, RunCommand(folder.Combine("a"), folder.Combine("b")).ExitCode, "two folders");
        Assert.AreEqual(2, RunCommand(folder.Combine("missing")).ExitCode, "folder not found");
        Assert.AreEqual(2, RunCommand(folder.Combine("empty")).ExitCode, "no packages to verify");
        using (StringWriter output = new())
        using (StringWriter missingValue = new())
        {
            Assert.AreEqual(2, new VerifyPackagesCommand().Run(["--layouts"], output, missingValue), "option without a value");
            Assert.Contains("--layouts needs a value", missingValue.ToString());
        }

        (int exitCode, _, string error) = RunCommand(folder.Combine("empty"));
        Assert.AreEqual(2, exitCode);
        Assert.Contains("no packages to verify", error);
    }

    [TestMethod]
    public void TheCommand_ReportsAnInvalidLayoutsFileAsAUsageError()
    {
        using TempFolder folder = new();
        PackageFixture.Library().WriteTo(folder.Path);
        string layouts = folder.Write("bad-layouts.json", "{ \"version\": 3 }");

        (int exitCode, _, string error) = RunCommand(folder.Path, "--layouts", layouts);

        Assert.AreEqual(2, exitCode);
        Assert.Contains("bad-layouts.json", error);
        Assert.AreEqual(2, RunCommand(folder.Path, "--layouts", folder.Combine("nope.json")).ExitCode);
    }

    [TestMethod]
    public void TheCommand_HelpDescribesTheUsage()
    {
        (int exitCode, string output, _) = RunCommand("--help");

        Assert.AreEqual(0, exitCode);
        Assert.Contains("usage: powersharp-eng verify-packages", output);
    }

    [TestMethod]
    public void TheCommand_IsRegisteredWithTheDispatcher()
    {
        using TempFolder folder = new();
        PackageFixture.Library().Without("package-icon.png").WriteTo(folder.Path);
        using StringWriter output = new();
        using StringWriter error = new();

        int exitCode = CommandDispatcher.CreateDefault().Run(["verify-packages", folder.Path], output, error);

        Assert.AreEqual(1, exitCode, error.ToString());
        Assert.Contains("'package-icon.png' is missing", output.ToString());
    }

    private static PackageLayouts RealLayouts()
    {
        return PackageLayouts.Load(RepoPaths.Combine("eng", "package-layouts.json"));
    }

    private static PackageVerification Verify(string folder)
    {
        return new PackageVerifier(RealLayouts(), AllowListFactory.Real()).VerifyFolder(folder);
    }

    private static (int ExitCode, string Output, string Error) RunCommand(params string[] arguments)
    {
        // The command finds eng/package-layouts.json and eng/dependency-allowlist.json from the working directory (the
        // repository root in CI); the tests pass them, so they do not depend on where the test host runs.
        string[] withFiles =
        [
            .. arguments,
            .. arguments.Contains("--layouts") ? [] : new[] { "--layouts", RepoPaths.Combine("eng", "package-layouts.json") },
            .. arguments.Contains("--allowlist") ? [] : new[] { "--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json") },
        ];
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new VerifyPackagesCommand().Run(withFiles, output, error);
        return (exitCode, output.ToString(), error.ToString());
    }
}
