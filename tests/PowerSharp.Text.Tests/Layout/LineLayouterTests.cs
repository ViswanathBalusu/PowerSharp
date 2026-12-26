// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

#pragma warning disable PSEXP002 // The test of the experimental option.

namespace PowerSharp.Text.Tests.Layout;

/// <summary>The light layout of short texts on one line gives what the full layout gives, to the last bit (T17.29.04, NFR-CHR-005).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("NFR-CHR-005")]
public sealed class LineLayouterTests
{
    private const string Characters = "0123456789 .,-+%$()/:abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ[]{}<>#&*@!?'\"_=~^|;`\\";

    private static readonly byte[] s_font = Font(
        "Latin",
        [("GSUB", SingleSubstitution("ccmp", [Glyph('f')], [Glyph('g')])), ("GPOS", LineBreakerTests.PairKerning(Glyph('1'), Glyph('2'), -300))],
        (Characters[..10], 507),
        (" ", 251),
        (Characters[11..40], 611),
        (Characters[40..], 733),
        ("\u4E00\u00E9", 1000));

    private static readonly string[] s_texts =
    [
        "0", "12", "3.5", "-7", "1,234.50", "45%", "$ 12", "(8)", " 9 ", "10  ", "a", "Item 1", "Series 12", "1st", "Q1 2025", "  lead", "trail  ", "f12f1", "[x] {y}", "(Q1)", "a/b:c", "North-East", "~", "2025-01-02",
        "   ", "a\tb", "caf\u00E9", "\u4E00", "a\u4E00", "A longer text that has far more characters than the short one that a label usually has.",
    ];

    [TestMethod]
    [DataRow(LayoutAlignment.Center, 10f, 0f, "en-US", 0f)]
    [DataRow(LayoutAlignment.Left, 11.97f, 0f, "ja-JP", 0f)]
    [DataRow(LayoutAlignment.Right, 9f, 0.35f, "zh-CN", 1f)]
    [DataRow(LayoutAlignment.Center, 18.6f, -0.2f, "ar-SA", 0f)]
    [DataRow(LayoutAlignment.Center, 1f / 3f, 0f, "", 0f)]
    public void EveryText_IsLaidOutAsInFull(LayoutAlignment alignment, float size, float spacing, string language, float kerning)
    {
        LayoutRunStyle style = Style("Latin", size: size, language: language) with { SpacingPt = spacing, KerningMinSizePt = kerning };
        foreach (LayoutCompatibility profile in (LayoutCompatibility[])[LayoutCompatibility.PowerPointCharts, LayoutCompatibility.PowerPointChartTitles, LayoutCompatibility.PowerPoint, LayoutCompatibility.Typographic])
        {
            using FontProvider fonts = Provider(s_font);
            TextLayoutOptions options = TextLayoutOptions.Default with { Compatibility = profile };
            TextLayoutInput input = Input(alignment, style, "0");
            LineLayouter layouter = LineLayouter.Create(input, fonts, options)!;
            int light = 0;
            foreach (string text in (IEnumerable<string>)[.. s_texts, .. RandomTexts(300)])
            {
                TextLayout actual = layouter.Layout(text, default);
                AssertSame(TextLayoutEngine.Layout(Input(alignment, style, text), fonts, options), actual, text);
                light += actual.IsLight ? 1 : 0;
            }

            Assert.IsGreaterThan(300, light);
        }
    }

    // The cells of a table break their lines. The width of 40 points is that of six to eight characters, so that some texts fit, some just do not and some are far too long.
    [TestMethod]
    [Requirement("NFR-TBL-003")]
    [DataRow(LayoutAlignment.Left, LayoutAnchor.Top, 40f, 12f)]
    [DataRow(LayoutAlignment.Center, LayoutAnchor.Center, 41.3f, 30f)]
    [DataRow(LayoutAlignment.Right, LayoutAnchor.Bottom, 200f, 5f)]
    public void TextInABox_IsLaidOutAsInFull(LayoutAlignment alignment, LayoutAnchor anchor, float width, float height)
    {
        LayoutRunStyle style = Style("Latin");
        TextBoxSettings box = NoInsets with { InsetLeftPt = 3.3f, InsetTopPt = 1.7f, InsetRightPt = 2, InsetBottomPt = 1, Anchor = anchor };
        using FontProvider fonts = Provider(s_font);
        LineLayouter layouter = LineLayouter.Create(InBox("0"), fonts, TextLayoutOptions.Default)!;
        int light = 0;
        foreach (string text in (IEnumerable<string>)[.. s_texts, .. RandomTexts(600)])
        {
            TextLayout actual = layouter.Layout(text, default);
            Assert.AreEqual(actual.IsLight, actual.HasOverflow && actual.IsLight, text);
            AssertSame(TextLayoutEngine.Layout(InBox(text), fonts), actual, text);
            light += actual.IsLight ? 1 : 0;
        }

        Assert.IsGreaterThan(100, light);

        TextLayoutInput InBox(string text)
        {
            return Input(alignment, style, text) with { TextRectangle = new SizeF(width, height), Box = box };
        }
    }

