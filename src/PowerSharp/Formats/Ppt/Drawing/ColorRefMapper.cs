// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Formats.Ppt.Tables;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Formats.Ppt.Drawing;

/// <summary>
/// Maps <c>OfficeArtCOLORREF</c> ([MS-ODRAW] 2.2.2) to colors of the model: RGB, palette and scheme colors, system colors, and the colors that
/// stand for another color of the same shape with a modification (SR-PPT-004, T22.09.01).
/// </summary>
internal static class ColorRefMapper
{
    private const uint SchemeFlag = 0x08000000;
    private const uint SystemFlag = 0x10000000;

    /// <summary>The default of the fill colors: white.</summary>
    internal const uint White = 0x00FFFFFF;

    /// <summary>Maps the color of a property.</summary>
    /// <param name="properties">The property tables of the shape.</param>
    /// <param name="property">The property.</param>
    /// <param name="fallback">The value that applies when the property is absent.</param>
    /// <param name="reporter">Receives PS2221 for a scheme index outside the scheme, or <see langword="null"/>.</param>
    /// <returns>The color.</returns>
    internal static ColorSpec Map(OfficeArtProperties properties, ushort property, uint fallback, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return Map(properties, properties.GetUInt32(property, fallback), reporter);
    }

    /// <summary>Maps a color.</summary>
    /// <param name="properties">The property tables of the shape, for the colors that refer to its other colors.</param>
    /// <param name="value">The <c>OfficeArtCOLORREF</c>.</param>
    /// <param name="reporter">Receives PS2221, or <see langword="null"/>.</param>
    /// <returns>The color.</returns>
    internal static ColorSpec Map(OfficeArtProperties properties, uint value, DiagnosticsReporter? reporter)
    {
        ArgumentNullException.ThrowIfNull(properties);
        return Map(properties, value, reporter, 0);
    }

    /// <summary>Applies an opacity.</summary>
    /// <param name="color">The color.</param>
    /// <param name="opacity">The opacity in 16.16 (SR-PPT-007).</param>
    /// <returns>The color, unchanged when it is opaque.</returns>
    internal static ColorSpec WithOpacity(ColorSpec color, double opacity)
    {
        var alpha = new Ratio((int)Math.Round(Math.Clamp(opacity / 0x10000, 0, 1) * Ratio.UnitsPerWhole, MidpointRounding.AwayFromZero));
        return alpha == Ratio.One ? color : color.AddTransform(ColorTransform.Alpha(alpha));
    }

    // Each reference goes to another property at most once, so a chain ends after four steps.
    private static ColorSpec Map(OfficeArtProperties properties, uint value, DiagnosticsReporter? reporter, int visited)
    {
        // A color that is ignored ([MS-ODRAW] 2.2.2) is black.
        if (value == uint.MaxValue)
        {
            return ColorSpec.FromSrgb(0, 0, 0);
        }

        if ((value & SystemFlag) != 0)
        {
            return MapSystem(properties, value, reporter, visited);
        }

        if ((value & SchemeFlag) != 0)
        {
            int index = (int)(value & 0xFF);
            if (ColorSchemeMap.TryGetSchemeColor(index, out SchemeColor color))
            {
                return ColorSpec.FromScheme(color);
            }

            if (reporter is not null && reporter.IsEnabled(DiagnosticDescriptors.SchemeColorIndexOutOfRange))
            {
                reporter.Report(DiagnosticDescriptors.SchemeColorIndexOutOfRange, new DiagnosticLocation(RecordReader.DefaultPartName), default, index.ToString(CultureInfo.InvariantCulture));
            }
        }

        return ColorSpec.FromSrgb((byte)value, (byte)(value >> 8), (byte)(value >> 16));
    }

    private static ColorSpec MapSystem(OfficeArtProperties properties, uint value, DiagnosticsReporter? reporter, int visited)
    {
        int index = (int)(value & 0xFF);
        (ushort Property, uint Fallback, int Bit)? target = index switch
        {
            0xF0 or 0xF7 => (PropertyIds.FillColor, White, 1),
            0xF1 or 0xF2 => (PropertyIds.LineColor, 0, 2),
            0xF3 => (PropertyIds.ShadowColor, 0x00808080, 4),
            0xF5 => (PropertyIds.FillBackColor, White, 8),
            0xF6 => (PropertyIds.LineBackColor, White, 16),
            _ => null,
        };

        ColorSpec color;
        if (target is { } reference)
        {
            color = (visited & reference.Bit) != 0
                ? ColorSpec.FromSrgb(0, 0, 0)
                : Map(properties, properties.GetUInt32(reference.Property, reference.Fallback), reporter, visited | reference.Bit);
        }
        else if (index == 0xF4)
        {
            color = ColorSpec.FromSrgb(255, 255, 255);
        }
        else if (index is >= 0 and <= 30 and not 25)
        {
            // The system colors have the numbers of GetSysColor; the model leaves out the number 25, which has no color.
            color = ColorSpec.FromSystem((SystemColor)(index > 25 ? index - 1 : index));
        }
        else
        {
            color = ColorSpec.FromSrgb(0, 0, 0);
        }

        return (value & 0xFF00) == 0 ? color : Modify(color, value);
    }

    // The transforms and their order are the ones that PowerPoint writes; it ignores a reverse subtraction, a threshold and an inverted high bit.
    private static ColorSpec Modify(ColorSpec color, uint value)
    {
        var amount = new Ratio((int)Math.Round((value >> 16 & 0xFF) * (double)Ratio.UnitsPerWhole / 255, MidpointRounding.AwayFromZero));
        var transforms = new List<ColorTransform>(8) { ColorTransform.Gamma() };
        if ((value & 0x8000) != 0)
        {
            transforms.Add(ColorTransform.Gray());
        }

        switch (value & 0x0F00)
        {
            case 0x0100:
                transforms.Add(ColorTransform.Shade(amount));
                break;
            case 0x0200:
                transforms.Add(ColorTransform.Tint(amount));
                break;
            case 0x0300:
                AddOffset(transforms, amount);
                break;
            case 0x0400:
                AddOffset(transforms, -amount);
                break;
            default:
                break;
        }

        if ((value & 0x2000) != 0)
        {
            transforms.Add(ColorTransform.Inverse());
        }

        transforms.Add(ColorTransform.InverseGamma());
        foreach (ColorTransform transform in transforms)
        {
            color = color.AddTransform(transform);
        }

        return color;
    }

    private static void AddOffset(List<ColorTransform> transforms, Ratio amount)
    {
        transforms.Add(ColorTransform.RedOffset(amount));
        transforms.Add(ColorTransform.GreenOffset(amount));
        transforms.Add(ColorTransform.BlueOffset(amount));
    }
}
