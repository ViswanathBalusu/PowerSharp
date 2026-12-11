// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Runtime.InteropServices;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// The validated map between the glyphs of a run and the UTF-16 ranges of its source text (spec 03 section 4.7, FR-DLS-062,
/// FR-DLS-060): which text a glyph stands for and which glyphs draw a piece of text.
/// </summary>
/// <remarks>
/// <para>
/// <b>Model.</b> Glyphs are stored in visual order. Each glyph maps to one range of the source text, its cluster. Taken in
/// logical order (the visual order of an even bidi level, the reverse of it for an odd level) the clusters tile the text:
/// each cluster starts where the one before it ended, so ranges never overlap, never leave a gap and are monotonic, increasing
/// along the glyphs of an even level and decreasing along the glyphs of an odd level. Glyphs with exactly the same range form
/// one cluster of several glyphs (one-to-many, a decomposed or reordered character such as a Devanagari consonant with a
/// vowel sign that is drawn on its left). One glyph with a range of several characters is a ligature (many-to-one). A glyph
/// with an empty range stands for no text, such as a hyphen that layout inserted; it sits at a boundary between two clusters.
/// </para>
/// <para>
/// <b>Validation.</b> <see cref="Create"/> rejects ranges that leave the text, that overlap or are out of order for the bidi
/// level, that leave a part of the text uncovered, and that start or end between the two halves of a surrogate pair. A lone
/// surrogate is not split by any range, so it is accepted like any other code unit. Text without glyphs is valid only when it
/// is empty.
/// </para>
/// <para>
/// <b>Queries.</b> The queries use <see cref="Range"/> for both kinds of index: the start is inclusive, the end exclusive and
/// "from the end" indexes count from <see cref="TextLength"/> or <see cref="GlyphCount"/>. A text range is in UTF-16 code
/// units and a glyph range in visual glyph indexes. A result is never a "from the end" range.
/// </para>
/// <para>
/// Instances are immutable and own a private copy of the clusters. Equality is structural over the text length, the bidi level
/// and the clusters.
/// </para>
/// </remarks>
public sealed class ClusterMap : IEquatable<ClusterMap>
{
    private readonly GlyphCluster[] _clusters;

    // The caller hands over validated clusters that nothing else refers to.
    private ClusterMap(int textLength, int bidiLevel, GlyphCluster[] clusters)
    {
        TextLength = textLength;
        BidiLevel = bidiLevel;
        _clusters = clusters;
    }

    /// <summary>Gets the length of the source text in UTF-16 code units.</summary>
    public int TextLength { get; }

    /// <summary>Gets the Unicode bidi embedding level of the run, 0 to <see cref="GlyphRun.MaxBidiLevel"/>.</summary>
    public int BidiLevel { get; }

    /// <summary>Gets a value that tells whether the bidi level is odd, so that the clusters decrease along the glyphs.</summary>
    public bool IsRightToLeft => (BidiLevel & 1) != 0;

    /// <summary>Gets the number of glyphs.</summary>
    public int GlyphCount => _clusters.Length;

    /// <summary>Gets the cluster range of every glyph in visual order, as a read-only view of the private storage.</summary>
    public ReadOnlySpan<GlyphCluster> Clusters => _clusters;

