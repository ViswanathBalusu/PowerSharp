// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;

namespace PowerSharp.Primitives.Colors;

/// <summary>
/// Color measurements for accessibility and off-brand checks (spec 04 section 3.4). This part holds the WCAG 2.2
/// relative luminance and contrast ratio (FR-CORE-210, FR-CORE-211).
/// </summary>
public static partial class ColorMetrics
{
    private const double RedCoefficient = 0.2126;
    private const double GreenCoefficient = 0.7152;
    private const double BlueCoefficient = 0.0722;
    private const double ContrastOffset = 0.05;

    /// <summary>
    /// Computes the relative luminance of a color as WCAG 2.2 defines it (FR-CORE-210): each gamma-encoded component is
    /// decoded to linear light with the sRGB function (threshold 0.04045, via <see cref="SrgbTransfer.Decode(double)"/>), and the
    /// result is <c>0.2126 R + 0.7152 G + 0.0722 B</c>. The alpha of <paramref name="color"/> is ignored: luminance is a
    /// property of an opaque color, and <see cref="ContrastRatio(ColorF, ColorF)"/> composites translucent colors first.
    /// </summary>
    /// <param name="color">The color. Components outside [0, 1] are clamped and NaN counts as 0.</param>
    /// <returns>The relative luminance in [0, 1]: 0 for black and 1 for white.</returns>
    public static double RelativeLuminance(ColorF color)
    {
        return RelativeLuminance(color.R, color.G, color.B);
    }

    /// <summary>
    /// Computes the WCAG 2.2 contrast ratio <c>(L1 + 0.05) / (L2 + 0.05)</c> of a foreground on a background (FR-CORE-211),
    /// where L1 is the larger and L2 the smaller of the two relative luminances. A translucent foreground is first
    /// composited over the background with source-over in the gamma-encoded sRGB space, which is the space the display list
    /// composites in (spec 03 section 4); the background is treated as opaque, so its alpha is ignored.
    /// </summary>
    /// <param name="foreground">The foreground color, for example text. Its alpha is honored.</param>
    /// <param name="background">The background color. Its alpha is ignored.</param>
    /// <returns>The contrast ratio in [1, 21]: 1 for equal colors and 21 for black on white. The result is symmetric in the two luminances.</returns>
    public static double ContrastRatio(ColorF foreground, ColorF background)
    {
        double alpha = Clamp01(foreground.A);
        double r = Composite(foreground.R, background.R, alpha);
        double g = Composite(foreground.G, background.G, alpha);
        double b = Composite(foreground.B, background.B, alpha);

        double foregroundLuminance = RelativeLuminance(r, g, b);
        double backgroundLuminance = RelativeLuminance(background.R, background.G, background.B);

        double lighter = Math.Max(foregroundLuminance, backgroundLuminance);
        double darker = Math.Min(foregroundLuminance, backgroundLuminance);
        return (lighter + ContrastOffset) / (darker + ContrastOffset);
    }

    private static double RelativeLuminance(double r, double g, double b)
    {
        return (RedCoefficient * SrgbTransfer.Decode(r)) + (GreenCoefficient * SrgbTransfer.Decode(g)) + (BlueCoefficient * SrgbTransfer.Decode(b));
    }

    // Source-over of a straight-alpha foreground component on an opaque background component, in encoded space.
    private static double Composite(double foreground, double background, double alpha)
    {
        return (Clamp01(foreground) * alpha) + (Clamp01(background) * (1.0 - alpha));
    }

    private static double Clamp01(double value)
    {
        if (!(value > 0.0))
        {
            return 0.0;
        }

        return value > 1.0 ? 1.0 : value;
    }
}
