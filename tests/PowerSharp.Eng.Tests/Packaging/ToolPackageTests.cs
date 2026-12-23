// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text.Json;
using System.Xml.Linq;
using PowerSharp.Eng.Tests.Support;

namespace PowerSharp.Eng.Tests.Packaging;

/// <summary>
/// T02.06.03 (FR-PLT-046): the .NET tool packages. eng/ToolPackage.props holds the shared settings; PowerSharp.Cli (command
/// <c>powersharp</c>) and PowerSharp.Mcp.Tool (command <c>powersharp-mcp</c>) import it. A fixture tool project that imports
/// the same file is packed, installed from the local package folder and run, which is what the pack job of CI does with the real
/// tools (T02.06.07).
/// </summary>
[TestClass]
public sealed class ToolPackageTests
{
    private const int SlowTimeout = 240_000;

    private const string ToolName = "PowerSharp.Cli";
    private const string ToolImport = "<Import Project=\"$(PowerSharpEngDir)ToolPackage.props\" />";
    private const string Program = "internal static class Program { private static int Main(string[] args) { System.Console.WriteLine(args.Length > 0 && args[0] == \"--version\" ? \"fixture-tool 1.2.3\" : \"hello\"); return 0; } }";

    [TestMethod]
    public void TheSharedPropsFile_SetsTheToolPackagingSettings()
    {
        string props = File.ReadAllText(RepoPaths.Combine("eng", "ToolPackage.props"));
        var document = XDocument.Parse(props);

        var values = document.Descendants().Where(static e => e.Name.LocalName == "PropertyGroup").SelectMany(static g => g.Elements()).ToDictionary(static e => e.Name.LocalName, static e => e.Value);

        Assert.AreEqual("true", values["PackAsTool"]);
        Assert.AreEqual("Major", values["RollForward"]);
        Assert.AreEqual("Exe", values["OutputType"]);
        Assert.IsFalse(values.ContainsKey("ToolCommandName"), "the command name is the project's own");
    }

    [TestMethod]
    [DataRow("PowerSharp.Cli", "powersharp")]
    [DataRow("PowerSharp.Mcp.Tool", "powersharp-mcp")]
    public void TheRealToolProjects_ImportTheSharedPropsAndNameTheirCommand(string project, string command)
    {
        string file = RepoPaths.Combine("src", project, project + ".csproj");
        Assert.Contains("ToolPackage.props", File.ReadAllText(file), project + " imports eng/ToolPackage.props");

        Dictionary<string, string> p = MSBuildRunner.GetProperties(file, ["PackAsTool", "ToolCommandName", "RollForward", "OutputType", "IsPackable", "PackageId", "TargetFramework"]);

        Assert.AreEqual("true", p["PackAsTool"]);
        Assert.AreEqual(command, p["ToolCommandName"]);
        Assert.AreEqual("Major", p["RollForward"]);
        Assert.AreEqual("Exe", p["OutputType"]);
        Assert.AreEqual("true", p["IsPackable"]);
        Assert.AreEqual(project, p["PackageId"]);
        Assert.AreEqual("net10.0", p["TargetFramework"]);
    }

