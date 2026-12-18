// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Rendering.Raster.Text;

/// <summary>
/// The quantized placement of one glyph on the device (spec 25 section 4.5, FR-RAS-090, FR-RAS-093, T25.10.01): the matrix from the
/// em-unit outline space of the glyph to device pixels, split into a device em size on a grid of 1/64 pixel, a 2 × 2 matrix normalized by
/// the em size on a grid of 1/4096, and an origin made of a whole pixel and a subpixel phase on a grid of 1/4 pixel.
/// </summary>
/// <remarks>
/// <para>
/// <b>Why.</b> A glyph is rasterized as its own coverage mask in a local frame whose origin is the whole pixel of the glyph origin
/// (<see cref="LocalTransform"/>), and the mask is composited at that whole pixel. Every glyph with the same face, glyph ID, em size,
/// normalized matrix and phase therefore has the same mask, wherever it lands on the page: that is what lets the glyph mask cache of
/// FR-RAS-093 store masks, and the quantization applies with or without the cache so that both render the same bytes.
/// </para>
/// <para>
/// <b>Em size (choice of this library; spec 25 does not define it for a matrix that is not a uniform scale).</b> The device em size is
/// the largest singular value σ of the 2 × 2 part of the glyph-to-device matrix, the length of the longest vector that one em becomes:
/// <c>σ = (√((a + d)² + (b − c)²) + √((a − d)² + (b + c)²)) ÷ 2</c> for the entries a = M11, b = M12, c = M21, d = M22. For a run under
/// a uniform scale k, σ is the em size of the run times k. It is rounded to the nearest multiple of 1/64 pixel, halves away from zero.
/// A glyph whose em size rounds to 0 (less than 1/128 pixel) covers no visible part of any pixel and is not placed.
/// </para>
/// <para>
/// <b>Normalized matrix.</b> Each entry of the 2 × 2 part is divided by σ (before σ is rounded, so every normalized entry lies in
/// [−1, 1]) and rounded to the nearest multiple of 1/4096, halves away from zero, so that a glyph and its mirror image get mirrored
/// matrices. The quantized linear part is the rounded em size times the rounded normalized matrix.
/// </para>
/// <para>
/// <b>Origin.</b> Each coordinate of the device origin (M31, M32) is rounded to the nearest multiple of 1/4 pixel, halves toward +∞
/// (<c>⌊4x + ½⌋ ÷ 4</c>), so that moving a glyph by a whole pixel never changes its phase, and then split into the whole pixel below it
/// (<see cref="WholeX"/>, <see cref="WholeY"/>) and the phase in quarters of a pixel, 0 to 3 (<see cref="PhaseX"/>, <see cref="PhaseY"/>).
/// An origin farther than 2^30 pixels from the device origin is not placed: its whole pixel would not fit the integer arithmetic of the
/// masks, and the largest surface (32,768 pixels a side) is a vanishing part of that distance.
/// </para>
/// <para>
/// All arithmetic is IEEE-754 double precision with correctly rounded operations and explicit rounding rules, so placements are identical
/// on every platform (RR-RAS-011). No hinting is involved: the quantization only moves and scales the outline as a whole (FR-RAS-094).
/// </para>
/// </remarks>
internal readonly record struct GlyphPlacement
{
    /// <summary>The steps of the device em size per pixel: 64.</summary>
    internal const int EmSizeSteps = 64;

    /// <summary>The steps of an entry of the normalized matrix per unit: 4096.</summary>
    internal const int MatrixSteps = 4096;

    /// <summary>The steps of the subpixel phase per pixel: 4.</summary>
    internal const int PhaseSteps = 4;

    /// <summary>The largest distance of a glyph origin from the device origin, in pixels, that can be placed: 2^30.</summary>
    internal const double MaxOrigin = 1_073_741_824.0;

    private GlyphPlacement(double emSize, double m11, double m12, double m21, double m22, int wholeX, int wholeY, int phaseX, int phaseY)
    {
        EmSize = emSize;
        M11 = m11;
        M12 = m12;
        M21 = m21;
        M22 = m22;
        WholeX = wholeX;
        WholeY = wholeY;
        PhaseX = phaseX;
        PhaseY = phaseY;
    }

    /// <summary>Gets the device em size in pixels, a multiple of 1/64 greater than 0.</summary>
    internal double EmSize { get; }

    /// <summary>Gets the entry M11 of the normalized 2 × 2 matrix, a multiple of 1/4096 in [−1, 1].</summary>
    internal double M11 { get; }

    /// <summary>Gets the entry M12 of the normalized 2 × 2 matrix, a multiple of 1/4096 in [−1, 1].</summary>
    internal double M12 { get; }

    /// <summary>Gets the entry M21 of the normalized 2 × 2 matrix, a multiple of 1/4096 in [−1, 1].</summary>
    internal double M21 { get; }

    /// <summary>Gets the entry M22 of the normalized 2 × 2 matrix, a multiple of 1/4096 in [−1, 1].</summary>
    internal double M22 { get; }

    /// <summary>Gets the column of the whole pixel that the quantized origin lies in.</summary>
    internal int WholeX { get; }

    /// <summary>Gets the row of the whole pixel that the quantized origin lies in.</summary>
    internal int WholeY { get; }

    /// <summary>Gets the horizontal subpixel phase of the origin in quarters of a pixel, 0 to 3.</summary>
    internal int PhaseX { get; }

    /// <summary>Gets the vertical subpixel phase of the origin in quarters of a pixel, 0 to 3.</summary>
    internal int PhaseY { get; }

    /// <summary>
    /// Gets the matrix from the em-unit outline space of the glyph to the local frame of its mask: the quantized linear part
    /// (<see cref="EmSize"/> × the normalized matrix) and the phase as the translation. A point of the local frame plus
    /// (<see cref="WholeX"/>, <see cref="WholeY"/>) is the device point.
    /// </summary>
    internal Matrix3x2 LocalTransform => new(
        Entry(EmSize * M11),
        Entry(EmSize * M12),
        Entry(EmSize * M21),
        Entry(EmSize * M22),
        PhaseX / (float)PhaseSteps,
        PhaseY / (float)PhaseSteps);

    /// <summary>Gets the quantized matrix from the em-unit outline space of the glyph to device pixels: <see cref="LocalTransform"/> moved by the whole pixel.</summary>
    internal Matrix3x2 DeviceTransform
    {
        get
        {
            Matrix3x2 local = LocalTransform;
            local.M31 = (float)(WholeX + (PhaseX / (double)PhaseSteps));
            local.M32 = (float)(WholeY + (PhaseY / (double)PhaseSteps));
            return local;
        }
    }

    /// <summary>
    /// Places a glyph: composes the matrix of the glyph from <c>GlyphRunGeometry</c> (em units to the space of the command) with the
    /// current transform (that space to device pixels) in double precision, in the row-vector convention of spec 03 section 3, and
    /// quantizes the product.
    /// </summary>
    /// <param name="glyph">The matrix of the glyph, from em-unit outline space (+y up) to the space of the command.</param>
    /// <param name="transform">The current transform, from the space of the command to device pixels.</param>
    /// <param name="placement">The placement, when the result is <see langword="true"/>.</param>
    /// <returns>
    /// <see langword="false"/> when the glyph draws nothing or cannot be placed: an entry is not finite, the em size rounds to 0 or the
    /// origin lies farther than <see cref="MaxOrigin"/> pixels away.
    /// </returns>
    internal static bool TryCreate(in Matrix3x2 glyph, in Matrix3x2 transform, out GlyphPlacement placement)
    {
        double m11 = ((double)glyph.M11 * transform.M11) + ((double)glyph.M12 * transform.M21);
        double m12 = ((double)glyph.M11 * transform.M12) + ((double)glyph.M12 * transform.M22);
        double m21 = ((double)glyph.M21 * transform.M11) + ((double)glyph.M22 * transform.M21);
        double m22 = ((double)glyph.M21 * transform.M12) + ((double)glyph.M22 * transform.M22);
        double m31 = ((double)glyph.M31 * transform.M11) + ((double)glyph.M32 * transform.M21) + transform.M31;
        double m32 = ((double)glyph.M31 * transform.M12) + ((double)glyph.M32 * transform.M22) + transform.M32;
        return TryCreate(m11, m12, m21, m22, m31, m32, out placement);
    }

    /// <summary>Quantizes a glyph-to-device matrix given by its entries, in the row-vector convention of spec 03 section 3.</summary>
    /// <param name="m11">The entry M11.</param>
    /// <param name="m12">The entry M12.</param>
    /// <param name="m21">The entry M21.</param>
    /// <param name="m22">The entry M22.</param>
    /// <param name="m31">The x of the device origin of the glyph.</param>
    /// <param name="m32">The y of the device origin of the glyph.</param>
    /// <param name="placement">The placement, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the glyph draws nothing or cannot be placed; see <see cref="TryCreate(in Matrix3x2, in Matrix3x2, out GlyphPlacement)"/>.</returns>
    internal static bool TryCreate(double m11, double m12, double m21, double m22, double m31, double m32, out GlyphPlacement placement)
    {
        placement = default;
        if (!double.IsFinite(m11) || !double.IsFinite(m12) || !double.IsFinite(m21) || !double.IsFinite(m22)
            || !(Math.Abs(m31) <= MaxOrigin) || !(Math.Abs(m32) <= MaxOrigin))
        {
            return false;
        }

        double sigma = LargestSingularValue(m11, m12, m21, m22);
        if (!double.IsFinite(sigma) || sigma <= 0d)
        {
            return false;
        }

        double emSize = Math.Round(sigma * EmSizeSteps, MidpointRounding.AwayFromZero) / EmSizeSteps;
        if (emSize <= 0d)
        {
            return false;
        }

        (int wholeX, int phaseX) = SplitOrigin(m31);
        (int wholeY, int phaseY) = SplitOrigin(m32);
        placement = new GlyphPlacement(
            emSize,
            Normalize(m11, sigma),
            Normalize(m12, sigma),
            Normalize(m21, sigma),
            Normalize(m22, sigma),
            wholeX,
            wholeY,
            phaseX,
            phaseY);
        return true;
    }

    /// <summary>
    /// Gives the largest singular value of a 2 × 2 matrix: <c>(√((a + d)² + (b − c)²) + √((a − d)² + (b + c)²)) ÷ 2</c>. Exact for a
    /// scale with or without a flip, and for a diagonal matrix whose entries are exact.
    /// </summary>
    /// <param name="a">The entry M11.</param>
    /// <param name="b">The entry M12.</param>
    /// <param name="c">The entry M21.</param>
    /// <param name="d">The entry M22.</param>
    /// <returns>The largest singular value, at least 0.</returns>
    internal static double LargestSingularValue(double a, double b, double c, double d)
    {
        double sumX = a + d;
        double sumY = b - c;
        double differenceX = a - d;
        double differenceY = b + c;
        double p = Math.Sqrt((sumX * sumX) + (sumY * sumY));
        double q = Math.Sqrt((differenceX * differenceX) + (differenceY * differenceY));
        return (p + q) / 2d;
    }

    // An entry of the normalized matrix: the entry divided by the em size, rounded to 1/4096 with the halves away from zero, without
    // negative zero.
    private static double Normalize(double entry, double sigma)
    {
        return (Math.Round(entry / sigma * MatrixSteps, MidpointRounding.AwayFromZero) / MatrixSteps) + 0d;
    }

    // Rounds a coordinate to 1/4 pixel with the halves toward +infinity and splits it into its whole pixel and its phase in quarters.
    private static (int Whole, int Phase) SplitOrigin(double coordinate)
    {
        // |coordinate| <= 2^30: 4x is exact (a power of two), the sum is correctly rounded and the quarters fit in a long with room to spare.
        long quarters = (long)Math.Floor((coordinate * PhaseSteps) + 0.5);
        long whole = quarters >> 2;
        return ((int)whole, (int)(quarters - (whole << 2)));
    }

    // The product of a quantized em size and a quantized normalized entry, rounded once to float, without negative zero.
    private static float Entry(double value)
    {
        return (float)value + 0f;
    }
}
