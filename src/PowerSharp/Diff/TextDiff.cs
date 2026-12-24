// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.AgentInterface;
using PowerSharp.RichText;

namespace PowerSharp.Diffing;

/// <summary>What happened to a range of words.</summary>
internal enum TextChangeKind
{
    /// <summary>The words are only in the text after; the range before is empty and says where they came in.</summary>
    Inserted = 0,

    /// <summary>The words are only in the text before; the range after is empty and says where they were.</summary>
    Deleted = 1,

    /// <summary>Other words stand in the place of the words before.</summary>
    Replaced = 2,

    /// <summary>The words are the same and their run formatting is not.</summary>
    Formatted = 3,
}

/// <summary>A change of a paragraph. The ranges are UTF-16 offsets within the text of the paragraph, as in <c>@start..end</c> of a ref to it.</summary>
/// <param name="Kind">What happened.</param>
/// <param name="Before">The range in the text before.</param>
/// <param name="After">The range in the text after.</param>
internal readonly record struct TextChange(TextChangeKind Kind, RefRange Before, RefRange After);

/// <summary>Compares the text of two paragraphs word by word with the algorithm of Myers, and the run formatting of the words that stayed (FR-ENH-003).</summary>
internal static class TextDiff
{
    /// <summary>
    /// How many inserted and deleted tokens the search follows. Its time and memory grow with the square of it; texts with less in common are reported as one replacement
    /// of all that is between their common start and end.
    /// </summary>
    internal const int MaxEdits = 1000;

    /// <summary>Compares two texts.</summary>
    /// <param name="before">The text before.</param>
    /// <param name="after">The text after.</param>
    /// <param name="options">Whether case and white space count. When white space does not, its amount is not compared, nor is that at both ends.</param>
    /// <returns>The changes in the order of the text; between two of them stands at least one token that is the same.</returns>
    internal static IReadOnlyList<TextChange> Compare(string before, string after, DiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(options);
        return ChangesOf(new Side(before, options), new Side(after, options), out _);
    }

    /// <summary>Compares two paragraphs.</summary>
    /// <param name="before">The paragraph before.</param>
    /// <param name="after">The paragraph after.</param>
    /// <param name="options">Whether case, white space and formatting count.</param>
    /// <returns>The changes of the words in the order of the text, then those of the formatting, one for each stretch with the same change.</returns>
    internal static IReadOnlyList<TextChange> Compare(Paragraph before, Paragraph after, DiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(before);
        ArgumentNullException.ThrowIfNull(after);
        ArgumentNullException.ThrowIfNull(options);
        var was = new Side(before.Text, options);
        var now = new Side(after.Text, options);
        List<TextChange> changes = ChangesOf(was, now, out List<(int Before, int After, int Count)> same);
        if (options.IncludeFormatting)
        {
            AddFormatting(changes, was, now, same, FormatsOf(before), FormatsOf(after));
        }

        return changes;
    }

    private static List<TextChange> ChangesOf(Side before, Side after, out List<(int Before, int After, int Count)> same)
    {
        same = Match(before, after);
        var changes = new List<TextChange>();
        int i = 0;
        int j = 0;
        foreach ((int first, int second, int count) in same)
        {
            Add(first, second);
            i = first + count;
            j = second + count;
        }

        Add(before.Count, after.Count);
        return changes;

        void Add(int toBefore, int toAfter)
        {
            if (i < toBefore || j < toAfter)
            {
                TextChangeKind kind = i == toBefore ? TextChangeKind.Inserted : j == toAfter ? TextChangeKind.Deleted : TextChangeKind.Replaced;
                changes.Add(new TextChange(kind, before.RangeOf(i, toBefore), after.RangeOf(j, toAfter)));
            }
        }
    }

    // The tokens that both texts have, as stretches in order.
    private static List<(int Before, int After, int Count)> Match(Side before, Side after)
    {
        int start = 0;
        int shorter = Math.Min(before.Count, after.Count);
        while (start < shorter && before.Key(start).SequenceEqual(after.Key(start)))
        {
            start++;
        }

        int end = 0;
        while (end < shorter - start && before.Key(before.Count - 1 - end).SequenceEqual(after.Key(after.Count - 1 - end)))
        {
            end++;
        }

        var pairs = new List<(int Before, int After, int Count)>();
        AddPair(pairs, 0, 0, start);
        int n = before.Count - start - end;
        int m = after.Count - start - end;
        if (n > 0 && m > 0)
        {
            Search(before, after, start, n, m, pairs);
        }

        AddPair(pairs, before.Count - end, after.Count - end, end);
        return pairs;
    }