    [TestMethod]
    [Timeout(SlowTimeout)] // It runs MSBuild in processes of their own, which takes most of the default limit on a busy machine.
    public void TheMcpToolAndTheMcpLibrary_ArePackedAsSeparatePackages()
    {
        string tool = RepoPaths.Combine("src", "PowerSharp.Mcp.Tool", "PowerSharp.Mcp.Tool.csproj");
        string library = RepoPaths.Combine("src", "PowerSharp.Mcp", "PowerSharp.Mcp.csproj");

        Dictionary<string, string> toolProperties = MSBuildRunner.GetProperties(tool, ["PackageId", "PackAsTool"]);
        Dictionary<string, string> libraryProperties = MSBuildRunner.GetProperties(library, ["PackageId", "PackAsTool"]);

        Assert.AreNotEqual(toolProperties["PackageId"], libraryProperties["PackageId"], "FR-PLT-046: a package separate from the PowerSharp.Mcp library");
        Assert.AreNotEqual("true", libraryProperties["PackAsTool"]);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void Pack_OfAToolProject_ProducesADotnetToolPackage()
    {
        using var repository = new PackableRepository();
        string project = AddTool(repository);

        ProcessResult result = PackableRepository.Pack(project, repository.PackageFolder);

        Assert.AreEqual(0, result.ExitCode, result.AllOutput);
        string nupkg = Path.Combine(repository.PackageFolder, ToolName + ".0.1.0-dev.nupkg");
        Assert.IsTrue(File.Exists(nupkg), result.AllOutput);
        using ZipArchive archive = ZipFile.OpenRead(nupkg);

        string[] entries = [.. archive.Entries.Select(static e => e.FullName).Order(StringComparer.Ordinal)];
        Assert.IsEmpty(entries.Where(static e => e.StartsWith("lib/", StringComparison.Ordinal)), "a tool package has no lib/ assets: " + string.Join(", ", entries));
        CollectionAssert.IsSubsetOf(
            new[] { "tools/net10.0/any/DotnetToolSettings.xml", "tools/net10.0/any/" + ToolName + ".dll", "tools/net10.0/any/" + ToolName + ".runtimeconfig.json", "README.md", "LICENSE", "THIRD-PARTY-NOTICES.md", "package-icon.png" },
            entries);

        XElement settings = XDocument.Parse(ReadText(archive, "tools/net10.0/any/DotnetToolSettings.xml")).Root!;
        XElement command = settings.Descendants("Command").Single();
        Assert.AreEqual("powersharp", command.Attribute("Name")?.Value);
        Assert.AreEqual(ToolName + ".dll", command.Attribute("EntryPoint")?.Value);

        using var runtimeConfig = JsonDocument.Parse(ReadText(archive, "tools/net10.0/any/" + ToolName + ".runtimeconfig.json"));
        Assert.AreEqual("Major", runtimeConfig.RootElement.GetProperty("runtimeOptions").GetProperty("rollForward").GetString());

        XElement nuspec = XDocument.Parse(ReadText(archive, ToolName + ".nuspec")).Root!;
        Assert.AreEqual("DotnetTool", nuspec.Descendants().Single(static e => e.Name.LocalName == "packageType").Attribute("name")?.Value);
        Assert.AreEqual("MIT", nuspec.Descendants().Single(static e => e.Name.LocalName == "license").Value);
    }

    [TestMethod]
    [TestCategory("Slow")]
    [Timeout(PackableRepository.SlowTimeout)]
    public void TheToolInstallsFromTheLocalPackageFolderAndRunsItsCommand()
    {
        using var repository = new PackableRepository();
        string project = AddTool(repository);
        ProcessResult pack = PackableRepository.Pack(project, repository.PackageFolder);
        Assert.AreEqual(0, pack.ExitCode, pack.AllOutput);
        string toolPath = Path.Combine(repository.Root, "tools-installed");

        // --source restricts the install to the package folder, so it needs no network and no nuget.org.
        ProcessResult install = ProcessRunner.Dotnet(["tool", "install", "--tool-path", toolPath, "--source", repository.PackageFolder, ToolName, "--version", "0.1.0-dev"], repository.Root);

        Assert.AreEqual(0, install.ExitCode, install.AllOutput);
        string executable = Path.Combine(toolPath, OperatingSystem.IsWindows() ? "powersharp.exe" : "powersharp");
        Assert.IsTrue(File.Exists(executable), "the tool shim of the command name 'powersharp': " + install.AllOutput);
        ProcessResult run = ProcessRunner.Run(executable, ["--version"], repository.Root);
        Assert.AreEqual(0, run.ExitCode, run.AllOutput);
        Assert.AreEqual("fixture-tool 1.2.3", run.StandardOutput.Trim());
    }

    private static string AddTool(PackableRepository repository)
    {
        string project = repository.AddPackage(
            name: ToolName,
            extraProperties: "<ToolCommandName>powersharp</ToolCommandName>",
            extraBody: ToolImport);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(project)!, "Program.cs"), Program);
        return project;
    }

    private static string ReadText(ZipArchive archive, string name)
    {
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new AssertFailedException(name + " is not in the package");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
