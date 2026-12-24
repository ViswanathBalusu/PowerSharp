// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.Shapes.Geometry;

#pragma warning disable PSR003 // A view box is in SVG user units, which have no unit of their own until the import gives them one (SvgImportOptions.Unit); they are not Length values.

/// <summary>
/// The <c>viewBox</c> of SVG path data (SVG 1.1 section 7.7): the rectangle of the path's user coordinates that is scaled to the shape
/// (T09.22.02, FR-SHP-165).
/// </summary>
/// <remarks>
/// The width and the height are above zero: SVG disables the rendering of an element whose <c>viewBox</c> has a zero or negative extent, and
/// the import has nothing to scale from, so the constructor refuses one. A value made with <see langword="default"/> has no extent and
/// is refused when it is used.
/// The SVG view box that maps to the width and height of an <c>a:path</c> (ECMA-376 Part 1, section 20.1.9.15).
/// </remarks>
public readonly record struct SvgViewBox
{
    /// <summary>Initializes a view box.</summary>
    /// <param name="minX">The x of the left edge, in user units.</param>
    /// <param name="minY">The y of the top edge, in user units.</param>
    /// <param name="width">The width in user units; above zero.</param>
    /// <param name="height">The height in user units; above zero.</param>
    /// <exception cref="ArgumentOutOfRangeException">A value is not finite, or <paramref name="width"/> or <paramref name="height"/> is not above zero.</exception>
    public SvgViewBox(double minX, double minY, double width, double height)
    {
        if (!double.IsFinite(minX))
        {
            throw new ArgumentOutOfRangeException(nameof(minX), minX, "The origin of a view box is a finite number.");
        }

        if (!double.IsFinite(minY))
        {
            throw new ArgumentOutOfRangeException(nameof(minY), minY, "The origin of a view box is a finite number.");
        }

        if (!double.IsFinite(width) || width <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(width), width, "The width of a view box is a finite number above zero.");
        }

        if (!double.IsFinite(height) || height <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(height), height, "The height of a view box is a finite number above zero.");
        }

        MinX = minX;
        MinY = minY;
        Width = width;
        Height = height;
    }

    /// <summary>Gets the x of the left edge, in user units.</summary>
    public double MinX { get; }

    /// <summary>Gets the y of the top edge, in user units.</summary>
    public double MinY { get; }

    /// <summary>Gets the width in user units.</summary>
    public double Width { get; }

    /// <summary>Gets the height in user units.</summary>
    public double Height { get; }
}

#pragma warning restore PSR003

/// <summary>
/// The options of the import of SVG path data as custom geometry (<see cref="CustomGeometry.FromSvgPathData"/>, T09.22.02, FR-SHP-165): the
/// <c>viewBox</c> that is scaled to the shape, the size of the shape and the unit of a user unit.
/// </summary>
/// <remarks>
/// <para>
/// <b>Scaling.</b> With a <see cref="ViewBox"/> its rectangle is scaled to the shape, each axis on its own (as <c>preserveAspectRatio="none"</c>,
/// which is also how a path <c>w</c> and <c>h</c> follow a resize), and the origin of the view box becomes the top-left of the shape. The
/// shape is <see cref="Width"/> by <see cref="Height"/>, or the size of the view box in <see cref="Unit"/> for an axis without one.
/// Without a view box a user unit is one <see cref="Unit"/> (the form <see cref="SvgPathWriter"/> writes), the origin is the top-left of the shape and the
/// size is <see cref="Width"/> by <see cref="Height"/>, or for an axis without one the extent of the path's points to the right or the bottom
/// (control points included), at least one EMU.
/// </para>
/// <para>
/// <b>Path space.</b> The path of the geometry gets <c>w</c> and <c>h</c> equal to the shape size in EMU and integer coordinates in that space, so the
/// geometry follows a resize of the shape and is exact within half an EMU at the size it was made for. The record is immutable; a property
/// rejects an invalid value when it is set.
/// </para>
/// How SVG path data becomes an <c>a:custGeom</c> (ECMA-376 Part 1, section 20.1.9).
/// </remarks>
public sealed record SvgImportOptions
{
    /// <summary>Gets the options with the defaults: no view box, a size from the path, points.</summary>
    public static SvgImportOptions Default { get; } = new();

    /// <summary>Gets the view box of the path data, or <see langword="null"/> for none (see the remarks).</summary>
    public SvgViewBox? ViewBox { get; init; }

    /// <summary>Gets the width of the shape the view box is scaled to, or <see langword="null"/> to take it from the view box or the path.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is zero or less, or more than 2^40 EMU (<see cref="GeometryValue.MaxLiteralMagnitude"/>).</exception>
    public Length? Width
    {
        get;
        init
        {
            CheckSize(value, nameof(value));
            field = value;
        }
    }

    /// <summary>Gets the height of the shape the view box is scaled to, or <see langword="null"/> to take it from the view box or the path.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is zero or less, or more than 2^40 EMU (<see cref="GeometryValue.MaxLiteralMagnitude"/>).</exception>
    public Length? Height
    {
        get;
        init
        {
            CheckSize(value, nameof(value));
            field = value;
        }
    }

    /// <summary>Gets the unit of one SVG user unit where the shape size comes from the view box or the path (default <see cref="LengthUnit.Point"/>).</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a <see cref="LengthUnit"/>.</exception>
    public LengthUnit Unit
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The unit is not a LengthUnit.");
            }

            field = value;
        }
    } = LengthUnit.Point;

    /// <summary>Gets the resolution in pixels per inch for <see cref="LengthUnit.Pixel"/>, from 1 to 1,000,000 (default 96); ignored for the other units.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not in the range.</exception>
    public double Dpi
    {
        get;
        init
        {
            if (!(value >= 1.0 && value <= 1_000_000.0))
            {
                throw new ArgumentOutOfRangeException(nameof(value), value, "The resolution must be from 1 to 1,000,000 pixels per inch.");
            }

            field = value;
        }
    } = 96.0;

    private static void CheckSize(Length? size, string name)
    {
        if (size is { } length && (length.Emu <= 0 || length.Emu > GeometryValue.MaxLiteralMagnitude))
        {
            throw new ArgumentOutOfRangeException(name, length, "The size of a shape is above zero and at most 2^40 EMU.");
        }
    }
}
