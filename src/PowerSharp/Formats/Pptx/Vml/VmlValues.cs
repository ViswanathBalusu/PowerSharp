// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Pptx.Vml;

/// <summary>The values of VML attributes (ECMA-376 Part 4 section 8.1): CSS-like styles and lengths. Unreadable values give nothing.</summary>
internal static class VmlValues
{
    /// <summary>The namespace of the Office extensions of VML.</summary>
    public const string OfficeNamespace = "urn:schemas-microsoft-com:office:office";

    private const double EmuPerPoint = 12_700;

    // Beyond this a length or coordinate is not one of a slide.
    private const double Limit = 1e12;

    /// <summary>Splits a style into its declarations; the last of a name wins.</summary>
    /// <param name="style">The style, or <see langword="null"/>.</param>
    /// <returns>The declarations by name.</returns>
    public static Dictionary<string, string> ReadStyle(string? style)
    {
        var declarations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (string declaration in (style ?? string.Empty).Split(';'))
        {
            int colon = declaration.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                declarations[declaration[..colon].Trim()] = declaration[(colon + 1)..].Trim();
            }
        }

        return declarations;
    }

    /// <summary>Reads a finite number.</summary>
    /// <param name="text">The text.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether it is one.</returns>
    public static bool TryReadNumber(ReadOnlySpan<char> text, out double value)
    {
        return double.TryParse(text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && Math.Abs(value) <= Limit;
    }

    /// <summary>Reads a length with a unit (<c>pt</c>, <c>in</c>, <c>cm</c>, <c>mm</c>, <c>pc</c>, <c>px</c>) as EMU.</summary>
    /// <param name="text">The text.</param>
    /// <param name="emuPerUnitless">What a number without a unit counts.</param>
    /// <param name="emu">The length.</param>
    /// <returns>Whether it is one.</returns>
    public static bool TryReadLength(string? text, double emuPerUnitless, out double emu)
    {
        emu = 0;
        if (text is null)
        {
            return false;
        }

        ReadOnlySpan<char> value = text.AsSpan().Trim();
        double factor = emuPerUnitless;
        if (value.Length > 2)
        {
            double unit = value[^2..] switch
            {
                "pt" => EmuPerPoint,
                "in" => 914_400,
                "cm" => 360_000,
                "mm" => 36_000,
                "pc" => 12 * EmuPerPoint,
                "px" => 9_525,
                _ => 0,
            };
            if (unit != 0)
            {
                factor = unit;
                value = value[..^2];
            }
        }

        if (!TryReadNumber(value, out double number) || Math.Abs(number * factor) > Limit)
        {
            return false;
        }

        emu = number * factor;
        return true;
    }

    /// <summary>Reads the position and size of a shape on a page: <c>left</c> or <c>margin-left</c>, <c>top</c> or <c>margin-top</c>, <c>width</c> and <c>height</c>; numbers without a unit are points.</summary>
    /// <param name="style">The declarations.</param>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether all four are there and the size is not negative.</returns>
    public static bool TryReadFrame(IReadOnlyDictionary<string, string> style, out Rect2D frame)
    {
        ArgumentNullException.ThrowIfNull(style);
        frame = default;
        bool hasLeft = TryReadLength(style.GetValueOrDefault("left"), EmuPerPoint, out double left);
        bool hasMarginLeft = TryReadLength(style.GetValueOrDefault("margin-left"), EmuPerPoint, out double marginLeft);
        bool hasTop = TryReadLength(style.GetValueOrDefault("top"), EmuPerPoint, out double top);
        bool hasMarginTop = TryReadLength(style.GetValueOrDefault("margin-top"), EmuPerPoint, out double marginTop);
        if (!(hasLeft || hasMarginLeft) || !(hasTop || hasMarginTop)
            || !TryReadLength(style.GetValueOrDefault("width"), EmuPerPoint, out double width)
            || !TryReadLength(style.GetValueOrDefault("height"), EmuPerPoint, out double height)
            || width < 0 || height < 0)
        {
            return false;
        }

        frame = new Rect2D(
            new Point2D(ToLength(left + marginLeft), ToLength(top + marginTop)),
            new Size2D(ToLength(width), ToLength(height)));
        return true;
    }

    /// <summary>Rounds EMU into a length, held inside the range of a slide coordinate.</summary>
    /// <param name="emu">The EMU.</param>
    /// <returns>The length.</returns>
    public static Length ToLength(double emu)
    {
        return new Length((long)Math.Round(Math.Clamp(emu, -2e10, 2e10), MidpointRounding.AwayFromZero));
    }
}
