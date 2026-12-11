// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// A reference from a glyph run to one font face (spec 03 section 4.6, FR-DLS-061): its identity, the outlines of its
/// glyphs, its metrics and the font program that fixed-layout backends embed.
/// </summary>
/// <remarks>
/// <para>
/// The display list sits below the text engine, so it knows a face only through this interface. The font engine of
/// <c>PowerSharp.Text</c> implements it for real fonts and the box-glyph face of <c>PowerSharp.Graphics.Testing</c> for tests
/// and conformance scenes.
/// </para>
/// <para>
/// <b>Coordinates.</b> All lengths are in em units: 1.0 is one em, whatever <see cref="UnitsPerEm"/> is, so a glyph run scales
/// them by its em size in points. Outlines use the font convention: the origin is the glyph origin on the baseline, +x runs
/// along the advance direction and +y runs up. Converting to the y-down page is the job of the glyph-run geometry, not of the
/// face.
/// </para>
/// <para>
/// <b>Contract for implementations.</b> A face is immutable and safe to use from any number of threads at once; every member
/// returns the same value for the same arguments for the lifetime of the face, so that rendering is deterministic. Two faces
/// with equal <see cref="Identity"/> must report the same outlines, metrics and advances.
/// </para>
/// </remarks>
public interface IFontFaceRef
{
    /// <summary>Gets the identity of the face; glyph runs of equal identity use the same face.</summary>
    FontFaceIdentity Identity { get; }

    /// <summary>
    /// Gets the number of design units in one em of the font file, for example 1000 or 2048. It is greater than 0. Outlines and
    /// metrics are already divided by it; it is exposed so that backends can write the font's own coordinate system.
    /// </summary>
    int UnitsPerEm { get; }

    /// <summary>Gets the number of glyphs; valid glyph IDs are 0 to <see cref="GlyphCount"/> - 1.</summary>
    int GlyphCount { get; }

    /// <summary>Gets the line metrics of the face for horizontal and vertical text, in em units.</summary>
    FontFaceMetrics Metrics { get; }

    /// <summary>Gets the font file that backends embed or subset. Its content hash is <see cref="FontFaceIdentity.ContentHash"/>.</summary>
    FontProgram Program { get; }

    /// <summary>Gets the outline of a glyph.</summary>
    /// <param name="glyphId">The glyph ID in the font file.</param>
    /// <returns>The outline in em units with y up, relative to the glyph origin; <see cref="Path.Empty"/> for a glyph that draws nothing, such as a space.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not less than <see cref="GlyphCount"/>.</exception>
    Path GetOutline(uint glyphId);

    /// <summary>Gets the advance of a glyph along the baseline in horizontal text.</summary>
    /// <param name="glyphId">The glyph ID in the font file.</param>
    /// <returns>The advance in em units, not negative.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not less than <see cref="GlyphCount"/>.</exception>
    float GetHorizontalAdvance(uint glyphId);

    /// <summary>Gets the advance of a glyph down the column in vertical text.</summary>
    /// <param name="glyphId">The glyph ID in the font file.</param>
    /// <returns>The advance in em units, not negative.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not less than <see cref="GlyphCount"/>.</exception>
    float GetVerticalAdvance(uint glyphId);
}
