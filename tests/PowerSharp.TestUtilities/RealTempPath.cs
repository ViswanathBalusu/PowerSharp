// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing;

/// <summary>
/// The system temporary folder with every link on its path resolved. On macOS <see cref="Path.GetTempPath"/> is below <c>/var</c>, a link to
/// <c>/private/var</c>: a tool that asks the system for its working directory then reports other paths than the test passed in, and the
/// compiler takes one file under both names for two.
/// </summary>
internal static class RealTempPath
{
    /// <summary>Gets the absolute path of the folder.</summary>
    public static string Value { get; } = Resolve(Path.GetFullPath(Path.GetTempPath()));

    private static string Resolve(string path)
    {
        string current = Path.GetPathRoot(path)!;
        foreach (string segment in path[current.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            string next = Path.Combine(current, segment);
            current = Directory.ResolveLinkTarget(next, returnFinalTarget: true)?.FullName ?? next;
        }

        return current;
    }
}