    /// <summary>Tells whether two maps are equal; see <see cref="Equals(ClusterMap)"/>.</summary>
    /// <param name="left">The first map, or <see langword="null"/>.</param>
    /// <param name="right">The second map, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are <see langword="null"/> or both are equal.</returns>
    public static bool operator ==(ClusterMap? left, ClusterMap? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two maps differ; see <see cref="Equals(ClusterMap)"/>.</summary>
    /// <param name="left">The first map, or <see langword="null"/>.</param>
    /// <param name="right">The second map, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when exactly one is <see langword="null"/> or they are not equal.</returns>
    public static bool operator !=(ClusterMap? left, ClusterMap? right)
    {
        return !(left == right);
    }

    /// <summary>Creates a cluster map after validating it.</summary>
    /// <param name="sourceText">The text the run was shaped from, in logical order.</param>
    /// <param name="bidiLevel">The Unicode bidi embedding level of the run, 0 to <see cref="GlyphRun.MaxBidiLevel"/>.</param>
    /// <param name="clusters">The range of <paramref name="sourceText"/> that each glyph stands for, in visual order; the map keeps a copy.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sourceText"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bidiLevel"/> is outside 0 to 125, or a range is negative or leaves <paramref name="sourceText"/>.</exception>
    /// <exception cref="ArgumentException">
    /// The ranges overlap, are not monotonic for the bidi level, leave part of the text uncovered, or split a surrogate pair.
    /// </exception>
    public static ClusterMap Create(string sourceText, int bidiLevel, ReadOnlySpan<GlyphCluster> clusters)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        if (bidiLevel < 0 || bidiLevel > GlyphRun.MaxBidiLevel)
        {
            throw new ArgumentOutOfRangeException(nameof(bidiLevel), bidiLevel, "The bidi level must be in 0 to 125.");
        }

        int length = sourceText.Length;
        for (int i = 0; i < clusters.Length; i++)
        {
            GlyphCluster cluster = clusters[i];
            if (cluster.Start < 0 || cluster.Length < 0 || cluster.Start > length || cluster.Length > length - cluster.Start)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(clusters),
                    string.Create(CultureInfo.InvariantCulture, $"The cluster of glyph {i} (start {cluster.Start}, length {cluster.Length}) is not inside the source text of {length} UTF-16 code units."));
            }

