// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.RichText;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Rendering.Scene;

/// <summary>A stretch of a paragraph with markers of its own: a run, or a word, letter or white space in it.</summary>
/// <param name="Start">Where it starts in the paragraph.</param>
/// <param name="Item">The index of its run, field or equation.</param>
/// <param name="Word">The range of the word that it is or is a part of.</param>
/// <param name="Letter">The range of the letter that it is.</param>
internal sealed record TextUnit(int Start, int Item, Range? Word, Range? Letter);

/// <summary>What a line shows of a unit, or of several that the layout cannot tell apart.</summary>
internal sealed class TextSegment
{
    internal required TextUnit Unit { get; init; }

    /// <summary>Gets the line.</summary>
    internal required int Line { get; init; }

    internal required float Left { get; init; }

    internal required float Right { get; set; }

    /// <summary>Gets the glyphs from left to right.</summary>
    internal List<PositionedGlyphRun> Glyphs { get; } = [];

    internal List<PositionedInlineObject> Objects { get; } = [];

    /// <summary>Gets the parts of the highlights, underlines and strikethroughs.</summary>
    internal List<TextDecoration> Decorations { get; } = [];
}

/// <summary>Cuts paragraphs at the ends of runs, words and letters (FR-SCN-501), and lines where these end (FR-SCN-502).</summary>
/// <param name="body">The text.</param>
/// <param name="level">How fine the parts are.</param>
/// <param name="cuts">Further places to cut at, by paragraph and in rising order, or <see langword="null"/>.</param>
internal sealed class TextUnits(TextBody body, ElementMarkerLevel level, IReadOnlyDictionary<int, int[]>? cuts = null)
{
    private readonly Dictionary<int, TextUnit[]> _units = [];

    /// <summary>Gets the parts of a line from left to right, with everything that the layout draws there except bullets.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="line">The index of the line.</param>
    /// <param name="glyphs">The glyph runs of the line.</param>
    /// <param name="objects">Its inline objects.</param>
    /// <param name="decorations">Its decorations.</param>
    internal List<TextSegment> GetSegments(
        TextLayout layout, int line, IEnumerable<PositionedGlyphRun> glyphs, IEnumerable<PositionedInlineObject> objects, IEnumerable<TextDecoration> decorations)
    {
        TextUnit[] units = GetUnits(layout.Lines[line].ParagraphIndex);
        var segments = new List<TextSegment>();
        foreach (TextClusterBox box in layout.GetClusterBoxes(line))
        {
            TextUnit unit = units[Find(units, box.Start)];
            if (segments.Count > 0 && segments[^1].Unit == unit)
            {
                segments[^1].Right = box.Right;
            }
            else
            {
                segments.Add(new TextSegment { Unit = unit, Line = line, Left = box.Left, Right = box.Right });
            }
        }

        if (segments.Count == 0)
        {
            segments.Add(new TextSegment { Unit = units[0], Line = line, Left = 0, Right = 0 });
        }

        // Glyphs that stand for no character of the line, such as a hyphen, stay with those before them.
        int at = 0;
        foreach (PositionedGlyphRun run in glyphs)
        {
            foreach ((PositionedGlyphRun piece, int index) in GlyphRunSplitter.Split(run, offset => Find(units, offset)))
            {
                int found = segments.FindIndex(at, segment => ReferenceEquals(segment.Unit, units[index]));
                at = found < 0 ? at : found;
                segments[at].Glyphs.Add(piece);
            }
        }

        foreach (PositionedInlineObject placed in objects)
        {
            segments[FindAt(segments, placed.Bounds.X + (placed.Bounds.Width / 2))].Objects.Add(placed);
        }

        foreach (TextDecoration decoration in decorations)
        {
            DecorationSplitter.Split(decoration, segments);
        }

        return segments;
    }

    /// <summary>Gets the index of the segment at a place, or of the nearest one.</summary>
    internal static int FindAt(List<TextSegment> segments, float x)
    {
        int low = 0;
        int high = segments.Count - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            (low, high) = segments[middle].Left <= x ? (middle, high) : (low, middle - 1);
        }

        return low;
    }

    private static int Find(TextUnit[] units, int offset)
    {
        int low = 0;
        int high = units.Length - 1;
        while (low < high)
        {
            int middle = (low + high + 1) / 2;
            (low, high) = units[middle].Start <= offset ? (middle, high) : (low, middle - 1);
        }

        return low;
    }

    private TextUnit[] GetUnits(int paragraph)
    {
        if (!_units.TryGetValue(paragraph, out TextUnit[]? units))
        {
            units = Cut(body.Paragraphs[paragraph]);
            if (cuts?.GetValueOrDefault(paragraph) is { } places)
            {
                units = CutAt(units, places);
            }

            _units.Add(paragraph, units);
        }

        return units;
    }

    // Both parts keep the markers of the whole.
    private static TextUnit[] CutAt(TextUnit[] units, int[] places)
    {
        var cut = new List<TextUnit>(units.Length + places.Length);
        int next = 0;
        for (int i = 0; i < units.Length; i++)
        {
            cut.Add(units[i]);
            int end = i + 1 < units.Length ? units[i + 1].Start : int.MaxValue;
            for (; next < places.Length && places[next] < end; next++)
            {
                if (places[next] > cut[^1].Start)
                {
                    cut.Add(units[i] with { Start = places[next] });
                }
            }
        }

        return [.. cut];
    }

    private TextUnit[] Cut(Paragraph paragraph)
    {
        var units = new List<TextUnit>();
        string text = level >= ElementMarkerLevel.Word ? AgentText.GetText(paragraph) : string.Empty;
        var words = new WordBoundaryEnumerator(text);
        var letters = new GraphemeEnumerator(text);
        int start = 0;
        for (int i = 0; i < paragraph.Items.Count; i++)
        {
            InlineItem item = paragraph.Items[i];
            int itemStart = start;
            int end = start + item.AgentLength;
            if (level < ElementMarkerLevel.Word || item is not (Run or TextField))
            {
                // An item without characters starts where the next one does, to which they belong.
                if (end > start)
                {
                    units.Add(new TextUnit(start, i, null, null));
                }

                start = end;
                continue;
            }

            while (start < end)
            {
                while (words.End <= start && words.MoveNext())
                {
                }

                while (level == ElementMarkerLevel.Letter && letters.End <= start && letters.MoveNext())
                {
                }

                // A word or letter that goes on in the next run is cut.
                int stop = Math.Min(end, words.End);
                Range? word = words.Current.IsWhiteSpace() ? null : Math.Max(words.Start, itemStart)..stop;
                Range? letter = null;
                if (level == ElementMarkerLevel.Letter)
                {
                    stop = Math.Min(stop, letters.End);
                    letter = start..stop;
                }

                units.Add(new TextUnit(start, i, word, letter));
                start = stop;
            }
        }

        return units.Count > 0 ? [.. units] : [new TextUnit(0, 0, null, null)];
    }
}
