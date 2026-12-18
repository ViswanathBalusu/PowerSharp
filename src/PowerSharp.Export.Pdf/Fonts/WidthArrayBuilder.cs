// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>One entry of a <c>/W</c> array of a CIDFont (ISO 32000-2 section 9.7.4.3): <c>c [w1 w2 ...]</c> or <c>c1 c2 w</c>.</summary>
internal readonly struct WidthSegment : IEquatable<WidthSegment>
{
    private readonly int[] _widths;

    private WidthSegment(int firstCid, int lastCid, bool isRange, int[] widths)
    {
        FirstCid = firstCid;
        LastCid = lastCid;
        IsRange = isRange;
        _widths = widths;
    }

    /// <summary>Gets the first CID of the entry.</summary>
    public int FirstCid { get; }

    /// <summary>Gets the last CID of the entry.</summary>
    public int LastCid { get; }

    /// <summary>Gets a value that tells whether the entry is the range form <c>c1 c2 w</c> (one width for every CID from <see cref="FirstCid"/> to <see cref="LastCid"/>), not the array form.</summary>
    public bool IsRange { get; }

    /// <summary>Gets the widths: one for the range form, one for each CID from <see cref="FirstCid"/> for the array form.</summary>
    public ReadOnlySpan<int> Widths => _widths;

    /// <summary>Gets the number of elements that the entry adds to the <c>/W</c> array: 3 for a range, 2 for an array plus its widths.</summary>
    public int ElementCount => IsRange ? 3 : 2 + _widths.Length;

    /// <summary>Makes the range form <c>first last width</c>.</summary>
    /// <param name="firstCid">The first CID.</param>
    /// <param name="lastCid">The last CID.</param>
    /// <param name="width">The width of each CID of the range.</param>
    /// <returns>The entry.</returns>
    public static WidthSegment Range(int firstCid, int lastCid, int width)
    {
        return new WidthSegment(firstCid, lastCid, isRange: true, [width]);
    }

    /// <summary>Makes the array form <c>first [w1 w2 ...]</c>.</summary>
    /// <param name="firstCid">The CID of the first width.</param>
    /// <param name="widths">The widths of consecutive CIDs; not empty.</param>
    /// <returns>The entry.</returns>
    public static WidthSegment Array(int firstCid, int[] widths)
    {
        return new WidthSegment(firstCid, firstCid + widths.Length - 1, isRange: false, widths);
    }

    /// <inheritdoc />
    public bool Equals(WidthSegment other)
    {
        return FirstCid == other.FirstCid && LastCid == other.LastCid && IsRange == other.IsRange && Widths.SequenceEqual(other.Widths);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is WidthSegment other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return HashCode.Combine(FirstCid, LastCid, IsRange);
    }

    /// <summary>Compares two entries by value.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns><see langword="true"/> when both are the same form with the same CIDs and widths.</returns>
    public static bool operator ==(WidthSegment left, WidthSegment right)
    {
        return left.Equals(right);
    }

    /// <summary>Compares two entries by value.</summary>
    /// <param name="left">The first entry.</param>
    /// <param name="right">The second entry.</param>
    /// <returns><see langword="true"/> when the entries differ.</returns>
    public static bool operator !=(WidthSegment left, WidthSegment right)
    {
        return !left.Equals(right);
    }
}

/// <summary>The widths of a CIDFont: <c>/DW</c> and the entries of <c>/W</c> for the glyphs whose width is not the default.</summary>
internal sealed class WidthArray
{
    internal WidthArray(int defaultWidth, IReadOnlyList<WidthSegment> segments)
    {
        DefaultWidth = defaultWidth;
        Segments = segments;
        int count = 0;
        foreach (WidthSegment segment in segments)
        {
            count += segment.ElementCount;
        }

        ElementCount = count;
    }

    /// <summary>Gets <c>/DW</c>: the most frequent width of the glyphs, in thousandths of an em.</summary>
    public int DefaultWidth { get; }

    /// <summary>Gets the entries of <c>/W</c> in ascending order of CID; empty when every glyph has the default width (no <c>/W</c> is written).</summary>
    public IReadOnlyList<WidthSegment> Segments { get; }

    /// <summary>
    /// Gets the number of elements of the <c>/W</c> array counted conservatively: every number, and every nested array as one element in addition to
    /// its widths. It bounds the size of the outer array and of each nested one, which the PDF/A-1 limit of 8,191 elements applies to.
    /// </summary>
    public int ElementCount { get; }
}

/// <summary>A run of glyphs, by index into the sorted glyph list, that one font of a split holds.</summary>
/// <param name="Start">The index of the first glyph.</param>
/// <param name="Length">The number of glyphs.</param>
internal readonly record struct GlyphGroup(int Start, int Length);

