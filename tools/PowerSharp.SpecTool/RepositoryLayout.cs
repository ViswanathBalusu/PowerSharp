namespace PowerSharp.SpecTool;

/// <summary>Locates the documents the tool reads and writes inside a repository checkout.</summary>
internal sealed class RepositoryLayout
{
    /// <summary>Initializes a new instance of the <see cref="RepositoryLayout"/> class.</summary>
    /// <param name="root">Repository root directory.</param>
    public RepositoryLayout(string root)
    {
        Root = Path.GetFullPath(root);
    }

    /// <summary>Gets the absolute repository root.</summary>
    public string Root { get; }

    /// <summary>Gets the spec directory (<c>docs/spec</c>).</summary>
    public string SpecDirectory => Path.Combine(Root, "docs", "spec");

    /// <summary>Gets the spec index (<c>docs/spec/README.md</c>) that holds the chapter and area-code table.</summary>
    public string SpecIndexPath => Path.Combine(SpecDirectory, "README.md");

    /// <summary>Gets the backlog directory (<c>docs/backlog</c>).</summary>
    public string BacklogDirectory => Path.Combine(Root, "docs", "backlog");

    /// <summary>Gets the Aspose.Slides inventory (<c>api-surface.json</c>) used for coverage checks only.</summary>
    public string InventoryPath => Path.Combine(Root, "docs", "research", "aspose-slides-inspection", "api-surface.json");

    /// <summary>Gets the standards index (<c>docs/standards/README.md</c>) whose keys spec citations must match.</summary>
    public string StandardsIndexPath => Path.Combine(Root, "docs", "standards", "README.md");

    /// <summary>Gets the owner decisions file (<c>docs/decisions.md</c>) that open questions link to.</summary>
    public string DecisionsPath => Path.Combine(Root, "docs", "decisions.md");

    /// <summary>Gets the generated status report path.</summary>
    public string StatusPath => Path.Combine(BacklogDirectory, "STATUS.md");

    /// <summary>Gets the generated machine-readable backlog index path.</summary>
    public string IndexPath => Path.Combine(BacklogDirectory, "index.json");

    /// <summary>Gets a value indicating whether the spec index and backlog directory exist.</summary>
    public bool IsValid => File.Exists(SpecIndexPath) && Directory.Exists(BacklogDirectory);

    /// <summary>Walks up from <paramref name="start"/> to the first directory that holds <c>docs/spec/README.md</c> and <c>docs/backlog</c>.</summary>
    /// <param name="start">Directory to start from.</param>
    /// <returns>The layout, or <see langword="null"/> when no ancestor qualifies.</returns>
    public static RepositoryLayout? Discover(string start)
    {
        DirectoryInfo? directory = new(Path.GetFullPath(start));
        while (directory is not null)
        {
            RepositoryLayout candidate = new(directory.FullName);
            if (candidate.IsValid)
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }

    /// <summary>Returns <paramref name="path"/> relative to the root, with forward slashes.</summary>
    /// <param name="path">An absolute or root-relative path.</param>
    /// <returns>The repository-relative path.</returns>
    public string Relative(string path)
    {
        return Path.GetRelativePath(Root, Path.GetFullPath(path, Root)).Replace('\\', '/');
    }
}
