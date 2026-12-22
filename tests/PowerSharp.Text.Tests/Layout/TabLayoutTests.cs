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

    private static readonly TextLayoutOptions s_specification = new() { Compatibility = LayoutCompatibility.PowerPoint with { Rules = TextLayoutRules.Specification } };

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
        Assert.AreEqual(72f, X(Break("a\tb\tc", style, 300, options: s_specification), 4), 1e-3f);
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
        Assert.AreEqual(100f, X(Break(text, left, 300, options: s_specification), 2), 1e-3f);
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

        // Measured: the text, the tab and the text after it stand on three lines.
        Assert.AreEqual("ab|\t|cd", string.Join('|', result.Lines.Select(line => result.Paragraph.Text[line.Start..line.End])));
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    [DataRow(LayoutTabAlignment.Center, "a\tabcdefgh")]
    [DataRow(LayoutTabAlignment.Decimal, "a\t1.2345678")]
    public void TextOfAStopInsideTheLineThatWouldPassTheEnd_MovesBackAndEndsThere(LayoutTabAlignment alignment, string text)
    {
        // The stop is 10 pt before the end; the text is 40 pt or 42 pt wide.
        BrokenParagraph result = Break(text, Stop(190, alignment), 200);
        BrokenParagraph specification = Break(text, Stop(190, alignment), 200, options: s_specification);

        Assert.HasCount(1, result.Lines);
        Assert.AreEqual(200f, result.Lines[0].WidthPt, 1e-3f);
        Assert.IsGreaterThan(1, specification.Lines.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void TextOfACenteredStopThatDoesNotFitBehindTheTab_Wraps()
    {
        // 5 pt before the tab and 50 pt after it on a line of 50 pt.
        Assert.IsGreaterThan(1, Break("a\tabcdefghab", Stop(40, LayoutTabAlignment.Center), 50).Lines.Count);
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
        LineAreas areas = Indents.Create(style, width, null, options.Compatibility.Rules);
        var settings = new LineBreakSettings(areas, Wrap: true, HangingPunctuation: false, options.Compatibility.LineBreakBehavior, new TabLayout(paragraph, areas, wrap: true, options.Compatibility.Rules));
        return new LineBreaker(shaper).Break(shaper.Shape(paragraph), LineBreakOpportunities.Create(paragraph, null, options.Compatibility.LineBreakBehavior), settings);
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