    // Myers, "An O(ND) Difference Algorithm and Its Variations", 1986: the furthest point on every diagonal after each edit, kept for the way back.
    private static void Search(Side before, Side after, int offset, int n, int m, List<(int Before, int After, int Count)> pairs)
    {
        int limit = Math.Min(n + m, MaxEdits);
        int[] furthest = new int[(2 * limit) + 3];
        int center = limit + 1;
        var trace = new List<int[]>();
        for (int d = 0; d <= limit; d++)
        {
            for (int k = -d; k <= d; k += 2)
            {
                int x = k == -d || (k != d && furthest[center + k - 1] < furthest[center + k + 1]) ? furthest[center + k + 1] : furthest[center + k - 1] + 1;
                while (x < n && x - k < m && before.Key(offset + x).SequenceEqual(after.Key(offset + x - k)))
                {
                    x++;
                }

                furthest[center + k] = x;
                if (x >= n && x - k >= m)
                {
                    WalkBack(trace, d, n, m, offset, pairs);
                    return;
                }
            }

            trace.Add(furthest[(center - d)..(center + d + 1)]);
        }
    }

    private static void WalkBack(List<int[]> trace, int edits, int n, int m, int offset, List<(int Before, int After, int Count)> pairs)
    {
        var found = new List<(int Before, int After, int Count)>();
        int x = n;
        int y = m;
        for (int d = edits; d > 0; d--)
        {
            // Row d - 1 has the diagonals from -(d - 1) to d - 1.
            int[] row = trace[d - 1];
            int k = x - y;
            bool isInsertion = k == -d || (k != d && At(row, d, k - 1) < At(row, d, k + 1));
            int fromX = At(row, d, isInsertion ? k + 1 : k - 1);
            int fromY = fromX - (isInsertion ? k + 1 : k - 1);
            int startX = isInsertion ? fromX : fromX + 1;
            found.Add((offset + startX, offset + startX - k, x - startX));
            x = fromX;
            y = fromY;
        }

        found.Add((offset, offset, x));
        for (int i = found.Count - 1; i >= 0; i--)
        {
            AddPair(pairs, found[i].Before, found[i].After, found[i].Count);
        }
    }

    // Diagonals of the other parity and those outside of the row were not reached with these edits: the forward pass saw an older or no value there and never used it.
    private static int At(int[] row, int d, int diagonal)
    {
        int index = diagonal + d - 1;
        return index >= 0 && index < row.Length ? row[index] : -1;
    }

    private static void AddPair(List<(int Before, int After, int Count)> pairs, int before, int after, int count)
    {
        if (count <= 0)
        {
            return;
        }

        if (pairs.Count > 0 && pairs[^1] is var last && last.Before + last.Count == before && last.After + last.Count == after)
        {
            pairs[^1] = (last.Before, last.After, last.Count + count);
            return;
        }

        pairs.Add((before, after, count));
    }

