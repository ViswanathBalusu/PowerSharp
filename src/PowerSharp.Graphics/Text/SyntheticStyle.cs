// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Graphics.Text;

/// <summary>
/// The synthetic style of a glyph run: a bold stroke width in em units and an oblique skew angle in radians, which the text
/// engine uses when a family lacks a bold or italic face (spec 03 section 4.7, FR-DLS-063, spec 12 FR-LYT-295 and FR-LYT-296).
/// </summary>
/// <remarks>
/// <para>
/// <b>One definition for every backend.</b> A rasterizer, the PDF writer and the SVG writer all embolden and slant a glyph the
/// same way because they all derive it from these two numbers with the helpers of this type: <see cref="EmboldenOutline"/>
/// builds the outline of the bold glyph, <see cref="ObliqueTransform"/> the skew matrix. The PDF writer may instead select
/// fill-then-stroke text rendering with the stroke width <see cref="BoldWidth"/> × the em size, which covers the same area.
/// </para>
/// <para>
/// <b>Bold.</b> <see cref="BoldWidth"/> is the full width of the stroke in em units, so the outline grows by half of it on
/// each side. 0 means no emboldening. Widening the advance by the same amount (FR-LYT-295) is the job of the text engine, not of
/// the style.
/// </para>
/// <para>
/// <b>Oblique.</b> <see cref="ObliqueAngle"/> is the angle in radians by which the glyph leans to the right of the vertical; 0
/// means upright and a negative angle leans to the left. The skew is horizontal about the baseline origin, so the baseline stays
/// where it is and a point at height h above it moves by h × tan(angle). The angle lies strictly between -π/2 and π/2.
/// </para>
/// <para>
/// The value is immutable and a default value is <see cref="None"/>. Equality is exact; negative zero is stored as zero, so
/// equal styles have equal bit patterns (FR-DLS-011).
/// </para>
/// </remarks>
[SuppressMessage(
    "PowerSharp.Api",
    "PSR003",
    Justification = "Display-list lengths are float em units and angles are float radians (spec 03 section 3, FR-DLS-063, IR-DLS-008); Length and Angle are the model unit types, not the drawing contract's.")]
