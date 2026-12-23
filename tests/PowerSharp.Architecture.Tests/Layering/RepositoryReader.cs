// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Xml.Linq;

namespace PowerSharp.Architecture.Tests.Layering;

/// <summary>What a project file under src/ declares.</summary>
internal sealed record ProjectFile(
    string Name,
    string RelativePath,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PowerSharpPackageReferences,
    IReadOnlyList<string> FrameworkReferences,
    IReadOnlyList<string> OtherPackageReferences);

/// <summary>A compiled assembly and the names in its AssemblyRef table.</summary>
internal sealed record CompiledAssembly(string Name, string Path, IReadOnlyList<string> ReferencedAssemblies);

/// <summary>Reads the inputs of the layering test: eng/layering.json, the project files under src/ and the compiled assemblies.</summary>
internal static class RepositoryReader
{
    /// <summary>The file the test project's build writes next to the test assembly: one compiled assembly path per line.</summary>
    public const string CompiledAssemblyList = "layering-assemblies.txt";

    private static readonly Lazy<string> s_root = new(FindRoot);

    /// <summary>The repository root: the folder that holds global.json and AGENTS.md.</summary>
    public static string Root => s_root.Value;

    /// <summary>Reads eng/layering.json.</summary>
    /// <returns>The manifest.</returns>
    public static LayeringManifest ReadManifest()
    {
        return LayeringManifest.Parse(File.ReadAllText(Path.Combine(Root, "eng", "layering.json")));
    }

    /// <summary>Reads every <c>src/*/*.csproj</c>.</summary>
    /// <returns>The project files in path order.</returns>
    public static IReadOnlyList<ProjectFile> ReadSourceProjects()
    {
        List<ProjectFile> projects = [];
        foreach (string directory in Directory.EnumerateDirectories(Path.Combine(Root, "src")).Order(StringComparer.Ordinal))
        {
            foreach (string file in Directory.EnumerateFiles(directory, "*.csproj").Order(StringComparer.Ordinal))
            {
                string relative = Path.GetRelativePath(Root, file).Replace('\\', '/');
                projects.Add(ParseProject(relative, File.ReadAllText(file)));
            }
        }

        return projects;
    }

    /// <summary>Reads the compiled assemblies of the projects under src/ that the test project built.</summary>
    /// <returns>The assemblies in name order.</returns>
    public static IReadOnlyList<CompiledAssembly> ReadCompiledAssemblies()
    {
        string list = Path.Combine(AppContext.BaseDirectory, CompiledAssemblyList);
        if (!File.Exists(list))
        {
            throw new FileNotFoundException(
                $"{CompiledAssemblyList} is missing next to the test assembly. PowerSharp.Architecture.Tests.csproj writes it after a build; build the project instead of running the assembly from a stale output folder.",
                list);
        }

        List<CompiledAssembly> assemblies = [];
        foreach (string line in File.ReadAllLines(list))
        {
            if (line.Length > 0)
            {
                using FileStream stream = File.OpenRead(line);
                assemblies.Add(ReadAssembly(stream, line));
            }
        }

        return [.. assemblies.OrderBy(assembly => assembly.Name, StringComparer.Ordinal)];
    }

    /// <summary>Parses the text of a project file.</summary>
    /// <param name="relativePath">The path of the project file below the repository root, with forward slashes.</param>
    /// <param name="xml">The project file text.</param>
    /// <returns>The declarations.</returns>
    public static ProjectFile ParseProject(string relativePath, string xml)
    {
        var document = XDocument.Parse(xml);
        IEnumerable<XElement> items = document.Descendants();

        List<string> projectReferences = [];
        List<string> packageReferences = [];
        List<string> frameworkReferences = [];
        List<string> otherPackageReferences = [];
        foreach (XElement item in items)
        {
            string? include = (string?)item.Attribute("Include");
            if (include is null)
            {
                continue;
            }

            switch (item.Name.LocalName)
            {
                case "ProjectReference":
                    projectReferences.Add(Path.GetFileNameWithoutExtension(include.Replace('\\', '/')));
                    break;
                case "PackageReference" when include == "PowerSharp" || include.StartsWith("PowerSharp.", StringComparison.Ordinal):
                    packageReferences.Add(include);
                    break;
                case "PackageReference":
                    otherPackageReferences.Add(include);
                    break;
                case "FrameworkReference":
                    frameworkReferences.Add(include);
                    break;
            }
        }

        return new ProjectFile(Path.GetFileNameWithoutExtension(relativePath), relativePath, projectReferences, packageReferences, frameworkReferences, otherPackageReferences);
    }

