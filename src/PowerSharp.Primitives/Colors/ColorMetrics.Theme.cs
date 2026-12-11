// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors.Spaces;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Colors;

// The theme-aware part of ColorMetrics (FR-CORE-215, FR-CORE-216); the other parts carry the type documentation.
public static partial class ColorMetrics
{
    // The slots NearestSchemeColor searches: bg1, tx1, bg2, tx2, accent1 to accent6, hlink and folHlink, which are the first
    // twelve members of SchemeColor in this order. The order is also the tie-break order.
    private const int ThemeSlotCount = (int)SchemeColor.FollowedHyperlink + 1;

    // The iterations of the bisection of AdjustForContrast: far more than the 53 bits of a double need, fixed so that the
    // result never depends on a convergence test.
    private const int BisectionSteps = 64;

    /// <summary>
    /// Finds the theme slot whose color is closest to a color by CIEDE2000 (FR-CORE-215), for the off-brand lint PSL3829 and for
    /// agent hints.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The search covers the twelve slots of the color scheme after the color map has been applied, in the order
    /// <see cref="SchemeColor.Background1"/>, <see cref="SchemeColor.Text1"/>, <see cref="SchemeColor.Background2"/>,
    /// <see cref="SchemeColor.Text2"/>, <see cref="SchemeColor.Accent1"/> to <see cref="SchemeColor.Accent6"/>,
    /// <see cref="SchemeColor.Hyperlink"/> and <see cref="SchemeColor.FollowedHyperlink"/>. Each slot is resolved with
    /// <see cref="ColorResolver"/>, so a slot color with its own transforms counts as the color it ends up as. A slot the
    /// context has no color for, and a slot whose resolution failed into the black fallback (PS0401, PS0402, PS0404 or PS0405
    /// of <see cref="ColorResolution.DiagnosticCodes"/>), is not a theme color and is skipped.
    /// </para>
    /// <para>
    /// The alpha of <paramref name="color"/> and of the slot colors is ignored, like in <see cref="DeltaE2000(ColorF, ColorF)"/>.
    /// When two slots are at exactly the same distance the earlier one in the order above wins, which makes the result
    /// deterministic; a slot that holds the same color as an earlier one is therefore never returned.
    /// </para>
    /// </remarks>
    /// <param name="color">The color to look for. Components outside [0, 1] are clamped and NaN counts as 0.</param>
    /// <param name="context">The context that supplies the scheme colors.</param>
    /// <returns>
    /// The nearest slot and its CIEDE2000 distance, which is 0 when a slot has exactly the color. When no slot has a usable color,
    /// the slot is <see cref="SchemeColor.Unknown"/> and the distance is <see cref="double.PositiveInfinity"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="context"/> is <see langword="null"/>.</exception>
    public static (SchemeColor Slot, double DeltaE) NearestSchemeColor(ColorF color, IColorContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var target = Cielab.FromSrgb(color);
        SchemeColor bestSlot = SchemeColor.Unknown;
        double bestDistance = double.PositiveInfinity;

        for (int i = 0; i < ThemeSlotCount; i++)
        {
            var slot = (SchemeColor)i;
            if (context.GetSchemeColor(slot) is null)
            {
                continue;
            }

            ColorResolution resolution = ColorResolver.Explain(ColorSpec.FromScheme(slot), context);
            if (IsFallback(resolution))
            {
                continue;
            }

            double distance = DeltaE2000(target, Cielab.FromSrgb(resolution.Color));

            // Strictly smaller: an equal distance keeps the earlier slot, and a NaN distance never wins.
            if (distance < bestDistance)
            {
                bestDistance = distance;
                bestSlot = slot;
            }
        }

        return (bestSlot, bestDistance);
    }

