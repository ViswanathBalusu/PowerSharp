using System.Globalization;
using System.Text;

namespace PowerSharp.Reports;

/// <summary>How a golden file changed in a pull request.</summary>
internal enum SnapshotChangeKind
{
    /// <summary>The file is new.</summary>
    Added,

    /// <summary>The file exists on both sides and its content differs.</summary>
    Modified,

    /// <summary>The file was removed.</summary>
    Deleted,

    /// <summary>The file was moved, possibly with edits.</summary>
    Renamed,

    /// <summary>The input only said that the file changed (<c>git diff --name-only</c> has no status).</summary>
    Changed,
}

/// <summary>A changed golden file.</summary>
/// <param name="Kind">How it changed.</param>
/// <param name="Path">Repository-relative path with forward slashes; the new path of a rename.</param>
/// <param name="OldPath">The path before a rename, otherwise <see langword="null"/>.</param>
internal sealed record SnapshotChange(SnapshotChangeKind Kind, string Path, string? OldPath);

/// <summary>
/// Lists the golden files a pull request changes, for the job summary and the review (spec 36 section 4.14,
/// FR-TST-303). The input is the output of <c>git diff --name-status</c> (or <c>--name-only</c>) between the base
/// and the head of the pull request, so this code starts no process and reads no repository. A golden file is any
/// file below a folder named <c>Snapshots</c> (FR-TST-300: the folder beside the test file).
/// </summary>
internal static class SnapshotSummary
{
    /// <summary>The name of the folder that holds golden files (<c>Snapshot.FolderName</c> of the test utilities).</summary>
    public const string FolderName = "Snapshots";

    /// <summary>The default for <c>--max-listed</c>: golden files listed in the Markdown summary.</summary>
    public const int DefaultMaxListed = 200;

