// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// Turns a <see cref="GlyphRun"/> into page-space geometry: one matrix per glyph from em-unit outline space to page space, and
/// the combined outline of the whole run (spec 03 section 4.7, FR-DLS-060, FR-DLS-063, FR-DLS-064, FR-DLS-084). Glyph clips, the
/// <c>TextAsGlyphs</c> fallback and the binary encoding all use these helpers, so every consumer puts a glyph in the same place.
/// </summary>
/// <remarks>
/// <para>
/// <b>Spaces and conventions.</b> The outline of a glyph is in em units with +y up and its origin on the baseline
/// (<see cref="IFontFaceRef.GetOutline(uint)"/>). Page space is in points with +y down. The matrices are row-vector matrices as
/// in spec 03 section 3, <c>[x' y'] = [x y 1] · M</c>, so <see cref="Vector2.Transform(Vector2, Matrix3x2)"/> applies them. Every
/// matrix contains the scale by <see cref="GlyphRun.EmSize"/> and the flip from y-up to y-down; their determinant is therefore
/// negative. Entries are computed in double precision with <see cref="DeterministicMath"/> and rounded once to float, so the
/// results are the same on every platform (NFR-DLS-001); negative zero is stored as zero.
/// </para>
/// <para>
/// <b>Horizontal runs.</b> The origin of glyph i is <see cref="GlyphRun.GetGlyphOrigin(int)"/>, the pen position plus the offset.
/// With the oblique angle 0 the matrix is the scale by the em size, the flip and the translation to that origin: an outline point
/// (x, y) lands at (origin.X + s·x, origin.Y - s·y).
/// </para>
/// <para>
/// <b>Oblique.</b> A <see cref="SyntheticStyle"/> with an <see cref="SyntheticStyle.ObliqueAngle"/> skews every glyph about the
/// horizontal line through its own baseline origin, as <see cref="SyntheticStyle.ObliqueTransform(PointF, float)"/> defines it for
/// an upright glyph: <c>x' = x + tan(angle)·y</c> in outline space, which is <c>x' = x - tan(angle)·(y' - origin.Y)</c> in page
/// space. The skew is part of the glyph's own outline frame, so it is applied before the orientation of the glyph: a turned glyph
/// of a vertical run leans along its own up direction. The overloads without a style use <see cref="GlyphRun.SyntheticStyle"/> of
/// the run; the overloads with a style take that one instead, for a caller that wants to see the run with another style.
/// </para>
/// <para>
/// <b>Vertical runs, upright glyphs (placement rule of this library).</b> FR-DLS-064 fixes where the pen of each glyph stands
/// (<see cref="GlyphRun.GetGlyphOrigin(int)"/>: on the em-box center line of the column, at the top of the glyph's advance cell)
/// but not where the outline of an upright glyph sits relative to that pen, and <see cref="IFontFaceRef"/> exposes no per-glyph
/// vertical origin. This type uses the default that OpenType gives a face without a vertical origin (<c>VORG</c>) table: the
/// glyph is centered on the center line by half of its horizontal advance, and its baseline origin lies
/// <see cref="FontFaceMetrics.Ascender"/> below the pen. So the glyph origin is
/// <c>(pen.X - s·advance/2, pen.Y + s·Ascender)</c> with <c>advance</c> = <see cref="IFontFaceRef.GetHorizontalAdvance(uint)"/>
/// and the outline is scaled and flipped as in a horizontal run. A face whose glyphs need another vertical origin is not
/// representable until the face interface grows one; that is recorded as a gap of FR-DLS-064.
/// </para>
/// <para>
/// <b>Vertical runs, turned glyphs.</b> A <see cref="VerticalGlyphForm.Rotated90"/> glyph is turned a quarter turn clockwise
/// as seen on the page, so that its baseline runs down the column from the pen and its up direction points right: the outline
/// point (x, y) goes to (base.X + s·y, base.Y + s·x). The em box of the glyph is centered across the column: the baseline lies
/// <c>s·(Ascender + Descender)/2</c> to the left of the center line, <c>base = (pen.X - s·(Ascender + Descender)/2, pen.Y)</c>,
/// so that the middle of the line height of the face stands on the center line.
/// </para>
/// <para>
/// <b>Bold.</b> A style with a <see cref="SyntheticStyle.BoldWidth"/> makes <see cref="GetOutline(GlyphRun, SyntheticStyle)"/>
/// embolden each glyph outline with <see cref="SyntheticStyle.EmboldenOutline(Path, float)"/> in em units before the matrix
/// applies; the emboldened outline of a glyph is the union of the glyph and its stroke (FR-DLS-100), one canonical outline of
/// straight contours per glyph. The matrices do not depend on the bold width.
/// </para>
/// </remarks>
public static class GlyphRunGeometry
{
    // Rents at most this many origins from the stack.
    private const int StackOrigins = 64;

