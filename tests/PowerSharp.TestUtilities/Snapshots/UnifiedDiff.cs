// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;

namespace PowerSharp.Testing.Snapshots;

/// <summary>
/// Compares two texts line by line and formats the difference as a unified diff (the format of <c>diff -u</c> and
/// <c>git diff</c>): a <c>---</c> and a <c>+++</c> header and hunks that start with <c>@@ -a,b +c,d @@</c> and carry
/// context lines. The edit script is a shortest one (Myers, "An O(ND) Difference Algorithm and Its Variations",
/// 1986). Lines end at LF; a last line without a line end is marked with <c>\ No newline at end of file</c> and
/// differs from the same text with a line end.
/// </summary>
public static class UnifiedDiff
{
    /// <summary>The number of context lines around a change that <see cref="Create"/> uses by default.</summary>
    public const int DefaultContext = 3;

    private enum OpKind
    {
        Equal,
        Delete,
        Insert,
    }

    /// <summary>Creates the unified diff from <paramref name="expected"/> to <paramref name="actual"/>.</summary>
    /// <param name="expected">The old text.</param>
    /// <param name="actual">The new text.</param>
    /// <param name="expectedName">The name written after <c>---</c>.</param>
    /// <param name="actualName">The name written after <c>+++</c>.</param>
    /// <param name="context">The number of unchanged lines around each change.</param>
    /// <returns>The diff with LF line ends, or an empty string when the texts are equal.</returns>
    public static string Create(
        string expected,
        string actual,
        string expectedName = "expected",
        string actualName = "actual",
        int context = DefaultContext)
    {
        ArgumentNullException.ThrowIfNull(expected);
        ArgumentNullException.ThrowIfNull(actual);
        ArgumentOutOfRangeException.ThrowIfNegative(context);

        Line[] oldLines = Split(expected);
        Line[] newLines = Split(actual);
        List<Op> ops = Diff(oldLines, newLines);
        if (ops.TrueForAll(static op => op.Kind == OpKind.Equal))
        {
            return string.Empty;
        }

        StringBuilder text = new();
        text.Append("--- ").Append(expectedName).Append('\n');
        text.Append("+++ ").Append(actualName).Append('\n');

        int count = ops.Count;
        int index = 0;
        while (index < count)
        {
            while (index < count && ops[index].Kind == OpKind.Equal)
            {
                index++;
            }

            if (index == count)
            {
                break;
            }

            // The hunk covers the changes that are at most 2 * context equal lines apart.
            int lastChange = index;
            int scan = index;
            while (scan < count)
            {
                if (ops[scan].Kind != OpKind.Equal)
                {
                    lastChange = scan;
                    scan++;
                    continue;
                }

                int runEnd = scan;
                while (runEnd < count && ops[runEnd].Kind == OpKind.Equal)
                {
                    runEnd++;
                }

                if (runEnd == count || runEnd - scan > 2 * context)
                {
                    break;
                }

                scan = runEnd;
            }

            int start = Math.Max(0, index - context);
            int end = Math.Min(count, lastChange + 1 + context);
            AppendHunk(text, ops, start, end);
            index = end;
        }

        return text.ToString();
    }

    private static void AppendHunk(StringBuilder text, List<Op> ops, int start, int end)
    {
        int oldCount = 0;
        int newCount = 0;
        for (int i = start; i < end; i++)
        {
            if (ops[i].Kind != OpKind.Insert)
            {
                oldCount++;
            }

            if (ops[i].Kind != OpKind.Delete)
            {
                newCount++;
            }
        }

        text.Append("@@ -").Append(Range(ops[start].OldIndex, oldCount))
            .Append(" +").Append(Range(ops[start].NewIndex, newCount))
            .Append(" @@\n");

        for (int i = start; i < end; i++)
        {
            Op op = ops[i];
            text.Append(op.Kind switch
            {
                OpKind.Delete => '-',
                OpKind.Insert => '+',
                _ => ' ',
            });
            text.Append(op.Line.Text).Append('\n');
            if (!op.Line.HasLineEnd)
            {
                text.Append("\\ No newline at end of file\n");
            }
        }
    }

    // "start,count" with the 1-based start; for an empty range the start is the line before it, and a count of 1 is left out.
    private static string Range(int zeroBasedStart, int count)
    {
        int start = count == 0 ? zeroBasedStart : zeroBasedStart + 1;
        return count == 1
            ? start.ToString(CultureInfo.InvariantCulture)
            : start.ToString(CultureInfo.InvariantCulture) + "," + count.ToString(CultureInfo.InvariantCulture);
    }

