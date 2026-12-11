// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml.Linq;
using PowerSharp.Eng.Commands;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.06 (FR-PLT-048): what the real build produces passes <c>powersharp-eng verify-packages</c>. Fixture projects with the
/// names and the project files of the real packages (the real files of PowerSharp.Generators and
/// PowerSharp.Migration.Analyzers, a library, a tool and the meta-package) are packed in a synthetic copy of the build
/// infrastructure and the folder is verified with the real eng/package-layouts.json and eng/dependency-allowlist.json. A project
/// without the analyzer pack shape, which is how PowerSharp.Migration.Analyzers was packed before this task, is rejected.
/// </summary>
[TestClass]
public sealed class PackageVerifierPackTests
{
    private const string Marker = "namespace Fixture { internal static class Marker { } }";
    private const string ToolProgram = "internal static class Program { private static int Main(string[] args) { System.Console.WriteLine(args.Length); return 0; } }";

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void ALibraryAndTheMetaPackage_PassTheVerifier()
    {
        using var repository = new PackableRepository();
        string library = repository.AddPackage(name: "PowerSharp.Primitives", folder: "src");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(library)!, "Marker.cs"), Marker);
        string meta = repository.AddPackage(
            name: "PowerSharp.All",
            folder: "src",
            extraProperties: "<IncludeBuildOutput>false</IncludeBuildOutput><IncludeSymbols>false</IncludeSymbols><EnablePackageValidation>false</EnablePackageValidation><NoWarn>$(NoWarn);NU5128</NoWarn>",
            extraBody: "<ItemGroup><ProjectReference Include=\"..\\PowerSharp.Primitives\\PowerSharp.Primitives.csproj\" /></ItemGroup>");
        string solution = WriteSolution(repository.Root, library, meta);

        ProcessResult pack = PackableRepository.Pack(solution, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        (int exitCode, string output) = Verify(repository.PackageFolder);
        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 2 packages verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    [DataRow("PowerSharp.Generators")]
    [DataRow("PowerSharp.Migration.Analyzers")]
    public void TheRealAnalyzerProjects_PassTheVerifier(string name)
    {
        using var repository = new PackableRepository();
        string project = repository.AddRealProject(RepoPaths.Combine("src", name, name + ".csproj"));
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Marker.cs"), Marker);

        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        (int exitCode, string output) = Verify(repository.PackageFolder);
        Assert.AreEqual(0, exitCode, output);
        Assert.Contains("verify-packages: 1 package verified, no findings", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AnAnalyzerProjectWithoutThePackShape_IsRejected()
    {
        // PowerSharp.Migration.Analyzers had only a description and tags: its assembly went under lib/netstandard2.0.
        using var repository = new PackableRepository();
        string project = repository.AddPackage(name: "PowerSharp.Migration.Analyzers");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Marker.cs"), Marker);

        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        (int exitCode, string output) = Verify(repository.PackageFolder);
        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("missing-file: required file 'analyzers/dotnet/cs/PowerSharp.Migration.Analyzers.dll' is missing", output);
        Assert.Contains("unexpected-file: unexpected file 'lib/netstandard2.0/PowerSharp.Migration.Analyzers.dll'", output);
        Assert.Contains("metadata: a package of kind 'analyzer' must be a development dependency", output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackage_PassesTheVerifierWithItsCommand()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(
            name: "PowerSharp.Cli",
            extraProperties: "<ToolCommandName>powersharp</ToolCommandName>",
            extraBody: "<Import Project=\"$(PowerSharpEngDir)ToolPackage.props\" />");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Program.cs"), ToolProgram);

        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        (int exitCode, string output) = Verify(repository.PackageFolder);
        Assert.AreEqual(0, exitCode, output);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void AToolPackageWithAnotherCommandName_IsRejected()
    {
        using var repository = new PackableRepository();
        string project = repository.AddPackage(
            name: "PowerSharp.Cli",
            extraProperties: "<ToolCommandName>ps</ToolCommandName>",
            extraBody: "<Import Project=\"$(PowerSharpEngDir)ToolPackage.props\" />");
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Program.cs"), ToolProgram);

        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        (int exitCode, string output) = Verify(repository.PackageFolder);
        Assert.AreEqual(1, exitCode, output);
        Assert.Contains("tool: the tool command must be 'powersharp'", output);
    }

    private static (int ExitCode, string Output) Verify(string folder)
    {
        using StringWriter output = new();
        using StringWriter error = new();
        int exitCode = new VerifyPackagesCommand().Run(
            [folder, "--layouts", RepoPaths.Combine("eng", "package-layouts.json"), "--allowlist", RepoPaths.Combine("eng", "dependency-allowlist.json")],
            output,
            error);
        return (exitCode, output + error.ToString());
    }

    private static string WriteSolution(string root, params string[] projects)
    {
        string file = Path.Combine(root, "Fixture.slnx");
        XElement solution = new("Solution", projects.Select(project => new XElement("Project", new XAttribute("Path", Path.GetRelativePath(root, project).Replace('\\', '/')))));
        solution.Save(file);
        return file;
    }
}