    /// <summary>
    /// Returns, for every glyph of a run, the matrix from em-unit outline space (+y up) to page space (+y down, points), with the
    /// synthetic style of the run (<see cref="GlyphRun.SyntheticStyle"/>); see <see cref="GetGlyphTransforms(GlyphRun, SyntheticStyle)"/>.
    /// </summary>
    /// <param name="run">The glyph run.</param>
    /// <returns>A new array with one matrix per glyph in visual order; empty for a run without glyphs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A matrix entry leaves the range of <see cref="float"/>.</exception>
    public static Matrix3x2[] GetGlyphTransforms(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return GetGlyphTransforms(run, run.SyntheticStyle);
    }

    /// <summary>
    /// Returns, for every glyph of a run, the matrix from em-unit outline space (+y up) to page space (+y down, points),
    /// including the glyph's pen position and offset, the orientation of the run, the form of the glyph and the oblique skew of
    /// the style. The placement rules are in the remarks of <see cref="GlyphRunGeometry"/>.
    /// </summary>
    /// <param name="run">The glyph run.</param>
    /// <param name="style">The synthetic style of the run; only its <see cref="SyntheticStyle.ObliqueAngle"/> affects the matrices.</param>
    /// <returns>A new array with one matrix per glyph in visual order; empty for a run without glyphs.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A matrix entry leaves the range of <see cref="float"/>.</exception>
    public static Matrix3x2[] GetGlyphTransforms(GlyphRun run, SyntheticStyle style)
    {
        ArgumentNullException.ThrowIfNull(run);
        var matrices = new Matrix3x2[run.GlyphCount];
        CopyGlyphTransforms(run, style, matrices);
        return matrices;
    }