    private static Line[] Split(string text)
    {
        if (text.Length == 0)
        {
            return [];
        }

        List<Line> lines = [];
        int position = 0;
        while (position < text.Length)
        {
            int lf = text.IndexOf('\n', position);
            if (lf < 0)
            {
                lines.Add(new Line(text.Substring(position), HasLineEnd: false));
                break;
            }

            lines.Add(new Line(text.Substring(position, lf - position), HasLineEnd: true));
            position = lf + 1;
        }

        return [.. lines];
    }

    private static List<Op> Diff(Line[] a, Line[] b)
    {
        // Common prefix and suffix need no search, which keeps the Myers trace small for the usual case of a few changes.
        int prefix = 0;
        while (prefix < a.Length && prefix < b.Length && a[prefix] == b[prefix])
        {
            prefix++;
        }

        int suffix = 0;
        while (suffix < a.Length - prefix && suffix < b.Length - prefix && a[a.Length - 1 - suffix] == b[b.Length - 1 - suffix])
        {
            suffix++;
        }

        List<Op> ops = new(a.Length + b.Length);
        for (int i = 0; i < prefix; i++)
        {
            ops.Add(new Op(OpKind.Equal, a[i], i, i));
        }

        int aStart = prefix;
        int bStart = prefix;
        ReadOnlySpan<Line> middleA = a.AsSpan(prefix, a.Length - prefix - suffix);
        ReadOnlySpan<Line> middleB = b.AsSpan(prefix, b.Length - prefix - suffix);
        Myers(middleA, middleB, aStart, bStart, ops);

        for (int i = 0; i < suffix; i++)
        {
            int ai = a.Length - suffix + i;
            int bi = b.Length - suffix + i;
            ops.Add(new Op(OpKind.Equal, a[ai], ai, bi));
        }

        return ops;
    }

    // Myers' greedy forward algorithm. v[k] is the furthest x on diagonal k = x - y; the trace keeps v after each d for the backtrack.
    private static void Myers(ReadOnlySpan<Line> a, ReadOnlySpan<Line> b, int aOffset, int bOffset, List<Op> ops)
    {
        int n = a.Length;
        int m = b.Length;
        if (n == 0 && m == 0)
        {
            return;
        }

        int max = n + m;
        int[] v = new int[(2 * max) + 2];
        int offset = max;
        List<int[]> trace = [];
        int finalD = -1;
        for (int d = 0; d <= max && finalD < 0; d++)
        {
            trace.Add((int[])v.Clone());
            for (int k = -d; k <= d; k += 2)
            {
                int x = (k == -d || (k != d && v[offset + k - 1] < v[offset + k + 1]))
                    ? v[offset + k + 1]
                    : v[offset + k - 1] + 1;
                int y = x - k;
                while (x < n && y < m && a[x] == b[y])
                {
                    x++;
                    y++;
                }

                v[offset + k] = x;
                if (x >= n && y >= m)
                {
                    finalD = d;
                    break;
                }
            }
        }

        // Backtrack from (n, m) to (0, 0); the operations come out in reverse.
        List<Op> reversed = [];
        int px = n;
        int py = m;
        for (int d = finalD; d > 0; d--)
        {
            int[] previous = trace[d];
            int k = px - py;
            int previousK = (k == -d || (k != d && previous[offset + k - 1] < previous[offset + k + 1])) ? k + 1 : k - 1;
            int previousX = previous[offset + previousK];
            int previousY = previousX - previousK;
            while (px > previousX && py > previousY)
            {
                px--;
                py--;
                reversed.Add(new Op(OpKind.Equal, a[px], aOffset + px, bOffset + py));
            }

            if (px == previousX)
            {
                py--;
                reversed.Add(new Op(OpKind.Insert, b[py], aOffset + px, bOffset + py));
            }
            else
            {
                px--;
                reversed.Add(new Op(OpKind.Delete, a[px], aOffset + px, bOffset + py));
            }
        }

        while (px > 0 && py > 0)
        {
            px--;
            py--;
            reversed.Add(new Op(OpKind.Equal, a[px], aOffset + px, bOffset + py));
        }

        for (int i = reversed.Count - 1; i >= 0; i--)
        {
            ops.Add(reversed[i]);
        }
    }

    private readonly record struct Line(string Text, bool HasLineEnd);

    // OldIndex and NewIndex are the 0-based numbers of the lines before the operation in the old and the new text.
    private readonly record struct Op(OpKind Kind, Line Line, int OldIndex, int NewIndex);
}
