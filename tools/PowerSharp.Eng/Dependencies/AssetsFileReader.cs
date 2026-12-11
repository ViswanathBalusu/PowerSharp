// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;

namespace PowerSharp.Eng.Dependencies;

/// <summary>Thrown when a <c>project.assets.json</c> is missing or cannot be read.</summary>
internal sealed class AssetsFileException : Exception
{
    public AssetsFileException(string message)
        : base(message)
    {
    }
}

/// <summary>
/// Reads the runtime closure of a project from its <c>obj/project.assets.json</c> (FR-PLT-005, T02.02.02). Every target
/// (<c>net10.0</c> and <c>net10.0/&lt;rid&gt;</c>) is walked from the direct dependencies of the project; direct
/// dependencies with <c>suppressParent: All</c> (<c>PrivateAssets="all"</c>, analyzers, build tooling, implicit packages)
/// and project references with <c>privateAssets: all</c> are skipped together with everything that is reachable only
/// through them. For every item the shortest chain from the project is recorded; framework references are returned
/// separately.
/// </summary>
internal static class AssetsFileReader
{
    private const string RootHolder = "";

    /// <summary>Reads the assets file at <paramref name="assetsFile"/>.</summary>
    public static RuntimeClosure Read(string assetsFile)
    {
        string fullPath = Path.GetFullPath(assetsFile);
        if (!File.Exists(fullPath))
        {
            throw new AssetsFileException($"{assetsFile}: project.assets.json not found; restore the project first");
        }

        return Parse(File.ReadAllText(fullPath), fullPath);
    }

    /// <summary>Reads assets JSON. <paramref name="sourceName"/> names the file in messages.</summary>
    public static RuntimeClosure Parse(string json, string sourceName)
    {
        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException exception)
        {
            throw new AssetsFileException($"{sourceName}: not valid JSON: {exception.Message}");
        }

        using (document)
        {
            JsonElement root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("targets", out JsonElement targets) || targets.ValueKind != JsonValueKind.Object)
            {
                throw new AssetsFileException($"{sourceName}: not a project.assets.json (no \"targets\" object)");
            }

            ProjectInfo project = ReadProject(root, sourceName);
            Dictionary<string, LibraryInfo> libraries = ReadLibraries(root);
            Dictionary<string, List<string>> directDependencies = ReadDirectDependencies(root);

            Dictionary<string, ItemBuilder> items = new(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, FrameworkBuilder> frameworks = new(StringComparer.OrdinalIgnoreCase);

            List<JsonProperty> targetList = [.. targets.EnumerateObject()];
            targetList.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
            foreach (JsonProperty target in targetList)
            {
                WalkTarget(target, project, libraries, directDependencies, items, frameworks);
            }

            List<ClosureItem> closureItems = [.. items.Values.Select(static builder => builder.Build())];
            closureItems.Sort(CompareItems);
            List<ClosureFrameworkReference> closureFrameworks = [.. frameworks.Values.Select(static builder => builder.Build())];
            closureFrameworks.Sort(static (left, right) => string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

            return new RuntimeClosure(project.Name, project.ProjectFile, sourceName, ReadPackageFolders(root), closureItems, closureFrameworks);
        }
    }

