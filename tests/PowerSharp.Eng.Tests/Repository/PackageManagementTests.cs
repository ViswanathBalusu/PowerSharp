// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Repository;

/// <summary>
/// T02.01.03: package versions live only in Directory.Packages.props, floating versions and overrides fail the
/// build, every project commits a lock file and CI restores in locked mode (FR-PLT-025).
/// </summary>
[TestClass]
public sealed class PackageManagementTests
{
    private static string Fixture(string name)
    {
        return Path.Combine(RepoPaths.Fixtures, name, name + ".csproj");
    }

    private static string Relative(string path)
    {
        return Path.GetRelativePath(RepoPaths.Root, path).Replace('\\', '/');
    }

    [TestMethod]
    public void RealProjects_AreFound()
    {
        List<string> names = [.. RepoProjects.ProjectFiles().Select(static project => Path.GetFileName(project))];
        CollectionAssert.Contains(names, "PowerSharp.Eng.csproj");
        CollectionAssert.Contains(names, "PowerSharp.Eng.Tests.csproj");
        Assert.IsFalse(RepoProjects.ProjectFiles().Any(static project => project.Contains("Fixtures", StringComparison.Ordinal)), "fixtures are not real projects");
    }

    [TestMethod]
    public void PackageReferences_NeverCarryAVersionOrVersionOverride()
    {
        List<string> violations = [];
        foreach (string file in RepoProjects.MSBuildFiles())
        {
            var document = XDocument.Load(file);
            foreach (XElement reference in document.Descendants().Where(static element => element.Name.LocalName == "PackageReference"))
            {
                foreach (string name in new[] { "Version", "VersionOverride" })
                {
                    if (reference.Attribute(name) is not null || reference.Elements().Any(child => child.Name.LocalName == name))
                    {
                        violations.Add($"{Relative(file)}: PackageReference '{reference.Attribute("Include")?.Value ?? reference.Attribute("Update")?.Value}' sets {name}");
                    }
                }
            }
        }

        Assert.IsEmpty(violations, string.Join(Environment.NewLine, violations));
    }

    [TestMethod]
    public void PackageVersions_AreDeclaredOnlyInDirectoryPackagesProps()
    {
        List<string> violations = [];
        foreach (string file in RepoProjects.MSBuildFiles().Where(static file => Path.GetFileName(file) != "Directory.Packages.props"))
        {
            var document = XDocument.Load(file);
            if (document.Descendants().Any(static element => element.Name.LocalName is "PackageVersion" or "GlobalPackageReference"))
            {
                violations.Add(Relative(file));
            }
        }

        Assert.IsEmpty(violations, "PackageVersion items belong in Directory.Packages.props only: " + string.Join(", ", violations));
    }

    [TestMethod]
    public void EveryRealProject_HasALockFileNextToIt()
    {
        List<string> missing = [];
        List<string> invalid = [];
        foreach (string project in RepoProjects.ProjectFiles())
        {
            string lockFile = Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json");
            if (!File.Exists(lockFile))
            {
                missing.Add(Relative(lockFile));
                continue;
            }

            using var document = JsonDocument.Parse(File.ReadAllText(lockFile));
            if (!document.RootElement.TryGetProperty("version", out _) || !document.RootElement.TryGetProperty("dependencies", out _))
            {
                invalid.Add(Relative(lockFile));
            }
        }

        Assert.IsEmpty(missing, "projects without a committed packages.lock.json: " + string.Join(", ", missing));
        Assert.IsEmpty(invalid, "lock files without version and dependencies: " + string.Join(", ", invalid));
    }

    [TestMethod]
    public void DirectoryPackagesProps_EnablesCentralManagementWithTransitivePinningAndNoFloatingVersions()
    {
        var document = XDocument.Load(RepoPaths.Combine("Directory.Packages.props"));
        string Value(string name)
        {
            return document.Descendants().First(element => element.Name.LocalName == name).Value;
        }

        Assert.AreEqual("true", Value("ManagePackageVersionsCentrally"));
        Assert.AreEqual("true", Value("CentralPackageTransitivePinningEnabled"));
        Assert.AreEqual("false", Value("CentralPackageFloatingVersionsEnabled"));
    }

    [TestMethod]
    public void DirectoryPackagesProps_DeclaresEachPackageOnceWithAnExactVersion()
    {
        var document = XDocument.Load(RepoPaths.Combine("Directory.Packages.props"));
        List<XElement> versions = [.. document.Descendants().Where(static element => element.Name.LocalName == "PackageVersion")];
        Assert.IsNotEmpty(versions);

        List<string> ids = [.. versions.Select(static element => element.Attribute("Include")!.Value)];
        CollectionAssert.AllItemsAreUnique(ids, "one PackageVersion per package ID");

        foreach (XElement version in versions)
        {
            string value = version.Attribute("Version")!.Value;
            Assert.IsTrue(Regex.IsMatch(value, @"^\d+\.\d+\.\d+(-[0-9A-Za-z.\-]+)?$"), $"{version.Attribute("Include")!.Value}: '{value}' is not an exact version");
            Assert.IsNull(version.Attribute("VersionOverride"));
        }

        foreach (string expected in new[] { "System.IO.Hashing", "Microsoft.CodeAnalysis.PublicApiAnalyzers", "Microsoft.SourceLink.GitHub", "Microsoft.Sbom.Targets", "Microsoft.DotNet.ApiCompat.Task" })
        {
            CollectionAssert.Contains(ids, expected, "spec 02 sections 2.1 and 2.2 name this package");
        }
    }

