// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Raster.Text;

/// <summary>
/// Synthetic bold and oblique of glyph runs in the raster backend (spec 25 section 4.5, FR-RAS-090, FR-RAS-091, T25.10.03): the outline that
/// a glyph mask fills under a <see cref="SyntheticStyle"/>, and the key that tells two glyph masks apart.
/// </summary>
/// <remarks>
/// <para>
/// <b>Bold.</b> When the bold width w (em units) of the style is not 0, the mask of a glyph is the non-zero fill of the glyph outline together
/// with the outline of a stroke of width w around it, with round joins, drawn in the fill paint (FR-RAS-091). That shape is exactly
/// <see cref="SyntheticStyle.EmboldenOutline(Path, float)"/> of S03.07: the union of the glyph and its stroke, one outline of straight
/// contours with winding 1 inside, computed in em units with a fixed tolerance, so the rasterizer, the glyph clips, the PDF and the SVG
/// writers all embolden a glyph the same way. Because the emboldened outline is in em units it is placed, quantized and rasterized like
/// any other outline, and the glyph grows by w ÷ 2 em on every side.
/// </para>
/// <para>
/// <b>Oblique.</b> The skew of the style is not applied to the outline: it is part of the matrix of each glyph that
/// <see cref="GlyphRunGeometry.CopyGlyphTransforms"/> gives (a skew about the baseline origin of the glyph, in the glyph's own frame, so a
/// turned glyph of a vertical run leans along its own up direction), and that matrix is quantized by <see cref="GlyphPlacement"/> with the
/// rest of the placement. The skew therefore reaches the mask key through the normalized 2 × 2 matrix.
/// </para>
/// <para>
/// <b>Mask key.</b> <see cref="GlyphMaskKey"/> holds what FR-RAS-093 lists (face identity, glyph ID, device em size on the 1/64-pixel grid,
/// normalized matrix on the 1/4096 grid, subpixel phase on the 1/4-pixel grid) plus the bold width, which changes the outline but not the
/// matrix. Two glyphs with equal keys have byte-identical masks; the glyph mask cache of T25.10.05 stores masks under these keys.
/// </para>
/// </remarks>
internal static class SyntheticGlyphs
{
    /// <summary>Gives the em-unit outline that the mask of a glyph fills under a style: the outline itself, or its emboldened outline.</summary>
    /// <param name="outline">The em-unit outline of the glyph, as <see cref="IFontFaceRef.GetOutline(uint)"/> returns it.</param>
    /// <param name="boldWidth">The bold width of the style in em units, finite and at least 0; 0 means no emboldening.</param>
    /// <returns>
    /// <paramref name="outline"/> when the width is 0 or the outline is empty; otherwise the union of the glyph and its stroke of width
    /// <paramref name="boldWidth"/> with round joins (<see cref="SyntheticStyle.EmboldenOutline(Path, float)"/>).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="boldWidth"/> is not finite or is negative.</exception>
    internal static Path MaskOutline(Path outline, float boldWidth)
    {
        ArgumentNullException.ThrowIfNull(outline);
        return boldWidth == 0f ? outline : SyntheticStyle.EmboldenOutline(outline, boldWidth);
    }

    /// <summary>Gives the key of the mask of one glyph placed on the device under a style.</summary>
    /// <param name="face">The face of the glyph.</param>
    /// <param name="glyphId">The glyph ID.</param>
    /// <param name="style">The synthetic style of the run: its bold width enters the key; its skew is already part of <paramref name="placement"/>.</param>
    /// <param name="placement">The quantized placement of the glyph, made from the glyph matrix that includes the skew of the style.</param>
    /// <returns>The key.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    internal static GlyphMaskKey MaskKey(IFontFaceRef face, uint glyphId, SyntheticStyle style, in GlyphPlacement placement)
    {
        ArgumentNullException.ThrowIfNull(face);

        // Every quantity is an exact multiple of its step, so the products are exact integers.
        return new GlyphMaskKey(
            face.Identity,
            glyphId,
            (long)(placement.EmSize * GlyphPlacement.EmSizeSteps),
            Steps(placement.M11),
            Steps(placement.M12),
            Steps(placement.M21),
            Steps(placement.M22),
            placement.PhaseX,
            placement.PhaseY,
            style.BoldWidth);
    }

    private static int Steps(double normalized)
    {
        return (int)(normalized * GlyphPlacement.MatrixSteps);
    }
}

/// <summary>
/// The identity of a glyph coverage mask (FR-RAS-093, T25.10.03): face identity, glyph ID, device em size in 1/64 pixel, the normalized
/// 2 × 2 matrix in 1/4096 (which includes the oblique skew), the subpixel phase in 1/4 pixel and the synthetic bold width in em units.
/// </summary>
/// <param name="Face">The identity of the face; faces with equal identities have the same outlines.</param>
/// <param name="GlyphId">The glyph ID.</param>
/// <param name="EmSize">The device em size in steps of 1/64 pixel.</param>
/// <param name="M11">The entry M11 of the normalized matrix in steps of 1/4096.</param>
/// <param name="M12">The entry M12 of the normalized matrix in steps of 1/4096.</param>
/// <param name="M21">The entry M21 of the normalized matrix in steps of 1/4096; the oblique skew shows here.</param>
/// <param name="M22">The entry M22 of the normalized matrix in steps of 1/4096.</param>
/// <param name="PhaseX">The horizontal subpixel phase in quarters of a pixel, 0 to 3.</param>
/// <param name="PhaseY">The vertical subpixel phase in quarters of a pixel, 0 to 3.</param>
/// <param name="BoldWidth">The synthetic bold width in em units; 0 for a regular glyph.</param>
internal readonly record struct GlyphMaskKey(
    FontFaceIdentity Face,
    uint GlyphId,
    long EmSize,
    int M11,
    int M12,
    int M21,
    int M22,
    int PhaseX,
    int PhaseY,
    float BoldWidth);
