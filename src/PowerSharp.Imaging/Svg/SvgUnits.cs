// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Imaging.Svg.Css;

namespace PowerSharp.Imaging.Svg;

/// <summary>The unit of an <see cref="SvgLength"/> (spec 14 section 6.9.3, FR-IMG-504).</summary>
internal enum SvgLengthUnit : byte
{
    /// <summary>No unit: user units, the same as <see cref="Px"/>.</summary>
    None,

    /// <summary><c>px</c>: one user unit.</summary>
    Px,

    /// <summary><c>em</c>: the font size of the element.</summary>
    Em,

    /// <summary><c>ex</c>: half the font size of the element.</summary>
    Ex,

    /// <summary><c>in</c>: 96 user units.</summary>
    In,

    /// <summary><c>cm</c>: 96 / 2.54 user units.</summary>
    Cm,

    /// <summary><c>mm</c>: 96 / 25.4 user units.</summary>
    Mm,

    /// <summary><c>pt</c>: 4 / 3 user units.</summary>
    Pt,

    /// <summary><c>pc</c>: 16 user units.</summary>
    Pc,

    /// <summary><c>%</c>: a percentage of the viewport (see <see cref="SvgLengthAxis"/>).</summary>
    Percent,
}

/// <summary>The direction that a percentage length refers to (SVG 1.1 section 7.10).</summary>
internal enum SvgLengthAxis : byte
{
    /// <summary>A length along the x axis: <c>x</c>, <c>width</c>, <c>cx</c>, <c>rx</c>; a percentage refers to the viewport width.</summary>
    X,

    /// <summary>A length along the y axis: <c>y</c>, <c>height</c>, <c>cy</c>, <c>ry</c>; a percentage refers to the viewport height.</summary>
    Y,

    /// <summary>A length in no direction (<c>r</c>, <c>stroke-width</c>): a percentage refers to √((width² + height²) ÷ 2) of the viewport.</summary>
    Other,
}

/// <summary>A length as written in an SVG attribute or property: a number and a unit, not yet resolved to user units.</summary>
/// <param name="Value">The number.</param>
/// <param name="Unit">The unit.</param>
internal readonly record struct SvgLength(double Value, SvgLengthUnit Unit)
{
    /// <summary>
    /// Parses a length (FR-IMG-504): a number with an optional unit <c>px</c>, <c>pt</c>, <c>pc</c>, <c>mm</c>, <c>cm</c>, <c>in</c>,
    /// <c>em</c>, <c>ex</c> or <c>%</c>; whitespace around it is ignored. Units are matched ignoring ASCII case, as CSS does.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The length.</param>
    /// <returns><see langword="true"/> when the whole text is one length.</returns>
    internal static bool TryParse(ReadOnlySpan<char> text, out SvgLength length)
    {
        int position = 0;
        SvgNumber.SkipWhitespace(text, ref position);
        if (TryRead(text, ref position, out length))
        {
            SvgNumber.SkipWhitespace(text, ref position);
            if (position == text.Length)
            {
                return true;
            }
        }

        length = default;
        return false;
    }

    /// <summary>Reads a length at a position, leaving the position after it.</summary>
    /// <param name="text">The text.</param>
    /// <param name="position">The position; moved past the length when one was read, unchanged otherwise.</param>
    /// <param name="length">The length.</param>
    /// <returns><see langword="true"/> when a length was read.</returns>
    internal static bool TryRead(ReadOnlySpan<char> text, ref int position, out SvgLength length)
    {
        int index = position;
        if (!SvgNumber.TryRead(text, ref index, out double value))
        {
            length = default;
            return false;
        }

        int unitStart = index;
        if (index < text.Length && text[index] == '%')
        {
            index++;
        }
        else
        {
            while (index < text.Length && char.IsAsciiLetter(text[index]))
            {
                index++;
            }
        }

        if (!TryGetUnit(text[unitStart..index], out SvgLengthUnit unit))
        {
            length = default;
            return false;
        }

        position = index;
        length = new SvgLength(value, unit);
        return true;
    }

    private static bool TryGetUnit(ReadOnlySpan<char> text, out SvgLengthUnit unit)
    {
        if (text.Length == 0)
        {
            unit = SvgLengthUnit.None;
            return true;
        }

        if (text[0] == '%')
        {
            unit = SvgLengthUnit.Percent;
            return true;
        }

        unit = SvgLengthUnit.None;
        if (text.Length != 2)
        {
            return false;
        }

        unit = (char.ToLowerInvariant(text[0]), char.ToLowerInvariant(text[1])) switch
        {
            ('p', 'x') => SvgLengthUnit.Px,
            ('e', 'm') => SvgLengthUnit.Em,
            ('e', 'x') => SvgLengthUnit.Ex,
            ('i', 'n') => SvgLengthUnit.In,
            ('c', 'm') => SvgLengthUnit.Cm,
            ('m', 'm') => SvgLengthUnit.Mm,
            ('p', 't') => SvgLengthUnit.Pt,
            ('p', 'c') => SvgLengthUnit.Pc,
            _ => SvgLengthUnit.None,
        };
        return unit != SvgLengthUnit.None;
    }
}

