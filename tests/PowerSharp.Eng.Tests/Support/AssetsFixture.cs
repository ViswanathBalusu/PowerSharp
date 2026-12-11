// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;

namespace PowerSharp.Eng.Tests.Support;

/// <summary>
/// Builds a <c>project.assets.json</c> in the format NuGet restore writes (version 4: <c>targets</c>, <c>libraries</c>,
/// <c>projectFileDependencyGroups</c>, <c>packageFolders</c> and the <c>project</c> section with <c>suppressParent</c>,
/// <c>frameworkReferences</c> and project references). The shape was checked against assets files restore wrote for
/// projects with package, project and framework references and <c>PrivateAssets="all"</c>. Libraries appear in every
/// target unless limited with <c>targets</c>, like real assets files, and private direct dependencies keep their
/// transitive libraries in the targets, so the reader has to exclude them by walking.
/// </summary>
internal sealed class AssetsFixture
{
    private const string Framework = "net10.0";

    private readonly string _projectName;
    private readonly List<Library> _libraries = [];
    private readonly List<(string Name, bool IsPrivate)> _direct = [];
    private readonly List<string> _targets = [Framework];
    private readonly List<string> _rootFrameworks = ["Microsoft.NETCore.App"];
    private readonly List<string> _packageFolders = [];

    public AssetsFixture(string projectName)
    {
        _projectName = projectName;
    }

    /// <summary>The (not existing) folder of the project; project libraries are placed next to it.</summary>
    private string ProjectDirectory => Path.Combine(Path.GetTempPath(), "psharp-fixture-repo", "src", _projectName);

    /// <summary>Replaces the targets (default <c>net10.0</c>), for example with <c>net10.0</c> and <c>net10.0/win-x64</c>.</summary>
    public AssetsFixture Targets(params string[] targets)
    {
        _targets.Clear();
        _targets.AddRange(targets);
        return this;
    }

    /// <summary>Adds a package library with dependencies given by name (the version is looked up in the fixture).</summary>
    public AssetsFixture Package(string name, string version, string[]? dependencies = null, string[]? frameworkReferences = null, string[]? targets = null)
    {
        _libraries.Add(new Library(name, version, IsProject: false, dependencies ?? [], frameworkReferences ?? [], targets));
        return this;
    }

    /// <summary>Adds a referenced project (version 1.0.0).</summary>
    public AssetsFixture Project(string name, string[]? dependencies = null, string[]? frameworkReferences = null)
    {
        _libraries.Add(new Library(name, "1.0.0", IsProject: true, dependencies ?? [], frameworkReferences ?? [], null));
        return this;
    }

    /// <summary>Declares direct dependencies (package references and project references) that flow to consumers.</summary>
    public AssetsFixture Direct(params string[] names)
    {
        _direct.AddRange(names.Select(static name => (name, false)));
        return this;
    }

    /// <summary>Declares direct dependencies with <c>PrivateAssets="all"</c> (<c>suppressParent: All</c> for packages, <c>privateAssets: all</c> for projects).</summary>
    public AssetsFixture PrivateDirect(params string[] names)
    {
        _direct.AddRange(names.Select(static name => (name, true)));
        return this;
    }

    /// <summary>Adds shared framework references of the project itself (<c>Microsoft.NETCore.App</c> is always present).</summary>
    public AssetsFixture RootFramework(params string[] names)
    {
        _rootFrameworks.AddRange(names);
        return this;
    }

    /// <summary>Records a NuGet package folder, like the <c>packageFolders</c> section of a real file.</summary>
    public AssetsFixture PackageFolder(string folder)
    {
        _packageFolders.Add(folder);
        return this;
    }