    /// <summary>Writes the matrices that <see cref="GetGlyphTransforms(GlyphRun, SyntheticStyle)"/> returns into a span.</summary>
    /// <param name="run">The glyph run.</param>
    /// <param name="style">The synthetic style of the run; only its <see cref="SyntheticStyle.ObliqueAngle"/> affects the matrices.</param>
    /// <param name="destination">The span that receives one matrix per glyph in visual order; it may be longer than the run has glyphs, and the rest is not touched.</param>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than <see cref="GlyphRun.GlyphCount"/>, or a matrix entry leaves the range of <see cref="float"/>.</exception>
    public static void CopyGlyphTransforms(GlyphRun run, SyntheticStyle style, Span<Matrix3x2> destination)
    {
        ArgumentNullException.ThrowIfNull(run);
        int count = run.GlyphCount;
        if (destination.Length < count)
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The destination has room for {destination.Length} matrices but the run has {count} glyphs."),
                nameof(destination));
        }

        if (count == 0)
        {
            return;
        }

        PointF[]? rented = null;
        Span<PointF> origins = count <= StackOrigins
            ? stackalloc PointF[StackOrigins]
            : (rented = ArrayPool<PointF>.Shared.Rent(count));
        try
        {
            run.CopyGlyphOrigins(origins);
            double size = run.EmSize;
            double tangent = style.ObliqueAngle == 0f ? 0d : DeterministicMath.Tan(style.ObliqueAngle);
            FontFaceMetrics metrics = run.Face.Metrics;
            double ascender = metrics.Ascender;
            double middle = ((double)metrics.Ascender + metrics.Descender) / 2d;
            bool vertical = run.Orientation == GlyphOrientation.Vertical;
            for (int i = 0; i < count; i++)
            {
                PointF origin = origins[i];
                if (vertical && run.GetGlyphForm(i) == VerticalGlyphForm.Rotated90)
                {
                    destination[i] = Create(0d, size, size, size * tangent, origin.X - (size * middle), origin.Y, i, nameof(run));
                }
                else if (vertical)
                {
                    double advance = run.Face.GetHorizontalAdvance(run.GetGlyphId(i));
                    destination[i] = Create(size, 0d, size * tangent, -size, origin.X - (size * advance / 2d), origin.Y + (size * ascender), i, nameof(run));
                }
                else
                {
                    destination[i] = Create(size, 0d, size * tangent, -size, origin.X, origin.Y, i, nameof(run));
                }
            }
        }
        finally
        {
            if (rented is not null)
            {
                ArrayPool<PointF>.Shared.Return(rented);
            }
        }
    }

    /// <summary>
    /// Returns the combined page-space outline of a run with the synthetic style of the run (<see cref="GlyphRun.SyntheticStyle"/>); see
    /// <see cref="GetOutline(GlyphRun, SyntheticStyle)"/>.
    /// </summary>
    /// <param name="run">The glyph run.</param>
    /// <returns>The path of all glyphs in page space; <see cref="Path.Empty"/> when no glyph draws anything.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate of the result leaves the range of <see cref="float"/>.</exception>
    public static Path GetOutline(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        return GetOutline(run, run.SyntheticStyle);
    }

    /// <summary>
    /// Returns the combined page-space outline of a run: the outline of every glyph, emboldened when the style has a bold width,
    /// moved by the matrix of <see cref="GetGlyphTransforms(GlyphRun, SyntheticStyle)"/>, with the subpaths of the glyphs in
    /// visual order. It is what glyph clips, the <c>TextAsGlyphs</c> fallback and the binary encoding draw.
    /// </summary>
    /// <param name="run">The glyph run.</param>
    /// <param name="style">The synthetic style of the run: its bold width and oblique angle.</param>
    /// <returns>
    /// The path of all glyphs in page space, to be filled with <see cref="FillRule.NonZero"/> (the glyph contours keep the direction
    /// the face gives them, mirrored by the y flip, so a glyph and its holes agree under the non-zero rule as in the font).
    /// <see cref="Path.Empty"/> when no glyph draws anything.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A coordinate of the result leaves the range of <see cref="float"/>.</exception>
    public static Path GetOutline(GlyphRun run, SyntheticStyle style)
    {
        ArgumentNullException.ThrowIfNull(run);
        int count = run.GlyphCount;
        if (count == 0)
        {
            return Path.Empty;
        }

        Matrix3x2[] matrices = GetGlyphTransforms(run, style);
        var placed = new Path[count];
        Dictionary<uint, Path>? bold = style.IsBold ? [] : null;
        int verbCount = 0;
        int pointCount = 0;
        int subpathCount = 0;
        for (int i = 0; i < count; i++)
        {
            uint glyphId = run.GetGlyphId(i);
            Path outline = run.Face.GetOutline(glyphId);
            if (bold is not null && !outline.IsEmpty)
            {
                if (!bold.TryGetValue(glyphId, out Path? emboldened))
                {
                    emboldened = SyntheticStyle.EmboldenOutline(outline, style.BoldWidth);
                    bold.Add(glyphId, emboldened);
                }

                outline = emboldened;
            }

            Path path = PathTransform.Transform(outline, matrices[i]);
            placed[i] = path;
            verbCount += path.VerbCount;
            pointCount += path.PointCount;
            subpathCount += path.SubpathCount;
        }

        if (verbCount == 0)
        {
            return Path.Empty;
        }

        // Concatenating canonical paths gives a canonical path: none of them ends with a lone MoveTo.
        var verbs = new PathVerb[verbCount];
        var points = new Vector2[pointCount];
        int verbAt = 0;
        int pointAt = 0;
        foreach (Path path in placed)
        {
            path.Verbs.CopyTo(verbs.AsSpan(verbAt));
            path.Points.CopyTo(points.AsSpan(pointAt));
            verbAt += path.VerbCount;
            pointAt += path.PointCount;
        }

        return new Path(verbs, points, subpathCount);
    }

    // Rounds the entries once to float, maps negative zero to zero and rejects entries outside the float range.
    private static Matrix3x2 Create(double m11, double m12, double m21, double m22, double m31, double m32, int glyphIndex, string parameterName)
    {
        var matrix = new Matrix3x2((float)m11 + 0f, (float)m12 + 0f, (float)m21 + 0f, (float)m22 + 0f, (float)m31 + 0f, (float)m32 + 0f);
        if (!float.IsFinite(matrix.M11) || !float.IsFinite(matrix.M12) || !float.IsFinite(matrix.M21)
            || !float.IsFinite(matrix.M22) || !float.IsFinite(matrix.M31) || !float.IsFinite(matrix.M32))
        {
            throw new ArgumentException(
                string.Create(CultureInfo.InvariantCulture, $"The matrix of glyph {glyphIndex} leaves the range of float; check the em size, the positions and the oblique angle (FR-DLS-013)."),
                parameterName);
        }

        return matrix;
    }
}
