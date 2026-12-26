// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

#pragma warning disable PSEXP003 // The tests of the experimental option.

/// <summary>
/// High-quality justification (T12.27.02, FR-LYT-204). At 10 pt a letter of the test font is 5 pt wide and a space 2.5 pt. So a word space takes 1.25 pt before
/// the letters help, and the gap between two letters takes at most 0.1 pt (2 percent of the advance) and 0.3 pt (0.03 em).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-204")]
public sealed class HighQualityJustifierTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-/?!.,:()|";
    private const string Han = "\u6F22";
    private const string Thai = "\u0E01";
    private const string Vav = "\u05D5";
    private const double LetterGap = 0.4;
    private const double Tolerance = 1e-9;

    // Three words of four letters: 65 pt, with two word spaces and nine gaps between letters.
    private const string Words = "aaaa aaaa aaaa bbbbbbbbbb";

    private static readonly TextLayoutOptions s_high = new() { Justification = JustificationQuality.High };
    private static readonly byte[] s_font = Font("Latin", null, (Letters, 500), (" \u00A0", 250), (Vav + Thai + "\u0627", 500), ("\u00AD\u200B", 0));
    private static readonly byte[] s_wide = Font("Wide", null, (Han + "\u3002\u3000", 1000));

    private static readonly string[] s_texts =
    [
        "Revenue grew in every region this quarter, and the outlook for next year is stable.",
        "The new platform reduces the time to onboard a customer from eleven days to less than two, without additional staff.",
        "We will consolidate four data centers into two, which lowers operating costs and removes a long-standing risk.",
        "Extraordinarily long words, internationalization for instance, make the word spaces of justified lines uneven.",
    ];

    public TestContext TestContext { get; set; } = null!;

    // ------------------------------------------------------------------ the default

    /// <summary>The numbers are those of the lines before the option existed, to the last bit. The hashes of <see cref="DeterminismTests"/> guard the fixtures in the same way.</summary>
    [TestMethod]
    public void TheDefault_WidensOnlyTheWordSpaces()
    {
        Assert.AreEqual(JustificationQuality.Standard, TextLayoutOptions.Default.Justification);
        Assert.IsFalse(TextLayoutOptions.Default.IsHighQualityJustification);

        double[] expected = [0, 5, 10, 15, 20, 30, 35, 40, 45, 50, 60, 65, 70, 75];
        Assert.AreSequenceEqual(expected, Lefts(Align(Words, 80, isHighQuality: false)[0]));
        Assert.AreSequenceEqual(expected, Lefts(Lay(Words, 80, TextLayoutOptions.Default)));
        Assert.AreSequenceEqual(expected, Lefts(Lay(Words, 80, new TextLayoutOptions { Justification = JustificationQuality.Standard })));
    }

    // ------------------------------------------------------------------ the letters take a part

    /// <summary>2.5 pt are half of each word space: nothing for the letters to do, and the same numbers to the last bit.</summary>
    [TestMethod]
    [DataRow(65f)]
    [DataRow(66f)]
    [DataRow(67.5f)]
    public void AlmostFullLines_StayAsTheyAre(float width)
    {
        Assert.AreSequenceEqual(Lefts(Align(Words, width, isHighQuality: false)[0]), Lefts(Align(Words, width)[0]));
    }

    /// <summary>Of 5 pt the word spaces take half of their width, 2.5 pt, and the nine gaps between letters the rest.</summary>
    [TestMethod]
    public void WhatTheWordSpacesShouldNotTake_GoesBetweenTheLetters()
    {
        PlacedCluster[] line = Align(Words, 70)[0];

        AssertWidths(line, [.. Word(4, 2.5 / 9), 3.75, .. Word(4, 2.5 / 9), 3.75, .. Word(4, 2.5 / 9)]);
        Assert.AreEqual(70, line[^1].LeftPt + line[^1].AdvancePt, Tolerance);
    }

    /// <summary>Of 15 pt the letters take at most 9 times 0.4 pt; the word spaces get the other 11.4 pt, and not 15.</summary>
    [TestMethod]
    public void TheLetters_HaveABound()
    {
        PlacedCluster[] line = Align(Words, 80)[0];

        AssertWidths(line, [.. Word(4, LetterGap), 8.2, .. Word(4, LetterGap), 8.2, .. Word(4, LetterGap)]);
        Assert.AreEqual(80, line[^1].LeftPt + line[^1].AdvancePt, Tolerance);
    }

    /// <summary>The bound follows the size of each letter and the width of its glyph without the character spacing.</summary>
    [TestMethod]
    public void TheBound_FollowsTheSizeOfTheLetters()
    {
        using FontProvider provider = Provider(s_font);
        LayoutRunStyle small = Style("Latin");

        PlacedCluster[] line = Align(provider, Paragraph(Justified(), ("aa ", small with { SpacingPt = 1 }), ("aa ", small with { SizePt = 20 }), ("bbbbbbbbbbbb", small)), 60, true)[0];

        // 6 + 6 + 3.5 + 10 + 10 pt of 60 pt; the letters take 0.4 and 0.8 pt.
        AssertWidths(line, [6.4, 6, 26.8, 10.8, 10], 1e-5);
    }

    [TestMethod]
    [DataRow(LayoutAlignment.Justify)]
    [DataRow(LayoutAlignment.JustifyLow)]
    [DataRow(LayoutAlignment.ThaiDistributed)]
    public void EveryJustifyingAlignment_HasIt_ButNotItsLastLine(LayoutAlignment alignment)
    {
        PlacedCluster[][] lines = Align(Words, 80, alignment: alignment);

        Assert.AreEqual(5 + LetterGap, lines[0][0].AdvancePt, Tolerance);
        AssertWidths(lines[1], Word(10, 0));
    }

    [TestMethod]
    public void AnInvisibleCharacter_DoesNotDivideAWord()
    {
        PlacedCluster[] line = Align("aa\u00ADaa aaaa aaaa bbbbbbbbbb", 80)[0];

        Assert.AreEqual(5 + LetterGap, line[1].AdvancePt, Tolerance);
        Assert.AreEqual(0, line[2].AdvancePt, Tolerance);
        Assert.AreEqual(8.2, line[5].AdvancePt, Tolerance);
    }

    [TestMethod]
    public void TheTextBeforeATab_StaysAtItsPlace()
    {
        PlacedCluster[] standard = Align("aaaa aa\taaaa aaaa bbbbbbbbbb", 130, isHighQuality: false)[0];
        PlacedCluster[] high = Align("aaaa aa\taaaa aaaa bbbbbbbbbb", 130)[0];

        Assert.AreSequenceEqual(Lefts(standard)[..9], Lefts(high)[..9]);
        Assert.AreEqual(5 + LetterGap, high[8].AdvancePt, Tolerance);
        Assert.AreEqual(130, high[^1].LeftPt + high[^1].AdvancePt, Tolerance);
    }

    // ------------------------------------------------------------------ what stays as it is

    /// <summary>These lines spread their characters already, have letters that join, have no gap to open or are not justified.</summary>
    [TestMethod]
    [DataRow("aaaa aaaa aaaa bbbbbbbbbb", LayoutAlignment.Distributed)]
    [DataRow("aaaa aaaa aaaa bbbbbbbbbb", LayoutAlignment.Left)]
    [DataRow("aaaa aaaa aaaa bbbbbbbbbb", LayoutAlignment.Center)]
    [DataRow("aaaa aaaa aaaa bbbbbbbbbb", LayoutAlignment.Right)]
    [DataRow("aaaaaaaaaaaa bbbbbbbbbbbbbb", LayoutAlignment.Justify)]
    [DataRow(Han + Han + "aaaa aaaa" + Han + Han + Han + Han + Han, LayoutAlignment.Justify)]
    [DataRow("aaaa " + Thai + Thai + Thai + " aaaa bbbbbbbbbbbb", LayoutAlignment.ThaiDistributed)]
    [DataRow("\u0627\u0627\u0627 \u0627\u0627\u0627 \u0627\u0627\u0627 \u0627\u0627\u0627\u0627\u0627\u0627\u0627\u0627", LayoutAlignment.Justify)]
    [DataRow(Vav + Vav + Vav + " " + Vav + Vav + Vav + " " + Vav + Vav + Vav + Vav + Vav + Vav + Vav + Vav + Vav + Vav + Vav, LayoutAlignment.Justify)]
    public void OtherLines_AreTheSameToTheLastBit(string text, LayoutAlignment alignment)
    {
        PlacedCluster[][] standard = Align(text, 78, isHighQuality: false, alignment);
        PlacedCluster[][] high = Align(text, 78, isHighQuality: true, alignment);

        Assert.HasCount(standard.Length, high);
        for (int i = 0; i < standard.Length; i++)
        {
            Assert.AreSequenceEqual(standard[i], high[i]);
        }
    }

    // ------------------------------------------------------------------ rivers

    /// <summary>Over every text and width the lines are the same, no word space is wider, and the widest ones, which make the rivers, get narrower.</summary>
    [TestMethod]
    public void WordSpaces_AreNarrower_InTheSameLines()
    {
        double standardExcess = 0;
        double highExcess = 0;
        foreach (string text in s_texts)
        {
            for (float width = 90; width <= 330; width += 12)
            {
                PlacedCluster[][] standard = Align(text, width, isHighQuality: false);
                PlacedCluster[][] high = Align(text, width);

                Assert.HasCount(standard.Length, high);
                for (int i = 0; i < standard.Length; i++)
                {
                    Assert.HasCount(standard[i].Length, high[i]);
                    for (int j = 0; j < standard[i].Length; j++)
                    {
                        if (text[standard[i][j].Index] == ' ')
                        {
                            Assert.IsLessThanOrEqualTo(standard[i][j].AdvancePt + Tolerance, high[i][j].AdvancePt);
                            standardExcess += Square(standard[i][j].AdvancePt - 2.5);
                            highExcess += Square(high[i][j].AdvancePt - 2.5);
                        }
                    }
                }
            }
        }

        TestContext.WriteLine(string.Create(CultureInfo.InvariantCulture, $"Squares of the growth of the word spaces: {highExcess:0} of {standardExcess:0} pt²"));
        Assert.IsLessThan(standardExcess * 0.8, highExcess);

        static double Square(double value)
        {
            return value * value;
        }
    }

    /// <summary>Whatever the text is: the same lines with the same width, no letter beyond its bound, and nothing moves to the left of the cluster before it.</summary>
    [TestMethod]
    public void AnyText_StaysWithinTheBounds()
    {
        const string Alphabet = "abcde fgh  ij-\t\u00AD\u200B\u05D5\u6F22\u3002\u3000\u00A0\u0E01\u0627";
        using FontProvider provider = Provider(s_font, s_wide);
        var random = new Random(17);
        int changed = 0;
        for (int round = 0; round < 1_000; round++)
        {
            string text = string.Concat(Enumerable.Range(0, random.Next(80)).Select(_ => Alphabet[random.Next(random.Next(3) == 0 ? Alphabet.Length : 14)]));
            float width = random.Next(20, 200);
            LayoutParagraphStyle style = Justified() with { Alignment = (LayoutAlignment)random.Next(Enum.GetValues<LayoutAlignment>().Length), RightToLeft = round % 4 == 0, HangingPunctuation = round % 3 == 0 };
            LayoutParagraph paragraph = Paragraph(style, (text, Style("Latin", "Wide") with { SpacingPt = round % 3 }));

            AlignedLine[] standard = Place(provider, paragraph, width, false);
            AlignedLine[] high = Place(provider, paragraph, width, true);

            Assert.HasCount(standard.Length, high);
            for (int i = 0; i < standard.Length; i++)
            {
                Assert.AreEqual(standard[i].WidthPt, high[i].WidthPt);
                Assert.AreEqual(standard[i].LeftPt, high[i].LeftPt);
                PlacedCluster[] before = standard[i].Clusters;
                PlacedCluster[] after = high[i].Clusters;
                Assert.HasCount(before.Length, after);
                for (int j = 0; j < before.Length; j++)
                {
                    Assert.AreEqual(before[j].Index, after[j].Index);
                    Assert.IsLessThanOrEqualTo(before[j].AdvancePt + LetterGap + 1e-6, after[j].AdvancePt, $"round {round}");
                    changed += before[j] == after[j] ? 0 : 1;
                }

                if (after.Length > 0)
                {
                    Assert.AreEqual(before[^1].LeftPt + before[^1].AdvancePt, after[^1].LeftPt + after[^1].AdvancePt, 1e-6, $"round {round}");
                }
            }
        }

        Assert.IsGreaterThan(0, changed);
    }

    // ------------------------------------------------------------------ the engine

    [TestMethod]
    public void TheEngine_UsesTheOption()
    {
        TextLayout standard = Lay(Words, 80, TextLayoutOptions.Default);
        TextLayout high = Lay(Words, 80, s_high);

        Assert.AreSequenceEqual(standard.Lines, high.Lines);
        Assert.AreEqual(standard.ContentBounds, high.ContentBounds);
        Assert.AreEqual(5.4f, high.GlyphRuns[0].Run.Positions.Advances[0], 1e-5f);
        Assert.AreEqual(8.2f, high.GlyphRuns[0].Run.Positions.Advances[4], 1e-5f);
        Assert.AreEqual(29.4f, high.GetClusterBoxes(0)[5].Left, 1e-5f);
    }

    /// <summary>The same numbers to the last bit in a second run and with a culture that writes numbers in another way.</summary>
    [TestMethod]
    public void TheResult_IsRepeatable_InEveryCulture()
    {
        double[][] expected = [.. s_texts.Select(static text => Lefts(Lay(text, 150, s_high)))];
        CultureInfo previous = CultureInfo.CurrentCulture;
        var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        other.NumberFormat = new NumberFormatInfo { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NegativeSign = "\u2212" };
        try
        {
            CultureInfo.CurrentCulture = other;
            for (int i = 0; i < s_texts.Length; i++)
            {
                Assert.AreSequenceEqual(expected[i], Lefts(Lay(s_texts[i], 150, s_high)));
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }

    private static double[] Word(int letters, double gap)
    {
        return [.. Enumerable.Repeat(5 + gap, letters - 1), 5];
    }

    private static void AssertWidths(PlacedCluster[] line, double[] expected, double tolerance = Tolerance)
    {
        Assert.HasCount(expected.Length, line);
        for (int i = 0; i < expected.Length; i++)
        {
            Assert.AreEqual(expected[i], line[i].AdvancePt, tolerance, $"cluster {i}");
        }
    }

    private static double[] Lefts(PlacedCluster[] line)
    {
        return Array.ConvertAll(line, static cluster => cluster.LeftPt);
    }

    private static double[] Lefts(TextLayout layout)
    {
        return [.. layout.GetClusterBoxes(0).Select(static box => (double)box.Left)];
    }

    private static LayoutParagraphStyle Justified()
    {
        return new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify };
    }

    private static TextLayout Lay(string text, float width, TextLayoutOptions options)
    {
        using FontProvider provider = Provider(s_font);
        return TextLayoutEngine.Layout(new TextLayoutInput { TextRectangle = new SizeF(width, 200), Box = NoInsets, Paragraphs = Paragraphs(Justified(), text) }, provider, options);
    }

    private static PlacedCluster[][] Align(string text, float width, bool isHighQuality = true, LayoutAlignment alignment = LayoutAlignment.Justify)
    {
        using FontProvider provider = Provider(s_font, s_wide);
        return Align(provider, Paragraph(Justified() with { Alignment = alignment }, (text, Style("Latin", "Wide"))), width, isHighQuality);
    }

    private static PlacedCluster[][] Align(FontProvider provider, LayoutParagraph source, float width, bool isHighQuality)
    {
        return Array.ConvertAll(Place(provider, source, width, isHighQuality), static line => line.Clusters);
    }

    private static AlignedLine[] Place(FontProvider provider, LayoutParagraph source, float width, bool isHighQuality)
    {
        ItemizedParagraph paragraph = Itemizer(provider).Itemize(source);
        var shaper = new ParagraphShaper(provider);
        BrokenParagraph broken = new LineBreaker(shaper).Break(
            shaper.Shape(paragraph),
            LineBreakOpportunities.Create(paragraph, null, LineBreakBehavior.PowerPoint),
            LineBreakSettings.Create(source.Style, width, wrap: true));
        return [.. broken.Lines.Select(line => LineAligner.Align(broken, line, width, LayoutCompatibility.PowerPoint, isHighQuality))];
    }
}