/// <summary>
/// What a length needs to become user units (spec 14 section 6.9.3): the font size of the element for <c>em</c> and <c>ex</c>, and the
/// size of the nearest viewport for percentages. The viewport size is the size of the <c>viewBox</c> when the viewport has one, so
/// that it is the size in user units (SVG 1.1 section 7.10).
/// </summary>
/// <param name="FontSize">The font size of the element in user units.</param>
/// <param name="ViewportWidth">The width of the nearest viewport in user units.</param>
/// <param name="ViewportHeight">The height of the nearest viewport in user units.</param>
internal readonly record struct SvgLengthContext(double FontSize, double ViewportWidth, double ViewportHeight)
{
    /// <summary>Creates the context of an element: its computed font size and the viewport that it lies in.</summary>
    /// <param name="style">The style of the element.</param>
    /// <param name="viewportWidth">The width of the nearest viewport in user units.</param>
    /// <param name="viewportHeight">The height of the nearest viewport in user units.</param>
    /// <returns>The context.</returns>
    internal static SvgLengthContext ForElement(SvgStyle style, double viewportWidth, double viewportHeight)
    {
        ArgumentNullException.ThrowIfNull(style);
        return new SvgLengthContext(SvgUnits.GetFontSize(style), viewportWidth, viewportHeight);
    }

    /// <summary>Converts a length to user units.</summary>
    /// <param name="length">The length.</param>
    /// <param name="axis">The direction that a percentage refers to.</param>
    /// <returns>The length in user units.</returns>
    internal double Resolve(SvgLength length, SvgLengthAxis axis)
    {
        return length.Unit switch
        {
            SvgLengthUnit.Em => length.Value * FontSize,
            SvgLengthUnit.Ex => length.Value * FontSize * SvgUnits.ExPerEm,
            SvgLengthUnit.Percent => length.Value / 100.0 * GetPercentageBase(axis),
            _ => length.Value * SvgUnits.GetAbsoluteFactor(length.Unit),
        };
    }

    /// <summary>Parses an attribute value as a length and converts it to user units.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when there is none.</param>
    /// <param name="axis">The direction that a percentage refers to.</param>
    /// <param name="fallback">The value to return when there is no length.</param>
    /// <returns>The length in user units, or <paramref name="fallback"/> when <paramref name="text"/> is missing or not a length.</returns>
    internal double Resolve(string? text, SvgLengthAxis axis, double fallback)
    {
        return text is not null && SvgLength.TryParse(text, out SvgLength length) ? Resolve(length, axis) : fallback;
    }

    /// <summary>Gets the size that a percentage of a direction refers to.</summary>
    /// <param name="axis">The direction.</param>
    /// <returns>The viewport width, height, or √((width² + height²) ÷ 2).</returns>
    internal double GetPercentageBase(SvgLengthAxis axis)
    {
        return axis switch
        {
            SvgLengthAxis.X => ViewportWidth,
            SvgLengthAxis.Y => ViewportHeight,
            _ => Math.Sqrt(((ViewportWidth * ViewportWidth) + (ViewportHeight * ViewportHeight)) / 2.0),
        };
    }
}

/// <summary>The conversion of SVG units (spec 14 section 6.9.3, FR-IMG-504) and the computed font size.</summary>
internal static class SvgUnits
{
    /// <summary>User units per inch: 1 in = 96 px.</summary>
    internal const double PixelsPerInch = 96.0;

    /// <summary>The font size of the keyword <c>medium</c>, 16 px (CSS Fonts 4, which SVG 1.1 leaves to the user agent).</summary>
    internal const double MediumFontSize = 16.0;

    /// <summary>The height of <c>ex</c> as a fraction of <c>em</c> (spec 14 section 6.9.3).</summary>
    internal const double ExPerEm = 0.5;

    /// <summary>The factor of the keywords <c>larger</c> and <c>smaller</c> (CSS Fonts 4 section 2.5).</summary>
    private const double RelativeSizeRatio = 1.2;

    /// <summary>Gets the user units that one of an absolute unit is worth.</summary>
    /// <param name="unit">A unit other than <c>em</c>, <c>ex</c> and <c>%</c>; those give 1.</param>
    /// <returns>The number of user units: 1 for none and px, 96 for in, 96 ÷ 2.54 for cm, 96 ÷ 25.4 for mm, 4 ÷ 3 for pt, 16 for pc.</returns>
    internal static double GetAbsoluteFactor(SvgLengthUnit unit)
    {
        return unit switch
        {
            SvgLengthUnit.In => PixelsPerInch,
            SvgLengthUnit.Cm => PixelsPerInch / 2.54,
            SvgLengthUnit.Mm => PixelsPerInch / 25.4,
            SvgLengthUnit.Pt => 4.0 / 3.0,
            SvgLengthUnit.Pc => 16.0,
            _ => 1.0,
        };
    }

