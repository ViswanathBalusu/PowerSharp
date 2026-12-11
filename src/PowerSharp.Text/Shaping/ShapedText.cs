// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Text.Shaping;

/// <summary>The flags of a shaped glyph (chapter 12 section 3.4, FR-LYT-140).</summary>
#pragma warning disable CA1711 // The name is the one of spec 12 section 3.4; the type is a [Flags] enum, so the suffix is accurate.
[Flags]
public enum GlyphFlags
#pragma warning restore CA1711
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>Breaking a line before the cluster of this glyph and shaping the two parts separately would give other glyphs (FR-LYT-150).</summary>
    UnsafeToBreak = 1,

    /// <summary>Joining the text before this glyph's cluster with other text and shaping it again could change the glyphs.</summary>
    UnsafeToConcat = 2,

    /// <summary>The glyph is a mark: its <c>GDEF</c> glyph class is mark, or, when the face has no glyph classes, its character is a nonspacing or enclosing mark.</summary>
    Mark = 4,

    /// <summary>The glyph replaces several glyphs (a ligature substitution).</summary>
    Ligature = 8,
}

/// <summary>The position of a shaped glyph in font units, x to the right and y up like the glyph outlines (chapter 12 section 3.4).</summary>
/// <param name="XAdvance">How far the pen moves along x after the glyph.</param>
/// <param name="YAdvance">How far the pen moves along y after the glyph; negative in vertical text, where the pen moves down.</param>
/// <param name="XOffset">The horizontal offset of the glyph from the pen position; it does not move the pen.</param>
/// <param name="YOffset">The vertical offset of the glyph from the pen position; it does not move the pen.</param>
/// <remarks>In horizontal text the glyph origin is its horizontal origin; in vertical text it is its vertical origin (<see cref="GlyphMetrics.OriginY"/>, horizontally centred).</remarks>
public readonly record struct GlyphPosition(int XAdvance, int YAdvance, int XOffset, int YOffset);

/// <summary>
/// The result of <see cref="TextShaper.Shape"/> (chapter 12 section 3.4, FR-LYT-140, FR-LYT-149): the glyphs of one item with their
/// clusters, positions in font units and flags, in visual order.
/// </summary>
/// <remarks>
/// <para>
/// The glyphs are in visual order: for <see cref="TextDirection.LeftToRight"/> in the order of the text, for
/// <see cref="TextDirection.RightToLeft"/> reversed, so that a renderer always places them one after the other by their advances. The
/// cluster of a glyph is the UTF-16 index, in the context text given to <see cref="TextShaper.Shape"/>, of the first code unit of the
/// text the glyph comes from. Clusters are whole grapheme clusters (UAX #29) or merges of them, and they are monotonic: non-decreasing
/// for left-to-right items, non-increasing for right-to-left items. Every glyph therefore maps to one UTF-16 range
/// (<see cref="GetClusterRange"/>), which hit testing, <c>ActualText</c> and ToUnicode use; the glyphs of one cluster share it.
/// </para>
/// <para>The object is immutable and thread-safe.</para>
/// </remarks>
public sealed class ShapedText
{
    private readonly ushort[] _glyphIds;
    private readonly int[] _clusters;
    private readonly GlyphPosition[] _positions;
    private readonly GlyphFlags[] _flags;

    /// <summary>Initializes a new instance of the <see cref="ShapedText"/> class; the arrays are kept, not copied.</summary>
    internal ShapedText(FontFace face, int textStart, int textLength, TextDirection direction, bool vertical, ushort[] glyphIds, int[] clusters, GlyphPosition[] positions, GlyphFlags[] flags)
    {
        Face = face;
        TextStart = textStart;
        TextLength = textLength;
        Direction = direction;
        IsVertical = vertical;
        _glyphIds = glyphIds;
        _clusters = clusters;
        _positions = positions;
        _flags = flags;
    }

    /// <summary>Gets the face the glyph IDs belong to.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the UTF-16 index of the shaped item in the context text.</summary>
    public int TextStart { get; }

    /// <summary>Gets the number of UTF-16 code units of the shaped item.</summary>
    public int TextLength { get; }

    /// <summary>Gets the direction of the item.</summary>
    public TextDirection Direction { get; }

    /// <summary>Gets a value indicating whether the item was shaped for vertical text.</summary>
    public bool IsVertical { get; }

    /// <summary>Gets the number of glyphs.</summary>
    public int GlyphCount => _glyphIds.Length;

    /// <summary>Gets the glyph IDs, in visual order.</summary>
    public ReadOnlySpan<ushort> GlyphIds => _glyphIds;

    /// <summary>Gets the cluster of each glyph: the UTF-16 index in the context text of the start of the text the glyph comes from.</summary>
    public ReadOnlySpan<int> Clusters => _clusters;

    /// <summary>Gets the advance and offset of each glyph, in font units.</summary>
    public ReadOnlySpan<GlyphPosition> Positions => _positions;

    /// <summary>Gets the flags of each glyph.</summary>
    public ReadOnlySpan<GlyphFlags> Flags => _flags;

    /// <summary>Gets the UTF-16 range, in the context text, of the cluster a glyph belongs to: from its cluster value to the next cluster value of the item, or to the end of the item.</summary>
    /// <param name="glyphIndex">The index of the glyph, 0 to <see cref="GlyphCount"/> - 1.</param>
    /// <returns>The range, with indexes from the start of the context text.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphIndex"/> is negative or not less than <see cref="GlyphCount"/>.</exception>
    public Range GetClusterRange(int glyphIndex)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(glyphIndex);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(glyphIndex, _clusters.Length);
        int cluster = _clusters[glyphIndex];
        int end = TextStart + TextLength;

        // The clusters grow in the direction of the text: forward for left-to-right items, backward for right-to-left ones.
        int step = Direction == TextDirection.RightToLeft ? -1 : 1;
        for (int i = glyphIndex + step; i >= 0 && i < _clusters.Length; i += step)
        {
            if (_clusters[i] != cluster)
            {
                end = _clusters[i];
                break;
            }
        }

        return new Range(cluster, end);
    }
}
