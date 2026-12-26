// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Samples;

/// <summary>One sample project: <c>samples/&lt;Area&gt;/&lt;Name&gt;/&lt;Name&gt;.csproj</c> and its transcript file.</summary>
/// <param name="Name">The folder of the project relative to the samples folder, with <c>/</c> separators.</param>
/// <param name="ProjectPath">The full path of the project file.</param>
/// <param name="ExpectedPath">The full path of the sibling <c>&lt;Name&gt;.expected.txt</c> (it may not exist).</param>
internal sealed record SampleProject(string Name, string ProjectPath, string ExpectedPath)
{
    /// <summary>The folder that contains the project file.</summary>
    public string Folder => Path.GetDirectoryName(ProjectPath)!;
}

/// <summary>Finds the sample projects of a repository.</summary>
internal static class SampleDiscovery
{
    /// <summary>The suffix of the file that holds the exact standard output of a sample.</summary>
    public const string ExpectedSuffix = ".expected.txt";

    /// <summary>
    /// Every <c>*.csproj</c> below <paramref name="samplesFolder"/> outside <c>bin</c>, <c>obj</c> and <c>node_modules</c>,
    /// ordered by ordinal comparison of the relative path so that the order never depends on the file system. A project of the SDK
    /// <c>Microsoft.NET.Sdk.WebAssembly</c> runs in a page and has no transcript, so it is left out; its own script drives it.
    /// </summary>
    public static IReadOnlyList<SampleProject> Find(string samplesFolder)
    {
        ArgumentException.ThrowIfNullOrEmpty(samplesFolder);
        string root = Path.GetFullPath(samplesFolder);
        List<SampleProject> samples = [];
        foreach (string project in Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(root, project).Replace('\\', '/');
            string[] segments = relative.Split('/');
            if (segments.Take(segments.Length - 1).Any(static segment => segment is "bin" or "obj" or "node_modules"))
            {
                continue;
            }

            if (File.ReadLines(project).Any(static line => line.Contains("Sdk=\"Microsoft.NET.Sdk.WebAssembly\"", StringComparison.Ordinal)))
            {
                continue;
            }

            string folder = Path.GetDirectoryName(project)!;
            string name = Path.GetFileNameWithoutExtension(project);
            string display = Path.GetRelativePath(root, folder).Replace('\\', '/');
            samples.Add(new SampleProject(display == "." ? name : display, project, Path.Combine(folder, name + ExpectedSuffix)));
        }

        samples.Sort(static (left, right) => string.CompareOrdinal(left.Name, right.Name));
        return samples;
    }

    /// <summary>The nearest folder at or above <paramref name="start"/> that holds <c>PowerSharp.slnx</c>, or <see langword="null"/>.</summary>
    public static string? FindRepositoryRoot(string start)
    {
        string? folder = Path.GetFullPath(start);
        while (folder is not null)
        {
            if (File.Exists(Path.Combine(folder, "PowerSharp.slnx")))
            {
                return folder;
            }

            folder = Path.GetDirectoryName(folder);
        }

        return null;
    }
}
