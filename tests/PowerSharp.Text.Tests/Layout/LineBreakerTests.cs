// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Fonts.OpenType;
using PowerSharp.Text.Unicode;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// Line breaking and character spacing (T12.05.03, FR-LYT-150, FR-LYT-193 to FR-LYT-195, chapter 12 sections 6.9 and 6.11). At 10 pt a letter of
/// the test font is 5 pt wide, a space 2.5 pt and an ideograph 10 pt, so the lines are worked out by hand. The pairs of the PowerPoint
/// behaviour were measured in PowerPoint 16.0 build 20625 (Windows, Office Home and Business 2019) with a text box as wide as the text
/// before the candidate, in Arial and Yu Gothic at 20 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class LineBreakerTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-/?!.,:()|\u2013\u2014\u2026\u00A0";
    private const string Ideographs = "\u6F22\u5B57\u4EEE\u540D\u6587\u3002\u3001\u300C\u300D\u3041\u30FC\u3000";
    private const string Han = "\u6F22";

    private static readonly byte[] s_font = Font("Latin", null, (Letters, 500), (" ", 250), ("\u05D0\u05D1\u05D2", 500));
    private static readonly byte[] s_wide = Font("Wide", null, (Ideographs, 1000));

    // ------------------------------------------------------------------ first fit

    [TestMethod]
    [Requirement("FR-LYT-194")]
    [DataRow(32.5f, "aaa bbb |ccc")]
    [DataRow(32.4f, "aaa |bbb |ccc")]
    [DataRow(50f, "aaa bbb ccc")]
    [DataRow(15f, "aaa |bbb |ccc")]
    public void Latin_FillsEachLineUpToTheLastSpaceThatFits(float width, string expected)
    {
        BrokenParagraph result = Break("aaa bbb ccc", width);

        Assert.AreEqual(expected, Lines(result));
    }

    [TestMethod]
    [Requirement("FR-TBL-140")]
    [DataRow(true, "a|a|a |b|b|b|b")]
    [DataRow(false, "aaa |bbbb")]
    public void WithoutBreakWords_AWordStaysWholeAndIsWiderThanItsLine(bool breakWords, string expected)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("aaa bbbb", Style("Latin", "Wide"))));
        LineBreakSettings settings = LineBreakSettings.Create(paragraph.Source.Style, 6, true, TextLayoutOptions.Default, null) with { BreakWords = breakWords };

        BrokenParagraph result = new LineBreaker(new ParagraphShaper(provider)).Break(
            new ParagraphShaper(provider).Shape(paragraph),
            LineBreakOpportunities.Create(paragraph, null, LineBreakBehavior.PowerPoint),
            settings);

        Assert.AreEqual(expected, Lines(result));
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void WhiteSpaceAtTheEndHangs_AndIsNotInTheWidth()
    {
        BrokenParagraph result = Break("aaa     bbb    ", 16);

        Assert.AreEqual("aaa     |bbb    ", Lines(result));
        Assert.AreEqual(15f, result.Lines[0].WidthPt, 1e-4f);
        Assert.AreEqual(3, result.Lines[0].ContentEnd);
        Assert.AreEqual(8, result.Lines[0].End);
        Assert.AreEqual(LineEndReason.Opportunity, result.Lines[0].Reason);
        Assert.AreEqual(LineEndReason.ParagraphEnd, result.Lines[1].Reason);
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void NoBreakSpaceDoesNotHang()
    {
        Assert.AreEqual("aa|a\u00A0", Lines(Break("aaa\u00A0", 14)));
        Assert.AreEqual("aaa|\u00A0", Lines(Break("aaa\u00A0", 16)));
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void LeadingSpacesStayOnTheirLine_WhenTheWordNeedsAnother()
    {
        // Measured: "   bbbbbb" in a narrow box gives the spaces, then the divided word.
        Assert.AreEqual("   |bbb|bbb", Lines(Break("   bbbbbb", 17)));
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void NoWrap_BreaksOnlyAtLineBreaks()
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle style = Style("Latin");

        BrokenParagraph result = Break(provider, Paragraph(null, ("aaa bbb ccc", style), ("\v", style), ("ddd eee", style)), 10, wrap: false);

        Assert.AreEqual("aaa bbb ccc\u2028|ddd eee", Lines(result));
        Assert.AreEqual(LineEndReason.LineBreak, result.Lines[0].Reason);
        Assert.AreEqual(50f, result.Lines[0].WidthPt, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void Indents_NarrowTheirLines_AndANegativeStartIsTheEdge()
    {
        // 60 - 20 - 10 = 30 pt for the first line, 60 - 10 - 10 = 40 pt for the others.
        Assert.AreEqual("aaa |bbb ccc |ddd", Lines(Break("aaa bbb ccc ddd", 60, new LayoutParagraphStyle { MarginLeftPt = 10, IndentPt = 10, MarginRightPt = 10 })));
        Assert.AreEqual("aaa bbb |ccc", Lines(Break("aaa bbb ccc", 35, new LayoutParagraphStyle { IndentPt = -40 })));
        Assert.AreEqual(new LineArea(0, 35), LineAreas.Create(new LayoutParagraphStyle { IndentPt = -40 }, 35).First);
        Assert.AreEqual(new LineArea(30, 95), LineAreas.Create(new LayoutParagraphStyle { MarginLeftPt = 30, IndentPt = -30, MarginRightPt = 5 }, 100).Following);
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void LineBreakAtTheEnd_IsFollowedByAnEmptyLine_AndAnEmptyParagraphHasOneLine()
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle style = Style("Latin");

        BrokenParagraph result = Break(provider, Paragraph(null, ("aaa", style), ("\v", style)), 100);

        Assert.AreEqual("aaa\u2028|", Lines(result));
        Assert.AreEqual(4, result.Lines[1].Start);
        Assert.AreEqual(0f, result.Lines[1].WidthPt);
        Assert.HasCount(1, Break(string.Empty, 100).Lines);
        Assert.AreEqual(LineEndReason.ParagraphEnd, Break(string.Empty, 100).Lines[0].Reason);
    }

    // ------------------------------------------------------------------ words wider than the line

    [TestMethod]
    [Requirement("FR-LYT-195")]
    public void LongWord_StartsOnItsOwnLine_AndIsDivided_ReportedOncePerBody()
    {
        using FontProvider provider = Provider(s_font);
        var sink = new CollectingDiagnosticsSink();
        var breaker = new LineBreaker(new ParagraphShaper(provider), new DiagnosticsReporter(sink));
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("ab wwwwwwww cd", Style("Latin"))));

        BrokenParagraph result = Break(provider, breaker, paragraph, 15);
        _ = Break(provider, breaker, paragraph, 15);

        Assert.AreEqual("ab |www|www|ww |cd", Lines(result));
        Assert.AreEqual("Opportunity,Emergency,Emergency,Opportunity,ParagraphEnd", string.Join(',', result.Lines.Select(static l => l.Reason)));
        Assert.HasCount(1, sink.Diagnostics.Where(static d => d.Code.Value == "PS1213"));
    }

    [TestMethod]
    [Requirement("FR-LYT-195")]
    [DataRow(3f)]
    [DataRow(-20f)]
    public void AreaNarrowerThanALetter_HoldsOneClusterPerLine(float width)
    {
        Assert.AreEqual("a|a |b", Lines(Break("aa b", width)));
        Assert.AreEqual("a\u0301|a\u0301", Lines(Break("a\u0301a\u0301", width)));
    }

    // ------------------------------------------------------------------ opportunities

    [TestMethod]
    [Requirement("FR-LYT-107")]
    [DataRow("ab-", "cd", true)]
    [DataRow("10-", "20", true)]
    [DataRow("a -", "55", true)]
    [DataRow("ab-", ")c", true)]
    [DataRow("ab\u2013", "cd", true)]
    [DataRow("ab\u2014", "cd", true)]
    [DataRow("ab\u2003", "cd", true)]
    [DataRow("ab", "\tcd", true)]
    [DataRow("ab\t", "cd", false)]
    [DataRow("ab/", "cd", false)]
    [DataRow("ab?", "cd", false)]
    [DataRow("ab!", "cd", false)]
    [DataRow("ab|", "cd", false)]
    [DataRow("ab\u2026", "cd", false)]
    [DataRow("ab\u200B", "cd", false)]
    [DataRow("ab\u2009", "cd", false)]
    [DataRow("ab\u2010", "cd", false)]
    [DataRow("ab", "\u2014cd", false)]
    [DataRow("ab ", ")c", false)]
    [DataRow("\uAC00", "\uAC00", false)]
    [DataRow("a\uAC00", "\u6F22", false)]
    [DataRow("\u6F22", "\u6F22", true)]
    [DataRow("ab", "\u6F22", true)]
    [DataRow("\u6F22", "ab", true)]
    [DataRow("\u6F22", "\u3002", false)]
    [DataRow("\u6F22", "\u3041", false)]
    [DataRow("\u6F22", "\u30FC", false)]
    [DataRow("\u6F22", "\u30FB", false)]
    [DataRow("\u6F22", "%", false)]
    [DataRow("\u6F22", "\u2026", true)]
    [DataRow("\u6F22", "\u301C", true)]
    [DataRow("\u6F22", "/", true)]
    [DataRow("\u300C", "\u6F22", false)]
    [DataRow("\u6F22$", "\u6F22", false)]
    [DataRow("\u6F22\u00A0", "\u6F22", false)]
    [DataRow("a\u2460", "b", true)]
    [DataRow("\U0001F600", "\U0001F600", false)]
    [DataRow("\U0001F600", "\u6F22", true)]
    public void PowerPoint_BreaksBetweenThePairsThatWereMeasured(string before, string after, bool expected)
    {
        LineBreakOpportunities result = Opportunities(before + after, new LayoutParagraphStyle(), LineBreakBehavior.PowerPoint);

        Assert.AreEqual(expected ? LineBreakOpportunity.Allowed : LineBreakOpportunity.None, result[before.Length]);
    }

    [TestMethod]
    [Requirement("FR-LYT-107")]
    public void PowerPoint_EaLnBrkOffDropsTheEdgeRules_AndLatinLnBrkDividesWords()
    {
        var noRules = new LayoutParagraphStyle { EastAsianLineBreak = false };
        var words = new LayoutParagraphStyle { LatinLineBreak = true };

        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("\u6F22\u6F22", noRules, LineBreakBehavior.PowerPoint)[1]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("\u6F22\u3002", noRules, LineBreakBehavior.PowerPoint)[1]);
        Assert.AreEqual(LineBreakOpportunity.None, Opportunities("ab", noRules, LineBreakBehavior.PowerPoint)[1]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("ab", words, LineBreakBehavior.PowerPoint)[1]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("\uAC00\uAC00", words, LineBreakBehavior.PowerPoint)[1]);
        Assert.AreEqual(LineBreakOpportunity.None, Opportunities("\u6F22\u3002", words, LineBreakBehavior.PowerPoint)[1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-107")]
    public void Unicode_BreaksWhereUax14Does()
    {
        var style = new LayoutParagraphStyle();

        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("ab/cd", style, LineBreakBehavior.Unicode)[3]);
        Assert.AreEqual(LineBreakOpportunity.None, Opportunities("10-20", style, LineBreakBehavior.Unicode)[3]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, Opportunities("ab\tcd", style, LineBreakBehavior.Unicode)[3]);
        Assert.AreEqual(LineBreakOpportunity.None, Opportunities("\u6F22\u6F22", style with { EastAsianLineBreak = false }, LineBreakBehavior.Unicode)[1]);
    }

    [TestMethod]
    [Requirement("FR-LYT-107")]
    [DataRow(false)]
    [DataRow(true)]
    public void KinsokuSet_AppliesToTheTextInItsLanguageOnly(bool unicode)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        var set = new KinsokuSet("ja-JP", "\u5B57", string.Empty);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("\u6F22\u5B57", Style("Latin", "Wide", language: "ja-JP")), ("\u6F22\u5B57", Style("Latin", "Wide", language: "zh-CN"))));

        var result = LineBreakOpportunities.Create(paragraph, set, unicode ? LineBreakBehavior.Unicode : LineBreakBehavior.PowerPoint);

        Assert.AreEqual(LineBreakOpportunity.None, result[1]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, result[2]);
        Assert.AreEqual(LineBreakOpportunity.Allowed, result[3]);
    }

    // ------------------------------------------------------------------ East Asian text

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void Ideographs_BreakAnywhere_ButNoLineStartsWithAFullStop()
    {
        var style = new LayoutParagraphStyle { HangingPunctuation = false };

        Assert.AreEqual("\u6F22\u5B57\u4EEE|\u540D\u6587", Lines(Break("\u6F22\u5B57\u4EEE\u540D\u6587", 35)));
        Assert.AreEqual("\u6F22\u5B57|\u4EEE\u3002\u540D", Lines(Break("\u6F22\u5B57\u4EEE\u3002\u540D", 35, style)));
    }

    [TestMethod]
    [Requirement("FR-LYT-212")]
    public void HangingPunctuation_OneMarkHangsAfterAnIdeograph_AndNoneAfterALetter()
    {
        BrokenParagraph result = Break("\u6F22\u5B57\u4EEE\u3002\u540D", 32);

        Assert.AreEqual("\u6F22\u5B57\u4EEE\u3002|\u540D", Lines(result));
        Assert.AreEqual(8f, result.Lines[0].OverhangPt, 1e-4f);
        Assert.AreEqual(40f, result.Lines[0].WidthPt, 1e-4f);
        Assert.AreEqual("\u6F22\u5B57|\u4EEE\u3002\u3002", Lines(Break("\u6F22\u5B57\u4EEE\u3002\u3002", 32)));
        Assert.AreEqual("\u6F22\u5B57|\u4EEE\u300D", Lines(Break("\u6F22\u5B57\u4EEE\u300D", 32)));
        Assert.AreEqual("aaa |bbb.", Lines(Break("aaa bbb.", 33)));
        Assert.AreEqual("aaa bbb.", Lines(Break("aaa bbb.", 33, language: "ja-JP")));
        Assert.AreEqual("aaa bbb.", Lines(Break("aaa bbb.", 33, options: new TextLayoutOptions { Compatibility = LayoutCompatibility.PowerPoint with { LineBreakBehavior = LineBreakBehavior.Unicode } })));
    }

    // ------------------------------------------------------------------ character spacing

    [TestMethod]
    [Requirement("FR-LYT-193")]
    public void Spacing_FollowsTheLastClusterToo_ButNotHangingSpaces()
    {
        // Seven clusters of 5, 5, 5, 2.5, 5, 5, 5 pt with 2 pt after each: 46.5 pt; the last space is not in it.
        BrokenParagraph result = Break("aaa bbb ", 46.5f, spacing: 2);

        Assert.AreEqual("aaa bbb ", Lines(result));
        Assert.AreEqual(46.5f, result.Lines[0].WidthPt, 1e-4f);
        Assert.AreEqual("aaa |bbb ", Lines(Break("aaa bbb ", 46.4f, spacing: 2)));
        Assert.AreEqual(25.5f, Break("aaa bbb ", 100, spacing: -1).Lines[0].WidthPt, 1e-4f);
        Assert.AreEqual(2f, result.Clusters[6].SpacingPt);
    }

    [TestMethod]
    [Requirement("FR-LYT-193")]
    public void Spacing_StaysWithTheAutofit_AndSkipsInvisibleCharacters()
    {
        using FontProvider provider = Provider(s_font);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("a\u00ADa", Style("Latin") with { SpacingPt = 2 })));

        ShapedParagraph shaped = new ParagraphShaper(provider).Shape(paragraph, 0.5f);

        Assert.AreEqual("4.5,0,4.5", string.Join(',', shaped.Clusters.Select(static c => c.AdvancePt.ToString(CultureInfo.InvariantCulture))));
    }

    [TestMethod]
    [Requirement("FR-LYT-295")]
    public void SyntheticBold_WidensTheClusters()
    {
        using FontProvider provider = Provider(s_font);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("aaa", Style("Latin") with { Bold = true })));

        // Each letter grows by 1/24 of the size.
        Assert.AreEqual(15f + (30f / 24f), Break(provider, new LineBreaker(new ParagraphShaper(provider)), paragraph, 100).Lines[0].WidthPt, 1e-4f);
    }

    // ------------------------------------------------------------------ soft hyphen, tabs, objects

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void SoftHyphen_ShowsAHyphenThatHasToFit()
    {
        BrokenParagraph result = Break("aa aaa\u00ADbbb", 32.5f);

        Assert.AreEqual("aa aaa\u00AD|bbb", Lines(result));
        Assert.AreEqual(5f, result.Lines[0].Hyphen!.AdvancePt, 1e-4f);
        Assert.AreEqual(32.5f, result.Lines[0].WidthPt, 1e-4f);
        Assert.AreEqual("aa |aaa\u00ADbbb", Lines(Break("aa aaa\u00ADbbb", 32f)));
        Assert.IsNull(Break("aa aaa\u00ADbbb", 100).Lines[0].Hyphen);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    public void Tab_MovesToTheNextLineWithItsText()
    {
        // The stop is at 72 pt. Measured: "tab" and a tab with four letters in a box that has room for one letter after the stop.
        Assert.AreEqual("aaa|\tb|bbb", Lines(Break("aaa\tbbbb", 80)));
        Assert.AreEqual("aaa|\t|bbbb", Lines(Break("aaa\tbbbb", 60)));
        Assert.AreEqual("aaa\tbbbb", Lines(Break("aaa\tbbbb", 92)));
        Assert.AreEqual(57f, Break("aaa\tbbbb", 92).Lines[0].Tabs.Single().AdvancePt, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-197")]
    [DataRow(LayoutTabAlignment.Left, 40f, 75f)]
    [DataRow(LayoutTabAlignment.Right, 15f, 50f)]
    [DataRow(LayoutTabAlignment.Center, 27.5f, 62.5f)]
    [DataRow(LayoutTabAlignment.Decimal, 30f, 65f)]
    public void TabStops_AlignTheTextAfterTheTab(LayoutTabAlignment alignment, float advance, float width)
    {
        using FontProvider provider = Provider(s_font);
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("aa\t12.34", Style("Latin"))));
        var tabs = new OneStop(50, alignment);

        BrokenLine line = Break(provider, new LineBreaker(new ParagraphShaper(provider)), paragraph, 200, tabs: tabs).Lines.Single();

        // The tab starts at 10 pt, the text after it is 25 pt wide and 10 pt of it are before the separator.
        Assert.AreEqual(advance, line.Tabs.Single().AdvancePt, 1e-4f);
        Assert.AreEqual(width, line.WidthPt, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void ObjectWiderThanTheLine_StandsAlone_WithoutADiagnostic()
    {
        using FontProvider provider = Provider(s_font);
        var sink = new CollectingDiagnosticsSink();
        LayoutRunStyle style = Style("Latin");
        var paragraph = new LayoutParagraph(
            new LayoutParagraphStyle(),
            [new LayoutInline.Text("aa ", style, 0, 3), new LayoutInline.Object(new InlineObjectMetrics(80, 10, 2), 1, style, 3), new LayoutInline.Text(" bb", style, 4, 3)],
            style,
            null,
            0);

        BrokenParagraph result = Break(provider, new LineBreaker(new ParagraphShaper(provider), new DiagnosticsReporter(sink)), Itemizer(provider).Itemize(paragraph), 40);

        Assert.AreEqual("aa |\uFFFC |bb", Lines(result));
        Assert.IsEmpty(sink.Diagnostics);
    }

    // ------------------------------------------------------------------ glyphs across breaks

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void BreakBetweenKernedGlyphs_ShapesBothSidesAgain()
    {
        // The hyphen is 3 pt narrower before a b. Without the b it is 5 pt wide again.
        using FontProvider provider = Provider(Font("Kern", [("GPOS", PairKerning(2, 3, -300))], ("a-b", 500), (" ", 250)));
        LayoutRunStyle style = Style("Kern", language: "tr-TR") with { KerningMinSizePt = 1 };
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(Paragraph(null, ("aa a-bb", style)));
        var breaker = new LineBreaker(new ParagraphShaper(provider));
        Assert.AreEqual(2f, new ParagraphShaper(provider).Shape(paragraph).Clusters[4].AdvancePt, 1e-4f);

        BrokenParagraph fits = Break(provider, breaker, paragraph, 22.5f);
        BrokenParagraph tooWide = Break(provider, breaker, paragraph, 21f);

        Assert.AreEqual("aa a-|bb", Lines(fits));
        Assert.AreEqual(22.5f, fits.Lines[0].WidthPt, 1e-4f);
        Assert.IsGreaterThan(1, fits.Pieces.Count);
        Assert.AreEqual("aa |a-bb", Lines(tooWide), "With its full width the hyphen does not fit.");
        Assert.AreEqual(17f, tooWide.Lines[1].WidthPt, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void SafeBreaks_KeepTheShapedItem_AndTheRangesCoverItsGlyphsOnce()
    {
        BrokenParagraph result = Break("aaa bbb ccc", 15);

        Assert.HasCount(1, result.Pieces);
        Assert.AreEqual("0+3|4+3|8+3", string.Join('|', result.Lines.SelectMany(result.GetGlyphRanges).Select(static r => $"{r.GlyphStart}+{r.GlyphCount}")));
    }

    [TestMethod]
    [Requirement("FR-LYT-150")]
    public void RightToLeftText_BreaksInLogicalOrder_WithVisualGlyphRanges()
    {
        BrokenParagraph result = Break("\u05D0\u05D1 \u05D2\u05D0", 10, new LayoutParagraphStyle { RightToLeft = true });

        // The glyphs of the item run from the last character to the first one.
        Assert.AreEqual("\u05D0\u05D1 |\u05D2\u05D0", Lines(result));
        Assert.AreEqual("3+2|0+2", string.Join('|', result.Lines.SelectMany(result.GetGlyphRanges).Select(static r => $"{r.GlyphStart}+{r.GlyphCount}")));
    }

    [TestMethod]
    [Requirement("FR-LYT-194")]
    public void AnyText_IsPartitionedIntoLinesThatFit()
    {
        const string Alphabet = "ab -\t\u00AD\u200B\u0301\u05D0\u6F22\u3002\u3000\u00A0\u2028\uD83D\uDE00\uAC00\u0E01\uFFFC\n";
        using FontProvider provider = Provider(s_font, s_wide);
        var random = new Random(12);
        for (int round = 0; round < 400; round++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(40)).Select(_ => Alphabet[random.Next(Alphabet.Length)]));
            float width = random.Next(60);
            var options = new TextLayoutOptions { Compatibility = LayoutCompatibility.PowerPoint with { LineBreakBehavior = round % 2 == 0 ? LineBreakBehavior.PowerPoint : LineBreakBehavior.Unicode } };
            var style = new LayoutParagraphStyle { RightToLeft = round % 3 == 0, LatinLineBreak = round % 5 == 0, HangingPunctuation = false };

            BrokenParagraph result = Break(provider, Paragraph(style, (text, Style("Latin", "Wide") with { SpacingPt = round % 4 })), width, options: options);

            Assert.AreEqual(text, string.Concat(result.Lines.Select(l => text[l.Start..l.End])));
            Assert.AreEqual(text, string.Concat(result.Clusters.Select(c => text.Substring(c.Start, c.Length))));
            foreach (BrokenLine line in result.Lines)
            {
                Assert.IsTrue(line.WidthPt <= width + LineBreaker.WidthTolerance || line.ContentEndCluster - line.FirstCluster == 1, $"round {round}: {line.WidthPt} of {width}");
            }
        }
    }

    private static BrokenParagraph Break(string text, float width, LayoutParagraphStyle? style = null, float spacing = 0, string language = "en-US", TextLayoutOptions? options = null)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        LayoutRunStyle run = Style("Latin", "Wide", language: language) with { SpacingPt = spacing };
        return Break(provider, Paragraph(style, (text, run)), width, options: options);
    }

    private static BrokenParagraph Break(IFontProvider provider, LayoutParagraph paragraph, float width, bool wrap = true, TextLayoutOptions? options = null)
    {
        return Break(provider, new LineBreaker(new ParagraphShaper(provider)), Itemizer(provider).Itemize(paragraph), width, wrap, options);
    }

    private static BrokenParagraph Break(IFontProvider provider, LineBreaker breaker, ItemizedParagraph paragraph, float width, bool wrap = true, TextLayoutOptions? options = null, ILineTabs? tabs = null)
    {
        options ??= TextLayoutOptions.Default;
        var opportunities = LineBreakOpportunities.Create(paragraph, null, options.Compatibility.LineBreakBehavior);
        return breaker.Break(new ParagraphShaper(provider).Shape(paragraph), opportunities, LineBreakSettings.Create(paragraph.Source.Style, width, wrap, options, tabs));
    }

    private static LineBreakOpportunities Opportunities(string text, LayoutParagraphStyle style, LineBreakBehavior behavior)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        return LineBreakOpportunities.Create(Itemizer(provider).Itemize(Paragraph(style, (text, Style("Latin", "Wide")))), null, behavior);
    }

    private static string Lines(BrokenParagraph paragraph)
    {
        return string.Join('|', paragraph.Lines.Select(l => paragraph.Paragraph.Text[l.Start..l.End]));
    }

    /// <summary>A GPOS table whose <c>kern</c> feature changes the advance of one glyph before another.</summary>
    internal static byte[] PairKerning(int left, int right, int adjustment)
    {
        return LayoutTestData.LayoutTable(
            [("kern", [0])],
            [
                LayoutTestData.Lookup(2, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(1);
                    int coverage = w.Offset16();
                    w.U16(4, 0, 1);
                    int pairSet = w.Offset16();
                    w.Here16(coverage, subtable);
                    w.Coverage1(left);
                    w.Here16(pairSet, subtable);
                    w.U16(1, right, adjustment & 0xFFFF);
                }),
            ]);
    }

    private sealed class OneStop(float position, LayoutTabAlignment alignment) : ILineTabs
    {
        public LineTabStop FindNext(float penPt, int textIndex)
        {
            return new LineTabStop(position, alignment);
        }
    }
}