    [TestMethod]
    public void VersionOnPackageReference_FailsWithPSPKG001()
    {
        ProcessResult result = MSBuildRunner.Run(Fixture("BadVersion"), ["-t:PowerSharpCheckPackageReferences"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "error PSPKG001", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "Project 'BadVersion': PackageReference 'System.IO.Hashing' sets Version='11.0.1'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void VersionOverride_FailsWithPSPKG002()
    {
        ProcessResult result = MSBuildRunner.Run(Fixture("VersionOverride"), ["-t:PowerSharpCheckPackageReferences"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "error PSPKG002", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "PackageReference 'System.IO.Hashing' sets VersionOverride='10.0.0'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FloatingVersionOnPackageReference_FailsWithPSPKG003()
    {
        ProcessResult result = MSBuildRunner.Run(Fixture("FloatingVersion"), ["-t:PowerSharpCheckPackageReferences"]);

        Assert.AreNotEqual(0, result.ExitCode);
        StringAssert.Contains(result.AllOutput, "error PSPKG003", StringComparison.Ordinal);
        StringAssert.Contains(result.AllOutput, "uses a floating version", StringComparison.Ordinal);
    }

    [TestMethod]
    public void FloatingVersionInDirectoryPackagesProps_FailsWithPSPKG004()
    {
        string directory = Path.Combine(Path.GetTempPath(), "psharp-eng-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(directory);
        try
        {
            string props = Path.Combine(directory, "Directory.Packages.props");
            File.WriteAllText(props, "<Project><PropertyGroup><ManagePackageVersionsCentrally>true</ManagePackageVersionsCentrally></PropertyGroup><ItemGroup><PackageVersion Include=\"System.IO.Hashing\" Version=\"11.*\" /></ItemGroup></Project>");

            ProcessResult result = MSBuildRunner.Run(Fixture("GoodPackage"), ["-t:PowerSharpCheckPackageReferences", "-p:DirectoryPackagesPropsPath=" + props]);

            Assert.AreNotEqual(0, result.ExitCode);
            StringAssert.Contains(result.AllOutput, "error PSPKG004", StringComparison.Ordinal);
            StringAssert.Contains(result.AllOutput, "PackageVersion 'System.IO.Hashing'", StringComparison.Ordinal);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [TestMethod]
    public void CentralVersion_PassesTheCheck()
    {
        ProcessResult result = MSBuildRunner.Run(Fixture("GoodPackage"), ["-t:PowerSharpCheckPackageReferences"]);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
    }

    [TestMethod]
    [DoNotParallelize] // It builds the repository analyzers, as the tests of ApiGatesTests do.
    [Timeout(PackableRepository.SlowTimeout)]
    public void GoodFixture_RestoresAndBuildsWithTheCentralVersion()
    {
        // Restores System.IO.Hashing from nuget.org (or the local package cache).
        ProcessResult result = ProcessRunner.Dotnet(["build", Fixture("GoodPackage"), "-c", "Release", "-nologo", "-v:minimal", "-nodeReuse:false"], RepoPaths.Fixtures);
        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
    }

    [TestMethod]
    [Timeout(PackableRepository.SlowTimeout)] // It runs the SDK, which takes most of the default limit on a busy machine.
    public void LockedRestore_FailsWhenTheProjectChangedAfterTheLockFileWasWritten()
    {
        using var repository = new SyntheticRepository();
        string project = repository.AddProject("src", "PowerSharp.Locked", "<ItemGroup><PackageReference Include=\"System.IO.Hashing\" /></ItemGroup>");
        string directory = Path.GetDirectoryName(project)!;
        string lockFile = Path.Combine(directory, "packages.lock.json");
        Dictionary<string, string?> ci = new() { ["CI"] = "true" };

        // A normal restore writes the lock file because RestorePackagesWithLockFile is true.
        ProcessResult create = ProcessRunner.Dotnet(["restore", project, "-nologo", "-v:minimal"], directory);
        Assert.AreEqual(0, create.ExitCode, create.AllOutput);
        Assert.IsTrue(File.Exists(lockFile), "restore writes packages.lock.json");

        // CI=true switches on RestoreLockedMode; the unchanged project restores.
        ProcessResult locked = ProcessRunner.Dotnet(["restore", project, "-nologo", "-v:minimal"], directory, ci);
        Assert.AreEqual(0, locked.ExitCode, locked.AllOutput);

        // A new package reference without a new lock file: the locked restore fails.
        File.WriteAllText(project, File.ReadAllText(project).Replace("</Project>", "<ItemGroup><PackageReference Include=\"System.Numerics.Tensors\" /></ItemGroup></Project>", StringComparison.Ordinal));
        ProcessResult stale = ProcessRunner.Dotnet(["restore", project, "-nologo", "-v:minimal"], directory, ci);
        Assert.AreNotEqual(0, stale.ExitCode, "a stale lock file must fail the locked restore" + Environment.NewLine + stale.AllOutput);
        StringAssert.Contains(stale.AllOutput, "NU1004", StringComparison.Ordinal);

        // Without CI the same restore updates the lock file.
        ProcessResult update = ProcessRunner.Dotnet(["restore", project, "-nologo", "-v:minimal"], directory);
        Assert.AreEqual(0, update.ExitCode, update.AllOutput);
        StringAssert.Contains(File.ReadAllText(lockFile), "System.Numerics.Tensors", StringComparison.Ordinal);
    }
}