    /// <summary>
    /// Gets the computed <c>font-size</c> of an element in user units: absolute lengths and the size keywords as they are, <c>em</c>, <c>ex</c>
    /// and percentages and <c>larger</c> and <c>smaller</c> relative to the font size of the parent of the style that declares the value,
    /// so that an inherited <c>2em</c> is twice the font size of the declaring element's parent and does not compound (spec 14
    /// section 6.9.3, <see cref="SvgPropertyValue.Source"/>).
    /// </summary>
    /// <remarks>
    /// <para>
    /// The size keywords <c>xx-small</c> to <c>xxx-large</c> use the scaling factors of CSS Fonts 4 section 2.5 on <c>medium</c>,
    /// 16 px: 9.6, 12, 14.2222, 16, 19.2, 24, 32 and 48 px. A value that is not a length, keyword or percentage, or is negative, is
    /// invalid and is treated as <c>inherit</c>; the root has the font size of <c>medium</c>.
    /// </para>
    /// <para>The chain of relative values is folded without recursion into <c>size = factor × parent size + offset</c>.</para>
    /// </remarks>
    /// <param name="style">The style of the element.</param>
    /// <returns>The font size in user units; never negative.</returns>
    internal static double GetFontSize(SvgStyle style)
    {
        ArgumentNullException.ThrowIfNull(style);
        double factor = 1.0;
        double offset = 0.0;
        SvgStyle? current = style;
        while (current is not null)
        {
            SvgPropertyValue value = current.Resolve(CssProperty.FontSize);
            if (!TryParseFontSize(value.Value, out double ratio, out double absolute))
            {
                // Invalid: as if the declaration were 'inherit'; an invalid initial value cannot happen, so the source is not null.
                current = value.Source?.Parent;
                continue;
            }

            if (ratio == 0.0)
            {
                return Finish(factor, offset, absolute);
            }

            offset += factor * absolute;
            factor *= ratio;
            current = value.Source?.Parent;
        }

        // The root has no parent: its relative sizes refer to medium.
        return Finish(factor, offset, MediumFontSize);
    }

    private static double Finish(double factor, double offset, double baseSize)
    {
        double size = (factor * baseSize) + offset;
        return double.IsFinite(size) && size > 0.0 ? size : 0.0;
    }

    /// <summary>Reads a <c>font-size</c> value as <c>ratio × parent + absolute</c>; a ratio of 0 means that the value is absolute.</summary>
    private static bool TryParseFontSize(string text, out double ratio, out double absolute)
    {
        ratio = 0.0;
        absolute = 0.0;
        ReadOnlySpan<char> value = text.AsSpan().Trim();
        if (value.Length > 0 && char.IsAsciiLetter(value[0]))
        {
            return TryParseFontSizeKeyword(value, out ratio, out absolute);
        }

        if (!SvgLength.TryParse(value, out SvgLength length) || length.Value < 0.0)
        {
            return false;
        }

        switch (length.Unit)
        {
            case SvgLengthUnit.Em:
                ratio = length.Value;
                break;
            case SvgLengthUnit.Ex:
                ratio = length.Value * ExPerEm;
                break;
            case SvgLengthUnit.Percent:
                ratio = length.Value / 100.0;
                break;
            default:
                absolute = length.Value * GetAbsoluteFactor(length.Unit);
                break;
        }

        // A relative size of zero is absolute zero, which the ratio of 0 also stands for.
        return true;
    }

    private static bool TryParseFontSizeKeyword(ReadOnlySpan<char> value, out double ratio, out double absolute)
    {
        ratio = 0.0;
        absolute = 0.0;
        Span<char> lower = stackalloc char[16];
        if (value.Length > lower.Length)
        {
            return false;
        }

        value.ToLowerInvariant(lower);
        switch (lower[..value.Length])
        {
            case "xx-small":
                absolute = MediumFontSize * 3.0 / 5.0;
                return true;
            case "x-small":
                absolute = MediumFontSize * 3.0 / 4.0;
                return true;
            case "small":
                absolute = MediumFontSize * 8.0 / 9.0;
                return true;
            case "medium":
                absolute = MediumFontSize;
                return true;
            case "large":
                absolute = MediumFontSize * 6.0 / 5.0;
                return true;
            case "x-large":
                absolute = MediumFontSize * 3.0 / 2.0;
                return true;
            case "xx-large":
                absolute = MediumFontSize * 2.0;
                return true;
            case "xxx-large":
                absolute = MediumFontSize * 3.0;
                return true;
            case "larger":
                ratio = RelativeSizeRatio;
                return true;
            case "smaller":
                ratio = 1.0 / RelativeSizeRatio;
                return true;
            default:
                return false;
        }
    }
}
