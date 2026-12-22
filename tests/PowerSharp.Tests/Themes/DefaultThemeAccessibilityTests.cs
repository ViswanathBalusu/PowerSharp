// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Tests.Themes;

/// <summary>
/// Tests of the accessibility report and of the thresholds of the default theme (T08.07.04, FR-THM-181, FR-THM-182, TR-THM-007). The thresholds are written out here as in spec 08;
/// the ratios of the report test are worked out by hand from the WCAG 2.x formula.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-THM-181")]
[Requirement("FR-THM-182")]
[Requirement("TR-THM-007")]
public sealed class DefaultThemeAccessibilityTests
{
    private const ThemeColorSlot FirstAccent = ThemeColorSlot.Accent1;
    private const ThemeColorSlot LastAccent = ThemeColorSlot.Accent6;

    [TestMethod]
    public void LightColors_KeepEveryThreshold()
    {
        ColorScheme colors = BuiltInThemes.Default.Colors;

        AssertThresholds(colors, ThemeColorSlot.Light1);
    }

    [TestMethod]
    public void DarkVariant_KeepsEveryThresholdAgainstItsDarkBackground()
    {
        ExtraColorScheme variant = BuiltInThemes.Default.ExtraColorSchemes.Single();

        AssertThresholds(variant.Colors, ThemeColorSlot.Dark1);
    }

    // Not a threshold of the spec, but what a reader needs: links and the second text color are text on the first background.
    [TestMethod]
    public void LinksAndSecondText_AreReadableOnTheBackgrounds()
    {
        Theme theme = BuiltInThemes.Default;
        ColorScheme dark = theme.ExtraColorSchemes[0].Colors;
        foreach (ThemeColorSlot slot in (ThemeColorSlot[])[ThemeColorSlot.Hyperlink, ThemeColorSlot.FollowedHyperlink])
        {
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(theme.Colors[slot], theme.Colors.Light1));
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(theme.Colors[slot], theme.Colors.Light2));
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(dark[slot], dark.Dark1));
            Assert.IsGreaterThanOrEqualTo(4.5, Contrast(dark[slot], dark.Dark2));
        }

        Assert.IsGreaterThanOrEqualTo(4.5, Contrast(theme.Colors.Dark2, theme.Colors.Light1));
        Assert.IsGreaterThanOrEqualTo(4.5, Contrast(dark.Light2, dark.Dark1));
    }

    [TestMethod]
    public void Report_OfTheDefaultTheme_MeetsTheThresholds()
    {
        ThemeAccessibilityReport report = BuiltInThemes.Default.CheckAccessibility();

        Assert.IsTrue(report.MeetsThresholds);
        Assert.AreEqual(ThemeColorSlot.Light1, report.Colors.BackgroundSlot);
        Assert.AreEqual(ThemeColorSlot.Dark1, report.Variants.Single().BackgroundSlot);
        Assert.HasCount(6, report.Colors.AccentContrasts);
        Assert.HasCount(15, report.Colors.AccentDistances);
    }

    [TestMethod]
    public void Report_GivesTheMeasuredValues()
    {
        var theme = new Theme();
        theme.Colors.Dark1 = ColorSpec.FromSrgb(0, 0, 0);
        theme.Colors.Light1 = ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF);
        theme.Colors.Dark2 = ColorSpec.FromSrgb(0xFF, 0, 0);
        theme.Colors.Light2 = ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF);
        theme.Colors.Accent1 = ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF);
        theme.Colors.Accent2 = ColorSpec.FromSrgb(0xFF, 0xFF, 0xFF);
        theme.Colors.Accent3 = ColorSpec.FromSrgb(0, 0, 0);

        ColorSchemeAccessibility report = theme.CheckAccessibility().Colors;

        // Black on white is (1 + 0.05) / 0.05; red on white is 1.05 / (0.2126 + 0.05).
        Assert.AreEqual(21, report.PrimaryContrast, 1e-6);
        Assert.AreEqual(1.05 / 0.2626, report.SecondaryContrast, 1e-6);
        Assert.AreEqual(new AccentContrast(ThemeColorSlot.Accent1, 1), report.AccentContrasts[0]);
        Assert.AreEqual(21, report.AccentContrasts[2].Ratio, 1e-6);

        // Two equal colors are 0 apart; black and white differ in lightness only, by 100 at a mean lightness of 50, where the weight is 1.
        Assert.AreEqual(new AccentDistance(ThemeColorSlot.Accent1, ThemeColorSlot.Accent2, 0), report.AccentDistances[0]);
        Assert.AreEqual((ThemeColorSlot.Accent1, ThemeColorSlot.Accent3), (report.AccentDistances[1].First, report.AccentDistances[1].Second));
        Assert.AreEqual(100, report.AccentDistances[1].DeltaE, 1e-2);
        Assert.IsFalse(report.MeetsThresholds);
    }

    [TestMethod]
    public void Report_OfAThemeWithOneBadVariant_DoesNotMeetTheThresholds()
    {
        Theme theme = BuiltInThemes.Default;
        theme.ExtraColorSchemes[0].Colors.Accent2 = theme.ExtraColorSchemes[0].Colors.Accent1;

        ThemeAccessibilityReport report = theme.CheckAccessibility();

        Assert.IsTrue(report.Colors.MeetsThresholds);
        Assert.IsFalse(report.Variants[0].MeetsThresholds);
        Assert.IsFalse(report.MeetsThresholds);
    }

    private static void AssertThresholds(ColorScheme colors, ThemeColorSlot background)
    {
        Assert.IsGreaterThanOrEqualTo(7.0, Contrast(colors.Dark1, colors.Light1), "dk1/lt1");
        Assert.IsGreaterThanOrEqualTo(4.5, Contrast(colors.Dark2, colors.Light2), "dk2/lt2");
        for (ThemeColorSlot first = FirstAccent; first <= LastAccent; first++)
        {
            Assert.IsGreaterThanOrEqualTo(3.0, Contrast(colors[first], colors[background]), first.ToString());
            for (ThemeColorSlot second = first + 1; second <= LastAccent; second++)
            {
                Assert.IsGreaterThanOrEqualTo(15.0, ColorMetrics.DeltaE2000(Rgb(colors[first]), Rgb(colors[second])), first + "/" + second);
            }
        }
    }

    private static double Contrast(ColorSpec first, ColorSpec second)
    {
        return ColorMetrics.ContrastRatio(Rgb(first), Rgb(second));
    }

    private static ColorF Rgb(ColorSpec color)
    {
        return ColorResolver.Resolve(color, new EffectiveThemeDeck().Slide.GetEffectiveTheme());
    }
}