    /// <summary>Tells whether a repository-relative path is a golden file.</summary>
    /// <param name="path">The path, with either kind of separator.</param>
    /// <returns><see langword="true"/> when a folder of the path is named <c>Snapshots</c> (ordinal, case-sensitive) and the path continues below it.</returns>
    public static bool IsSnapshotPath(string path)
    {
        string[] segments = Normalize(path).Split('/');
        for (int i = 0; i < segments.Length - 1; i++)
        {
            if (string.Equals(segments[i], FolderName, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Reads the changed golden files from the lines of <c>git diff --name-status</c> or <c>--name-only</c>.</summary>
    /// <param name="lines">The lines. A line with a tab is <c>status TAB path</c> (a rename or copy has two paths); a line without one is a path. Blank lines are skipped, Git's double quotes around a path are removed.</param>
    /// <returns>The changes of golden files only, ordered by path (ordinal) and then by kind.</returns>
    public static IReadOnlyList<SnapshotChange> Parse(IEnumerable<string> lines)
    {
        ArgumentNullException.ThrowIfNull(lines);
        List<SnapshotChange> changes = [];
        foreach (string raw in lines)
        {
            string line = raw.TrimEnd('\r', '\n');
            if (line.Trim().Length == 0)
            {
                continue;
            }

            SnapshotChange? change = ParseLine(line);
            if (change is not null)
            {
                changes.Add(change);
            }
        }

        return [.. changes.OrderBy(c => c.Path, StringComparer.Ordinal).ThenBy(c => c.Kind)];
    }

    /// <summary>Renders the Markdown for the job summary and the pull-request comment.</summary>
    /// <param name="changes">The changes from <see cref="Parse"/>.</param>
    /// <param name="title">The heading text.</param>
    /// <param name="maxListed">The most golden files listed; the counts always cover all of them.</param>
    /// <returns>The Markdown text, deterministic for the same changes.</returns>
    public static string RenderMarkdown(IReadOnlyList<SnapshotChange> changes, string title, int maxListed)
    {
        ArgumentNullException.ThrowIfNull(changes);
        StringBuilder md = new();
        md.Append("## ").Append(title).Append("\n\n");
        if (changes.Count == 0)
        {
            md.Append("No snapshot files changed.\n");
            return md.ToString();
        }

        IReadOnlyList<IGrouping<string, SnapshotChange>> groups = [.. changes.GroupBy(c => Project(c.Path), StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal)];
        md.Append(Number(changes.Count)).Append(changes.Count == 1 ? " snapshot file" : " snapshot files").Append(" changed in ")
            .Append(Number(groups.Count)).Append(groups.Count == 1 ? " folder (" : " folders (").Append(Counts(changes)).Append("). ")
            .Append("Golden files are reviewed like code: read each diff and check that the change is intended (FR-TST-303).\n");

        int remaining = Math.Max(maxListed, 0);
        foreach (IGrouping<string, SnapshotChange> group in groups)
        {
            md.Append("\n### ").Append(group.Key).Append(" (").Append(Number(group.Count())).Append(")\n\n");
            if (remaining == 0)
            {
                md.Append("Not listed here; see the diff of the pull request.\n");
                continue;
            }

            md.Append("| Change | File |\n|---|---|\n");
            foreach (SnapshotChange change in group)
            {
                if (remaining == 0)
                {
                    break;
                }

                remaining--;
                md.Append("| ").Append(change.Kind).Append(" | `").Append(change.Path).Append('`');
                if (change.OldPath is not null)
                {
                    md.Append(" (from `").Append(change.OldPath).Append("`)");
                }

                md.Append(" |\n");
            }
        }

        int total = changes.Count;
        int listed = Math.Max(maxListed, 0) - remaining;
        if (listed < total)
        {
            md.Append('\n').Append(Number(total - listed)).Append(" more changed snapshot files are not listed; see the diff of the pull request.\n");
        }

        return md.ToString();
    }

    /// <summary>Gets the one-line count for the log.</summary>
    /// <param name="changes">The changes.</param>
    /// <returns>For example <c>3 added, 1 modified</c>; <c>none</c> for an empty list.</returns>
    public static string Counts(IReadOnlyList<SnapshotChange> changes)
    {
        ArgumentNullException.ThrowIfNull(changes);
        List<string> parts = [];
        foreach (SnapshotChangeKind kind in Enum.GetValues<SnapshotChangeKind>())
        {
            int count = changes.Count(c => c.Kind == kind);
            if (count > 0)
            {
                parts.Add(Number(count) + " " + kind.ToString().ToLowerInvariant());
            }
        }

        return parts.Count == 0 ? "none" : string.Join(", ", parts);
    }

    private static SnapshotChange? ParseLine(string line)
    {
        string[] fields = line.Split('\t');
        if (fields.Length == 1)
        {
            string path = Normalize(Unquote(fields[0].Trim()));
            return IsSnapshotPath(path) ? new SnapshotChange(SnapshotChangeKind.Changed, path, null) : null;
        }

        string status = fields[0].Trim();
        if (status.Length == 0)
        {
            return null;
        }

        char letter = status[0];
        if (letter is 'R' or 'C' && fields.Length >= 3)
        {
            string oldPath = Normalize(Unquote(fields[1].Trim()));
            string newPath = Normalize(Unquote(fields[2].Trim()));
            bool oldSnapshot = IsSnapshotPath(oldPath);
            bool newSnapshot = IsSnapshotPath(newPath);
            if (newSnapshot)
            {
                return letter == 'R' && oldSnapshot
                    ? new SnapshotChange(SnapshotChangeKind.Renamed, newPath, oldPath)
                    : new SnapshotChange(SnapshotChangeKind.Added, newPath, null);
            }

            return letter == 'R' && oldSnapshot ? new SnapshotChange(SnapshotChangeKind.Deleted, oldPath, null) : null;
        }

        string target = Normalize(Unquote(fields[^1].Trim()));
        if (!IsSnapshotPath(target))
        {
            return null;
        }

        SnapshotChangeKind kind = letter switch
        {
            'A' => SnapshotChangeKind.Added,
            'D' => SnapshotChangeKind.Deleted,
            'M' or 'T' or 'U' => SnapshotChangeKind.Modified,
            _ => SnapshotChangeKind.Changed,
        };
        return new SnapshotChange(kind, target, null);
    }

    private static string Unquote(string path)
    {
        return path.Length >= 2 && path[0] == '"' && path[^1] == '"' ? path[1..^1] : path;
    }

    private static string Normalize(string path)
    {
        string normalized = path.Replace('\\', '/');
        while (normalized.StartsWith("./", StringComparison.Ordinal))
        {
            normalized = normalized[2..];
        }

        return normalized;
    }

    // The first two folders of the path (tests/<project>) name the group; a shorter path is grouped by its own folders.
    private static string Project(string path)
    {
        string[] segments = path.Split('/');
        int folders = Math.Min(2, segments.Length - 1);
        return folders <= 0 ? "." : string.Join('/', segments.Take(folders));
    }

    private static string Number(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }
}
