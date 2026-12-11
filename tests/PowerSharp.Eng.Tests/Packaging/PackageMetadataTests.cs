// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using System.IO.Compression;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.01 (FR-PLT-042, FR-PLT-040): packable projects import eng/Packaging.props for the shared package metadata,
/// pack README.md, the icon, LICENSE and THIRD-PARTY-NOTICES.md at the package root, and fail before the nuspec is
/// generated when a required property is empty (PSPACK001) or a required file is missing (PSPACK002). The projects
/// are created in a synthetic copy of the build infrastructure, so the real files of eng/ are exercised without
/// adding projects to the real tree; the real packages are checked against the same target at the end.
/// </summary>
[TestClass]
public sealed class PackageMetadataTests
{
    // A packable project of kind analyzer (netstandard2.0, no analyzer references of its own), so that a real pack needs
    // nothing but the SDK and the package cache.
    private const string PackageName = "PowerSharp.Generators";
    private const string DescriptionText = "A fixture package for the packaging tests.";
    private const string TagsText = "powersharp;fixture";
    private const string CheckTarget = "-t:PowerSharpCheckPackageMetadata";

    private static readonly string[] s_rootFiles = ["README.md", "package-icon.png", "LICENSE", "THIRD-PARTY-NOTICES.md"];

    [TestMethod]
    public void Pack_WithoutDescription_FailsWithPspack001AndWritesNoPackage()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(description: null);

        ProcessResult result = Pack(project, repository.PackageFolder);

