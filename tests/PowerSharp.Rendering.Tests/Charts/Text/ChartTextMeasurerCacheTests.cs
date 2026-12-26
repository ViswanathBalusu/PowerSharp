// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Tests.Charts.Text;

/// <summary>Texts of charts are laid out once (T17.29.03, NFR-CHR-001, NFR-CHR-011).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-011")]
public sealed class ChartTextMeasurerCacheTests
{
    [TestMethod]
    public void SameText_IsLaidOutOnceByAMeasurer()
    {
        using var deck = new ChartTestDeck();
        ChartFrame frame = deck.AddColumns(1).Frame!;
        var laidOut = new List<TextLayoutInput>();
        var measurer = new ChartTextMeasurer(frame, new PowerSharp.Rendering.Text.TextLayoutInputBuilder(), (input, _) =>
        {
            laidOut.Add(input);
            return TextLayoutEngine.Layout(input, deck.Fonts);
        });

        ChartTextStyle style = ChartTestDeck.Style();
        ChartTextBlock first = measurer.MeasureLabel("North", style);
        ChartTextBlock again = measurer.MeasureLabel("North", style);
        _ = measurer.MeasureLabel("South", style);
        _ = measurer.MeasureLabel("North", ChartTestDeck.Style(style.Size + 1));

        Assert.AreSame(first, again);
        Assert.HasCount(3, laidOut);
    }

    // T17.29.04: each series makes a style for its labels, all of the same formats.
    [TestMethod]
    [Requirement("NFR-CHR-005")]
    public void StylesOfTheSameFormats_ShareTheirTexts()
    {
        using var deck = new ChartTestDeck();
        Chart chart = deck.AddColumns(1);
        chart.TextFormat.DefaultRun.Bold = true;
        ChartTextMeasurer measurer = deck.NewMeasurer(chart);
        ChartTextBlock first = measurer.MeasureLabel("North", Create(10));

        Assert.AreSame(first, measurer.MeasureLabel("North", Create(10)));
        Assert.AreNotSame(first, measurer.MeasureLabel("North", Create(11)));
        Assert.AreNotSame(first, measurer.MeasureLabel("North", new ChartTextStyle(10, false, ChartTestDeck.Solid(0))));
        Assert.AreNotSame(first, measurer.MeasureLabel("North", new ChartTextStyle(10, false, ChartTestDeck.Solid(1), chart.TextFormat)));

        ChartTextStyle Create(double size)
        {
            return new ChartTextStyle(size, false, ChartTestDeck.Solid(0), chart.TextFormat);
        }
    }

    // The second chart has the texts of the first, but for its title.
    [TestMethod]
    public void ChartsOfASession_ShareTheirTexts_AndLookTheSame()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(2, 4).SetTitle("One");
        long alone = Misses(deck);
        _ = deck.AddColumns(2, 4).SetTitle("Two");

        Assert.AreEqual(alone + 1, Misses(deck));
    }

    [TestMethod]
    public void LaterPagesOfASession_AreTheSameAsWithoutIt()
    {
        using var deck = new ChartTestDeck();
        _ = deck.AddColumns(2, 4).SetTitle("One");
        using RenderSession session = NewSession(deck);
        PageRef page = session.GetPages(PageSelection.AllSlides)[^1];
        int commands = session.BuildPage(page).DisplayList.CommandCount;
        long misses = session.Caches.TextLayouts.Misses;

        Assert.AreEqual(commands, session.BuildPage(page).DisplayList.CommandCount);
        Assert.AreEqual(misses, session.Caches.TextLayouts.Misses);
    }

    private static RenderSession NewSession(ChartTestDeck deck)
    {
        return RenderSession.Create(deck.Presentation, new RenderOptions(), deck.Fonts);
    }

    private static long Misses(ChartTestDeck deck)
    {
        using RenderSession session = NewSession(deck);
        _ = session.BuildPage(session.GetPages(PageSelection.AllSlides)[^1]);
        return session.Caches.TextLayouts.Misses;
    }
}
