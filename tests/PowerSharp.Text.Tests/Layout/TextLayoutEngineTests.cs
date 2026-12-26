// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>
/// The layout of whole bodies (T12.05.08, FR-LYT-206, FR-LYT-211, FR-LYT-214). At 10 pt a letter of the test font is 5 pt wide, a line 12 pt high
/// and its baseline 9.702 pt below its top: the ascent of 1.9 em and the descent of 0.45 em share the 12 pt.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextLayoutEngineTests
{
    private const string Han = "\u4E00";
    private const float Baseline = 12f - (12f * 0.45f / 2.35f);

    private static readonly byte[] s_font = Font("Latin", null, ("abcdefgh0123456789.-", 500), (" ", 250), ("\u05D0\u05D1\u05D2", 400), (Han, 1000));

    // ------------------------------------------------------------------ positions

    [TestMethod]
    [Requirement("FR-LYT-194")]
    [Requirement("FR-LYT-200")]
    public void Lines_StackBelowEachOther_AcrossParagraphs()
    {
        var spaced = new LayoutParagraphStyle { SpaceBefore = new LayoutSpacing(IsPoints: true, 6), Alignment = LayoutAlignment.Right };
        TextLayout layout = Layout(50, [Paragraph(null, ("abcd efgh abcd efgh", Style("Latin"))), Paragraph(spaced, ("ab", Style("Latin")))]);

        Assert.HasCount(3, layout.Lines);
        CollectionAssert.AreEqual(new List<float> { 0, 12, 30 }, layout.Lines.Select(static l => l.Bounds.Y).ToList());
        Assert.AreEqual(Baseline, layout.Lines[0].BaselinePt, 1e-4f);
        Assert.AreEqual(12f + Baseline, layout.Lines[1].BaselinePt, 1e-4f);
        Assert.AreEqual(40f, layout.GlyphRuns[^1].Run.Origin.X, 1e-4f);
        Assert.AreEqual(30f + Baseline, layout.GlyphRuns[^1].Run.Origin.Y, 1e-4f);
        Assert.AreEqual((1, 2, 0, 2), (layout.GlyphRuns[^1].ParagraphIndex, layout.GlyphRuns[^1].LineIndex, layout.GlyphRuns[^1].Start, layout.GlyphRuns[^1].Length));
    }

    // T13.17.02: the rows of a table grow after their texts were laid out once.
    [TestMethod]
    [Requirement("NFR-TBL-003")]
    [DataRow(LayoutAnchor.Top, 30f, 90f, true)]
    [DataRow(LayoutAnchor.Top, 100f, 60f, true)]
    [DataRow(LayoutAnchor.Top, 30f, 40.05f, false)]
    [DataRow(LayoutAnchor.Top, 30f, 20f, false)]
    [DataRow(LayoutAnchor.Top, 2f, 90f, false)]
    [DataRow(LayoutAnchor.Center, 30f, 90f, false)]
    [DataRow(LayoutAnchor.Bottom, 30f, 90f, false)]
    public void AnotherHeight_KeepsTheLines_WhereNothingDependsOnIt(LayoutAnchor anchor, float from, float to, bool isKept)
    {
        using FontProvider fonts = Provider(s_font);
        TextLayoutInput input = InHeight(from);
        TextLayout layout = TextLayoutEngine.Layout(input, fonts);
        TextLayout expected = TextLayoutEngine.Layout(InHeight(to), fonts);

        TextLayout? resized = layout.TryResize(InHeight(to));

        Assert.HasCount(3, layout.Lines);
        Assert.AreEqual(isKept, resized is not null);
        if (resized is not null)
        {
            CollectionAssert.AreEqual(expected.Lines.ToArray(), resized.Lines.ToArray());
            CollectionAssert.AreEqual(expected.GlyphRuns.ToArray(), resized.GlyphRuns.ToArray());
            CollectionAssert.AreEqual(expected.Columns.ToArray(), resized.Columns.ToArray());
            CollectionAssert.AreEqual(expected.GetClusterBoxes(2).ToArray(), resized.GetClusterBoxes(2).ToArray());
            Assert.AreEqual(expected.ContentBounds, resized.ContentBounds);
            Assert.AreEqual(expected.FrameTransform, resized.FrameTransform);
            Assert.AreEqual(expected.FrameEdges, resized.FrameEdges);
            Assert.AreEqual(expected.Overflow, resized.Overflow);
            Assert.AreEqual(expected.Trace.Available, resized.Trace.Available);
            Assert.AreEqual(expected.Trace.FirstOverflowParagraph, resized.Trace.FirstOverflowParagraph);
            Assert.AreEqual(expected.HitTest(new PointF(12, 20)), resized.HitTest(new PointF(12, 20)));
        }

        TextLayoutInput InHeight(float height)
        {
            return new TextLayoutInput
            {
                TextRectangle = new SizeF(56, height),
                Box = NoInsets with { InsetLeftPt = 3, InsetTopPt = 2, InsetRightPt = 3, InsetBottomPt = 2, Anchor = anchor },
                Paragraphs = [Paragraph(null, ("abcd efgh abcd efgh", Style("Latin"))), Paragraph(null, ("ab", Style("Latin")))],
            };
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-240")]
    public void Insets_NarrowTheLines_AndALargeInsetLeavesOneClusterPerLine()
    {
        LayoutParagraph paragraph = Paragraph(null, ("abcd", Style("Latin")));

        Assert.HasCount(2, Layout(20, [paragraph], new TextBoxSettings { InsetLeftPt = 5, InsetRightPt = 5 }).Lines);
        Assert.HasCount(4, Layout(20, [paragraph], new TextBoxSettings { InsetLeftPt = 50, InsetRightPt = 5 }).Lines);
    }

    [TestMethod]
    [Requirement("FR-LYT-206")]
    public void RightToLeftRun_HasItsGlyphsFromLeftToRight()
    {
        TextLayout layout = Layout(100, [Paragraph(null, ("ab \u05D0\u05D1\u05D2", Style("Latin")))]);

        PositionedGlyphRun run = layout.GlyphRuns[^1];
        Assert.IsTrue(run.Run.IsRightToLeft);
        Assert.AreEqual(12.5f, run.Run.Origin.X, 1e-4f);
        CollectionAssert.AreEqual(new List<int> { 2, 1, 0 }, run.Run.Clusters.ToArray().Select(static c => c.Start).ToList());

        // The right half of a right-to-left letter is its start.
        TextHitTestResult hit = layout.HitTest(new PointF(24, 5));
        Assert.AreEqual((3, false, 3), (hit.Start, hit.IsTrailing, hit.CaretOffset));
        Assert.AreEqual(4, layout.HitTest(new PointF(21, 5)).CaretOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-203")]
    public void JustifiedSpace_IsInTheAdvances()
    {
        var style = new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify };
        TextLayout layout = Layout(50, [Paragraph(style, ("abcd efgh abcd", Style("Latin")))]);

        PositionedGlyphRun run = layout.GlyphRuns[0];
        Assert.AreEqual(50f, layout.Lines[0].Bounds.Width, 1e-4f);
        Assert.AreEqual(50f, run.Run.Positions.Advances.ToArray().Sum(), 1e-3f);
        Assert.AreEqual(10f, run.Run.Positions.Advances[4], 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-291")]
    public void Superscript_StandsAboveTheBaseline()
    {
        TextLayout layout = Layout(100, [Paragraph(null, ("a", Style("Latin")), ("b", Style("Latin") with { BaselineShift = 0.3f }))]);

        Assert.AreEqual(Baseline, layout.GlyphRuns[0].Run.Origin.Y, 1e-4f);
        Assert.AreEqual(Baseline - 3, layout.GlyphRuns[1].Run.Origin.Y, 1e-4f);
        Assert.AreEqual(12f, layout.Lines[0].Bounds.Height, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-298")]
    public void EqualCharacterHeights_ComeWithTheRun()
    {
        TextLayout layout = Layout(100, [Paragraph(null, ("a", Style("Latin")), ("bc", Style("Latin") with { NormalizeHeight = true }))]);

        Assert.IsNull(layout.GlyphRuns[0].HeightTransforms);
        Assert.HasCount(2, layout.GlyphRuns[1].HeightTransforms!);
        Assert.IsGreaterThan(1f, layout.GlyphRuns[1].HeightTransforms![0].ScaleY);
    }

    [TestMethod]
    [Requirement("FR-LYT-193")]
    public void EmptyBodies()
    {
        TextLayout none = Layout(100, []);
        TextLayout empty = Layout(100, [Paragraph(null)]);

        Assert.IsEmpty(none.Lines);
        Assert.AreEqual(default, none.HitTest(new PointF(3, 3)));
        Assert.HasCount(1, empty.Lines);
        Assert.AreEqual((0, 0, false), (empty.HitTest(new PointF(3, 3)).Start, empty.HitTest(new PointF(3, 3)).Length, empty.HitTest(new PointF(3, 3)).IsInside));
    }

    // ------------------------------------------------------------------ bullets

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void Bullet_StandsInTheIndentOnTheFirstBaseline()
    {
        LayoutParagraph paragraph = Bulleted("ab cd ef", new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "h", Style = Style("Latin") with { StyleKey = 9 } }, rightToLeft: false);

        TextLayout layout = Layout(45, [paragraph]);

        PositionedBullet bullet = layout.Bullets.Single();
        Assert.AreEqual((0, 0, 9, -1), (bullet.ParagraphIndex, bullet.LineIndex, bullet.StyleKey, bullet.PictureId));
        Assert.AreEqual(0f, bullet.GlyphRuns.Single().Run.Origin.X);
        Assert.AreEqual(Baseline, bullet.GlyphRuns.Single().Run.Origin.Y, 1e-4f);
        Assert.AreEqual(20f, layout.Lines[0].Bounds.X);
        Assert.AreEqual(20f, layout.Lines[1].Bounds.X);
        Assert.AreEqual(0f, layout.ContentBounds.X);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void Bullet_OfARightToLeftParagraph_StandsAtTheRight()
    {
        LayoutParagraph paragraph = Bulleted("\u05D0\u05D1", new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "h", Style = Style("Latin") }, rightToLeft: true);

        TextLayout layout = Layout(100, [paragraph]);

        Assert.AreEqual(95f, layout.Bullets.Single().GlyphRuns.Single().Run.Origin.X, 1e-4f);
        Assert.AreEqual(72f, layout.GlyphRuns.Single().Run.Origin.X, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-199")]
    public void PictureBullet_StandsOnTheBaseline()
    {
        LayoutParagraph paragraph = Bulleted("ab", new LayoutBullet { Kind = LayoutBulletKind.Picture, Style = Style("Latin", size: 16), PictureId = 4 }, rightToLeft: false);

        PositionedBullet bullet = Layout(100, [paragraph]).Bullets.Single();

        // 11/16 of the size.
        Assert.AreEqual(4, bullet.PictureId);
        Assert.IsEmpty(bullet.GlyphRuns);
        Assert.AreEqual(new SizeF(11, 11), bullet.Bounds.Size);
        Assert.AreEqual(Baseline, bullet.Bounds.Bottom, 1e-4f);
    }

    // ------------------------------------------------------------------ digits in vertical text

    [TestMethod]
    [Requirement("FR-LYT-211")]
    public void Kumimoji_PutsTwoDigitsSideBySide()
    {
        // Measured: "345" becomes a cell of two digits and one of one digit.
        TextLayout layout = Vertical(Han + "345" + Han, LayoutVerticalType.EastAsianVertical, kumimoji: true);
        double cell = CellHeight();

        PositionedGlyphRun digits = layout.GlyphRuns.Single(static r => r.Run.SourceText == "345");
        Assert.IsTrue(digits.IsUpright);
        // Without vertical metrics an ideograph advances by the typographic ascent and descent, 2.2 em.
        Assert.AreEqual(22 + (2 * cell) + 22, layout.Lines[0].Bounds.Width, 1e-3);
        Assert.AreEqual(3, digits.Run.GlyphCount);

        // Both digits of the first cell are at the same place along the line, and across it to both sides of the center.
        ReadOnlySpan<PointF> offsets = digits.Run.Positions.Offsets;
        Assert.AreEqual(0f, digits.Run.Positions.Advances[0], 1e-4f);
        Assert.AreEqual((float)cell, digits.Run.Positions.Advances[1], 1e-3f);
        Assert.AreEqual(offsets[0].X, offsets[1].X);
        Assert.AreEqual(5f, offsets[0].Y, 1e-4f);
        Assert.AreEqual(0f, offsets[1].Y, 1e-4f);
        Assert.AreEqual(2.5f, offsets[2].Y, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-211")]
    [DataRow(LayoutVerticalType.Horizontal, true)]
    [DataRow(LayoutVerticalType.Vertical, true)]
    [DataRow(LayoutVerticalType.Vertical270, true)]
    [DataRow(LayoutVerticalType.EastAsianVertical, false)]
    public void Kumimoji_HasNoEffectInOtherText(LayoutVerticalType type, bool kumimoji)
    {
        TextLayout layout = Vertical("345", type, kumimoji);

        Assert.IsFalse(layout.GlyphRuns.Single().IsUpright);
        Assert.AreEqual(15f, layout.Lines[0].Bounds.Width, 1e-4f);
    }

    [TestMethod]
    [Requirement("FR-LYT-211")]
    public void Kumimoji_TypographicProfile_HasFourDigitsInAnEm()
    {
        TextLayout layout = Vertical("12345", LayoutVerticalType.EastAsianVertical, kumimoji: true, new TextLayoutOptions { Compatibility = LayoutCompatibility.Typographic });

        Assert.AreEqual(20f, layout.Lines[0].Bounds.Width, 1e-4f);
    }

    // ------------------------------------------------------------------ determinism and limits

    [TestMethod]
    [Requirement("FR-LYT-214")]
    public void Layout_IsTheSameToTheLastBit()
    {
        TextLayoutInput input = Mixed();
        string[] hashes = new string[8];
        using (FontProvider shared = Provider(s_font))
        {
            _ = Parallel.For(0, hashes.Length, i =>
            {
                // Half of them with caches that others have filled.
                using FontProvider own = Provider(s_font);
                hashes[i] = Hash(TextLayoutEngine.Layout(input, i % 2 == 0 ? shared : own));
            });
        }

        Assert.HasCount(1, hashes.Distinct().ToList());

        // The same on every system. It changes only when a rule of layout changes.
        Assert.AreEqual("8BB32BADD94564B6B3FFC93257354FA2D6D6883A0A372FC9CE32B400D493142A", hashes[0]);
    }

    [TestMethod]
    [Requirement("FR-LYT-214")]
    public void Layout_DoesNotDependOnTheCulture()
    {
        CultureInfo before = CultureInfo.CurrentCulture;
        using FontProvider provider = Provider(s_font);
        string expected = Hash(TextLayoutEngine.Layout(Mixed(), provider));
        try
        {
            var other = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            other.NumberFormat.NumberDecimalSeparator = ",";
            other.NumberFormat.NegativeSign = "~";
            CultureInfo.CurrentCulture = other;
            Assert.AreEqual(expected, Hash(TextLayoutEngine.Layout(Mixed(), provider)));
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void TooManyLines_AreRefused()
    {
        LayoutParagraph[] paragraphs = [.. Enumerable.Repeat(Paragraph(null), TextLimits.MaxLinesPerBody + 1)];
        using FontProvider provider = Provider(s_font);

        ResourceLimitExceededException thrown = Assert.ThrowsExactly<ResourceLimitExceededException>(() => TextLayoutEngine.Layout(Input(100, paragraphs), provider));

        Assert.AreEqual("Layout.MaxLinesPerBody", thrown.LimitId.ToString());
    }

    [TestMethod]
    public void CancellationAndNull_AreHonored()
    {
        using FontProvider provider = Provider(s_font);
        TextLayoutInput input = Input(100, [Paragraph(null, ("ab", Style("Latin")))]);

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => TextLayoutEngine.Layout(input, provider, cancellationToken: new CancellationToken(canceled: true)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => TextLayoutEngine.Layout(null!, provider));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => TextLayoutEngine.Layout(input, null!));
    }

    private static double CellHeight()
    {
        using FontProvider provider = Provider(s_font);
        FontMetrics metrics = provider.Resolve(new FontRequest("Latin")).Face!.Metrics;
        return (metrics.TypoAscender - metrics.TypoDescender + metrics.TypoLineGap) / 100.0;
    }

    private static LayoutParagraph Bulleted(string text, LayoutBullet bullet, bool rightToLeft)
    {
        var style = new LayoutParagraphStyle { MarginLeftPt = 20, IndentPt = -20, RightToLeft = rightToLeft, Alignment = rightToLeft ? LayoutAlignment.Right : LayoutAlignment.Left };
        return Paragraph(style, (text, Style("Latin"))) with { Bullet = bullet };
    }

    private static TextLayoutInput Mixed()
    {
        var justified = new LayoutParagraphStyle { Alignment = LayoutAlignment.Justify, LineSpacing = new LayoutSpacing(IsPoints: false, 1.17f) };
        var tabbed = new LayoutParagraphStyle { Alignment = LayoutAlignment.Center, TabStops = [new LayoutTabStop(61.3f, LayoutTabAlignment.Decimal)], RightToLeft = true };
        return Input(
            97.3f,
            [
                Paragraph(justified, ("abcd efgh ab" + Han + Han + " cd", Style("Latin", size: 11.3f)), ("\u05D0\u05D1 \u05D2 12.5", Style("Latin", size: 7.1f) with { SpacingPt = 0.37f }), ("\v", Style("Latin")), ("gh", Style("Latin") with { BaselineShift = -0.25f })),
                Paragraph(tabbed, ("ab\t12.75 \u05D0", Style("Latin", size: 9.7f))),
                Bulleted("abc abc abc abc", new LayoutBullet { Kind = LayoutBulletKind.Text, Text = "1.", Style = Style("Latin", size: 6.6f) }, rightToLeft: false),
            ]);
    }

    private static string Hash(TextLayout layout)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (LayoutLine line in layout.Lines)
        {
            Add(line.Start, line.Length, (int)line.EndReason);
            AddFloats(line.Bounds.X, line.Bounds.Y, line.Bounds.Width, line.Bounds.Height, line.BaselinePt, line.AscentPt, line.DescentPt);
        }

        foreach (PositionedGlyphRun run in layout.GlyphRuns.Concat(layout.Bullets.SelectMany(static b => b.GlyphRuns)))
        {
            Add(run.ParagraphIndex, run.LineIndex, run.Start, run.Length, run.Run.BidiLevel);
            AddFloats(run.Run.EmSize, run.Run.Origin.X, run.Run.Origin.Y);
            hash.AppendData(Encoding.UTF8.GetBytes(run.Run.SourceText));
            for (int i = 0; i < run.Run.GlyphCount; i++)
            {
                Add((int)run.Run.GlyphIds[i]);
                AddFloats(run.Run.Positions.Advances[i], run.Run.Positions.Offsets[i].X, run.Run.Positions.Offsets[i].Y);
            }
        }

        AddFloats(layout.ContentBounds.X, layout.ContentBounds.Width, layout.ContentBounds.Height);
        return Convert.ToHexString(hash.GetHashAndReset());

        void Add(params ReadOnlySpan<int> values)
        {
            Span<byte> bytes = stackalloc byte[4];
            foreach (int value in values)
            {
                BinaryPrimitives.WriteInt32LittleEndian(bytes, value);
                hash.AppendData(bytes);
            }
        }

        void AddFloats(params ReadOnlySpan<float> values)
        {
            foreach (float value in values)
            {
                Add(BitConverter.SingleToInt32Bits(value));
            }
        }
    }

    private static TextLayout Vertical(string text, LayoutVerticalType type, bool kumimoji, TextLayoutOptions? options = null)
    {
        using FontProvider provider = Provider(s_font);
        TextLayoutInput input = Input(200, [Paragraph(null, (text, Style("Latin", language: "ja-JP") with { Kumimoji = kumimoji }))]);
        return TextLayoutEngine.Layout(input with { Box = input.Box with { VerticalType = type } }, provider, options);
    }

    private static TextLayout Layout(float width, LayoutParagraph[] paragraphs, TextBoxSettings? box = null)
    {
        using FontProvider provider = Provider(s_font);
        TextLayoutInput input = Input(width, paragraphs);
        return TextLayoutEngine.Layout(box is null ? input : input with { Box = box }, provider);
    }

    private static TextLayoutInput Input(float width, LayoutParagraph[] paragraphs)
    {
        return new TextLayoutInput
        {
            TextRectangle = new SizeF(width, 200),
            Box = new TextBoxSettings { InsetLeftPt = 0, InsetTopPt = 0, InsetRightPt = 0, InsetBottomPt = 0 },
            Paragraphs = paragraphs,
        };
    }
}
