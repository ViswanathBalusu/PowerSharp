// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;

namespace PowerSharp.Formats.Odf.Text;

/// <summary>
/// The color of text that follows the window (<c>style:use-window-font-color</c>, or no color at all): it is dark on a light ground and light on a dark one,
/// which the model has no value for. Text on a dark fill therefore gets the background color of the theme (FR-ODP-196).
/// </summary>
/// <remarks>
/// LibreOffice 26.8 was measured on 19 filled shapes: its text is white up to the gray 158 and black from the gray 160 on, and white on #FF0000 and #0000FF but
/// black on #00C000. That is a relative luminance (linear light, the weights of ITU-R BT.709) between 0.342 and 0.351.
/// </remarks>
internal static class WindowFontColor
{
    private const double Threshold = 0.347;

    /// <summary>Tells whether text that follows the window is light on a fill.</summary>
    /// <param name="fill">The fill, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> for an opaque dark color; other fills are taken for light ones.</returns>
    public static bool IsLightOn(Fill? fill)
    {
        return fill is SolidFill { Color: { Kind: ColorKind.Srgb, Transforms.Count: 0 } color }
            && (0.2126 * ToLinear(color.Srgb.R)) + (0.7152 * ToLinear(color.Srgb.G)) + (0.0722 * ToLinear(color.Srgb.B)) < Threshold;
    }

    /// <summary>Gives the text that follows the window the color that it has on a fill.</summary>
    /// <param name="body">The text.</param>
    /// <param name="fill">The fill behind it, or <see langword="null"/>.</param>
    public static void Apply(TextBody body, Fill? fill)
    {
        ArgumentNullException.ThrowIfNull(body);
        if (!IsLightOn(fill))
        {
            return;
        }

        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (Run run in paragraph.Runs)
            {
                if (run.Properties.Fill is null or SolidFill { Color: { Kind: ColorKind.Scheme, Scheme: SchemeColor.Text1, Transforms.Count: 0 } })
                {
                    run.Properties.Fill = new SolidFill(ColorSpec.FromScheme(SchemeColor.Background1));
                }
            }
        }
    }

    private static double ToLinear(byte component)
    {
        double value = component / 255d;
        return value <= 0.04045 ? value / 12.92 : DeterministicMath.Pow((value + 0.055) / 1.055, 2.4);
    }
}