    /// <summary>The assets file as JSON text.</summary>
    public string ToJson()
    {
        JsonObject targets = [];
        foreach (string target in _targets)
        {
            JsonObject entries = [];
            foreach (Library library in _libraries)
            {
                if (library.Targets is not null && !library.Targets.Contains(target, StringComparer.Ordinal))
                {
                    continue;
                }

                JsonObject entry = new() { ["type"] = library.IsProject ? "project" : "package" };
                if (library.IsProject)
                {
                    entry["framework"] = ".NETCoreApp,Version=v10.0";
                }

                if (library.Dependencies.Length > 0)
                {
                    JsonObject dependencies = [];
                    foreach (string dependency in library.Dependencies)
                    {
                        dependencies[dependency] = VersionOf(dependency);
                    }

                    entry["dependencies"] = dependencies;
                }

                entry[library.IsProject ? "compile" : "runtime"] = new JsonObject { ["lib/net10.0/" + library.Name + ".dll"] = new JsonObject() };
                if (library.FrameworkReferences.Length > 0)
                {
                    entry["frameworkReferences"] = new JsonArray([.. library.FrameworkReferences.Select(static name => (JsonNode?)JsonValue.Create(name))]);
                }

                entries[library.Name + "/" + library.Version] = entry;
            }

            targets[target] = entries;
        }

        JsonObject libraries = [];
        foreach (Library library in _libraries)
        {
            JsonObject entry = new() { ["type"] = library.IsProject ? "project" : "package" };
            if (library.IsProject)
            {
                string path = "../" + library.Name + "/" + library.Name + ".csproj";
                entry["path"] = path;
                entry["msbuildProject"] = path;
            }
            else
            {
                entry["sha512"] = "fixture";
                entry["path"] = library.Name.ToLowerInvariant() + "/" + library.Version;
            }

            libraries[library.Name + "/" + library.Version] = entry;
        }

        JsonArray groupItems = [];
        JsonObject projectDependencies = [];
        JsonObject projectReferences = [];
        foreach ((string name, bool isPrivate) in _direct)
        {
            Library library = Find(name);
            groupItems.Add(name + " >= " + library.Version);
            if (library.IsProject)
            {
                string absolute = Path.GetFullPath(Path.Combine(ProjectDirectory, "..", name, name + ".csproj"));
                JsonObject reference = new() { ["projectPath"] = absolute };
                if (isPrivate)
                {
                    reference["privateAssets"] = "all";
                }

                projectReferences[absolute] = reference;
            }
            else
            {
                JsonObject dependency = new();
                if (isPrivate)
                {
                    dependency["suppressParent"] = "All";
                }

                dependency["target"] = "Package";
                dependency["version"] = "[" + library.Version + ", )";
                projectDependencies[name] = dependency;
            }
        }

        JsonObject frameworkReferences = [];
        foreach (string name in _rootFrameworks)
        {
            frameworkReferences[name] = name == "Microsoft.NETCore.App" ? new JsonObject { ["privateAssets"] = "all" } : new JsonObject();
        }

        JsonObject packageFolders = [];
        foreach (string folder in _packageFolders)
        {
            packageFolders[folder] = new JsonObject();
        }

        string projectFile = Path.Combine(ProjectDirectory, _projectName + ".csproj");
        JsonObject root = new()
        {
            ["version"] = 4,
            ["targets"] = targets,
            ["libraries"] = libraries,
            ["projectFileDependencyGroups"] = new JsonObject { [Framework] = groupItems },
            ["packageFolders"] = packageFolders,
            ["project"] = new JsonObject
            {
                ["version"] = "1.0.0",
                ["restore"] = new JsonObject
                {
                    ["projectUniqueName"] = projectFile,
                    ["projectName"] = _projectName,
                    ["projectPath"] = projectFile,
                    ["projectStyle"] = "PackageReference",
                    ["frameworks"] = new JsonObject { [Framework] = new JsonObject { ["targetAlias"] = Framework, ["projectReferences"] = projectReferences } },
                },
                ["frameworks"] = new JsonObject
                {
                    [Framework] = new JsonObject
                    {
                        ["targetAlias"] = Framework,
                        ["dependencies"] = projectDependencies,
                        ["frameworkReferences"] = frameworkReferences,
                    },
                },
            },
        };

        return root.ToJsonString(new JsonSerializerOptions { WriteIndented = true });
    }

    /// <summary>Writes <c>obj/project.assets.json</c> below <paramref name="projectFolder"/> and returns its path.</summary>
    public string WriteTo(string projectFolder)
    {
        string obj = Path.Combine(projectFolder, "obj");
        Directory.CreateDirectory(obj);
        string file = Path.Combine(obj, "project.assets.json");
        File.WriteAllText(file, ToJson());
        return file;
    }

    private Library Find(string name)
    {
        return _libraries.First(library => library.Name == name);
    }

    private string VersionOf(string name)
    {
        // A dependency that is not a library of the fixture models a package that is pruned from the target.
        return _libraries.FirstOrDefault(library => library.Name == name)?.Version ?? "10.0.0";
    }

    private sealed record Library(string Name, string Version, bool IsProject, string[] Dependencies, string[] FrameworkReferences, string[]? Targets);
}
