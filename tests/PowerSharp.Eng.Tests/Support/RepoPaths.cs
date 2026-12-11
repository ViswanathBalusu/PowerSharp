// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Eng.Tests.Support;

/// <summary>Locates the repository the tests run in.</summary>
internal static class RepoPaths
{
    private static readonly Lazy<string> s_root = new(FindRoot);

    /// <summary>The repository root: the folder that holds global.json and AGENTS.md.</summary>
    public static string Root => s_root.Value;

    /// <summary>The folder of the fixtures (tests/PowerSharp.Eng.Tests/Fixtures).</summary>
    public static string Fixtures => Path.Combine(Root, "tests", "PowerSharp.Eng.Tests", "Fixtures");

    /// <summary>A path below the repository root.</summary>
    public static string Combine(params string[] parts)
    {
        return Path.Combine([Root, .. parts]);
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