public readonly record struct SyntheticStyle
{
    /// <summary>
    /// The tolerance, in em units, of the stroke that <see cref="EmboldenOutline"/> applies: 1/2048 em. It is a constant so that
    /// every backend gets the same outline; at 12 points it is about 0.006 points.
    /// </summary>
    public const float EmboldenTolerance = 1f / 2048f;

    /// <summary>Creates a synthetic style and validates both values (FR-DLS-013).</summary>
    /// <param name="boldWidth">The full width of the bold stroke in em units, finite and at least 0; 0 means no emboldening.</param>
    /// <param name="obliqueAngle">The skew angle in radians, finite and strictly between -π/2 and π/2; 0 means upright.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="boldWidth"/> is not finite or is negative, or <paramref name="obliqueAngle"/> is not finite or not strictly between -π/2 and π/2.</exception>
    public SyntheticStyle(float boldWidth, float obliqueAngle)
    {
        RequireWidth(boldWidth, nameof(boldWidth));
        RequireAngle(obliqueAngle, nameof(obliqueAngle));

        // Adding zero turns negative zero into zero.
        BoldWidth = boldWidth + 0f;
        ObliqueAngle = obliqueAngle + 0f;
    }

    /// <summary>Gets the style without emboldening and without skew; the value of a default instance.</summary>
    public static SyntheticStyle None => default;

    /// <summary>Gets the full width of the bold stroke in em units; 0 means no emboldening.</summary>
    public float BoldWidth { get; }

    /// <summary>Gets the oblique skew angle in radians; 0 means upright, positive leans to the right.</summary>
    public float ObliqueAngle { get; }

    /// <summary>Gets a value that tells whether the style neither emboldens nor skews.</summary>
    public bool IsNone => BoldWidth == 0f && ObliqueAngle == 0f;

    /// <summary>Gets a value that tells whether <see cref="BoldWidth"/> is greater than 0.</summary>
    public bool IsBold => BoldWidth > 0f;

    /// <summary>Gets a value that tells whether <see cref="ObliqueAngle"/> is not 0.</summary>
    public bool IsOblique => ObliqueAngle != 0f;

    /// <summary>
    /// Builds the skew that leans glyphs to the right by an angle, about the horizontal line through a baseline origin, in page
    /// space (+x to the right, +y downward, points are row vectors as in spec 03 section 3).
    /// </summary>
    /// <param name="origin">The baseline origin; points on the horizontal line through it do not move.</param>
    /// <param name="angle">The skew angle in radians, finite and strictly between -π/2 and π/2; positive leans to the right.</param>
    /// <returns>
    /// The matrix <c>x' = x - t·(y - origin.Y)</c>, <c>y' = y</c> with <c>t = tan(angle)</c> computed by
    /// <see cref="DeterministicMath.Tan(double)"/>: <c>M21 = -t</c>, <c>M31 = t·origin.Y</c>, the rest of the identity. A point
    /// above the baseline (smaller y) moves to the right for a positive angle. An angle of 0 gives the identity matrix.
    /// </returns>
    /// <remarks>
    /// Outline space of a face is y-up (<see cref="IFontFaceRef"/>); the glyph-run geometry converts it to page space before
    /// this skew applies, or flips the sign of M21 when it skews in outline space.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="angle"/> is not finite or not strictly between -π/2 and π/2.</exception>
    /// <exception cref="ArgumentException"><paramref name="origin"/> is not finite, or the matrix leaves the range of <see cref="float"/>.</exception>
    public static Matrix3x2 ObliqueTransform(PointF origin, float angle)
    {
        RequireAngle(angle, nameof(angle));
        if (!float.IsFinite(origin.X) || !float.IsFinite(origin.Y))
        {
            throw new ArgumentException("The origin must be finite (FR-DLS-013).", nameof(origin));
        }

        if (angle == 0f)
        {
            return Matrix3x2.Identity;
        }

        double tangent = DeterministicMath.Tan(angle);
        float shear = (float)-tangent;
        float shift = (float)(tangent * origin.Y);
        if (!float.IsFinite(shear) || !float.IsFinite(shift))
        {
            throw new ArgumentException("The skew about this origin leaves the range of float (FR-DLS-013).", nameof(origin));
        }

        return new Matrix3x2(1f, 0f, shear, 1f, shift, 0f);
    }

    /// <summary>
    /// Returns the outline of a glyph emboldened by a stroke of the given width: the boolean union of the glyph and the outline of
    /// the stroke around it (<see cref="PathGeometry.Union(System.Collections.Generic.IReadOnlyList{Path}, float)"/>, FR-DLS-100).
    /// </summary>
    /// <param name="path">The glyph outline in em units, as <see cref="IFontFaceRef.GetOutline(uint)"/> returns it; not changed.</param>
    /// <param name="width">The full width of the stroke in em units, finite and at least 0.</param>
    /// <returns>
    /// A path of straight closed contours in the same space that covers the glyph and a band of half the width around every edge,
    /// with winding 1 inside and 0 outside, so any fill rule gives the same area. The stroke has round joins and is computed with
    /// <see cref="Stroker"/> at <see cref="EmboldenTolerance"/>; the union flattens the glyph's curves at that tolerance too and
    /// puts the result on a grid of 2<sup>-15</sup> em, so the result is the same on every platform. Open subpaths are closed
    /// first, as a fill does. <paramref name="path"/> itself when <paramref name="width"/> is 0 or the path is empty.
    /// </returns>
    /// <remarks>
    /// The glyph and the stroke are filled with the nonzero rule each on its own, so the direction of the stroke's contours never
    /// cancels the glyph (the fallback needs a sign heuristic for that). The glyph keeps its own meaning under the nonzero rule: a
    /// spot where its contours cancel stays empty unless the stroke band covers it. A producer that has not switched to the union
    /// can still use <see cref="EmboldenOutlineOverlapping(Path, float)"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is not finite or is negative.</exception>
    public static Path EmboldenOutline(Path path, float width)
    {
        ArgumentNullException.ThrowIfNull(path);
        RequireWidth(width, nameof(width));
        if (width == 0f || path.IsEmpty)
        {
            return path;
        }

        Path closed = CloseSubpaths(path);
        var style = new StrokeStyle(width, StrokeCap.Flat, StrokeJoin.Round);
        Path stroke = Stroker.Stroke(closed, style, EmboldenTolerance);
        if (stroke.IsEmpty)
        {
            return closed;
        }

        return PathGeometry.Union([closed, stroke], EmboldenTolerance);
    }

    /// <summary>
    /// Returns the outline of a glyph emboldened by a stroke of the given width as the glyph's own contours plus the outline of
    /// the stroke around them, to be filled with <see cref="FillRule.NonZero"/> in one <c>FillPath</c>: the fallback of FR-DLS-100
    /// for producers that have not switched to <see cref="EmboldenOutline(Path, float)"/>, which returns the union instead.
    /// </summary>
    /// <param name="path">The glyph outline in em units, as <see cref="IFontFaceRef.GetOutline(uint)"/> returns it; not changed.</param>
    /// <param name="width">The full width of the stroke in em units, finite and at least 0.</param>
    /// <returns>
    /// A path in the same space whose non-zero fill covers the glyph and a band of half the width around every edge: the stroke
    /// has round joins and is computed with <see cref="Stroker"/> at <see cref="EmboldenTolerance"/>, so the result is the same
    /// on every platform. Open subpaths are closed first, as a fill does. <paramref name="path"/> itself when <paramref name="width"/>
    /// is 0 or the path is empty.
    /// </returns>
    /// <remarks>
    /// Overlapping contours add their winding numbers, so the stroke would cancel the glyph where the two wind in opposite
    /// directions. The method therefore reverses the contours of the stroke when the glyph's total signed area has the opposite
    /// sign, which gives the same winding sign over the whole solid area for the usual glyph with outer contours of one direction
    /// and holes of the other. <see cref="EmboldenOutline(Path, float)"/> needs no such heuristic.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> is not finite or is negative.</exception>
    public static Path EmboldenOutlineOverlapping(Path path, float width)
    {
        ArgumentNullException.ThrowIfNull(path);
        RequireWidth(width, nameof(width));
        if (width == 0f || path.IsEmpty)
        {
            return path;
        }

        Path closed = CloseSubpaths(path);
        var style = new StrokeStyle(width, StrokeCap.Flat, StrokeJoin.Round);
        Path stroke = Stroker.Stroke(closed, style, EmboldenTolerance);
        if (stroke.IsEmpty)
        {
            return closed;
        }

        bool reverse = SignedArea(closed) * SignedArea(stroke) < 0d;
        var builder = new PathBuilder();
        Append(builder, closed, reverse: false);
        Append(builder, stroke, reverse);
        return builder.ToPath();
    }

    /// <summary>Returns the text form of the style, with the angle in radians and invariant formatting.</summary>
    /// <returns>For example <c>bold 0.04 oblique 0.2</c>, or <c>none</c>.</returns>
    public override string ToString()
    {
        if (IsNone)
        {
            return "none";
        }

        return string.Create(CultureInfo.InvariantCulture, $"bold {BoldWidth} oblique {ObliqueAngle}");
    }

    private static void RequireWidth(float width, string parameterName)
    {
        if (!float.IsFinite(width) || width < 0f)
        {
            throw new ArgumentOutOfRangeException(parameterName, width, "The bold width must be a finite number of em units that is not negative (FR-DLS-013).");
        }
    }

    private static void RequireAngle(float angle, string parameterName)
    {
        if (!float.IsFinite(angle) || Math.Abs((double)angle) >= Math.PI / 2d)
        {
            throw new ArgumentOutOfRangeException(parameterName, angle, "The oblique angle must be a finite number of radians strictly between -π/2 and π/2 (FR-DLS-013).");
        }
    }

    // Copies the path and gives every open subpath its Close verb, so that the stroke also runs along the closing edge.
    private static Path CloseSubpaths(Path path)
    {
        var builder = new PathBuilder();
        Append(builder, path, reverse: false);
        return builder.ToPath();
    }

    // Appends the subpaths of a path, each closed; with reverse, every contour runs backwards from its start, which is only
    // right for contours of straight segments (the stroke outline).
    private static void Append(PathBuilder builder, Path path, bool reverse)
    {
        foreach (Subpath subpath in path.EnumerateSubpaths())
        {
            ReadOnlySpan<Vector2> points = subpath.Points;
            if (reverse)
            {
                builder.MoveTo(points[0]);
                for (int i = points.Length - 1; i >= 1; i--)
                {
                    builder.LineTo(points[i]);
                }
            }
            else
            {
                int next = 0;
                foreach (PathVerb verb in subpath.Verbs)
                {
                    switch (verb)
                    {
                        case PathVerb.MoveTo:
                            builder.MoveTo(points[next++]);
                            break;
                        case PathVerb.LineTo:
                            builder.LineTo(points[next++]);
                            break;
                        case PathVerb.QuadTo:
                            builder.QuadTo(points[next], points[next + 1]);
                            next += 2;
                            break;
                        case PathVerb.CubicTo:
                            builder.CubicTo(points[next], points[next + 1], points[next + 2]);
                            next += 3;
                            break;
                        default:
                            break;
                    }
                }
            }

            builder.Close();
        }
    }

    // The sum of the signed areas of all subpaths (shoelace formula in double, curves flattened at the embolden tolerance);
    // positive for counter-clockwise contours in a y-up space.
    private static double SignedArea(Path path)
    {
        var points = new ArrayBufferWriter<Vector2>();
        var subpaths = new ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(path, EmboldenTolerance, points, subpaths);
        ReadOnlySpan<Vector2> all = points.WrittenSpan;
        double total = 0d;
        foreach (FlatSubpath flat in subpaths.WrittenSpan)
        {
            ReadOnlySpan<Vector2> contour = all.Slice(flat.Start, flat.Count);
            double sum = 0d;
            for (int i = 0; i < contour.Length; i++)
            {
                Vector2 a = contour[i];
                Vector2 b = contour[(i + 1) % contour.Length];
                sum += ((double)a.X * b.Y) - ((double)b.X * a.Y);
            }

            total += sum;
        }

        return total / 2d;
    }
}
