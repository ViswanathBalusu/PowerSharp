// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.RegularExpressions;

namespace PowerSharp.Tests.Traceability;

/// <summary>Which requirement rows of a spec chapter no test cites. A test cites a row by writing its ID, as <c>[Requirement("FR-DOM-001")]</c> does.</summary>
internal static partial class SpecTraceability
{
    private static readonly Lazy<string> s_root = new(FindRoot);
    private static readonly Lazy<HashSet<string>> s_cited = new(ReadCitations);

    /// <summary>The IDs of the FR, SR, RR and IR rows of sections 4, 5, 7 and 12 of a chapter.</summary>
    public static string[] Rows(string chapterFile, string area)
    {
        var rows = new List<string>();
        bool counted = false;
        foreach (string line in File.ReadLines(Path.Combine(s_root.Value, "docs", "spec", chapterFile)))
        {
            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                string number = line.AsSpan(3).Trim().ToString().Split('.', ' ')[0];
                counted = number is "4" or "5" or "7" or "12";
            }
            else if (counted && RowId().Match(line) is { Success: true } match && match.Groups[2].Value == area)
            {
                rows.Add(match.Groups[1].Value);
            }
        }

        return [.. rows.Distinct(StringComparer.Ordinal)];
    }

    public static string[] Uncited(IEnumerable<string> ids)
    {
        return [.. ids.Where(static id => !s_cited.Value.Contains(id))];
    }

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "PowerSharp.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("The repository root, which holds PowerSharp.slnx, is not above the test binaries.");
    }

    // The traceability tests name rows that nothing tests, so they are no citations.
    private static HashSet<string> ReadCitations()
    {
        var cited = new HashSet<string>(StringComparer.Ordinal);
        string skipped = Path.DirectorySeparatorChar + "Traceability" + Path.DirectorySeparatorChar;
        foreach (string project in Directory.EnumerateDirectories(Path.Combine(s_root.Value, "tests")))
        {
            foreach (string folder in Directory.EnumerateDirectories(project).Where(static folder => Path.GetFileName(folder) is not ("bin" or "obj" or "TestResults")).Append(project))
            {
                SearchOption depth = folder == project ? SearchOption.TopDirectoryOnly : SearchOption.AllDirectories;
                foreach (string file in Directory.EnumerateFiles(folder, "*.cs", depth))
                {
                    if (!file.Contains(skipped, StringComparison.Ordinal))
                    {
                        cited.UnionWith(Id().Matches(File.ReadAllText(file)).Select(static match => match.Value));
                    }
                }
            }
        }

        return cited;
    }

    [GeneratedRegex(@"^\| ((?:FR|SR|RR|IR)-([A-Z]{3})-\d{3}) \|")]
    private static partial Regex RowId();

    [GeneratedRegex(@"\b(?:FR|SR|RR|IR)-[A-Z]{3}-\d{3}\b")]
    private static partial Regex Id();
}
