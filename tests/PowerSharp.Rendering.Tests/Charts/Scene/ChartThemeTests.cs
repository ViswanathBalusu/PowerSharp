// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Charts;
using PowerSharp.Testing;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Tests.Charts.Scene;

/// <summary>Charts with a theme or a color map of their own.</summary>
[TestClass]
public sealed class ChartThemeTests
{
    [TestMethod]
    [Requirement("RR-THM-006")]
    public void Draw_ThemeOverride_ColorsTheChartOnly()
    {
        using var deck = new ChartTestDeck();
        Chart own = deck.AddColumns(series: 2);
        own.LoadThemeOverride(new ThemeOverride { Colors = new ColorScheme { Accent2 = ColorSpec.FromSrgb(255, 0, 0) } });
        _ = deck.AddColumns(series: 2);

        ColorF[] colors = Colors(deck.Build());

        // The theme of the page comes back for the next chart.
        ColorF page = deck.Slide.GetEffectiveTheme().Resolve(ColorSpec.FromScheme(SchemeColor.Accent2));
        CollectionAssert.Contains(colors, new ColorF(1, 0, 0, 1));
        CollectionAssert.Contains(colors, page);
        Assert.IsLessThan(Array.IndexOf(colors, page), Array.IndexOf(colors, new ColorF(1, 0, 0, 1)));
    }

    [TestMethod]
    public void Draw_ColorMapOverride_SwapsTextAndBackground()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        ColorF light = deck.Slide.GetEffectiveTheme().Resolve(ColorSpec.FromScheme(SchemeColor.Background1));
        int before = Colors(deck.Build()).Count(color => color == light);

        chart.ColorMapOverride = ColorMap.Inverted;

        Assert.IsGreaterThan(before, Colors(deck.Build()).Count(color => color == light));
    }

    [TestMethod]
    public void Measure_FontsOfTheChart_AreNamedInTheText()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns();
        var fonts = new FontScheme();
        fonts.Minor.Latin = new ThemeFont("Own Font");
        chart.LoadThemeOverride(new ThemeOverride { Fonts = fonts });
        string? typeface = null;

        _ = deck.Draw(chart, scene =>
        {
            var text = ChartTextMeasurer.Create(scene.Element.Page, chart.Frame, ChartRenderInputBuilder.Build(chart).Theme);
            typeface = ((RichText.Run)text.MeasureLabel("a", ChartTestDeck.Style()).Body.Paragraphs[0].Items[0]).Properties.Latin!.Typeface;
        });

        Assert.AreEqual("Own Font", typeface);
    }

    private static ColorF[] Colors(ScenePage page)
    {
        return [.. page.DisplayList.Resources.Paints.AsSpan().ToArray().OfType<SolidPaint>().Select(static paint => paint.Color)];
    }
}
