// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Xml.Linq;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>
/// A <see cref="SyntheticRepository"/> with the files a package needs next to its build infrastructure (icon, LICENSE and
/// THIRD-PARTY-NOTICES.md) and helpers to create packable fixture projects and to pack them. Used by the packaging tests
/// (T02.06.xx), which exercise the real eng/Packaging.props and eng/Packaging.targets without adding projects to the real tree.
/// </summary>
internal sealed class PackableRepository : IDisposable
{
    /// <summary>The package ID of the default fixture: an analyzer-kind project (netstandard2.0), the lightest kind to pack.</summary>
    public const string DefaultPackageName = "PowerSharp.Generators";

    /// <summary>The limit of a test that restores, builds and packs projects: 4 minutes (the Slow limit of docs/testing/conventions.md, FR-TST-007); the default of 10 seconds is too short for it.</summary>
    public const int SlowTimeout = 240_000;

    public const string DescriptionText = "A fixture package for the packaging tests.";

    public const string TagsText = "powersharp;fixture";

    // The tests run side by side (assembly attribute) and a pack restores, compiles with analyzers and packs: more than a few of
    // them at once starve the other tests of the assembly, which have the default limit of 10 seconds.
    private static readonly SemaphoreSlim s_packGate = new(2);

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

    public string Root => _repository.Root;

    public string PackageFolder => Path.Combine(_repository.Root, "pkg");

    /// <summary>The folder that <see cref="SetOutput"/> names.</summary>
    public string OutputFolder(string name)
    {
        return Path.Combine(PackageFolder, name);
    }

    /// <summary>
    /// Gives a project of a solution what the pack of a single project gets on the command line: an output folder of its own below
    /// <see cref="PackageFolder"/>, and other <paramref name="properties"/>. They go into a Directory.Build.props beside the project, which imports the one
    /// above it, so they are set before the files of the repository read them. Returns the project path.
    /// </summary>
    public string SetOutput(string project, string name, params (string Name, string Value)[] properties)
    {
        IEnumerable<XElement> elements = properties.Append(("PackageOutputPath", OutputFolder(name))).Select(static property => new XElement(property.Item1, property.Item2));
        XElement file = new(
            "Project",
            new XElement("PropertyGroup", elements),
            new XElement("Import", new XAttribute("Project", "$([MSBuild]::GetPathOfFileAbove('Directory.Build.props', '$(MSBuildThisFileDirectory)../'))")));
        file.Save(Path.Combine(Path.GetDirectoryName(project)!, "Directory.Build.props"));
        return project;
    }

    /// <summary>Writes a solution of the projects into <paramref name="root"/>, each one in a solution folder of its own because some have the same name.</summary>
    public static string WriteSolution(string root, IEnumerable<string> projects)
    {
        string file = Path.Combine(root, "Fixture.slnx");
        XElement solution = new("Solution", projects.Select((project, index) => new XElement(
            "Folder",
            new XAttribute("Name", string.Create(CultureInfo.InvariantCulture, $"/p{index}/")),
            new XElement("Project", new XAttribute("Path", Path.GetRelativePath(root, project).Replace('\\', '/'))))));
        solution.Save(file);
        return file;
    }

    /// <summary>Creates the packable project; a null <paramref name="description"/> or <paramref name="tags"/> leaves the property out.</summary>
    public string AddPackage(
        string? description = DescriptionText,
        string? tags = TagsText,
        bool readme = true,
        string extraProperties = "",
        string name = DefaultPackageName,
        string extraBody = "",
        string? folder = null)
    {
        string properties = (description is null ? string.Empty : $"<Description>{description}</Description>")
            + (tags is null ? string.Empty : $"<PackageTags>{tags}</PackageTags>")
            + extraProperties;
        string body = $"<PropertyGroup>{properties}</PropertyGroup>{extraBody}";
        string project = folder is null ? _repository.AddProject("src", name, body) : _repository.AddProjectIn(folder, name, body);
        if (readme)
        {
            File.WriteAllText(
                Path.Combine(Path.GetDirectoryName(project)!, "README.md"),
                $"# {name}{Environment.NewLine}{Environment.NewLine}A fixture package.{Environment.NewLine}");
        }

        return project;
    }

    /// <summary>
    /// Creates <c>src/&lt;name&gt;/&lt;name&gt;.csproj</c> with the content of a real project file of the repository (everything between
    /// the opening and the closing Project tag, so the project keeps its own properties, items and relative project references),
    /// together with a README.md. Returns the project path.
    /// </summary>
    public string AddRealProject(string realProjectFile)
    {
        var document = XDocument.Load(realProjectFile);
        string name = Path.GetFileNameWithoutExtension(realProjectFile);
        string body = string.Concat(document.Root!.Nodes());
        string project = _repository.AddProjectIn("src", name, body);
        File.WriteAllText(
            Path.Combine(Path.GetDirectoryName(project)!, "README.md"),
            $"# {name}{Environment.NewLine}{Environment.NewLine}A fixture package.{Environment.NewLine}");

        // The files that the items of an analyzer project name, such as its props and its list of rules, and the code that has these rules.
        string source = Path.GetDirectoryName(realProjectFile)!;
        string[] named = [.. document.Descendants().Select(static element => element.Attribute("Include")?.Value.Replace('\\', '/')).OfType<string>()
            .Where(item => !item.StartsWith("..", StringComparison.Ordinal) && File.Exists(Path.Combine(source, item)))];
        IEnumerable<string> code = named.Length == 0
            ? []
            : Directory.EnumerateFiles(source, "*.cs", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(source, file).Replace('\\', '/'))
                .Where(static file => !file.StartsWith("bin/", StringComparison.Ordinal) && !file.StartsWith("obj/", StringComparison.Ordinal));
        foreach (string item in named.Concat(code))
        {
            string copy = Path.Combine(Path.GetDirectoryName(project)!, item);
            _ = Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(Path.Combine(source, item), copy, overwrite: true);
        }

        return project;
    }

    /// <summary>
    /// Packs a project in Release configuration into <paramref name="outputFolder"/>, or a solution whose projects name their own folders
    /// (<see cref="SetOutput"/>) with <see langword="null"/>. The Unicode table generator of
    /// eng/Unicode.targets is switched off: a fixture named like PowerSharp.Text has none of its inputs.
    /// </summary>
    public static ProcessResult Pack(string project, string? outputFolder, IEnumerable<string>? arguments = null, IReadOnlyDictionary<string, string?>? environment = null)
    {
        List<string> args = ["pack", project, "-c", "Release", "-nologo", "-v:minimal", "-nodeReuse:false", "-p:PowerSharpGenerateUnicodeTables=false"];
        if (outputFolder is not null)
        {
            args.AddRange(["-o", outputFolder]);
        }

        if (arguments is not null)
        {
            args.AddRange(arguments);
        }

        s_packGate.Wait();
        try
        {
            return ProcessRunner.Dotnet(args, Path.GetDirectoryName(project)!, environment);
        }
        finally
        {
            s_packGate.Release();
        }
    }

    /// <summary>The <c>.nupkg</c> files of a folder; the folder may not exist.</summary>
    public static string[] PackagesIn(string folder)
    {
        return Directory.Exists(folder) ? [.. Directory.EnumerateFiles(folder, "*.nupkg").Order(StringComparer.Ordinal)] : [];
    }

    public void Dispose()
    {
        _repository.Dispose();
    }
}
