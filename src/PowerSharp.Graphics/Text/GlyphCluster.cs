// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Graphics.Text;

/// <summary>
/// The range of the source text of a glyph run that one glyph stands for: a UTF-16 start index and a length in UTF-16 code
/// units (spec 03 section 4.7, FR-DLS-062).
/// </summary>
/// <remarks>
/// The type is a plain carrier and does not validate; <see cref="GlyphRun"/> and <see cref="ClusterMap"/> check that the range lies inside the source
/// text. A ligature glyph has a range of several characters, the glyphs of one decomposed cluster share one range, and a glyph
/// that stands for no text (a hyphen that layout inserted) has a length of 0. Its properties are declared without
/// <see langword="init"/> accessors, so a cluster cannot change after it is created.
/// </remarks>
/// <param name="Start">The zero-based UTF-16 index of the first code unit of the range.</param>
/// <param name="Length">The number of UTF-16 code units in the range.</param>
public readonly record struct GlyphCluster(int Start, int Length)
{
    /// <summary>Gets the zero-based UTF-16 index of the first code unit of the range.</summary>
    public int Start { get; } = Start;

    /// <summary>Gets the number of UTF-16 code units in the range.</summary>
    public int Length { get; } = Length;

    /// <summary>Gets the index one past the last code unit of the range.</summary>
    public int End => Start + Length;
}