    /// <summary>
    /// Changes the HSL lightness of a foreground color as little as possible so that its contrast against a background reaches a
    /// target ratio (FR-CORE-216), for the suggested fixes of the contrast lint PSL3823.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Hue, saturation and alpha stay as they are; only the HSL lightness moves, by bisection. With hue and saturation fixed every
    /// RGB component grows with the lightness, so the contrast ratio falls to 1 where the foreground has the luminance of the
    /// background and rises on both sides of it. The colors that meet the target therefore form a darker range and a lighter range,
    /// and the search finds the edge of each range that is nearest to the foreground. The one that is closer in lightness wins; at
    /// exactly equal distances the darker color wins.
    /// </para>
    /// <para>
    /// The ratio is measured as <see cref="ContrastRatio(ColorF, ColorF)"/> does, on the returned <see cref="ColorF"/> itself, so a
    /// returned color that is not <paramref name="foreground"/> always has a ratio of at least <paramref name="targetRatio"/> when
    /// the target is reachable. A caller that quantizes the result to 8 bits per component must check the ratio again.
    /// </para>
    /// </remarks>
    /// <param name="foreground">The color to adjust, for example a text color. Components outside [0, 1] are clamped and NaN counts as 0 when the lightness is read.</param>
    /// <param name="background">The color it is shown on; its alpha is ignored.</param>
    /// <param name="targetRatio">
    /// The contrast ratio to reach, for example 4.5 for WCAG 2.2 AA body text. A target of 1 or less is always met. A target above
    /// what black or white can reach on the background, and NaN, count as unreachable.
    /// </param>
    /// <returns>
    /// <paramref name="foreground"/> unchanged when it already meets the target; otherwise the nearest color in lightness that does.
    /// When no lightness reaches the target, the color with the highest ratio, which is black or white
    /// with the alpha of <paramref name="foreground"/>: black when both give the same ratio.
    /// </returns>
    public static ColorF AdjustForContrast(ColorF foreground, ColorF background, double targetRatio)
    {
        if (ContrastRatio(foreground, background) >= targetRatio)
        {
            return foreground;
        }

        HslConversion.RgbToHsl(Clamp01(foreground.R), Clamp01(foreground.G), Clamp01(foreground.B), out double hue, out double saturation, out double lightness);

        ColorF black = FromHsl(hue, saturation, 0.0, foreground.A);
        ColorF white = FromHsl(hue, saturation, 1.0, foreground.A);
        double blackRatio = ContrastRatio(black, background);
        double whiteRatio = ContrastRatio(white, background);
        bool darkerReaches = blackRatio >= targetRatio;
        bool lighterReaches = whiteRatio >= targetRatio;

        if (!darkerReaches && !lighterReaches)
        {
            return whiteRatio > blackRatio ? white : black;
        }

        double darkerLightness = darkerReaches ? Bisect(hue, saturation, foreground.A, background, targetRatio, 0.0, lightness) : double.NaN;
        double lighterLightness = lighterReaches ? Bisect(hue, saturation, foreground.A, background, targetRatio, 1.0, lightness) : double.NaN;

        double chosen = darkerReaches && (!lighterReaches || (lightness - darkerLightness) <= (lighterLightness - lightness))
            ? darkerLightness
            : lighterLightness;
        return FromHsl(hue, saturation, chosen, foreground.A);
    }

    // The edge of the range that meets the target, between a lightness that meets it and one that does not.
    private static double Bisect(double hue, double saturation, float alpha, ColorF background, double targetRatio, double meets, double fails)
    {
        for (int i = 0; i < BisectionSteps; i++)
        {
            double middle = (meets + fails) / 2.0;
            if (ContrastRatio(FromHsl(hue, saturation, middle, alpha), background) >= targetRatio)
            {
                meets = middle;
            }
            else
            {
                fails = middle;
            }
        }

        return meets;
    }

    private static ColorF FromHsl(double hue, double saturation, double lightness, float alpha)
    {
        HslConversion.HslToRgb(hue, saturation, lightness, out double r, out double g, out double b);
        return new ColorF((float)Clamp01(r), (float)Clamp01(g), (float)Clamp01(b), alpha);
    }

    // True for a resolution whose color is the black fallback of a failure rather than a theme color.
    private static bool IsFallback(ColorResolution resolution)
    {
        foreach (DiagnosticCode code in resolution.DiagnosticCodes)
        {
            if (code == DiagnosticDescriptors.ColorResolutionCycle.Code
                || code == DiagnosticDescriptors.UnknownColorToken.Code
                || code == DiagnosticDescriptors.SchemeColorUnavailable.Code
                || code == DiagnosticDescriptors.PlaceholderColorWithoutContext.Code)
            {
                return true;
            }
        }

        return false;
    }
}