        Assert.AreNotEqual(0, result.ExitCode, "a package without a Description must not be packed" + Environment.NewLine + result.AllOutput);
        Assert.Contains("error PSPACK001: " + PackageName + ": missing Description (spec 02 section 7, FR-PLT-042).", result.AllOutput);
        Assert.IsEmpty(PackagesIn(repository.PackageFolder), "the check runs before GenerateNuspec, so no package exists");
    }

    [TestMethod]
    public void Pack_WithCompleteMetadata_ProducesThePackageOfFrPlt042()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        ProcessResult result = Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.DoesNotContain("PSPACK", result.AllOutput);
        string[] packages = PackagesIn(repository.PackageFolder);
        Assert.HasCount(1, packages, string.Join(", ", packages));
        using ZipArchive archive = ZipFile.OpenRead(packages[0]);

        foreach (string name in s_rootFiles)
        {
            Assert.IsNotNull(archive.GetEntry(name), name + " is packed at the package root");
        }

        CollectionAssert.AreEqual(File.ReadAllBytes(RepoPaths.Combine("eng", "package-icon.png")), ReadEntry(archive, "package-icon.png"));
        CollectionAssert.AreEqual(File.ReadAllBytes(RepoPaths.Combine("LICENSE")), ReadEntry(archive, "LICENSE"));
        CollectionAssert.AreEqual(File.ReadAllBytes(RepoPaths.Combine("THIRD-PARTY-NOTICES.md")), ReadEntry(archive, "THIRD-PARTY-NOTICES.md"));
        Assert.AreEqual("# " + PackageName, System.Text.Encoding.UTF8.GetString(ReadEntry(archive, "README.md")).Split('\n')[0].TrimEnd());

        XElement metadata = ReadNuspec(archive);
        Assert.AreEqual(PackageName, Value(metadata, "id"));
        Assert.AreEqual("PowerSharp contributors", Value(metadata, "authors"));
        Assert.AreEqual(DescriptionText, Value(metadata, "description"));
        Assert.AreEqual(TagsText.Replace(';', ' '), Value(metadata, "tags"));
        Assert.AreEqual("README.md", Value(metadata, "readme"));
        Assert.AreEqual("package-icon.png", Value(metadata, "icon"));
        Assert.AreEqual("Copyright (c) 2026 PowerSharp contributors", Value(metadata, "copyright"));
        Assert.AreNotEqual("true", metadata.Elements().FirstOrDefault(e => e.Name.LocalName == "requireLicenseAcceptance")?.Value, "no license acceptance is required (NuGet leaves the element out when it is false)");
        XElement license = Element(metadata, "license");
        Assert.AreEqual("expression", license.Attribute("type")?.Value);
        Assert.AreEqual("MIT", license.Value);
        string projectUrl = Value(metadata, "projectUrl");
        Assert.StartsWith("https://", projectUrl);
        Assert.AreEqual("git", Element(metadata, "repository").Attribute("type")?.Value);
        Assert.AreEqual(projectUrl, Element(metadata, "repository").Attribute("url")?.Value, "the project URL and the repository URL are the one the build configures");
    }

    [TestMethod]
    public void TheCommittedIcon_IsA128By128Png()
    {
        byte[] icon = File.ReadAllBytes(RepoPaths.Combine("eng", "package-icon.png"));

        byte[] signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        CollectionAssert.AreEqual(signature, icon[..8], "PNG signature");
        Assert.AreEqual(128, ReadBigEndian(icon, 16), "width");
        Assert.AreEqual(128, ReadBigEndian(icon, 20), "height");
        Assert.IsLessThan(64 * 1024, icon.Length, "the icon stays small (NuGet allows 1 MB)");
    }

    [TestMethod]
    public void PackableProject_ImportsTheSharedPackagingProps()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        Dictionary<string, string> p = MSBuildRunner.GetProperties(
            project,
            ["IsPackable", "Authors", "Copyright", "PackageProjectUrl", "RepositoryUrl", "RepositoryType", "PackageLicenseExpression", "PackageRequireLicenseAcceptance", "PackageIcon", "PackageReadmeFile", "Description", "PackageTags"]);

        Assert.AreEqual("true", p["IsPackable"]);
        Assert.AreEqual("PowerSharp contributors", p["Authors"]);
        Assert.AreEqual("Copyright (c) 2026 PowerSharp contributors", p["Copyright"]);
        Assert.AreEqual("MIT", p["PackageLicenseExpression"]);
        Assert.AreEqual("false", p["PackageRequireLicenseAcceptance"]);
        Assert.AreEqual("package-icon.png", p["PackageIcon"]);
        Assert.AreEqual("README.md", p["PackageReadmeFile"]);
        Assert.AreEqual("git", p["RepositoryType"]);
        Assert.AreNotEqual(string.Empty, p["PackageProjectUrl"]);
        Assert.AreEqual(p["PackageProjectUrl"], p["RepositoryUrl"]);
        Assert.AreEqual(DescriptionText, p["Description"], "each project sets its own Description");
        Assert.AreEqual(TagsText, p["PackageTags"], "and its own PackageTags");
    }

    [TestMethod]
    public void RepositoryUrl_CanBeSetOnTheCommandLine()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["PackageProjectUrl", "RepositoryUrl"], ["-p:PowerSharpRepositoryUrl=https://example.test/owner/powersharp"]);

        Assert.AreEqual("https://example.test/owner/powersharp", p["PackageProjectUrl"]);
        Assert.AreEqual("https://example.test/owner/powersharp", p["RepositoryUrl"]);
    }

    [TestMethod]
    public void NonPackableProject_DoesNotImportThePackagingPropsAndIsNotChecked()
    {
        using var repository = new PackableRepository();
        string project = repository.Repository.AddProject("tests", "PowerSharp.Fixture.Tests");

        Dictionary<string, string> p = MSBuildRunner.GetProperties(project, ["IsPackable", "PackageIcon", "PackageReadmeFile", "PackageLicenseExpression"]);
        ProcessResult check = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreEqual("false", p["IsPackable"]);
        Assert.AreEqual(string.Empty, p["PackageIcon"]);
        Assert.AreEqual(string.Empty, p["PackageReadmeFile"]);
        Assert.AreEqual(string.Empty, p["PackageLicenseExpression"]);
        Assert.AreEqual(0, check.ExitCode, check.AllOutput);
        Assert.DoesNotContain("PSPACK", check.AllOutput);
    }

    [TestMethod]
    public void Check_WithCompleteMetadata_Passes()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        Assert.DoesNotContain("PSPACK", result.AllOutput);
    }

    [TestMethod]
    public void Check_WithoutPackageTags_ReportsPspack001()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(tags: null);

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.Contains("error PSPACK001: " + PackageName + ": missing PackageTags (spec 02 section 7, FR-PLT-042).", result.AllOutput);
        Assert.DoesNotContain("missing Description", result.AllOutput);
    }

    [TestMethod]
    public void Check_WithTheSdkPlaceholderDescription_CountsAsMissing()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(description: "Package Description");

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.Contains("error PSPACK001: " + PackageName + ": missing Description", result.AllOutput);
    }

    [TestMethod]
    [DataRow("PackageProjectUrl")]
    [DataRow("RepositoryUrl")]
    [DataRow("Authors")]
    [DataRow("PackageIcon")]
    [DataRow("PackageReadmeFile")]
    public void Check_WithAnEmptySharedProperty_ReportsPspack001(string property)
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage();

        // A global property wins over the import of eng/Packaging.props, so the property is empty when the target runs.
        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget, "-p:" + property + "="]);

        Assert.AreNotEqual(0, result.ExitCode, "an empty " + property + " must fail");
        Assert.Contains("error PSPACK001: " + PackageName + ": missing " + property, result.AllOutput);
    }

    [TestMethod]
    public void Check_WithAnotherLicenseExpression_ReportsPspack001()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(extraProperties: "<PackageLicenseExpression>Apache-2.0</PackageLicenseExpression>");

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.Contains("error PSPACK001: " + PackageName + ": PackageLicenseExpression must be MIT, not 'Apache-2.0' (ADR-0009, FR-PLT-042).", result.AllOutput);
    }

    [TestMethod]
    public void Check_WithoutTheProjectReadme_ReportsPspack002()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(readme: false);

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.Contains("error PSPACK002: " + PackageName + ": missing file README.md next to the project file (FR-PLT-042).", result.AllOutput);
        Assert.DoesNotContain("PSPACK001", result.AllOutput);
    }

    [TestMethod]
    [DataRow("icon", "missing icon file eng/package-icon.png")]
    [DataRow("license", "missing LICENSE at the repository root")]
    [DataRow("notices", "missing THIRD-PARTY-NOTICES.md at the repository root")]
    public void Check_WithoutARepositoryPackageFile_ReportsPspack002(string missing, string message)
    {
        using var repository = new PackableRepository(icon: missing != "icon", license: missing != "license", notices: missing != "notices");
        string project = repository.AddPackage();

        ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);

        Assert.AreNotEqual(0, result.ExitCode);
        Assert.Contains("error PSPACK002: " + PackageName + ": " + message + " (FR-PLT-042).", result.AllOutput);
    }

    [TestMethod]
    public void Pack_WithoutLicenseFile_FailsWithPspack002()
    {
        using var repository = new PackableRepository(license: false);
        string project = repository.AddPackage();

        ProcessResult result = Pack(project, repository.PackageFolder);

        Assert.AreNotEqual(0, result.ExitCode, result.AllOutput);
        Assert.Contains("error PSPACK002: " + PackageName + ": missing LICENSE at the repository root", result.AllOutput);
        Assert.IsEmpty(PackagesIn(repository.PackageFolder));
    }

    [TestMethod]
    public void RealPackages_HaveDescriptionTagsReadmeAndPassTheMetadataCheck()
    {
        string srcRoot = RepoPaths.Combine("src") + Path.DirectorySeparatorChar;
        string[] projects = [.. RepoProjects.ProjectFiles().Where(p => p.StartsWith(srcRoot, StringComparison.OrdinalIgnoreCase))];
        Assert.IsNotEmpty(projects, "the packages of src/ were not found");

        ConcurrentBag<string> problems = [];
        Parallel.ForEach(projects, new ParallelOptions { MaxDegreeOfParallelism = 4 }, project =>
        {
            string name = Path.GetFileNameWithoutExtension(project);
            ProcessResult result = MSBuildRunner.Run(project, [CheckTarget]);
            if (result.ExitCode != 0)
            {
                problems.Add(name + ": " + string.Join(" | ", result.AllOutput.Split('\n').Where(l => l.Contains("error PSPACK", StringComparison.Ordinal)).Select(l => l.Trim())));
            }

            string readme = Path.Combine(Path.GetDirectoryName(project)!, "README.md");
            if (!File.Exists(readme))
            {
                return;
            }

            string text = File.ReadAllText(readme);
            if (!text.StartsWith("# " + name, StringComparison.Ordinal))
            {
                problems.Add(name + ": README.md does not start with the heading '# " + name + "'");
            }

            if (!text.Contains("dotnet add package", StringComparison.Ordinal) && !text.Contains("dotnet tool install", StringComparison.Ordinal))
            {
                problems.Add(name + ": README.md has no install line (dotnet add package or dotnet tool install)");
            }

            if (!text.Contains("```", StringComparison.Ordinal))
            {
                problems.Add(name + ": README.md has no sample");
            }
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems.Order(StringComparer.Ordinal)));
    }

    private static ProcessResult Pack(string project, string outputFolder)
    {
        return ProcessRunner.Dotnet(["pack", project, "-c", "Release", "-nologo", "-v:minimal", "-nodeReuse:false", "-o", outputFolder], Path.GetDirectoryName(project)!);
    }

    private static string[] PackagesIn(string folder)
    {
        return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.nupkg")] : [];
    }

    private static byte[] ReadEntry(ZipArchive archive, string name)
    {
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new InvalidOperationException(name + " is not in the package");
        using Stream stream = entry.Open();
        using MemoryStream copy = new();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static XElement ReadNuspec(ZipArchive archive)
    {
        ZipArchiveEntry nuspec = archive.Entries.Single(e => e.FullName.EndsWith(".nuspec", StringComparison.Ordinal) && !e.FullName.Contains('/', StringComparison.Ordinal));
        using Stream stream = nuspec.Open();
        var document = XDocument.Load(stream);
        return document.Root!.Elements().Single(e => e.Name.LocalName == "metadata");
    }

    private static XElement Element(XElement metadata, string name)
    {
        return metadata.Elements().Single(e => e.Name.LocalName == name);
    }

    private static string Value(XElement metadata, string name)
    {
        return Element(metadata, name).Value;
    }

    private static int ReadBigEndian(byte[] bytes, int offset)
    {
        return (bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3];
    }

    /// <summary>A synthetic repository with the files a package needs next to its build infrastructure.</summary>
    private sealed class PackableRepository : IDisposable
    {
        private readonly SyntheticRepository _repository = new();

        public PackableRepository(bool icon = true, bool license = true, bool notices = true)
        {
            if (icon)
            {
                File.Copy(RepoPaths.Combine("eng", "package-icon.png"), Path.Combine(_repository.Root, "eng", "package-icon.png"));
            }

            if (license)
            {
                File.Copy(RepoPaths.Combine("LICENSE"), Path.Combine(_repository.Root, "LICENSE"));
            }

            if (notices)
            {
                File.Copy(RepoPaths.Combine("THIRD-PARTY-NOTICES.md"), Path.Combine(_repository.Root, "THIRD-PARTY-NOTICES.md"));
            }
        }

        public SyntheticRepository Repository => _repository;

        public string PackageFolder => Path.Combine(_repository.Root, "pkg");

        /// <summary>Creates the packable project; a null <paramref name="description"/> or <paramref name="tags"/> leaves the property out.</summary>
        public string AddPackage(string? description = DescriptionText, string? tags = TagsText, bool readme = true, string extraProperties = "")
        {
            string properties = (description is null ? string.Empty : $"<Description>{description}</Description>")
                + (tags is null ? string.Empty : $"<PackageTags>{tags}</PackageTags>")
                + extraProperties;
            string project = _repository.AddProject("src", PackageName, $"<PropertyGroup>{properties}</PropertyGroup>");
            if (readme)
            {
                File.WriteAllText(
                    Path.Combine(Path.GetDirectoryName(project)!, "README.md"),
                    $"# {PackageName}{Environment.NewLine}{Environment.NewLine}A fixture package.{Environment.NewLine}");
            }

            return project;
        }

        public void Dispose()
        {
            _repository.Dispose();
        }
    }
}
