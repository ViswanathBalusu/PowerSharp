namespace PowerSharp.CorpusTool;

/// <summary>The locations of the corpus files inside a repository (spec 36 section 3.3).</summary>
/// <param name="Root">The repository root.</param>
internal sealed record CorpusLayout(string Root)
{
    /// <summary>Gets the repository-relative path of the manifest schema.</summary>
    public const string SchemaRelativePath = "corpus/manifest.schema.json";

    /// <summary>Gets the repository-relative directory that holds one manifest per source group.</summary>
    public const string ManifestRelativeDirectory = "corpus/manifest";

    /// <summary>Gets the manifest schema file (<c>corpus/manifest.schema.json</c>).</summary>
    public string SchemaPath => Path.Combine(Root, "corpus", "manifest.schema.json");

    /// <summary>Gets the directory of the manifests (<c>corpus/manifest</c>).</summary>
    public string ManifestDirectory => Path.Combine(Root, "corpus", "manifest");

    /// <summary>Finds the repository root: the nearest ancestor of a directory that has a <c>corpus</c> directory.</summary>
    /// <param name="start">The directory to start from.</param>
    /// <returns>The layout, or <see langword="null"/> when no ancestor has a corpus directory.</returns>
    public static CorpusLayout? Discover(string start)
    {
        for (DirectoryInfo? directory = new(Path.GetFullPath(start)); directory is not null; directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, "corpus")))
            {
                return new CorpusLayout(directory.FullName);
            }
        }

        return null;
    }

    /// <summary>Returns a path relative to the repository root, with forward slashes.</summary>
    /// <param name="path">An absolute path inside the repository.</param>
    /// <returns>The relative path.</returns>
    public string Relative(string path)
    {
        return Path.GetRelativePath(Root, path).Replace('\\', '/');
    }
}
