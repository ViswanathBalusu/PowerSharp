// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Export.Svg.Writer;

namespace PowerSharp.Export.Svg;

/// <summary>
/// The unit of the <c>width</c> and <c>height</c> of the root element of an exported SVG (spec 29 section 3.3, FR-SVG-011). The nine units
/// are the CSS units of an SVG length plus <see cref="Percent"/>.
/// </summary>
public enum SvgUnit
{
    /// <summary>Inches (<c>in</c>): points divided by 72.</summary>
    Inch,

    /// <summary>Centimeters (<c>cm</c>): points times 2.54 divided by 72.</summary>
    Centimeter,

    /// <summary>Millimeters (<c>mm</c>): points times 25.4 divided by 72.</summary>
    Millimeter,

    /// <summary>Points (<c>pt</c>): the size of the page itself.</summary>
    Point,

    /// <summary>Picas (<c>pc</c>): points divided by 12.</summary>
    Pica,

    /// <summary>The font size of the document (<c>em</c>): points divided by <see cref="SvgSizing.EmSizePoints"/>.</summary>
    Em,

    /// <summary>The x-height of the font, taken as half an em (<c>ex</c>): points divided by half of <see cref="SvgSizing.EmSizePoints"/>.</summary>
#pragma warning disable CA1711 // The name is the unit of spec 29 section 3.3 (the CSS ex unit); it is not a suffix of an extended type.
    Ex,
#pragma warning restore CA1711

    /// <summary>Pixels (<c>px</c>): points times <see cref="SvgSizing.PixelsPerInch"/> divided by 72.</summary>
    Pixel,

    /// <summary>A percentage: both <c>width</c> and <c>height</c> are written <c>100%</c>, so that the page fills its container.</summary>
    Percent,
}

/// <summary>
/// How the root element of an exported SVG is sized (spec 29 section 3.3, FR-SVG-011): the unit of <c>width</c> and <c>height</c> and the two
/// numbers that relate the relative and device units to points. The <c>viewBox</c> is always in points whatever the unit.
/// </summary>
/// <param name="Unit">The unit of the <c>width</c> and <c>height</c> of the root element.</param>
/// <param name="EmSizePoints">The size of one <c>em</c> in points; used by <see cref="SvgUnit.Em"/> and <see cref="SvgUnit.Ex"/> (1 to 144 once validated by the options).</param>
/// <param name="PixelsPerInch">The number of pixels in one inch; used by <see cref="SvgUnit.Pixel"/> (24 to 1200 once validated by the options).</param>
public sealed record SvgSizing(SvgUnit Unit = SvgUnit.Pixel, float EmSizePoints = 12f, float PixelsPerInch = 96f)
{
    // The CSS unit that follows the number of a length, for each SvgUnit in declaration order.
    private static readonly string[] s_suffixes = ["in", "cm", "mm", "pt", "pc", "em", "ex", "px", "%"];

    /// <summary>Gets the unit text that follows the number of a length: <c>in</c>, <c>cm</c>, <c>mm</c>, <c>pt</c>, <c>pc</c>, <c>em</c>, <c>ex</c>, <c>px</c> or <c>%</c>.</summary>
    internal string UnitSuffix => s_suffixes[(int)Unit];

    /// <summary>Converts a length in points to the number that is written in <see cref="Unit"/> (FR-SVG-011).</summary>
    /// <param name="points">The length in points; finite.</param>
    /// <returns>The number; for <see cref="SvgUnit.Percent"/> 100, whatever the length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is not finite.</exception>
    /// <exception cref="InvalidOperationException">The unit needs <see cref="EmSizePoints"/> or <see cref="PixelsPerInch"/> and that value is not a positive finite number, or <see cref="Unit"/> is not a defined unit.</exception>
    internal double FromPoints(double points)
    {
        if (!double.IsFinite(points))
        {
            throw new ArgumentOutOfRangeException(nameof(points), "A length is finite.");
        }

        switch (Unit)
        {
            case SvgUnit.Inch:
                return points / 72d;
            case SvgUnit.Centimeter:
                return points * 2.54d / 72d;
            case SvgUnit.Millimeter:
                return points * 25.4d / 72d;
            case SvgUnit.Point:
                return points;
            case SvgUnit.Pica:
                return points / 12d;
            case SvgUnit.Pixel:
                return points * RequirePositive(PixelsPerInch, nameof(PixelsPerInch)) / 72d;
            case SvgUnit.Em:
                return points / RequirePositive(EmSizePoints, nameof(EmSizePoints));
            case SvgUnit.Ex:
                return points / (RequirePositive(EmSizePoints, nameof(EmSizePoints)) / 2d);
            case SvgUnit.Percent:
                return 100d;
            default:
                throw new InvalidOperationException("The unit is not one of the nine SVG units.");
        }
    }

    /// <summary>Formats a length in points as the value of a <c>width</c> or <c>height</c> attribute: the converted number and the unit.</summary>
    /// <param name="points">The length in points; finite.</param>
    /// <param name="decimals">The number of fractional digits, 0 to 6 (the <c>CoordinateDecimals</c> of the options).</param>
    /// <returns>For example <c>10in</c>, <c>25.4mm</c> or <c>100%</c>.</returns>
    internal string FormatLength(double points, int decimals)
    {
        double value = FromPoints(points);
        return string.Concat(SvgNumberFormat.Format(value, decimals), UnitSuffix);
    }

    private static double RequirePositive(float value, string name)
    {
        if (!float.IsFinite(value) || value <= 0f)
        {
            throw new InvalidOperationException(name + " is a positive finite number.");
        }

        return value;
    }
}