    private static void WalkTarget(
        JsonProperty target,
        ProjectInfo project,
        Dictionary<string, LibraryInfo> libraries,
        Dictionary<string, List<string>> directDependencies,
        Dictionary<string, ItemBuilder> items,
        Dictionary<string, FrameworkBuilder> frameworks)
    {
        string targetName = target.Name;
        int slash = targetName.IndexOf('/', StringComparison.Ordinal);
        string framework = slash < 0 ? targetName : targetName[..slash];

        Dictionary<string, JsonElement> entries = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> keyByName = new(StringComparer.OrdinalIgnoreCase);
        foreach (JsonProperty library in target.Value.EnumerateObject())
        {
            entries[library.Name] = library.Value;
            int separator = library.Name.IndexOf('/', StringComparison.Ordinal);
            keyByName[separator < 0 ? library.Name : library.Name[..separator]] = library.Name;
        }

        // Framework references of the project itself (the platform framework is private to it but still part of the audit).
        List<string> rootChain = [project.Name];
        foreach (string name in project.FrameworkReferences(framework))
        {
            AddFramework(frameworks, name, rootChain, RootHolder);
        }

        Dictionary<string, List<string>> chains = new(StringComparer.OrdinalIgnoreCase);
        Queue<string> queue = new();
        List<string> roots = Lookup(directDependencies, framework) ?? [];
        foreach (string name in roots.Order(StringComparer.OrdinalIgnoreCase))
        {
            if (!keyByName.TryGetValue(name, out string? key) || chains.ContainsKey(key))
            {
                continue;
            }

            if (project.IsPrivate(framework, name, libraries.GetValueOrDefault(key)))
            {
                continue;
            }

            chains[key] = [project.Name, Display(key, libraries)];
            queue.Enqueue(key);
        }

        while (queue.Count > 0)
        {
            string key = queue.Dequeue();
            JsonElement entry = entries[key];
            List<string> chain = chains[key];
            List<string> dependencyKeys = [];

            if (entry.TryGetProperty("dependencies", out JsonElement dependencies) && dependencies.ValueKind == JsonValueKind.Object)
            {
                foreach (string name in dependencies.EnumerateObject().Select(static property => property.Name).Order(StringComparer.OrdinalIgnoreCase))
                {
                    // A dependency that is not in the target was pruned (it comes with the shared framework).
                    if (!keyByName.TryGetValue(name, out string? dependencyKey))
                    {
                        continue;
                    }

                    dependencyKeys.Add(dependencyKey);
                    if (!chains.ContainsKey(dependencyKey))
                    {
                        chains[dependencyKey] = [.. chain, Display(dependencyKey, libraries)];
                        queue.Enqueue(dependencyKey);
                    }
                }
            }

            if (entry.TryGetProperty("frameworkReferences", out JsonElement references) && references.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement reference in references.EnumerateArray())
                {
                    if (reference.GetString() is { Length: > 0 } name)
                    {
                        AddFramework(frameworks, name, chain, key);
                    }
                }
            }

            RecordItem(items, key, libraries, chain, targetName, dependencyKeys);
        }
    }

    private static void RecordItem(Dictionary<string, ItemBuilder> items, string key, Dictionary<string, LibraryInfo> libraries, List<string> chain, string targetName, List<string> dependencyKeys)
    {
        if (!items.TryGetValue(key, out ItemBuilder? builder))
        {
            int separator = key.IndexOf('/', StringComparison.Ordinal);
            string name = separator < 0 ? key : key[..separator];
            string version = separator < 0 ? string.Empty : key[(separator + 1)..];
            ClosureItemKind kind = libraries.TryGetValue(key, out LibraryInfo? library) && library.IsProject ? ClosureItemKind.Project : ClosureItemKind.Package;
            builder = new ItemBuilder(name, version, kind, chain);
            items[key] = builder;
        }
        else if (chain.Count < builder.Chain.Count)
        {
            builder.Chain = chain;
        }

        builder.Targets.Add(targetName);
        foreach (string dependencyKey in dependencyKeys)
        {
            builder.DependencyKeys.Add(dependencyKey);
        }
    }

    private static void AddFramework(Dictionary<string, FrameworkBuilder> frameworks, string name, List<string> holderChain, string holderKey)
    {
        List<string> chain = [.. holderChain, name];
        if (!frameworks.TryGetValue(name, out FrameworkBuilder? builder))
        {
            builder = new FrameworkBuilder(name, chain);
            frameworks[name] = builder;
        }
        else if (chain.Count < builder.Chain.Count)
        {
            builder.Chain = chain;
        }

        builder.HolderKeys.Add(holderKey);
    }

    private static string Display(string key, Dictionary<string, LibraryInfo> libraries)
    {
        int separator = key.IndexOf('/', StringComparison.Ordinal);
        string name = separator < 0 ? key : key[..separator];
        string version = separator < 0 ? string.Empty : key[(separator + 1)..];
        return libraries.TryGetValue(key, out LibraryInfo? library) && library.IsProject ? name : name + " " + version;
    }

    private static int CompareItems(ClosureItem left, ClosureItem right)
    {
        int byName = string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        return byName != 0 ? byName : string.CompareOrdinal(left.Version, right.Version);
    }

    private static T? Lookup<T>(Dictionary<string, T> map, string framework)
        where T : class
    {
        if (map.TryGetValue(framework, out T? value))
        {
            return value;
        }

        return map.Count == 1 ? map.Values.First() : null;
    }

    private static ProjectInfo ReadProject(JsonElement root, string sourceName)
    {
        string? name = null;
        string? path = null;
        Dictionary<string, HashSet<string>> suppressed = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> frameworkReferences = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, HashSet<string>> privateProjectPaths = new(StringComparer.OrdinalIgnoreCase);

        if (root.TryGetProperty("project", out JsonElement project) && project.ValueKind == JsonValueKind.Object)
        {
            if (project.TryGetProperty("restore", out JsonElement restore) && restore.ValueKind == JsonValueKind.Object)
            {
                name = GetString(restore, "projectName");
                path = GetString(restore, "projectPath");
                if (restore.TryGetProperty("frameworks", out JsonElement restoreFrameworks) && restoreFrameworks.ValueKind == JsonValueKind.Object)
                {
                    foreach (JsonProperty framework in restoreFrameworks.EnumerateObject())
                    {
                        HashSet<string> privatePaths = new(StringComparer.OrdinalIgnoreCase);
                        privateProjectPaths[framework.Name] = privatePaths;
                        if (framework.Value.TryGetProperty("projectReferences", out JsonElement references) && references.ValueKind == JsonValueKind.Object)
                        {
                            foreach (JsonProperty reference in references.EnumerateObject())
                            {
                                if (string.Equals(GetString(reference.Value, "privateAssets"), "all", StringComparison.OrdinalIgnoreCase))
                                {
                                    privatePaths.Add(NormalizePath(reference.Name));
                                }
                            }
                        }
                    }
                }
            }

            if (project.TryGetProperty("frameworks", out JsonElement frameworks) && frameworks.ValueKind == JsonValueKind.Object)
            {
                foreach (JsonProperty framework in frameworks.EnumerateObject())
                {
                    HashSet<string> suppressedNames = new(StringComparer.OrdinalIgnoreCase);
                    suppressed[framework.Name] = suppressedNames;
                    if (framework.Value.TryGetProperty("dependencies", out JsonElement dependencies) && dependencies.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty dependency in dependencies.EnumerateObject())
                        {
                            if (string.Equals(GetString(dependency.Value, "suppressParent"), "all", StringComparison.OrdinalIgnoreCase))
                            {
                                suppressedNames.Add(dependency.Name);
                            }
                        }
                    }

                    HashSet<string> names = new(StringComparer.OrdinalIgnoreCase);
                    frameworkReferences[framework.Name] = names;
                    if (framework.Value.TryGetProperty("frameworkReferences", out JsonElement references) && references.ValueKind == JsonValueKind.Object)
                    {
                        foreach (JsonProperty reference in references.EnumerateObject())
                        {
                            names.Add(reference.Name);
                        }
                    }
                }
            }
        }

        name ??= InferProjectName(sourceName);
        string? projectDirectory = path is null ? null : Path.GetDirectoryName(path);
        return new ProjectInfo(name, path, projectDirectory, suppressed, frameworkReferences, privateProjectPaths);
    }

    private static string InferProjectName(string sourceName)
    {
        // <project>/obj/project.assets.json
        string? objDirectory = Path.GetDirectoryName(Path.GetFullPath(sourceName));
        string? projectDirectory = objDirectory is null ? null : Path.GetDirectoryName(objDirectory);
        return projectDirectory is null ? "(unknown project)" : Path.GetFileName(projectDirectory);
    }

    private static Dictionary<string, LibraryInfo> ReadLibraries(JsonElement root)
    {
        Dictionary<string, LibraryInfo> libraries = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("libraries", out JsonElement list) && list.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty library in list.EnumerateObject())
            {
                bool isProject = string.Equals(GetString(library.Value, "type"), "project", StringComparison.OrdinalIgnoreCase);
                libraries[library.Name] = new LibraryInfo(isProject, GetString(library.Value, "msbuildProject") ?? GetString(library.Value, "path"));
            }
        }

        return libraries;
    }

    private static Dictionary<string, List<string>> ReadDirectDependencies(JsonElement root)
    {
        Dictionary<string, List<string>> groups = new(StringComparer.OrdinalIgnoreCase);
        if (root.TryGetProperty("projectFileDependencyGroups", out JsonElement list) && list.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty group in list.EnumerateObject())
            {
                List<string> names = [];
                foreach (JsonElement item in group.Value.EnumerateArray())
                {
                    string text = item.GetString() ?? string.Empty;
                    int space = text.IndexOf(' ', StringComparison.Ordinal);
                    string name = (space < 0 ? text : text[..space]).Trim();
                    if (name.Length > 0)
                    {
                        names.Add(name);
                    }
                }

                groups[group.Name] = names;
            }
        }

        return groups;
    }

    private static List<string> ReadPackageFolders(JsonElement root)
    {
        List<string> folders = [];
        if (root.TryGetProperty("packageFolders", out JsonElement list) && list.ValueKind == JsonValueKind.Object)
        {
            foreach (JsonProperty folder in list.EnumerateObject())
            {
                folders.Add(folder.Name);
            }
        }

        return folders;
    }

    private static string? GetString(JsonElement element, string name)
    {
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static string NormalizePath(string path)
    {
        try
        {
            return Path.GetFullPath(path).Replace('\\', '/').TrimEnd('/');
        }
        catch (ArgumentException)
        {
            return path.Replace('\\', '/');
        }
    }

    private sealed class LibraryInfo
    {
        public LibraryInfo(bool isProject, string? projectPath)
        {
            IsProject = isProject;
            ProjectPath = projectPath;
        }

        public bool IsProject { get; }

        /// <summary>For a project library: the path of the project file, relative to the referencing project.</summary>
        public string? ProjectPath { get; }
    }

    private sealed class ProjectInfo
    {
        private readonly Dictionary<string, HashSet<string>> _suppressed;
        private readonly Dictionary<string, HashSet<string>> _frameworkReferences;
        private readonly Dictionary<string, HashSet<string>> _privateProjectPaths;

        public ProjectInfo(
            string name,
            string? projectFile,
            string? projectDirectory,
            Dictionary<string, HashSet<string>> suppressed,
            Dictionary<string, HashSet<string>> frameworkReferences,
            Dictionary<string, HashSet<string>> privateProjectPaths)
        {
            Name = name;
            ProjectFile = projectFile;
            ProjectDirectory = projectDirectory;
            _suppressed = suppressed;
            _frameworkReferences = frameworkReferences;
            _privateProjectPaths = privateProjectPaths;
        }

        public string Name { get; }

        public string? ProjectFile { get; }

        public string? ProjectDirectory { get; }

        public IEnumerable<string> FrameworkReferences(string framework)
        {
            return (Lookup(_frameworkReferences, framework) ?? []).Order(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>True when the direct dependency <paramref name="name"/> does not flow to consumers (private package or project).</summary>
        public bool IsPrivate(string framework, string name, LibraryInfo? library)
        {
            if (Lookup(_suppressed, framework)?.Contains(name) == true)
            {
                return true;
            }

            if (library is { IsProject: true, ProjectPath: not null } && Lookup(_privateProjectPaths, framework) is { Count: > 0 } privatePaths)
            {
                string libraryPath = ProjectDirectory is null ? library.ProjectPath : Path.Combine(ProjectDirectory, library.ProjectPath);
                return privatePaths.Contains(NormalizePath(libraryPath));
            }

            return false;
        }
    }

    private sealed class ItemBuilder
    {
        public ItemBuilder(string name, string version, ClosureItemKind kind, List<string> chain)
        {
            Name = name;
            Version = version;
            Kind = kind;
            Chain = chain;
        }

        public string Name { get; }

        public string Version { get; }

        public ClosureItemKind Kind { get; }

        public List<string> Chain { get; set; }

        public SortedSet<string> Targets { get; } = new(StringComparer.Ordinal);

        public SortedSet<string> DependencyKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public ClosureItem Build()
        {
            return new ClosureItem(Name, Version, Kind, Chain, [.. Targets], [.. DependencyKeys]);
        }
    }

    private sealed class FrameworkBuilder
    {
        public FrameworkBuilder(string name, List<string> chain)
        {
            Name = name;
            Chain = chain;
        }

        public string Name { get; }

        public List<string> Chain { get; set; }

        public SortedSet<string> HolderKeys { get; } = new(StringComparer.OrdinalIgnoreCase);

        public ClosureFrameworkReference Build()
        {
            return new ClosureFrameworkReference(Name, Chain, [.. HolderKeys]);
        }
    }
}