/// <summary>
/// Builds the widths of a CIDFont (spec 27 FR-PDF-187, FR-PDF-210; ISO 32000-2 section 9.7.4.3): the advances of the used glyphs from <c>hmtx</c>
/// as integers in thousandths of an em, <c>/DW</c> the most frequent of them, and <c>/W</c> for the other glyphs in the two compact forms.
/// </summary>
/// <remarks>
/// <para>
/// <b>Widths.</b> <see cref="MeasureAdvances"/> scales each advance with integer arithmetic, rounding halves away from zero, so the result does not
/// depend on floating-point behaviour.
/// </para>
/// <para>
/// <b>Default width.</b> The most frequent width among the glyphs, the smallest one among equally frequent widths; 1000, the default of the
/// format, when there is no glyph. Glyphs with that width are left out of <c>/W</c>.
/// </para>
/// <para>
/// <b>Compaction.</b> A group of consecutive CIDs that all differ from <c>/DW</c> is written as <c>c [w1 w2 ...]</c>; inside it a run of at least
/// three equal widths is written as <c>c1 c2 w</c>, which is shorter than listing them. Shorter runs stay in the array. A glyph with the default
/// width ends a group, because its width is not listed.
/// </para>
/// <para>
/// <b>PDF/A-1.</b> ISO 19005-1 inherits the implementation limit of 8,191 elements of an array (ISO 32000-1 Annex C.2). A font whose
/// <see cref="WidthArray.ElementCount"/> exceeds <see cref="MaxPdfA1ArrayElements"/> is split by <see cref="Partition"/> into runs of consecutive
/// glyphs that each fit; every run becomes a font of its own with its own <c>/DW</c>.
/// </para>
/// </remarks>
internal static class WidthArrayBuilder
{
    /// <summary>The width of a glyph in thousandths of an em when there is no glyph to take a default from (ISO 32000-2 Table 115: <c>/DW</c> defaults to 1000).</summary>
    public const int FallbackDefaultWidth = 1000;

    /// <summary>The size of an array that PDF/A-1 allows, 8,191 elements (ISO 32000-1 Annex C.2).</summary>
    public const int MaxPdfA1ArrayElements = 8191;

    // A run of this many equal widths is shorter as "c1 c2 w" (3 elements) than inside an array form (one element each).
    private const int MinRangeRun = 3;

    private const int GlyphSpaceUnits = 1000;

    /// <summary>Reads the advances of glyphs and scales them to thousandths of an em.</summary>
    /// <param name="face">The face.</param>
    /// <param name="glyphs">The glyph IDs.</param>
    /// <param name="variation">The variation coordinates of the instance; the default for a static face.</param>
    /// <returns>The widths, one for each glyph: <c>hmtx</c> advance times 1000 over the units per em, rounded half away from zero.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public static int[] MeasureAdvances(FontFace face, ReadOnlySpan<ushort> glyphs, in VariationCoordinates variation)
    {
        ArgumentNullException.ThrowIfNull(face);
        int[] widths = new int[glyphs.Length];
        for (int i = 0; i < widths.Length; i++)
        {
            widths[i] = ScaleToGlyphSpace(face.GetGlyphMetrics(glyphs[i], variation).Advance, face.UnitsPerEm);
        }

        return widths;
    }

    /// <summary>Scales a distance in font units to thousandths of an em, rounding halves away from zero.</summary>
    /// <param name="value">The distance in font units.</param>
    /// <param name="unitsPerEm">The font units per em; positive.</param>
    /// <returns>The distance in thousandths of an em.</returns>
    public static int ScaleToGlyphSpace(long value, int unitsPerEm)
    {
        long scaled = value * GlyphSpaceUnits;
        long half = unitsPerEm / 2;
        return (int)(scaled >= 0 ? (scaled + half) / unitsPerEm : -((-scaled + half) / unitsPerEm));
    }

    /// <summary>Chooses <c>/DW</c>.</summary>
    /// <param name="widths">The widths of the glyphs.</param>
    /// <returns>The most frequent width, the smallest among equally frequent ones; <see cref="FallbackDefaultWidth"/> for no width.</returns>
    public static int ChooseDefaultWidth(ReadOnlySpan<int> widths)
    {
        if (widths.IsEmpty)
        {
            return FallbackDefaultWidth;
        }

        Dictionary<int, int> counts = [];
        foreach (int width in widths)
        {
            counts[width] = counts.GetValueOrDefault(width) + 1;
        }

        int best = 0;
        int bestCount = 0;
        foreach (KeyValuePair<int, int> entry in counts)
        {
            if (entry.Value > bestCount || (entry.Value == bestCount && entry.Key < best))
            {
                best = entry.Key;
                bestCount = entry.Value;
            }
        }

        return best;
    }

