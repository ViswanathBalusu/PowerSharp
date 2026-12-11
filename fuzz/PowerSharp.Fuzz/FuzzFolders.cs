// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz;

/// <summary>Finds the folders of the harness inside the repository (<c>fuzz/regressions</c>, <c>fuzz/seeds</c>) from where the tool runs.</summary>
internal static class FuzzFolders
{
    /// <summary>The folder of the regression inputs, below <c>fuzz/</c> (FR-TST-215).</summary>
    public const string Regressions = "regressions";

    /// <summary>The folder of the seed corpora, below <c>fuzz/</c> (FR-TST-216).</summary>
    public const string Seeds = "seeds";

    /// <summary>
    /// Looks for <c>fuzz/&lt;name&gt;</c> in the folders above the tool's assembly and above the current directory, nearest first. A tool
    /// that runs from <c>artifacts/</c> or <c>bin/</c> of the repository, and a test assembly in its output folder, both find the
    /// repository's folder.
    /// </summary>
    /// <param name="name">The folder name below <c>fuzz/</c>.</param>
    /// <returns>The full path, or <see langword="null"/> when no folder above the starting points has it.</returns>
    public static string? Find(string name)
    {
        foreach (string start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (DirectoryInfo? directory = new(start); directory is not null; directory = directory.Parent)
            {
                string candidate = Path.Combine(directory.FullName, "fuzz", name);
                if (Directory.Exists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }
}
