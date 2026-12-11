// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Finds the real project and MSBuild files of the repository (never the policy fixtures, build output or Aspose.Slides).</summary>
internal static class RepoProjects
{
    private static readonly string[] s_projectFolders = ["src", "tests", "tools", "benchmarks", "fuzz", "samples", "apps"];

    private static readonly string[] s_skippedFolders = ["Fixtures", "bin", "obj", "node_modules", ".git", ".vs"];

    /// <summary>Every <c>.csproj</c>, <c>.fsproj</c> and <c>.vbproj</c> below the project folders of the repository.</summary>
    public static IReadOnlyList<string> ProjectFiles()
    {
        List<string> projects = [];
        foreach (string folder in s_projectFolders)
        {
            Collect(RepoPaths.Combine(folder), ["*.csproj", "*.fsproj", "*.vbproj"], projects);
        }

        projects.Sort(StringComparer.Ordinal);
        return projects;
    }

    /// <summary>Project files plus every <c>.props</c> and <c>.targets</c> file of the repository's build infrastructure.</summary>
    public static IReadOnlyList<string> MSBuildFiles()
    {
        List<string> files = [.. ProjectFiles()];
        foreach (string folder in s_projectFolders)
        {
            Collect(RepoPaths.Combine(folder), ["*.props", "*.targets"], files);
        }

        Collect(RepoPaths.Combine("eng"), ["*.props", "*.targets"], files);
        foreach (string pattern in new[] { "*.props", "*.targets" })
        {
            files.AddRange(Directory.EnumerateFiles(RepoPaths.Root, pattern, SearchOption.TopDirectoryOnly));
        }

        files.Sort(StringComparer.Ordinal);
        return files;
    }

    private static void Collect(string directory, string[] patterns, List<string> files)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (string pattern in patterns)
        {
            files.AddRange(Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly));
        }

        foreach (string child in Directory.EnumerateDirectories(directory))
        {
            if (Array.IndexOf(s_skippedFolders, Path.GetFileName(child)) < 0)
            {
                Collect(child, patterns, files);
            }
        }
    }
}