    /// <summary>Reads the assembly name and the AssemblyRef table of a managed assembly without loading it.</summary>
    /// <param name="stream">The assembly image.</param>
    /// <param name="path">The path shown in messages.</param>
    /// <returns>The assembly.</returns>
    public static CompiledAssembly ReadAssembly(Stream stream, string path)
    {
        using PEReader peReader = new(stream);
        MetadataReader reader = peReader.GetMetadataReader();
        string name = reader.GetString(reader.GetAssemblyDefinition().Name);
        List<string> references = [];
        foreach (AssemblyReferenceHandle handle in reader.AssemblyReferences)
        {
            references.Add(reader.GetString(reader.GetAssemblyReference(handle).Name));
        }

        return new CompiledAssembly(name, path, references);
    }

    /// <summary>The ProjectReference and PackageReference edges of project files.</summary>
    /// <param name="projects">The project files.</param>
    /// <returns>The edges.</returns>
    public static IEnumerable<ReferenceEdge> ProjectEdges(IEnumerable<ProjectFile> projects)
    {
        foreach (ProjectFile project in projects)
        {
            foreach (ReferenceEdge edge in ProjectReferenceEdges([project]))
            {
                yield return edge;
            }

            foreach (string package in project.PowerSharpPackageReferences)
            {
                yield return new ReferenceEdge(project.Name, package, project.RelativePath + " (PackageReference)");
            }
        }
    }

    /// <summary>The ProjectReference edges of project files.</summary>
    /// <param name="projects">The project files.</param>
    /// <returns>The edges.</returns>
    public static IEnumerable<ReferenceEdge> ProjectReferenceEdges(IEnumerable<ProjectFile> projects)
    {
        foreach (ProjectFile project in projects)
        {
            foreach (string reference in project.ProjectReferences)
            {
                yield return new ReferenceEdge(project.Name, reference, project.RelativePath + " (ProjectReference)");
            }
        }
    }

    /// <summary>The edges from compiled assemblies to PowerSharp assemblies (every name in the manifest or starting with <c>PowerSharp.</c>).</summary>
    /// <param name="assemblies">The compiled assemblies.</param>
    /// <param name="manifest">The manifest, which tells which names are PowerSharp assemblies.</param>
    /// <returns>The edges.</returns>
    public static IEnumerable<ReferenceEdge> CompiledEdges(IEnumerable<CompiledAssembly> assemblies, LayeringManifest manifest)
    {
        foreach (CompiledAssembly assembly in assemblies)
        {
            foreach (string reference in assembly.ReferencedAssemblies)
            {
                if (manifest.Assemblies.ContainsKey(reference) || reference == "PowerSharp" || reference.StartsWith("PowerSharp.", StringComparison.Ordinal))
                {
                    yield return new ReferenceEdge(assembly.Name, reference, "the AssemblyRef table of " + Path.GetFileName(assembly.Path));
                }
            }
        }
    }

    /// <summary>Every edge from compiled assemblies, including those to assemblies outside PowerSharp.</summary>
    /// <param name="assemblies">The compiled assemblies.</param>
    /// <returns>The edges.</returns>
    public static IEnumerable<ReferenceEdge> AllCompiledEdges(IEnumerable<CompiledAssembly> assemblies)
    {
        foreach (CompiledAssembly assembly in assemblies)
        {
            foreach (string reference in assembly.ReferencedAssemblies)
            {
                yield return new ReferenceEdge(assembly.Name, reference, "the AssemblyRef table of " + Path.GetFileName(assembly.Path));
            }
        }
    }

    private static string FindRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "global.json")) && File.Exists(Path.Combine(directory.FullName, "AGENTS.md")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("The repository root (global.json and AGENTS.md) was not found above " + AppContext.BaseDirectory);
    }
}