    /// <summary>Builds <c>/DW</c> and <c>/W</c> for glyphs whose CID is the glyph ID.</summary>
    /// <param name="glyphs">The glyph IDs in strictly ascending order.</param>
    /// <param name="widths">The width of each glyph in thousandths of an em.</param>
    /// <returns>The widths.</returns>
    /// <exception cref="ArgumentException">The spans differ in length, or the glyph IDs are not strictly ascending.</exception>
    public static WidthArray Build(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> widths)
    {
        if (glyphs.Length != widths.Length)
        {
            throw new ArgumentException("Each glyph needs exactly one width.", nameof(widths));
        }

        for (int i = 1; i < glyphs.Length; i++)
        {
            if (glyphs[i] <= glyphs[i - 1])
            {
                throw new ArgumentException("The glyph IDs must be in strictly ascending order.", nameof(glyphs));
            }
        }

        int defaultWidth = ChooseDefaultWidth(widths);
        List<WidthSegment> segments = [];
        int index = 0;
        while (index < glyphs.Length)
        {
            if (widths[index] == defaultWidth)
            {
                index++;
                continue;
            }

            // A group of consecutive CIDs that all differ from the default width.
            int groupEnd = index + 1;
            while (groupEnd < glyphs.Length && glyphs[groupEnd] == glyphs[groupEnd - 1] + 1 && widths[groupEnd] != defaultWidth)
            {
                groupEnd++;
            }

            // Inside it, long runs of equal widths take the range form and the glyphs between them the array form.
            int pending = index;
            int position = index;
            while (position < groupEnd)
            {
                int runEnd = position + 1;
                while (runEnd < groupEnd && widths[runEnd] == widths[position])
                {
                    runEnd++;
                }

                if (runEnd - position >= MinRangeRun)
                {
                    AddArray(segments, glyphs, widths, pending, position);
                    segments.Add(WidthSegment.Range(glyphs[position], glyphs[runEnd - 1], widths[position]));
                    pending = runEnd;
                }

                position = runEnd;
            }

            AddArray(segments, glyphs, widths, pending, groupEnd);
            index = groupEnd;
        }

        return new WidthArray(defaultWidth, segments);
    }

    /// <summary>
    /// Splits glyphs into runs of consecutive glyphs whose <c>/W</c> arrays each stay within a limit (FR-PDF-210): the runs are as long as
    /// possible, found by halving, and each is judged with its own <c>/DW</c>.
    /// </summary>
    /// <param name="glyphs">The glyph IDs in strictly ascending order.</param>
    /// <param name="widths">The width of each glyph.</param>
    /// <param name="maxElements">The limit of <see cref="WidthArray.ElementCount"/>, at least 3, which one glyph can need; <see cref="MaxPdfA1ArrayElements"/> by default.</param>
    /// <returns>
    /// The runs in order, together all glyphs, none empty; a single run (empty for no glyph) when the whole font fits. The runs are disjoint, so each
    /// glyph is shown by exactly one font.
    /// </returns>
    /// <exception cref="ArgumentException">The glyphs are not ascending or the spans differ in length.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxElements"/> is below 3.</exception>
    public static IReadOnlyList<GlyphGroup> Partition(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> widths, int maxElements = MaxPdfA1ArrayElements)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxElements, 3);
        if (Build(glyphs, widths).ElementCount <= maxElements)
        {
            return [new GlyphGroup(0, glyphs.Length)];
        }

        List<GlyphGroup> groups = [];
        int start = 0;
        while (start < glyphs.Length)
        {
            int remaining = glyphs.Length - start;
            if (Fits(glyphs, widths, start, remaining, maxElements))
            {
                groups.Add(new GlyphGroup(start, remaining));
                break;
            }

            // One glyph always fits; the whole remainder does not. The run found keeps "fits" at its low end, so it is valid even where the
            // element count does not grow evenly with the run (a new default width can make a longer run smaller).
            int low = 1;
            int high = remaining;
            while (high - low > 1)
            {
                int middle = low + ((high - low) / 2);
                if (Fits(glyphs, widths, start, middle, maxElements))
                {
                    low = middle;
                }
                else
                {
                    high = middle;
                }
            }

            groups.Add(new GlyphGroup(start, low));
            start += low;
        }

        return groups;
    }

    /// <summary>Writes <c>/DW</c> and, when some glyph differs from it, <c>/W</c> into the dictionary of a CIDFont.</summary>
    /// <param name="values">The writer, inside the dictionary.</param>
    /// <param name="widths">The widths.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PdfValueWriter values, WidthArray widths)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(widths);
        values.WriteName("DW"u8);
        values.WriteInteger(widths.DefaultWidth);
        if (widths.Segments.Count == 0)
        {
            return;
        }

        values.WriteName("W"u8);
        values.BeginArray();
        foreach (WidthSegment segment in widths.Segments)
        {
            values.WriteInteger(segment.FirstCid);
            if (segment.IsRange)
            {
                values.WriteInteger(segment.LastCid);
                values.WriteInteger(segment.Widths[0]);
                continue;
            }

            values.BeginArray();
            foreach (int width in segment.Widths)
            {
                values.WriteInteger(width);
            }

            values.EndArray();
        }

        values.EndArray();
    }

    private static bool Fits(ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> widths, int start, int length, int maxElements)
    {
        return Build(glyphs.Slice(start, length), widths.Slice(start, length)).ElementCount <= maxElements;
    }

    private static void AddArray(List<WidthSegment> segments, ReadOnlySpan<ushort> glyphs, ReadOnlySpan<int> widths, int start, int end)
    {
        if (start < end)
        {
            segments.Add(WidthSegment.Array(glyphs[start], widths[start..end].ToArray()));
        }
    }
}
