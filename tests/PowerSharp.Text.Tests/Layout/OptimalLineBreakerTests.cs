// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

#pragma warning disable PSEXP002 // The tests of the experimental option.

/// <summary>
/// Total-fit line breaking (T12.27.01, FR-LYT-196). At 10 pt a letter of the test font is 5 pt wide and a space 2.5 pt, so that the lines are worked out by hand; for
/// short texts every way to break them is tried and compared.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-196")]
public sealed class OptimalLineBreakerTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-/?!.,:()|\u2013\u2014\u2026\u00A0";

    // 2 em of the 10 pt text: the slack of a ragged line that has a badness of 100.
    private const double Stretch = 20;

    private static readonly TextLayoutOptions s_optimal = new() { LineBreaking = LineBreakingMode.Optimal };
    private static readonly LayoutParagraphStyle s_justified = new() { Alignment = LayoutAlignment.Justify };
    private static readonly byte[] s_font = Font("Latin", null, (Letters, 500), (" ", 250), ("\u05D0\u05D1\u05D2", 500));
    private static readonly byte[] s_wide = Font("Wide", null, ("\u6F22\u5B57\u4EEE\u540D\u6587\u3002\u3001\u3000", 1000));

    private static readonly string[] s_texts =
    [
        "Revenue grew in every region this quarter, and the outlook for next year is stable.",
        "The new platform reduces the time to onboard a customer from eleven days to less than two, without additional staff.",
        "We will consolidate four data centers into two, which lowers operating costs and removes a long-standing risk.",
        "Customers asked for three things: faster answers, fewer forms, and a single place to see everything they have ordered.",
        "Extraordinarily long words, internationalization for instance, make the ends of greedy lines uneven.",
        "a bb ccc dddd eeeee ffffff ggggggg hhhhhhhh iiiiiii jjjjjj kkkkk llll mmm nn o",
    ];

    public TestContext TestContext { get; set; } = null!;

    [TestMethod]
    public void TheDefault_IsGreedy()
    {
        Assert.AreEqual(LineBreakingMode.Greedy, TextLayoutOptions.Default.LineBreaking);
        Assert.AreEqual("aaa bb |cc |ddddd", Lines(Break("aaa bb cc ddddd", 27.5f, TextLayoutOptions.Default)));
    }

    /// <summary>Greedy: 0 and 17.5 pt are left free. Moving "bb" down leaves 12.5 and 5 pt.</summary>
    [TestMethod]
    public void AWordMovesDown_WhenThatMakesTheLinesMoreEven()
    {
        Assert.AreEqual("aaa |bb cc |ddddd", Lines(Break("aaa bb cc ddddd", 27.5f, s_optimal)));
    }

    [TestMethod]
    public void Demerits_AreThoseOfThePaper()
    {
        Assert.AreEqual(1, OptimalLineBreaker.GetDemerits(0, 20));
        Assert.AreEqual(1, OptimalLineBreaker.GetDemerits(-0.005, 20));
        Assert.AreEqual(101 * 101, OptimalLineBreaker.GetDemerits(20, 20));
        Assert.AreEqual(13.5 * 13.5, OptimalLineBreaker.GetDemerits(10, 20));
        Assert.AreEqual(51 * 51, OptimalLineBreaker.GetDemerits(0, 20, OptimalLineBreaker.HyphenPenalty));
    }

    /// <summary>The fixture set of the task: over every text and width no paragraph gets more lines or more demerits, and the sum of the squares of the free widths falls.</summary>
    [TestMethod]
    public void Raggedness_IsLessThanWithGreedyLines()
    {
        double greedyRaggedness = 0;
        double optimalRaggedness = 0;
        int changed = 0;
        foreach (string text in s_texts)
        {
            for (float width = 90; width <= 330; width += 12)
            {
                BrokenParagraph greedy = Break(text, width, TextLayoutOptions.Default);
                BrokenParagraph optimal = Break(text, width, s_optimal);

                string message = $"{width}: {Lines(greedy)} / {Lines(optimal)}";
                Assert.HasCount(greedy.Lines.Count, optimal.Lines, message);
                Assert.IsLessThanOrEqualTo(Demerits(greedy, width), Demerits(optimal, width), message);
                greedyRaggedness += Raggedness(greedy, width);
                optimalRaggedness += Raggedness(optimal, width);
                changed += Lines(greedy) == Lines(optimal) ? 0 : 1;
            }
        }

        TestContext.WriteLine($"{changed} paragraphs changed; {optimalRaggedness} of {greedyRaggedness} pt²");
        Assert.IsGreaterThan(0, changed);
        Assert.IsLessThan(greedyRaggedness, optimalRaggedness);
    }

    /// <summary>All ways to break short texts between their words are tried: none has fewer lines, and none with as many has less demerits.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true, DisplayName = "justified")]
    public void NoOtherWay_IsBetter(bool isJustified)
    {
        LayoutParagraphStyle? style = isJustified ? s_justified : null;
        var random = new Random(7);
        using FontProvider provider = Provider(s_font);
        for (int round = 0; round < 200; round++)
        {
            string[] words = [.. Enumerable.Range(0, random.Next(2, 11)).Select(_ => new string('a', random.Next(1, 8)))];
            float width = random.Next(35, 90);

            BrokenParagraph result = Break(provider, Paragraph(style, (string.Join(' ', words), Style("Latin"))), width, s_optimal);

            (int lines, double demerits) = (int.MaxValue, double.MaxValue);
            for (int breaks = 0; breaks < 1 << (words.Length - 1); breaks++)
            {
                if (Measure(words, breaks, width, isJustified) is { } way && (way.Lines < lines || (way.Lines == lines && way.Demerits < demerits)))
                {
                    (lines, demerits) = way;
                }
            }

            Assert.HasCount(lines, result.Lines);
            Assert.AreEqual(demerits, Demerits(result, width, isJustified), demerits * 1e-4, $"{width}: {Lines(result)}");
        }
    }

    [TestMethod]
    public void LineBreaks_StayAndEndALineWithoutDemerits()
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle style = Style("Latin");

        BrokenParagraph result = Break(provider, Paragraph(null, ("a\vaaa bb cc ddddd", style)), 27.5f, s_optimal);

        Assert.AreEqual("a\u2028|aaa |bb cc |ddddd", Lines(result).Replace('\v', '\u2028'));
        Assert.AreEqual(LineEndReason.LineBreak, result.Lines[0].Reason);
        Assert.AreEqual(LineEndReason.Opportunity, result.Lines[1].Reason);
        Assert.AreEqual(LineEndReason.ParagraphEnd, result.Lines[3].Reason);
    }

    [TestMethod]
    public void AWordWiderThanTheLine_IsDividedAsWithGreedyLines()
    {
        Assert.AreEqual("aa |bbbb|bbb |cc", Lines(Break("aa bbbbbbb cc", 20, TextLayoutOptions.Default)));
        Assert.AreEqual("aa |bbbb|bbb |cc", Lines(Break("aa bbbbbbb cc", 20, s_optimal)));
    }

    /// <summary>Two equal ways, "aa bb" or "aa" in the first line, give the longer line first. With an indent of 10 pt only the second one fits.</summary>
    [TestMethod]
    public void TheIndentOfTheFirstLine_Counts()
    {
        Assert.AreEqual("aa bb |cc |ddddd", Lines(Break("aa bb cc ddddd", 27.5f, s_optimal)));
        Assert.AreEqual("aa |bb cc |ddddd", Lines(Break("aa bb cc ddddd", 27.5f, s_optimal, new LayoutParagraphStyle { IndentPt = 10 })));
    }

    /// <summary>A soft hyphen has the penalty 50. A free width of 12.5 pt has the badness 24 and is taken instead; one of 17.5 pt has 67, so that the word is divided.</summary>
    [TestMethod]
    public void ASoftHyphen_IsAvoidedWhereTheLinesAreGoodWithoutIt()
    {
        Assert.AreEqual("aaaaa b\u00AD|cc dddd", Lines(Break("aaaaa b\u00ADcc dddd", 37.5f, TextLayoutOptions.Default)));
        Assert.AreEqual("aaaaa |b\u00ADcc dddd", Lines(Break("aaaaa b\u00ADcc dddd", 37.5f, s_optimal)));

        BrokenParagraph divided = Break("aaaaa bb\u00ADcc dddd", 42.5f, s_optimal);
        Assert.AreEqual("aaaaa bb\u00AD|cc dddd", Lines(divided));
        Assert.IsNotNull(divided.Lines[0].Hyphen);
    }

    /// <summary>In justified text the spaces between the words stretch: 5 pt in a line with one space are worse than 10 pt in a line with four.</summary>
    [TestMethod]
    public void JustifiedText_IsMeasuredByItsWordSpaces()
    {
        Assert.IsGreaterThan(OptimalLineBreaker.GetDemerits(10, GetStretch(4, true)), OptimalLineBreaker.GetDemerits(5, GetStretch(1, true)));
        foreach (string text in s_texts)
        {
            BrokenParagraph greedy = Break(text, 150, TextLayoutOptions.Default, s_justified);
            BrokenParagraph optimal = Break(text, 150, s_optimal, s_justified);

            Assert.HasCount(greedy.Lines.Count, optimal.Lines);
            Assert.IsLessThanOrEqualTo(Demerits(greedy, 150, true), Demerits(optimal, 150, true), text);
        }
    }

    [TestMethod]
    public void WithoutWrapping_NothingChanges()
    {
        Assert.AreEqual("aaa bb cc ddddd", Lines(Break("aaa bb cc ddddd", 27.5f, s_optimal, wrap: false)));
    }

    /// <summary>Whatever the text is, the lines are its parts, they fit, and there are not more of them than with greedy breaking.</summary>
    [TestMethod]
    public void AnyText_IsPartitionedIntoLinesThatFit()
    {
        const string Alphabet = "abc  -\t\u00AD\u200B\u0301\u05D0\u6F22\u3002\u3000\u00A0\u2028\uD83D\uDE00\uAC00\u0E01\uFFFC\n";
        using FontProvider provider = Provider(s_font, s_wide);
        var random = new Random(13);
        for (int round = 0; round < 600; round++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(60)).Select(_ => Alphabet[random.Next(Alphabet.Length)]));
            float width = random.Next(90);
            var greedy = new TextLayoutOptions { Compatibility = LayoutCompatibility.PowerPoint with { LineBreakBehavior = round % 2 == 0 ? LineBreakBehavior.PowerPoint : LineBreakBehavior.Unicode } };
            var style = new LayoutParagraphStyle { RightToLeft = round % 3 == 0, LatinLineBreak = round % 5 == 0, HangingPunctuation = round % 7 == 0 };
            LayoutParagraph paragraph = Paragraph(style, (text, Style("Latin", "Wide") with { SpacingPt = round % 4 }));

            BrokenParagraph expected = Break(provider, paragraph, width, greedy);
            BrokenParagraph result = Break(provider, paragraph, width, greedy with { LineBreaking = LineBreakingMode.Optimal });

            Assert.AreEqual(text, string.Concat(result.Lines.Select(l => text[l.Start..l.End])));
            Assert.IsLessThanOrEqualTo(expected.Lines.Count, result.Lines.Count, $"round {round}");
            foreach (BrokenLine line in result.Lines)
            {
                Assert.IsTrue(line.WidthPt - line.OverhangPt <= width + LineBreaker.WidthTolerance || line.ContentEndCluster - line.FirstCluster == 1, $"round {round}: {line.WidthPt} of {width}");
            }
        }
    }

    /// <summary>More text than the search is made for breaks greedily, in a time that does not grow with the square of its length.</summary>
    [TestMethod]
    [Timeout(60_000)]
    public void VeryLongText_IsBrokenGreedily()
    {
        string text = string.Concat(Enumerable.Repeat("a b ", 5_000));

        Assert.AreEqual(Lines(Break(text, 9_000, TextLayoutOptions.Default)), Lines(Break(text, 9_000, s_optimal)));
    }

    [TestMethod]
    public void TheEngine_UsesTheOption()
    {
        using FontProvider provider = Provider(s_font);
        var input = new TextLayoutInput { TextRectangle = new SizeF(27.5f, 100), Box = NoInsets, Paragraphs = [Paragraph(null, ("aaa bb cc ddddd", Style("Latin")))] };

        TextLayout greedy = TextLayoutEngine.Layout(input, provider);
        TextLayout optimal = TextLayoutEngine.Layout(input, provider, s_optimal);

        Assert.AreEqual("0 7 10", string.Join(' ', greedy.Lines.Select(static line => line.Start)));
        Assert.AreEqual("0 4 10", string.Join(' ', optimal.Lines.Select(static line => line.Start)));
        Assert.AreEqual(greedy.ContentBounds.Height, optimal.ContentBounds.Height);
    }

    private static (int Lines, double Demerits)? Measure(string[] words, int breaks, float width, bool isJustified)
    {
        int lines = 1;
        int spaces = 0;
        double demerits = 0;
        double used = words[0].Length * 5;
        for (int i = 1; i < words.Length; i++)
        {
            if ((breaks & (1 << (i - 1))) == 0)
            {
                used += 2.5 + (words[i].Length * 5);
                spaces++;
                continue;
            }

            if (used > width)
            {
                return null;
            }

            demerits += OptimalLineBreaker.GetDemerits(width - used, GetStretch(spaces, isJustified));
            lines++;
            spaces = 0;
            used = words[i].Length * 5;
        }

        return used > width ? null : (lines, demerits);
    }

    // A word space may grow by one half; a line without one stays ragged.
    private static double GetStretch(int spaces, bool isJustified)
    {
        return isJustified && spaces > 0 ? spaces * 2.5 * 0.5 : Stretch;
    }

    private static double Demerits(BrokenParagraph paragraph, float width, bool isJustified = false)
    {
        string text = paragraph.Paragraph.Text;
        return paragraph.Lines.SkipLast(1).Sum(line => OptimalLineBreaker.GetDemerits(width - line.WidthPt, GetStretch(text[line.Start..line.ContentEnd].Count(static c => c == ' '), isJustified)));
    }

    private static double Raggedness(BrokenParagraph paragraph, float width)
    {
        return paragraph.Lines.SkipLast(1).Sum(line => (double)(width - line.WidthPt) * (width - line.WidthPt));
    }

    private static BrokenParagraph Break(string text, float width, TextLayoutOptions options, LayoutParagraphStyle? style = null, bool wrap = true)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        return Break(provider, Paragraph(style, (text, Style("Latin", "Wide"))), width, options, wrap);
    }

    private static BrokenParagraph Break(FontProvider provider, string text, float width, TextLayoutOptions options)
    {
        return Break(provider, Paragraph(null, (text, Style("Latin"))), width, options);
    }

    private static BrokenParagraph Break(FontProvider provider, LayoutParagraph source, float width, TextLayoutOptions options, bool wrap = true)
    {
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(source);
        var opportunities = LineBreakOpportunities.Create(paragraph, null, options.Compatibility.LineBreakBehavior);
        var shaper = new ParagraphShaper(provider);
        return new LineBreaker(shaper).Break(shaper.Shape(paragraph), opportunities, LineBreakSettings.Create(paragraph.Source.Style, width, wrap, options));
    }

    private static string Lines(BrokenParagraph paragraph)
    {
        return string.Join('|', paragraph.Lines.Select(l => paragraph.Paragraph.Text[l.Start..l.End]));
    }
}
