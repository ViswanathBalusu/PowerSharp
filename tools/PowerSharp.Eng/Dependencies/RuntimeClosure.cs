// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Dependencies;

/// <summary>What a node of a dependency closure is.</summary>
internal enum ClosureItemKind
{
    /// <summary>A NuGet package.</summary>
    Package,

    /// <summary>A project reference (another PowerSharp project of the repository).</summary>
    Project,
}

/// <summary>One package or project of a runtime closure with the shortest chain that brings it in.</summary>
internal sealed class ClosureItem
{
    /// <summary>The separator of a chain as printed in findings and reports.</summary>
    public const string ChainSeparator = " → ";

    public ClosureItem(string name, string version, ClosureItemKind kind, IReadOnlyList<string> chain, IReadOnlyList<string> targets, IReadOnlyList<string> dependencyKeys)
    {
        Name = name;
        Version = version;
        Kind = kind;
        Chain = chain;
        Targets = targets;
        DependencyKeys = dependencyKeys;
    }

    public string Name { get; }

    public string Version { get; }

    public ClosureItemKind Kind { get; }

    /// <summary>The key used inside the assets file: <c>Name/Version</c>.</summary>
    public string Key => Name + "/" + Version;

    /// <summary>The nodes from the audited project to this item, as text: the project name, then <c>Name Version</c> for packages and <c>Name</c> for projects.</summary>
    public IReadOnlyList<string> Chain { get; }

    /// <summary>The chain as one line, for example <c>PowerSharp.Ai → Microsoft.Extensions.AI.Abstractions 11.1.0</c>.</summary>
    public string ChainText => string.Join(ChainSeparator, Chain);

    /// <summary>The assets-file targets (<c>net10.0</c>, <c>net10.0/win-x64</c>, ...) in which the item is part of the closure.</summary>
    public IReadOnlyList<string> Targets { get; }

    /// <summary>The keys of the items this item depends on.</summary>
    public IReadOnlyList<string> DependencyKeys { get; }

    /// <summary>The name and version as printed in messages: <c>Foo 1.2.3</c> for a package, the name for a project.</summary>
    public string Display => Kind == ClosureItemKind.Package ? Name + " " + Version : Name;
}

/// <summary>A shared framework reference of the audited project or of an item in its closure.</summary>
internal sealed class ClosureFrameworkReference
{
    public ClosureFrameworkReference(string name, IReadOnlyList<string> chain, IReadOnlyList<string> holderKeys)
    {
        Name = name;
        Chain = chain;
        HolderKeys = holderKeys;
    }

    /// <summary>The framework name, for example <c>Microsoft.AspNetCore.App</c>.</summary>
    public string Name { get; }

    /// <summary>The shortest chain from the project to the framework reference (it ends with the framework name).</summary>
    public IReadOnlyList<string> Chain { get; }

    public string ChainText => string.Join(ClosureItem.ChainSeparator, Chain);

    /// <summary>The keys of the closure items that declare the reference; the empty string stands for the audited project itself.</summary>
    public IReadOnlyList<string> HolderKeys { get; }
}

/// <summary>
/// The runtime dependency closure of one project (FR-PLT-005): every package and project reachable from its
/// direct dependencies in any target of its <c>project.assets.json</c>, without the references that are private
/// (<c>PrivateAssets="all"</c>, analyzers, build tooling) and without everything reachable only through them.
/// </summary>
internal sealed class RuntimeClosure
{
    private readonly Dictionary<string, ClosureItem> _byKey;

    public RuntimeClosure(
        string projectName,
        string? projectPath,
        string assetsFile,
        IReadOnlyList<string> packageFolders,
        IReadOnlyList<ClosureItem> items,
        IReadOnlyList<ClosureFrameworkReference> frameworkReferences)
    {
        ProjectName = projectName;
        ProjectPath = projectPath;
        AssetsFile = assetsFile;
        PackageFolders = packageFolders;
        Items = items;
        FrameworkReferences = frameworkReferences;
        _byKey = new Dictionary<string, ClosureItem>(StringComparer.OrdinalIgnoreCase);
        foreach (ClosureItem item in items)
        {
            _byKey[item.Key] = item;
        }
    }

    /// <summary>The audited project (the assets file's project name).</summary>
    public string ProjectName { get; }

    /// <summary>The path of the project file recorded by restore, or null.</summary>
    public string? ProjectPath { get; }

    /// <summary>The assets file the closure was read from.</summary>
    public string AssetsFile { get; }

    /// <summary>The NuGet package folders recorded by restore (the global packages folder first).</summary>
    public IReadOnlyList<string> PackageFolders { get; }

    /// <summary>Every package and project in the closure, sorted by name and version.</summary>
    public IReadOnlyList<ClosureItem> Items { get; }

    /// <summary>The packages of <see cref="Items"/>.</summary>
    public IEnumerable<ClosureItem> Packages => Items.Where(static item => item.Kind == ClosureItemKind.Package);

    /// <summary>The project references of <see cref="Items"/>.</summary>
    public IEnumerable<ClosureItem> Projects => Items.Where(static item => item.Kind == ClosureItemKind.Project);

    /// <summary>The shared framework references, sorted by name.</summary>
    public IReadOnlyList<ClosureFrameworkReference> FrameworkReferences { get; }

    /// <summary>The first item with this name (names are case-insensitive), or null.</summary>
    public ClosureItem? Find(string name)
    {
        return Items.FirstOrDefault(item => string.Equals(item.Name, name, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>The keys of every item that can be reached from <paramref name="starts"/> by following dependencies (the starts themselves are included only when they are reachable from another start).</summary>
    public HashSet<string> ReachableKeys(IEnumerable<ClosureItem> starts)
    {
        HashSet<string> reached = new(StringComparer.OrdinalIgnoreCase);
        Queue<ClosureItem> queue = new();
        foreach (ClosureItem start in starts)
        {
            queue.Enqueue(start);
        }

        while (queue.Count > 0)
        {
            ClosureItem item = queue.Dequeue();
            foreach (string key in item.DependencyKeys)
            {
                if (_byKey.TryGetValue(key, out ClosureItem? dependency) && reached.Add(dependency.Key))
                {
                    queue.Enqueue(dependency);
                }
            }
        }

        return reached;
    }

    /// <summary>
    /// True when a dependency held by the items <paramref name="holderKeys"/> (the empty key is the audited project)
    /// passes the scope of a scoped allow-list entry: the audited project itself is named, or a holder is a named
    /// project or package of the closure, or is reached through one (spec 02 section 2.1: "a project that references
    /// the named package inherits what it brings in").
    /// </summary>
    public bool IsAllowedByScope(AllowListEntry entry, IEnumerable<string> holderKeys)
    {
        if (entry.IsAllowedIn(ProjectName))
        {
            return true;
        }

        List<ClosureItem> allowedItems = [.. Items.Where(item => entry.IsAllowedIn(item.Name))];
        if (allowedItems.Count == 0)
        {
            return false;
        }

        HashSet<string> reachable = ReachableKeys(allowedItems);
        foreach (ClosureItem allowed in allowedItems)
        {
            reachable.Add(allowed.Key);
        }

        return holderKeys.Any(reachable.Contains);
    }
}
