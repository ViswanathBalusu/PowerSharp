// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Themes;

/// <summary>The contrast of an accent color against the background of its color scheme (spec 08 FR-THM-181).</summary>
/// <param name="Accent">The slot of the accent.</param>
/// <param name="Ratio">The WCAG 2.x contrast ratio, from 1 to 21.</param>
public readonly record struct AccentContrast(ThemeColorSlot Accent, double Ratio);

/// <summary>How far apart two accent colors of a color scheme are (spec 08 FR-THM-181).</summary>
/// <param name="First">The slot of the first accent.</param>
/// <param name="Second">The slot of the second accent, which comes after the first.</param>
/// <param name="DeltaE">The CIEDE2000 color difference.</param>
public readonly record struct AccentDistance(ThemeColorSlot First, ThemeColorSlot Second, double DeltaE);

/// <summary>The contrast and distinguishability of one color scheme of a theme, part of a <see cref="ThemeAccessibilityReport"/>.</summary>
public sealed class ColorSchemeAccessibility
{
    private const int AccentCount = 6;

    internal ColorSchemeAccessibility(ColorScheme scheme, ColorMap? map)
    {
        Name = scheme.Name;
        BackgroundSlot = map?.Background1 ?? ThemeColorSlot.Light1;
        PrimaryContrast = Contrast(scheme.Dark1, scheme.Light1);
        SecondaryContrast = Contrast(scheme.Dark2, scheme.Light2);
        ColorSpec background = scheme[BackgroundSlot];
        var contrasts = new AccentContrast[AccentCount];
        var distances = new List<AccentDistance>(AccentCount * (AccentCount - 1) / 2);
        for (int i = 0; i < AccentCount; i++)
        {
            ThemeColorSlot first = ThemeColorSlot.Accent1 + i;
            contrasts[i] = new AccentContrast(first, Contrast(scheme[first], background));
            for (int j = i + 1; j < AccentCount; j++)
            {
                ThemeColorSlot second = ThemeColorSlot.Accent1 + j;
                distances.Add(new AccentDistance(first, second, ColorMetrics.DeltaE2000(Resolve(scheme[first]), Resolve(scheme[second]))));
            }
        }

        AccentContrasts = Array.AsReadOnly(contrasts);
        AccentDistances = distances.AsReadOnly();
    }

    /// <summary>Gets the name of the color scheme.</summary>
    public string Name { get; }

    /// <summary>
    /// Gets the slot of the background that the accents are compared with: <see cref="ThemeColorSlot.Light1"/>, or the slot that the color map of a variant uses as the
    /// first background, which is <see cref="ThemeColorSlot.Dark1"/> for a dark variant.
    /// </summary>
    public ThemeColorSlot BackgroundSlot { get; }

    /// <summary>Gets the contrast ratio between the slots <c>dk1</c> and <c>lt1</c>.</summary>
    public double PrimaryContrast { get; }

    /// <summary>Gets the contrast ratio between the slots <c>dk2</c> and <c>lt2</c>.</summary>
    public double SecondaryContrast { get; }

    /// <summary>Gets the contrast of the six accents against <see cref="BackgroundSlot"/>, in slot order.</summary>
    public IReadOnlyList<AccentContrast> AccentContrasts { get; }

    /// <summary>Gets the difference of each of the fifteen pairs of accents, ordered by the first and then the second slot.</summary>
    public IReadOnlyList<AccentDistance> AccentDistances { get; }

    /// <summary>Gets a value indicating whether every value reaches the thresholds of <see cref="ThemeAccessibilityReport"/>.</summary>
    public bool MeetsThresholds =>
        PrimaryContrast >= ThemeAccessibilityReport.MinimumPrimaryContrast
        && SecondaryContrast >= ThemeAccessibilityReport.MinimumSecondaryContrast
        && AccentContrasts.All(static accent => accent.Ratio >= ThemeAccessibilityReport.MinimumAccentContrast)
        && AccentDistances.All(static pair => pair.DeltaE >= ThemeAccessibilityReport.MinimumAccentDistance);

    private static double Contrast(ColorSpec first, ColorSpec second)
    {
        return ColorMetrics.ContrastRatio(Resolve(first), Resolve(second));
    }

    private static ColorF Resolve(ColorSpec color)
    {
        return ColorResolver.Resolve(color, SlotColors.Instance);
    }

    // The colors of slots never refer to a scheme (FR-THM-021), so there is nothing to look up.
    private sealed class SlotColors : IColorContext
    {
        public static readonly SlotColors Instance = new();

        public SystemColorPolicy SystemColors => SystemColorPolicy.Default;

        public ColorSpec? GetSchemeColor(SchemeColor slot)
        {
            return null;
        }
    }
}

/// <summary>
/// The contrast and distinguishability of the colors of a theme and of its color variants, measured with <see cref="ColorMetrics"/> when
/// <see cref="Theme.CheckAccessibility"/> is called (spec 08 FR-THM-181, FR-THM-182). Later edits of the theme do not change it.
/// </summary>
public sealed class ThemeAccessibilityReport
{
    /// <summary>The least contrast ratio between <c>dk1</c> and <c>lt1</c> that the default theme keeps: 7.</summary>
    public const double MinimumPrimaryContrast = 7;

    /// <summary>The least contrast ratio between <c>dk2</c> and <c>lt2</c> that the default theme keeps: 4.5.</summary>
    public const double MinimumSecondaryContrast = 4.5;

    /// <summary>The least contrast ratio of an accent against the background that the default theme keeps: 3.</summary>
    public const double MinimumAccentContrast = 3;

    /// <summary>The least CIEDE2000 difference between two accents that the default theme keeps: 15.</summary>
    public const double MinimumAccentDistance = 15;

    internal ThemeAccessibilityReport(Theme theme)
    {
        Colors = new ColorSchemeAccessibility(theme.Colors, map: null);
        Variants = Array.AsReadOnly([.. theme.ExtraColorSchemes.Select(static variant => new ColorSchemeAccessibility(variant.Colors, variant.Map))]);
    }

    /// <summary>Gets the values of the color scheme of the theme; its accents are compared with <c>lt1</c>.</summary>
    public ColorSchemeAccessibility Colors { get; }

    /// <summary>Gets the values of the color variants of the theme, in the order of <see cref="Theme.ExtraColorSchemes"/>.</summary>
    public IReadOnlyList<ColorSchemeAccessibility> Variants { get; }

    /// <summary>Gets a value indicating whether the color scheme and every variant reach the thresholds of this class.</summary>
    public bool MeetsThresholds => Colors.MeetsThresholds && Variants.All(static variant => variant.MeetsThresholds);
}