    private static void AddFormatting(
        List<TextChange> changes, Side before, Side after, List<(int Before, int After, int Count)> same, List<(int End, RunProperties? Properties)> was, List<(int End, RunProperties? Properties)> now)
    {
        (RunProperties? Before, RunProperties? After) last = default;
        bool continues = false;
        foreach ((int first, int second, int count) in same)
        {
            continues = false;
            for (int t = 0; t < count; t++)
            {
                WordToken left = before.Token(first + t);
                WordToken right = after.Token(second + t);

                // Tokens that are equal without regard to white space can differ in length: these are compared by their first character.
                bool aligned = left.End - left.Start == right.End - right.Start;
                int length = aligned ? left.End - left.Start : 1;
                for (int c = 0; c < length;)
                {
                    (int leftEnd, RunProperties? leftFormat) = FormatAt(was, left.Start + c);
                    (int rightEnd, RunProperties? rightFormat) = FormatAt(now, right.Start + c);
                    int step = Math.Max(1, Math.Min(length - c, Math.Min(leftEnd - left.Start - c, rightEnd - right.Start - c)));
                    if (RunPropertiesComparer.Default.Equals(leftFormat, rightFormat))
                    {
                        continues = false;
                    }
                    else
                    {
                        int leftStop = aligned ? left.Start + c + step : left.End;
                        int rightStop = aligned ? right.Start + c + step : right.End;
                        if (continues && RunPropertiesComparer.Default.Equals(last.Before, leftFormat) && RunPropertiesComparer.Default.Equals(last.After, rightFormat))
                        {
                            changes[^1] = new TextChange(TextChangeKind.Formatted, new RefRange(changes[^1].Before.Start, leftStop), new RefRange(changes[^1].After.Start, rightStop));
                        }
                        else
                        {
                            changes.Add(new TextChange(TextChangeKind.Formatted, new RefRange(left.Start + c, leftStop), new RefRange(right.Start + c, rightStop)));
                        }

                        last = (leftFormat, rightFormat);
                        continues = true;
                    }

                    c += step;
                }
            }
        }
    }

    /// <summary>Gets the run properties of the character at an offset of the text of a paragraph, or <see langword="null"/> when there are none.</summary>
    internal static RunProperties? FormatAt(Paragraph paragraph, int offset)
    {
        return FormatAt(FormatsOf(paragraph), offset).Properties;
    }

    private static List<(int End, RunProperties? Properties)> FormatsOf(Paragraph paragraph)
    {
        var formats = new List<(int End, RunProperties? Properties)>(paragraph.Items.Count);
        int end = 0;
        foreach (InlineItem item in paragraph.Items)
        {
            if (item.AgentLength > 0)
            {
                end += item.AgentLength;
                formats.Add((end, item switch
                {
                    Run run => run.Properties,
                    LineBreak line => line.Properties,
                    TextField field => field.Properties,
                    _ => null,
                }));
            }
        }

        return formats;
    }

    private static (int End, RunProperties? Properties) FormatAt(List<(int End, RunProperties? Properties)> formats, int offset)
    {
        int low = 0;
        int high = formats.Count - 1;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (formats[middle].End <= offset)
            {
                low = middle + 1;
            }
            else
            {
                high = middle;
            }
        }

        return formats.Count == 0 ? (int.MaxValue, null) : formats[low];
    }

    /// <summary>A text and the tokens of it that are compared.</summary>
    private sealed class Side
    {
        private readonly string _text;
        private readonly string _compared;
        private readonly bool _spacesCount;
        private readonly List<WordToken> _tokens;

        public Side(string text, DiffOptions options)
        {
            _text = text;
            _spacesCount = options.WhitespaceSensitive;
            _tokens = WordTokenizer.Tokenize(text);
            if (!_spacesCount)
            {
                if (_tokens.Count > 0 && _tokens[^1].Kind == WordTokenKind.Whitespace)
                {
                    _tokens.RemoveAt(_tokens.Count - 1);
                }

                if (_tokens.Count > 0 && _tokens[0].Kind == WordTokenKind.Whitespace)
                {
                    _tokens.RemoveAt(0);
                }
            }

            // The simple upper case mapping keeps the length, so the offsets hold for both.
            _compared = options.CaseSensitive ? text : text.ToUpperInvariant();
        }

        public int Count => _tokens.Count;

        public WordToken Token(int index)
        {
            return _tokens[index];
        }

        public ReadOnlySpan<char> Key(int index)
        {
            WordToken token = _tokens[index];
            return !_spacesCount && token.Kind == WordTokenKind.Whitespace ? " " : _compared.AsSpan(token.Start, token.End - token.Start);
        }

        public RefRange RangeOf(int from, int to)
        {
            if (from < to)
            {
                return new RefRange(_tokens[from].Start, _tokens[to - 1].End);
            }

            int place = from < _tokens.Count ? _tokens[from].Start : _tokens.Count > 0 ? _tokens[^1].End : _text.Length;
            return new RefRange(place, place);
        }
    }
}
