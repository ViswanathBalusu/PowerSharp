// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.SmartArt;

/// <summary>Spreads the colors of a color list over the shapes of a style label (spec 18 section 6.5, FR-SMA-111, FR-SMA-112), as PowerPoint does it.</summary>
/// <remarks>
/// <c>repeat</c> takes the colors in turn, <c>cycle</c> goes to the last color and back to the first, and <c>span</c>, which every other method is read as, goes to the
/// last color. Between two colors hue, saturation, luminance and alpha change by their signed differences in HSL of the resolved sRGB values; PowerPoint ignores
/// <c>hueDir</c> (engine notes).
/// </remarks>
internal static class ColorListApplier
{
    // Below this a place between two colors is one of them.
    private const double Tolerance = 1e-9;

    /// <summary>Gets the color of shape <paramref name="index"/> of <paramref name="count"/>.</summary>
    /// <param name="list">The list.</param>
    /// <param name="index">The <c>presStyleIdx</c>; -1 when the point has none.</param>
    /// <param name="count">The <c>presStyleCnt</c>; -1 when the point has none.</param>
    /// <param name="theme">Resolves the colors before they are mixed.</param>
    /// <returns>
    /// A color of the list as it is, or the color before the place with the offsets to the place, also for the last color, so that another theme recolors it as PowerPoint recolors the drawing;
    /// <see langword="null"/> for an empty list.
    /// </returns>
    internal static ColorSpec? Pick(ColorList list, int index, int count, IColorContext theme)
    {
        int colors = list.Colors.Count;
        if (colors == 0)
        {
            return null;
        }

        if (index < 0 || count < 1)
        {
            (index, count) = (0, 1);
        }

        if (list.Method == ColorApplicationMethod.Repeat)
        {
            return list.Colors[index % colors];
        }

        int last = colors - 1;
        if (last == 0 || count == 1)
        {
            return list.Colors[0];
        }

        index = Math.Min(index, count - 1);
        double place = list.Method == ColorApplicationMethod.Cycle
            ? last * Math.Min(2.0 * index, 2.0 * (count - index)) / count
            : (double)last * index / (count - 1);

        // PowerPoint writes the last color as the one before it with offsets. That is the same color, unless the one before it is a gray: it has no hue to offset
        // (spec 04 section 6.8), so that Colorful Range - Accent Colors 3 to 4 ends in an orange red and not in the gold of accent 4.
        int start = Math.Min((int)(place + Tolerance), last - 1);
        double fraction = place - start;
        return fraction <= Tolerance ? list.Colors[start] : Between(list.Colors[start], list.Colors[start + 1], fraction, theme);
    }

    private static ColorSpec Between(ColorSpec from, ColorSpec to, double fraction, IColorContext theme)
    {
        ColorF first = ColorResolver.Resolve(from, theme);
        ColorF second = ColorResolver.Resolve(to, theme);
        (double hue, double saturation, double luminance) = Hsl(first);
        (double toHue, double toSaturation, double toLuminance) = Hsl(second);
        ColorSpec result = from;
        result = Add(result, ColorTransformKind.HueOffset, (toHue - hue) * fraction * Angle.UnitsPerDegree);
        result = Add(result, ColorTransformKind.SaturationOffset, (toSaturation - saturation) * fraction * Ratio.UnitsPerWhole);
        result = Add(result, ColorTransformKind.LuminanceOffset, (toLuminance - luminance) * fraction * Ratio.UnitsPerWhole);
        return Add(result, ColorTransformKind.AlphaOffset, ((double)second.A - first.A) * fraction * Ratio.UnitsPerWhole);

        static ColorSpec Add(ColorSpec color, ColorTransformKind kind, double units)
        {
            int value = (int)Math.Round(units, MidpointRounding.AwayFromZero);
            return value == 0 ? color : color.AddTransform(new ColorTransform(kind, value));
        }
    }

    private static (double Hue, double Saturation, double Luminance) Hsl(ColorF color)
    {
        double r = color.R;
        double g = color.G;
        double b = color.B;
        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double chroma = max - min;
        double luminance = (max + min) / 2;
        if (chroma <= 0)
        {
            return (0, 0, luminance);
        }

        double hue = max == r ? ((g - b) / chroma) + (g < b ? 6 : 0) : max == g ? ((b - r) / chroma) + 2 : ((r - g) / chroma) + 4;
        return (hue * 60, chroma / (1 - Math.Abs((2 * luminance) - 1)), luminance);
    }
}