    [TestMethod]
    public void FormattingThatNeedsMore_HasNoLightLayout()
    {
        using FontProvider fonts = Provider(s_font);
        LayoutRunStyle style = Style("Latin");

        Assert.IsNull(Create(style with { Caps = LayoutCaps.All }));
        Assert.IsNull(Create(style with { Underline = UnderlineStyle.Single }));
        Assert.IsNull(Create(style with { Strike = StrikeStyle.Single }));
        Assert.IsNull(Create(style with { HighlightKey = 1 }));
        Assert.IsNull(Create(style with { BaselineShift = 0.3f }));
        Assert.IsNull(Create(style with { RightToLeft = true }));
        Assert.IsNull(Create(style, LayoutAlignment.Justify));
        Assert.IsNull(LineLayouter.Create(Input(LayoutAlignment.Center, style, "0") with { Box = NoInsets with { AnchorCenter = true } }, fonts, TextLayoutOptions.Default));
        Assert.IsNull(LineLayouter.Create(Input(LayoutAlignment.Center, style, "0") with { Box = NoInsets }, fonts, TextLayoutOptions.Default with { LineBreaking = LineBreakingMode.Optimal }));

        LineLayouter? Create(LayoutRunStyle run, LayoutAlignment alignment = LayoutAlignment.Center)
        {
            return LineLayouter.Create(Input(alignment, run, "0"), fonts, TextLayoutOptions.Default);
        }
    }

    [TestMethod]
    public void FaceWithoutBold_KeepsItsSyntheticStyle()
    {
        using FontProvider fonts = Provider(s_font);
        LayoutRunStyle style = Style("Latin") with { Bold = true };
        LineLayouter layouter = LineLayouter.Create(Input(LayoutAlignment.Center, style, "0"), fonts, TextLayoutOptions.Default)!;

        foreach (string text in (string[])["12", "34", "ab", "cd"])
        {
            AssertSame(TextLayoutEngine.Layout(Input(LayoutAlignment.Center, style, text), fonts), layouter.Layout(text, default), text);
        }
    }

    [TestMethod]
    public void EightThreads_LayOutAlike()
    {
        using FontProvider fonts = Provider(s_font);
        LayoutRunStyle style = Style("Latin");
        LineLayouter layouter = LineLayouter.Create(Input(LayoutAlignment.Center, style, "0"), fonts, TextLayoutOptions.Default)!;
        string[] texts = [.. RandomTexts(50)];
        TextLayout[] expected = [.. texts.Select(text => TextLayoutEngine.Layout(Input(LayoutAlignment.Center, style, text), fonts))];

        _ = Parallel.For(0, 8, new ParallelOptions { MaxDegreeOfParallelism = 8 }, _ =>
        {
            for (int i = 0; i < texts.Length; i++)
            {
                AssertSame(expected[i], layouter.Layout(texts[i], default), texts[i]);
            }
        });
    }

    private static void AssertSame(TextLayout expected, TextLayout actual, string text)
    {
        CollectionAssert.AreEqual(expected.Lines.ToArray(), actual.Lines.ToArray(), text);
        CollectionAssert.AreEqual(expected.GlyphRuns.ToArray(), actual.GlyphRuns.ToArray(), text);
        CollectionAssert.AreEqual(expected.Columns.ToArray(), actual.Columns.ToArray(), text);
        CollectionAssert.AreEqual(expected.GetClusterBoxes(0).ToArray(), actual.GetClusterBoxes(0).ToArray(), text);
        CollectionAssert.AreEqual(expected.GetRangeRectangles(0, 0, text.Length).ToArray(), actual.GetRangeRectangles(0, 0, text.Length).ToArray(), text);
        CollectionAssert.AreEqual(expected.GetDecorations().ToArray(), actual.GetDecorations().ToArray(), text);
        Assert.AreEqual(expected.ContentBounds, actual.ContentBounds, text);
        Assert.AreEqual(expected.FrameTransform, actual.FrameTransform, text);
        Assert.AreEqual(expected.FrameEdges, actual.FrameEdges, text);
        Assert.AreEqual(expected.Overflow, actual.Overflow, text);
        Assert.AreEqual(expected.Overflow.ExcessHeightPt, actual.ExcessHeightPt, text);
        Assert.AreEqual(expected.Overflow.HiddenLineCount, actual.HiddenLineCount, text);
        Assert.AreEqual(expected.Autofit, actual.Autofit, text);
        Assert.AreEqual(expected.HitTest(new PointF(3, 5)), actual.HitTest(new PointF(3, 5)), text);
        Assert.IsEmpty(actual.Bullets);
        Assert.IsEmpty(actual.InlineObjects);
    }

    private static TextLayoutInput Input(LayoutAlignment alignment, LayoutRunStyle style, string text)
    {
        return new TextLayoutInput
        {
            TextRectangle = default,
            Box = NoInsets with { Wrap = false },
            Paragraphs = [Paragraph(new LayoutParagraphStyle { Alignment = alignment }, (text, style))],
        };
    }

    // The same texts in every run.
    private static IEnumerable<string> RandomTexts(int count)
    {
        uint state = 2463534242;
        for (int i = 0; i < count; i++)
        {
            yield return string.Create((int)(Next() % 20) + 1, 0, (span, _) =>
            {
                for (int c = 0; c < span.Length; c++)
                {
                    // Half of the texts have no letter.
                    span[c] = Characters[(int)(Next() % (uint)(i % 2 == 0 ? 21 : Characters.Length))];
                }
            });
        }

        uint Next()
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return state;
        }
    }

    private static int Glyph(char character)
    {
        return Characters.IndexOf(character, StringComparison.Ordinal) + 1;
    }
}
