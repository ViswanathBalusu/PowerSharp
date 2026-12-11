// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Architecture.Tests.Security;

/// <summary>Reads the documentation comment IDs of <c>eng/BannedSymbols.txt</c> (format: <c>ID;reason</c>, sections introduced by a title comment between two rules of dashes).</summary>
internal static class BannedSymbolsFile
{
    /// <summary>Gets the IDs of the section whose title starts with the given text.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="titlePrefix">The start of the section title, for example <c>Process launching, network</c>.</param>
    /// <returns>The IDs of the section, for example <c>T:System.Net.Dns</c>.</returns>
    public static string[] Section(string path, string titlePrefix)
    {
        return Section(File.ReadAllLines(path), titlePrefix);
    }

    /// <summary>Gets the IDs of the section whose title starts with the given text.</summary>
    /// <param name="lines">The lines of the file.</param>
    /// <param name="titlePrefix">The start of the section title.</param>
    /// <returns>The IDs of the section.</returns>
    public static string[] Section(IReadOnlyList<string> lines, string titlePrefix)
    {
        List<string> ids = [];
        bool inSection = false;
        for (int i = 0; i < lines.Count; i++)
        {
            string line = lines[i].Trim();
            if (line.StartsWith("// ", StringComparison.Ordinal) && i > 0 && lines[i - 1].TrimStart().StartsWith("// ----", StringComparison.Ordinal) && !line.StartsWith("// ----", StringComparison.Ordinal))
            {
                inSection = line["// ".Length..].StartsWith(titlePrefix, StringComparison.Ordinal);
            }
            else if (inSection && line.Length > 0 && !line.StartsWith("//", StringComparison.Ordinal))
            {
                int semicolon = line.IndexOf(';', StringComparison.Ordinal);
                ids.Add(semicolon < 0 ? line : line[..semicolon]);
            }
        }

        return [.. ids];
    }
}
