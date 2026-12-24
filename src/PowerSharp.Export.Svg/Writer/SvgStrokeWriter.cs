// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Text;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Svg.Writer;

/// <summary>
/// Writes a <see cref="StrokeStyle"/> as SVG stroke attributes and decides which strokes SVG cannot draw as a stroke (spec 29 FR-SVG-025, FR-SVG-026,
/// SR-SVG-010).
/// </summary>
/// <remarks>
/// <para>
/// <b>Attributes.</b> For a stroke the writer adds, in this order, <c>stroke-width</c>, <c>stroke-linecap</c> (<see cref="StrokeCap.Flat"/>, <see cref="StrokeCap.Round"/>,
/// <see cref="StrokeCap.Square"/> as <c>butt</c>, <c>round</c>, <c>square</c>), <c>stroke-linejoin</c> (<c>miter</c>, <c>round</c>, <c>bevel</c>), <c>stroke-miterlimit</c> and, for a dashed
/// style, <c>stroke-dasharray</c> (the lengths, separated by one space) and <c>stroke-dashoffset</c>. The cap, the join and the miter limit are always written,
/// although SVG has defaults for them: the SVG miter limit is 4 and that of the display list is 10, and a file that names every value does not depend on a default
/// that a consumer might have changed. Lengths have the <c>CoordinateDecimals</c> of the buffer (FR-SVG-018). The dash array and the dash offset are absolute lengths in
/// the user space of the path, as in the display list, and the offset is written as it is (it may be negative or longer than the pattern; SVG takes it modulo the pattern).
/// The pattern restarts with each subpath, in SVG as in the display list (FR-DLS-027).
/// </para>
/// <para>
/// <b>Hairlines (FR-SVG-026).</b> A width of 0 is one device pixel in the display list. It is written as <c>stroke-width="1"</c> with
/// <c>vector-effect="non-scaling-stroke"</c>, which keeps it one CSS pixel wide at any zoom. The <c>Simple</c> preset (spec 29 section 6.1) draws hairlines as a fixed width
/// instead, which the caller passes as <c>hairlineWidth</c> (<see cref="SimpleHairlineWidth"/>, 0.75 pt); there is then no <c>vector-effect</c>, which the oldest consumers do not know.
/// A dashed hairline keeps its dash lengths as written. A consumer that honors <c>non-scaling-stroke</c> may measure them in device pixels, like the width; the spec does not say
/// how the dashes of a hairline scale, so this is a gap of FR-SVG-026 and not a choice made here.
/// </para>
/// <para>
/// <b>Outline conversion (FR-SVG-025).</b> SVG caps every dash. A dashed stroke whose <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="false"/> and whose caps are
/// not flat (<see cref="NeedsOutline"/>) is therefore drawn as the filled outline of <see cref="Stroker"/> (nonzero rule), made in the user space of the path within
/// <see cref="OutlineTolerance"/> points of the page. A flat cap adds nothing to a dash, so a flat-capped dashed stroke is written with <c>stroke-dasharray</c> whatever
/// <see cref="StrokeStyle.CapsOnDashes"/> says, and a hairline never has an outline (FR-DLS-028). A zero-length subpath draws a disk or a square with round or square caps in
/// SVG as in the display list, so it needs no conversion. Of a path with many dashes only those near the visible rectangle are outlined, and a stroke that has more than <see cref="MaxOutlinedDashes"/>
/// there is a picture (FR-SVG-047), because a file with the outline of every dash of a very fine pattern takes gigabytes.
/// </para>
/// </remarks>
internal static class SvgStrokeWriter
{
    /// <summary>The width of a hairline in the <c>Simple</c> preset: 0.75 pt (spec 29 section 6.1), which is one pixel at 96 dpi.</summary>
    public const float SimpleHairlineWidth = 0.75f;

    /// <summary>The largest distance between an outline made for a stroke and the exact stroke boundary, in points of the page.</summary>
    public const float OutlineTolerance = 0.01f;

    /// <summary>The largest number of dashes that are written as outlines; each takes some hundred characters.</summary>
    public const int MaxOutlinedDashes = 50_000;

    /// <summary>The name of the attribute that makes a hairline one pixel wide at any zoom.</summary>
    public const string VectorEffectAttribute = "vector-effect";

    /// <summary>The value of <see cref="VectorEffectAttribute"/> of a hairline.</summary>
    public const string NonScalingStrokeValue = "non-scaling-stroke";

    /// <summary>Tells whether a stroke is drawn as a filled outline because SVG would cap its dashes differently.</summary>
    /// <param name="style">The stroke style.</param>
    /// <returns><see langword="true"/> for a dashed, non-hairline style whose <see cref="StrokeStyle.CapsOnDashes"/> is <see langword="false"/> and whose cap is not <see cref="StrokeCap.Flat"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="style"/> is <see langword="null"/>.</exception>
    public static bool NeedsOutline(StrokeStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        return !style.IsHairline && style.IsDashed && !style.CapsOnDashes && style.Cap != StrokeCap.Flat;
    }

