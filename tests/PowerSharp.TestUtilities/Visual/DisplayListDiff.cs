// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Testing.Visual;

/// <summary>
/// What changed in the display list of a page since its approved run (T36.26.01, FR-TST-149). It says what a page draws differently even when the pixels stay within the tolerance.
/// </summary>
/// <param name="Text">The unified diff from the approved text to the text of this run; empty when they are equal.</param>
/// <param name="Added">The number of added lines.</param>
/// <param name="Removed">The number of removed lines.</param>
public sealed record DisplayListDiff(string Text, int Added, int Removed)
{
    /// <summary>The name of the file with the display list of a page in the folder of the page.</summary>
    public const string ListFileName = "display-list.dl.txt";

    /// <summary>The name of the file with the diff in the folder of the page.</summary>
    public const string DiffFileName = "display-list.diff";

    /// <summary>The most changed lines of one text that are listed; the memory of the comparison grows with the square of their number.</summary>
    internal const int MaxLines = 2_000;

    /// <summary>Gets a value that tells whether the texts differ.</summary>
    public bool IsChanged => Text.Length > 0;

    /// <summary>Compares the display lists of two runs.</summary>
    /// <param name="approved">The text of the approved run.</param>
    /// <param name="actual">The text of this run.</param>
    /// <returns>The difference. The line ends of a checkout do not count.</returns>
    public static DisplayListDiff Create(string approved, string actual)
    {
        ArgumentNullException.ThrowIfNull(approved);
        ArgumentNullException.ThrowIfNull(actual);
        string[] before = Lines(approved);
        string[] after = Lines(actual);
        if (before.AsSpan().SequenceEqual(after))
        {
            return new DisplayListDiff(string.Empty, 0, 0);
        }

        // The part that changed is all that needs to be compared: what is equal at the start and the end can be long.
        int start = 0;
        while (start < before.Length && start < after.Length && before[start] == after[start])
        {
            start++;
        }

        int end = 0;
        while (end < before.Length - start && end < after.Length - start && before[^(end + 1)] == after[^(end + 1)])
        {
            end++;
        }

        int removed = before.Length - start - end;
        int added = after.Length - start - end;
        if (Math.Max(removed, added) > MaxLines)
        {
            string text = string.Create(CultureInfo.InvariantCulture, $"--- approved\n+++ actual\n@@ -{start + 1},{removed} +{start + 1},{added} @@ too many changed lines to list\n");
            return new DisplayListDiff(text, added, removed);
        }

        string diff = UnifiedDiff.Create(string.Join('\n', before), string.Join('\n', after), "approved", "actual");

        // The first two lines are the names of the texts; a line of a hunk starts with its sign.
        string[] changes = [.. diff.Split('\n').Skip(2)];
        return new DisplayListDiff(diff, changes.Count(static line => line.StartsWith('+')), changes.Count(static line => line.StartsWith('-')));
    }

    /// <inheritdoc/>
    public override string ToString()
    {
        return IsChanged ? string.Create(CultureInfo.InvariantCulture, $"The display list changed: {Added} lines added, {Removed} removed.") : "The display list is the same.";
    }

    private static string[] Lines(string text)
    {
        return text.ReplaceLineEndings("\n").Split('\n');
    }
}
