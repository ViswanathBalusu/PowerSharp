// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Tabs and indents (T12.05.04, FR-LYT-197, FR-LYT-198). At 10 pt a letter or digit of the test font is 5 pt and a point or comma 2 pt
/// wide. The PowerPoint behaviour was measured in PowerPoint 16.0 build 20625 (Windows, Office Home and Business 2019) in Arial at 18 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TabLayoutTests
{
    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh0123456789", 500), (".,", 200), (" ", 250), ("\u05D0\u05D1", 500));

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void DefaultStopsAreMultiplesFromTheStartEdge_NotFromTheMargin()
    {
        BrokenParagraph result = Break("a\tb\tc", new LayoutParagraphStyle(), 300);

        Assert.AreEqual(72f, X(result, 2), 1e-3f);
        Assert.AreEqual(144f, X(result, 4), 1e-3f);
        Assert.AreEqual(72f, X(Break("a\tb", new LayoutParagraphStyle { MarginLeftPt = 30 }, 300), 2), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void DefaultStopsStartAfterTheLastExplicitStop()
    {
        var style = new LayoutParagraphStyle { TabStops = [new LayoutTabStop(150, LayoutTabAlignment.Left)] };

        BrokenParagraph result = Break("\ta\tb", style, 300);

        Assert.AreEqual(150f, X(result, 1), 1e-3f);
        Assert.AreEqual(216f, X(result, 3), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    [DataRow(LayoutTabAlignment.Left, 200f)]
    [DataRow(LayoutTabAlignment.Right, 180f)]
    [DataRow(LayoutTabAlignment.Center, 190f)]
    [DataRow(LayoutTabAlignment.Decimal, 190f)]
    public void EachAlignmentPlacesTheFollowingText(LayoutTabAlignment alignment, float expected)
    {
        // "12.5" is 17 pt wide, of which 10 pt stand before the point; "abcd" is 20 pt wide.
        string text = alignment == LayoutTabAlignment.Decimal ? "a\t12.5" : "a\tabcd";

        BrokenParagraph result = Break(text, Stop(200, alignment), 300);

        Assert.AreEqual(expected, X(result, 2), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    [DataRow("en-US", "a\t1,234.5", 178f)]
    [DataRow("de-DE", "a\t1.234,5", 178f)]
    [DataRow("de-CH", "a\t1,234.5", 178f)]
    [DataRow("en-US", "a\t125", 185f)]
    public void DecimalStopAlignsTheSeparatorOfTheLanguage(string language, string text, float expected)
    {
        BrokenParagraph result = Break(text, Stop(200, LayoutTabAlignment.Decimal), 300, language);

        Assert.AreEqual(expected, X(result, 2), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-198")]
    public void HangingIndentIsAStop_AndTheDefaultStopsStartAfterIt()
    {
        var style = new LayoutParagraphStyle { MarginLeftPt = 100, IndentPt = -80, TabStops = [new LayoutTabStop(60, LayoutTabAlignment.Left)] };

        BrokenParagraph result = Break("a\tb\tc", style, 300);

        Assert.AreEqual(20f, X(result, 0), 1e-3f);
        Assert.AreEqual(60f, X(result, 2), 1e-3f);
        Assert.AreEqual(100f, X(result, 4), 1e-3f);
        Assert.AreEqual(72f, X(Break("a\tb\tc", style, 300, options: new TextLayoutOptions { Rules = TextLayoutRules.Specification }), 4), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-198")]
    public void FirstLineAndRightIndents_AndAStartBelowZeroIsZero()
    {
        var first = new LayoutParagraphStyle { MarginLeftPt = 20, IndentPt = 30, MarginRightPt = 15 };
        LineAreas areas = Indents.Create(first, 200);
        Assert.AreEqual(50f, areas.First.StartPt);
        Assert.AreEqual(20f, areas.Following.StartPt);
        Assert.AreEqual(185f, areas.First.EndPt);
        Assert.AreEqual(185f, areas.Following.EndPt);

        Assert.AreEqual(0f, Indents.Create(new LayoutParagraphStyle { MarginLeftPt = 10, IndentPt = -40 }, 200).First.StartPt);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void RightToLeft_StopsAreFromTheStartEdge_AndLeftAndRightChangePlaces()
    {
        // Positions are from the right edge: the text of a "left" stop ends at it, that of a "right" stop starts at it.
        LayoutParagraphStyle left = Stop(100, LayoutTabAlignment.Left) with { RightToLeft = true };
        LayoutParagraphStyle right = Stop(100, LayoutTabAlignment.Right) with { RightToLeft = true };
        const string text = "\u05D0\t\u05D1\u05D1";

        Assert.AreEqual(90f, X(Break(text, left, 300), 2), 1e-3f);
        Assert.AreEqual(100f, X(Break(text, right, 300), 2), 1e-3f);
        Assert.AreEqual(100f, X(Break(text, left, 300, options: new TextLayoutOptions { Rules = TextLayoutRules.Specification }), 2), 1e-3f);
        Assert.AreEqual(72f, X(Break(text, new LayoutParagraphStyle { RightToLeft = true }, 300), 2), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    [DataRow(LayoutTabAlignment.Right)]
    [DataRow(LayoutTabAlignment.Center)]
    [DataRow(LayoutTabAlignment.Decimal)]
    public void AStopBeyondTheLineThatIsNotLeftEndsItsTextAtTheEnd(LayoutTabAlignment alignment)
    {
        BrokenParagraph result = Break("ab\tcd", Stop(250, alignment), 200);

        Assert.HasCount(1, result.Lines);
        Assert.AreEqual(190f, X(result, 3), 1e-3f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void ALeftStopBeyondTheLineBreaksBeforeTheTabsText()
    {
        BrokenParagraph result = Break("ab\tcd", Stop(300, LayoutTabAlignment.Left), 200);

        Assert.IsGreaterThan(1, result.Lines.Count);
        Assert.AreEqual("cd", result.Paragraph.Text[result.Lines[^1].Start..result.Lines[^1].End]);
    }

    private static LayoutParagraphStyle Stop(float position, LayoutTabAlignment alignment)
    {
        return new LayoutParagraphStyle { TabStops = [new LayoutTabStop(position, alignment)] };
    }

    private static BrokenParagraph Break(string text, LayoutParagraphStyle style, float width, string language = "en-US", TextLayoutOptions? options = null)
    {
        options ??= TextLayoutOptions.Default;
        using FontProvider provider = Provider(s_font);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(style, (text, Style("Latin", language: language))));
        var shaper = new ParagraphShaper(provider);
        LineAreas areas = Indents.Create(style, width, null, options.Rules);
        var settings = new LineBreakSettings(areas, Wrap: true, HangingPunctuation: false, options.LineBreakBehavior, new TabLayout(paragraph, areas, wrap: true, options.Rules));
        return new LineBreaker(shaper).Break(shaper.Shape(paragraph), LineBreakOpportunities.Create(paragraph, null, options.LineBreakBehavior), settings);
    }

    // Where the character starts on the first line, from the start edge.
    private static float X(BrokenParagraph result, int index)
    {
        BrokenLine line = result.Lines[0];
        float x = line.Area.StartPt;
        for (int i = line.FirstCluster; i < line.EndCluster && result.Clusters[i].Start < index; i++)
        {
            x += result.Clusters[i].AdvancePt + line.Tabs.Where(t => t.ClusterIndex == i).Sum(static t => t.AdvancePt);
        }

        return x;
    }
}