            if (SplitsSurrogatePair(sourceText, cluster.Start) || SplitsSurrogatePair(sourceText, cluster.End))
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The cluster of glyph {i} (start {cluster.Start}, length {cluster.Length}) splits a surrogate pair."),
                    nameof(clusters));
            }
        }

        // Walk the glyphs in logical order and let the clusters tile the text.
        bool rightToLeft = (bidiLevel & 1) != 0;
        int covered = 0;
        GlyphCluster previous = default;
        bool hasPrevious = false;
        for (int step = 0; step < clusters.Length; step++)
        {
            int glyph = rightToLeft ? clusters.Length - 1 - step : step;
            GlyphCluster cluster = clusters[glyph];
            if (hasPrevious && cluster == previous)
            {
                continue;
            }

            if (cluster.Start > covered)
            {
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The text from {covered} to {cluster.Start} is not covered: the cluster of glyph {glyph} starts at {cluster.Start}."),
                    nameof(clusters));
            }

            if (cluster.Start < covered)
            {
                string order = rightToLeft ? "decrease" : "increase";
                throw new ArgumentException(
                    string.Create(CultureInfo.InvariantCulture, $"The cluster of glyph {glyph} (start {cluster.Start}, length {cluster.Length}) overlaps the cluster before it in text order or is out of order; at bidi level {bidiLevel} the clusters must {order} along the glyphs and must not overlap."),
                    nameof(clusters));
            }

            covered = cluster.End;
            previous = cluster;
            hasPrevious = true;
        }

        if (covered < length)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The text from {covered} to {length} is not covered by any glyph."),
                nameof(clusters));
        }

        return new ClusterMap(length, bidiLevel, clusters.ToArray());
    }

    /// <summary>Creates the cluster map of a glyph run.</summary>
    /// <param name="run">The run whose source text, bidi level and clusters are used.</param>
    /// <returns>The map.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The clusters of the run do not form a valid map; see <see cref="Create"/>.</exception>
    public static ClusterMap ForRun(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Create(run.SourceText, run.BidiLevel, run.Clusters);
    }

    /// <summary>Gets the range of the source text that a glyph stands for.</summary>
    /// <param name="glyphIndex">The zero-based index of the glyph in visual order.</param>
    /// <returns>The UTF-16 range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphIndex"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public GlyphCluster GetCluster(int glyphIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyphIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphIndex, _clusters.Length);
        return _clusters[glyphIndex];
    }

    /// <summary>Gets the glyphs that share the cluster of one glyph, which is one glyph for a plain or ligature cluster and several for a decomposed one.</summary>
    /// <param name="glyphIndex">The zero-based index of a glyph in visual order.</param>
    /// <returns>The range of visual glyph indexes of every glyph whose range equals the range of <paramref name="glyphIndex"/>, adjacent to it; it contains <paramref name="glyphIndex"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphIndex"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public Range GetClusterGlyphRange(int glyphIndex)
    {
        GlyphCluster cluster = GetCluster(glyphIndex);
        int first = glyphIndex;
        while (first > 0 && _clusters[first - 1] == cluster)
        {
            first--;
        }

        int end = glyphIndex + 1;
        while (end < _clusters.Length && _clusters[end] == cluster)
        {
            end++;
        }

        return new Range(first, end);
    }

    /// <summary>
    /// Gets the glyphs that draw a range of the source text: the query of PDF ToUnicode and ActualText writers and of hit testing.
    /// </summary>
    /// <param name="textRange">A range of UTF-16 code units inside <see cref="TextLength"/>.</param>
    /// <returns>
    /// The smallest range of visual glyph indexes that holds every glyph whose cluster shares at least one code unit with
    /// <paramref name="textRange"/>, and every glyph with an empty cluster that lies strictly inside it. It can hold glyphs
    /// that stand for more text than asked for: a ligature that is only partly inside the range is included whole. An empty
    /// text range selects no glyph and returns <c>0..0</c>.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="textRange"/> does not lie inside the text.</exception>
    public Range GetGlyphRange(Range textRange)
    {
        (int start, int length) = textRange.GetOffsetAndLength(TextLength);
        if (length == 0)
        {
            return new Range(0, 0);
        }

        int end = start + length;
        int first = -1;
        int last = -1;
        for (int i = 0; i < _clusters.Length; i++)
        {
            GlyphCluster cluster = _clusters[i];
            bool selected = cluster.Length == 0
                ? start < cluster.Start && cluster.Start < end
                : cluster.Start < end && start < cluster.End;
            if (selected)
            {
                if (first < 0)
                {
                    first = i;
                }

                last = i;
            }
        }

        return first < 0 ? new Range(0, 0) : new Range(first, last + 1);
    }

    /// <summary>Gets the source text that a range of glyphs stands for: the query of ActualText writers and of selection.</summary>
    /// <param name="glyphRange">A range of visual glyph indexes inside <see cref="GlyphCount"/>.</param>
    /// <returns>
    /// The smallest range of UTF-16 code units that holds the clusters of every glyph in <paramref name="glyphRange"/>. A glyph
    /// that shares its cluster with glyphs outside the range still contributes the whole cluster, since a cluster cannot be
    /// split. An empty glyph range returns <c>0..0</c>; glyphs with empty clusters only give an empty range at their position.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphRange"/> does not lie inside the glyphs.</exception>
    public Range GetTextRange(Range glyphRange)
    {
        (int start, int length) = glyphRange.GetOffsetAndLength(_clusters.Length);
        if (length == 0)
        {
            return new Range(0, 0);
        }

        int textStart = int.MaxValue;
        int textEnd = int.MinValue;
        for (int i = start; i < start + length; i++)
        {
            GlyphCluster cluster = _clusters[i];
            textStart = Math.Min(textStart, cluster.Start);
            textEnd = Math.Max(textEnd, cluster.End);
        }

        return new Range(textStart, textEnd);
    }

    /// <summary>Tells whether another map has the same text length, bidi level and clusters.</summary>
    /// <param name="other">The map to compare with.</param>
    /// <returns><see langword="true"/> when <paramref name="other"/> is not <see langword="null"/> and equal in every respect.</returns>
    public bool Equals(ClusterMap? other)
    {
        return other is not null
            && (ReferenceEquals(this, other)
                || (TextLength == other.TextLength
                    && BidiLevel == other.BidiLevel
                    && _clusters.AsSpan().SequenceEqual(other._clusters)));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as ClusterMap);
    }

    /// <summary>Returns a hash code over every field, consistent with <see cref="Equals(ClusterMap)"/>.</summary>
    /// <returns>The hash code. Like every <see cref="HashCode"/> value it differs between processes.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        hash.Add(TextLength);
        hash.Add(BidiLevel);
        hash.Add(_clusters.Length);
        hash.AddBytes(MemoryMarshal.AsBytes(_clusters.AsSpan()));
        return hash.ToHashCode();
    }

    /// <summary>Formats a summary of the map with the invariant culture, for diagnostics.</summary>
    /// <returns>For example <c>ClusterMap(3 glyphs, 4 chars, level 1)</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"ClusterMap({_clusters.Length} glyphs, {TextLength} chars, level {BidiLevel})");
    }

    // A boundary between two UTF-16 code units splits a surrogate pair when a high surrogate precedes it and a low surrogate follows it.
    private static bool SplitsSurrogatePair(string text, int boundary)
    {
        return boundary > 0 && boundary < text.Length && char.IsHighSurrogate(text[boundary - 1]) && char.IsLowSurrogate(text[boundary]);
    }
}