    /// <summary>Makes the outline of a stroke, for a stroke that <see cref="NeedsOutline"/>.</summary>
    /// <param name="path">The stroked path.</param>
    /// <param name="style">The stroke style; not a hairline.</param>
    /// <param name="transform">The transform from the user space of the path to the page: the outline is made in user space within <see cref="OutlineTolerance"/> points of the page.</param>
    /// <param name="visible">What is seen in user space, or <see langword="null"/> when it is not known: the dashes of a long path that are far from it are left out.</param>
    /// <param name="outline">The outline, to be filled with the nonzero rule; <see cref="Path.Empty"/> when the stroke draws nothing.</param>
    /// <param name="isTooFine">Whether the stroke has more dashes than a file can hold, so that it has to be a picture.</param>
    /// <returns>
    /// <see langword="false"/> for a hairline, when the outline overflows the range of single-precision numbers (the stroke is then written with its dashes, which SVG caps on every dash), or when it has more
    /// than <see cref="MaxOutlinedDashes"/> dashes.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="path"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    public static bool TryCreateOutline(Path path, StrokeStyle style, Matrix3x2 transform, RectangleF? visible, out Path outline, out bool isTooFine)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(style);
        outline = Path.Empty;
        isTooFine = false;
        if (style.IsHairline)
        {
            return false;
        }

        float tolerance = Flattener.UserSpaceTolerance(transform, OutlineTolerance);
        try
        {
            isTooFine = !Stroker.TryStrokeWithin(path, style, tolerance, ClipOf(visible), MaxOutlinedDashes, out outline);
            return !isTooFine;
        }
        catch (ArgumentException)
        {
            // Only an outline beyond the float range fails here (the style and the tolerance are valid).
            return false;
        }
    }

    // The visible rectangle with as much again on every side, for effects that carry content into view.
    private static DashClip? ClipOf(RectangleF? visible)
    {
        return visible is { } seen
            ? new DashClip((double)seen.Left - seen.Width, (double)seen.Top - seen.Height, (double)seen.Right + seen.Width, (double)seen.Bottom + seen.Height)
            : null;
    }

    /// <summary>Writes the stroke attributes of a style on the open start tag (FR-SVG-025, FR-SVG-026, SR-SVG-010).</summary>
    /// <param name="buffer">The buffer; a start tag is open. The color and opacity of the stroke are written by the caller (<see cref="SvgPaintWriter"/>).</param>
    /// <param name="style">The stroke style.</param>
    /// <param name="hairlineWidth">
    /// <see langword="null"/> to write a hairline as <c>stroke-width="1"</c> with <c>vector-effect="non-scaling-stroke"</c>; a width in points (<see cref="SimpleHairlineWidth"/>)
    /// to write it as that width without <c>vector-effect</c>.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="buffer"/> or <paramref name="style"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="hairlineWidth"/> is not finite or not positive.</exception>
    /// <exception cref="InvalidOperationException">No start tag is open.</exception>
    public static void WriteAttributes(SvgPageBuffer buffer, StrokeStyle style, float? hairlineWidth = null)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        ArgumentNullException.ThrowIfNull(style);
        if (hairlineWidth is { } fixedWidth && !(float.IsFinite(fixedWidth) && fixedWidth > 0f))
        {
            throw new ArgumentOutOfRangeException(nameof(hairlineWidth), hairlineWidth, "A fixed hairline width is positive and finite.");
        }

        bool vectorEffect = style.IsHairline && hairlineWidth is null;
        double width = style.IsHairline ? hairlineWidth ?? 1f : style.Width;
        _ = buffer.Attribute("stroke-width", width)
            .Attribute("stroke-linecap", CapValue(style.Cap))
            .Attribute("stroke-linejoin", JoinValue(style.Join))
            .Attribute("stroke-miterlimit", style.MiterLimit);
        if (style.IsDashed)
        {
            _ = buffer.Attribute("stroke-dasharray", FormatDashes(style.DashArray, buffer.CoordinateDecimals))
                .Attribute("stroke-dashoffset", style.DashOffset);
        }

        if (vectorEffect)
        {
            _ = buffer.Attribute(VectorEffectAttribute, NonScalingStrokeValue);
        }
    }

    /// <summary>Gets the <c>stroke-linecap</c> value of a cap (SR-SVG-010).</summary>
    /// <param name="cap">The cap.</param>
    /// <returns><c>butt</c> for <see cref="StrokeCap.Flat"/>, <c>round</c> or <c>square</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="cap"/> is not defined.</exception>
    public static string CapValue(StrokeCap cap)
    {
        return cap switch
        {
            StrokeCap.Flat => "butt",
            StrokeCap.Round => "round",
            StrokeCap.Square => "square",
            _ => throw new ArgumentOutOfRangeException(nameof(cap), cap, "The cap is not defined."),
        };
    }

    /// <summary>Gets the <c>stroke-linejoin</c> value of a join (SR-SVG-010).</summary>
    /// <param name="join">The join.</param>
    /// <returns><c>miter</c>, <c>round</c> or <c>bevel</c>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="join"/> is not defined.</exception>
    public static string JoinValue(StrokeJoin join)
    {
        return join switch
        {
            StrokeJoin.Miter => "miter",
            StrokeJoin.Round => "round",
            StrokeJoin.Bevel => "bevel",
            _ => throw new ArgumentOutOfRangeException(nameof(join), join, "The join is not defined."),
        };
    }

    // The lengths of a dash array, separated by one space.
    private static string FormatDashes(ReadOnlySpan<float> dashes, int decimals)
    {
        var text = new StringBuilder(dashes.Length * 6);
        for (int i = 0; i < dashes.Length; i++)
        {
            if (i != 0)
            {
                _ = text.Append(' ');
            }

            _ = text.Append(SvgNumberFormat.Format(dashes[i], decimals));
        }

        return text.ToString();
    }
}
