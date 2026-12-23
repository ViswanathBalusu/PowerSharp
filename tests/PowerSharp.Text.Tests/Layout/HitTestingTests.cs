// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Layout;
using PowerSharp.Text.Tests.Fonts.OpenType;
using static PowerSharp.Text.Tests.Layout.LayoutTestFonts;

namespace PowerSharp.Text.Tests.Layout;

/// <summary>Characters at points and places of carets (FR-LYT-312). At 10 pt a letter is 5 pt wide and a space 2.5 pt.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LYT-312")]
public sealed class HitTestingTests
{
    private const string Letters = "abcdefghijklmnopqrstuvwxyz\u05D0\u05D1\u05D2";
    private const int A = 1;
    private const int B = 2;
    private const int C = 3;
    private const int FirstSpare = 32;

    private static readonly byte[] s_font = Font("Latin", null, (Letters, 500), (" ", 250), ("\u0301", 0));

    [TestMethod]
    public void EveryBoundary_IsACaret()
    {
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, Paragraphs(null, "ab c"));

        Assert.AreEqual("0:0 1:5 2:10 3:12.5 4:17.5", Carets(layout, 0));
        Assert.IsTrue(layout.GetCarets(0).All(static c => c is { ParagraphIndex: 0, LineIndex: 0, Top: 0, Bottom: 12, IsRightToLeft: false }));
    }

    [TestMethod]
    public void LetterWithAnAccent_IsOneCharacter()
    {
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, Paragraphs(null, "ae\u0301b"));

        Assert.AreEqual("0:0 1:5 3:10 4:15", Carets(layout, 0));
        TextHitTestResult hit = layout.HitTest(new PointF(9, 5));
        Assert.AreEqual((1, 2, true, 3), (hit.Start, hit.Length, hit.IsTrailing, hit.CaretOffset));
        Assert.AreEqual(5f, layout.GetCaret(0, 2)!.Value.X, 1e-3f, "Between the letter and its accent is no place for a caret.");
    }

    [TestMethod]
    public void Ligature_IsSharedByItsCharacters()
    {
        // "abc" becomes one glyph that is 9 pt wide. The Latin script of the test table has features for Turkish only.
        byte[] font = Font("Latin", [("GSUB", Ligature(A, [B, C], FirstSpare))], (Letters, 500), (" ", 250));
        using FontProvider provider = Provider(font);
        var input = new TextLayoutInput { TextRectangle = new SizeF(100, 40), Box = NoInsets, Paragraphs = [Paragraph(null, ("abcd", Style("Latin", language: "tr-TR")))] };
        TextLayout layout = TextLayoutEngine.Layout(input, provider, new TextLayoutOptions { Compatibility = LayoutCompatibility.Typographic });

        Assert.HasCount(2, layout.GetClusterBoxes(0), "The ligature is one cluster.");
        Assert.AreEqual("0:0 1:3 2:6 3:9 4:14", Carets(layout, 0));
        TextHitTestResult hit = layout.HitTest(new PointF(4, 5));
        Assert.AreEqual((1, 1, false), (hit.Start, hit.Length, hit.IsTrailing));
    }

    [TestMethod]
    [Requirement("FR-LYT-206")]
    public void WhereDirectionsMeet_AnOffsetHasTwoPlaces()
    {
        // a b, then the Hebrew letters from right to left, then c.
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, Paragraphs(null, "ab\u05D0\u05D1c"));

        Assert.AreEqual("0:0 1:5 2:10 2:20R 3:15R 4:10R 4:20 5:25", Carets(layout, 0));
        Assert.AreEqual(20f, layout.GetCaret(0, 2)!.Value.X, 1e-3f);
        Assert.AreEqual(10f, layout.GetCaret(0, 2, afterPrevious: true)!.Value.X, 1e-3f);
        Assert.AreEqual(3, layout.HitTest(new PointF(14, 5)).Start);
        Assert.AreEqual(3, layout.HitTest(new PointF(14, 5)).CaretOffset);
        Assert.AreEqual(4, layout.HitTest(new PointF(11, 5)).CaretOffset);
    }

    [TestMethod]
    public void SpacesBehindTheLine_HaveCarets()
    {
        TextLayout layout = LayOut(s_font, 12, 40, NoInsets, Paragraphs(null, "ab  cd"));

        Assert.AreEqual("0:0 1:5 2:10 3:12.5 4:15", Carets(layout, 0));
        Assert.AreEqual("4:0 5:5 6:10", Carets(layout, 1));
    }

    [TestMethod]
    public void OffsetOfALineBreak_IsAtTheNextLineOrAtTheEndOfTheLine()
    {
        TextLayout layout = LayOut(s_font, 12, 40, NoInsets, Paragraphs(null, "abcd"));

        Assert.AreEqual((1, 0f), Place(layout.GetCaret(0, 2)));
        Assert.AreEqual((0, 10f), Place(layout.GetCaret(0, 2, afterPrevious: true)));
        Assert.AreEqual((1, 10f), Place(layout.GetCaret(0, 99)));
    }

    [TestMethod]
    public void EmptyLines_HaveOneCaret()
    {
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, [Paragraph(null), Paragraph(new LayoutParagraphStyle { RightToLeft = true, Alignment = LayoutAlignment.Right })]);

        Assert.AreEqual("0:0", Carets(layout, 0));
        Assert.AreEqual("0:100R", Carets(layout, 1));
        Assert.AreEqual((1, 100f), Place(layout.GetCaret(1, 0)));
    }

    [TestMethod]
    public void LineBreakCharacter_PutsTheCaretOnTheNextLine()
    {
        LayoutRunStyle style = Style("Latin");
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, Paragraph(null, ("ab", style), ("\v", style), ("c", style)));

        Assert.AreEqual((0, 10f), Place(layout.GetCaret(0, 2)));
        Assert.AreEqual((1, 0f), Place(layout.GetCaret(0, 3)));
    }

    [TestMethod]
    public void VerticalText_HasItsCharactersDownThePage()
    {
        // The lines run down and start at the right side of the 40 pt wide rectangle.
        TextLayout layout = LayOut(s_font, 40, 100, NoInsets with { VerticalType = LayoutVerticalType.Vertical }, Paragraphs(null, "ab c"));
        Assert.IsTrue(Matrix3x2.Invert(layout.FrameTransform, out Matrix3x2 inverse));

        var onC = Vector2.Transform(new Vector2(34, 14), inverse);
        Assert.AreEqual((3, false), (layout.HitTest(new PointF(onC.X, onC.Y)).Start, layout.HitTest(new PointF(onC.X, onC.Y)).IsTrailing));
        TextCaret caret = layout.GetCaret(0, 3)!.Value;
        var place = Vector2.Transform(new Vector2(caret.X, caret.Top), layout.FrameTransform);
        Assert.AreEqual((40f, 12.5f), (MathF.Round(place.X, 3), MathF.Round(place.Y, 3)));
    }

    [TestMethod]
    public void OtherParagraphsAndLines_AreRejected()
    {
        TextLayout layout = LayOut(s_font, 100, 40, NoInsets, Paragraphs(null, "ab"));

        Assert.IsNull(layout.GetCaret(1, 0));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCarets(1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCarets(-1));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => layout.GetCaret(0, -1));
    }

    private static (int Line, float X) Place(TextCaret? caret)
    {
        Assert.IsNotNull(caret);
        return (caret.Value.LineIndex, MathF.Round(caret.Value.X, 3));
    }

    private static string Carets(TextLayout layout, int line)
    {
        return string.Join(' ', layout.GetCarets(line).Select(static c => string.Create(CultureInfo.InvariantCulture, $"{c.Offset}:{MathF.Round(c.X, 2)}{(c.IsRightToLeft ? "R" : string.Empty)}")));
    }

    /// <summary>A GSUB table whose <c>liga</c> makes one ligature.</summary>
    private static byte[] Ligature(int first, int[] rest, int ligature)
    {
        return LayoutTestData.LayoutTable(
            [("liga", [0])],
            [
                LayoutTestData.Lookup(4, 0, w =>
                {
                    int subtable = w.Position;
                    w.U16(1);
                    int coverage = w.Offset16();
                    w.U16(1);
                    int setField = w.Offset16();
                    w.Here16(coverage, subtable);
                    w.Coverage1(first);
                    w.Here16(setField, subtable);
                    int set = w.Position;
                    w.U16(1);
                    int ligatureField = w.Offset16();
                    w.Here16(ligatureField, set);
                    w.U16(ligature, rest.Length + 1).U16(rest);
                }),
            ]);
    }
}
