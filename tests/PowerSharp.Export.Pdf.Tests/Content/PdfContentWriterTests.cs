// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Text;
using PowerSharp.Export.Pdf.Content;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Colors;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Tests.Content;

/// <summary>
/// Tests of the content-stream writer and its graphics-state tracker (T27.01.07): golden operator text per command, folding and
/// re-writing of scopes, redundant-state suppression and its restoration on <c>Q</c>, exact quadratic-to-cubic conversion, rectangles,
/// the depth-limit signal and the dashed-stroke outline conversion. Expected texts are written by hand from ISO 32000-2 sections 8.2
/// to 8.5 and spec 27 section 4.4; the outline checks test geometric facts of the stroke, not the bytes of the outline.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class PdfContentWriterTests
{
    private static readonly PdfContentWriterSettings s_lines = new() { OneOperatorPerLine = true };
    private static readonly ColorF s_red = new(1, 0, 0, 1);
    private static readonly ColorF s_blue = new(0, 0, 1, 1);
    private static readonly Path s_rect = Rect(0, 0, 100, 50);
    private static readonly Path s_clip = Rect(0, 0, 10, 10);
    private static readonly Path s_line = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(10, 0)).ToPath();

    private const string RectFill = "1 0 0 rg\n0 0 100 50 re\nf\n";

    private static Path Rect(float x, float y, float width, float height)
    {
        return new PathBuilder()
            .MoveTo(new Vector2(x, y))
            .LineTo(new Vector2(x + width, y))
            .LineTo(new Vector2(x + width, y + height))
            .LineTo(new Vector2(x, y + height))
            .Close()
            .ToPath();
    }

    private static Path Polygon(bool close, params float[] coordinates)
    {
        var builder = new PathBuilder();
        builder.MoveTo(new Vector2(coordinates[0], coordinates[1]));
        for (int index = 2; index < coordinates.Length; index += 2)
        {
            builder.LineTo(new Vector2(coordinates[index], coordinates[index + 1]));
        }

        if (close)
        {
            builder.Close();
        }

        return builder.ToPath();
    }

    private static string Render(Action<PdfContentWriter> write, PdfContentWriterSettings? settings = null)
    {
        using PooledBufferWriter output = new(initialCapacity: 1);
        var writer = new PdfContentWriter(output, settings ?? s_lines);
        write(writer);
        writer.Finish();
        return Encoding.ASCII.GetString(output.WrittenSpan);
    }

    // Page flip and transforms ----------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-050")]
    public void BeginPage_WritesTheFlipFirst()
    {
        Assert.AreEqual("1 0 0 -1 0 792 cm\n", Render(static w => w.BeginPage(792)));
        Assert.AreEqual("1 0 0 -1 0 540.5 cm\n", Render(static w => w.BeginPage(540.5)));
    }

    [TestMethod]
    [Requirement("FR-PDF-050")]
    public void BeginPage_AfterContent_Throws()
    {
        using PooledBufferWriter output = new();
        var writer = new PdfContentWriter(output, s_lines);
        writer.FillPath(s_rect, FillRule.NonZero, s_red);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => writer.BeginPage(792));
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PdfContentWriter(output).BeginPage(double.NaN));
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    [Requirement("SR-PDF-020")]
    public void PushTransform_WithFill_WritesQCmAndQ()
    {
        string text = Render(static w =>
        {
            Assert.IsTrue(w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20)));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
        });

        Assert.AreEqual("q\n1 0 0 1 10 20 cm\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    public void ConsecutiveTransforms_AreFoldedIntoOneCm()
    {
        // p × scale × translate: x' = 2x + 10, y' = 3y + 20.
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            _ = w.TryPushTransform(Matrix3x2.CreateScale(2, 3));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.PopTransform();
        });

        Assert.AreEqual("q\n2 0 0 3 10 20 cm\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    public void FoldedTransform_AfterInnerPop_IsWrittenAgain()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            _ = w.TryPushTransform(Matrix3x2.CreateScale(2, 3));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
        });

        // The color was set inside the first q, so Q forgets it and the second fill sets it again.
        Assert.AreEqual("q\n2 0 0 3 10 20 cm\n" + RectFill + "Q\nq\n1 0 0 1 10 20 cm\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-050")]
    [Requirement("FR-PDF-057")]
    public void NestedTransforms_WithPaintBetween_NestQAndKeepTheInheritedColor()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            _ = w.TryPushTransform(Matrix3x2.CreateScale(2, 3));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.PopTransform();
        });

        Assert.AreEqual("q\n1 0 0 1 10 20 cm\n" + RectFill + "q\n2 0 0 3 0 0 cm\n0 0 100 50 re\nf\nQ\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    public void ScopesWithoutDrawing_AndIdentityTransforms_WriteNothing()
    {
        Assert.AreEqual(string.Empty, Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            _ = w.TryPushClip(s_clip, FillRule.NonZero);
            w.PopClip();
            w.PopTransform();
        }));

        Assert.AreEqual(RectFill, Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateScale(2));
            _ = w.TryPushTransform(Matrix3x2.CreateScale(0.5f));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.PopTransform();
        }));
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    public void TransformsThatCancel_AfterInnerPop_WriteTheRemainingTransform()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateScale(2));
            _ = w.TryPushTransform(Matrix3x2.CreateScale(0.5f));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
        });

        // The first fill needs no q, so its color stays in effect for the second.
        Assert.AreEqual(RectFill + "q\n2 0 0 2 0 0 cm\n0 0 100 50 re\nf\nQ\n", text);
    }

    // Clips ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-052")]
    [Requirement("SR-PDF-021")]
    [DataRow(FillRule.NonZero, "W")]
    [DataRow(FillRule.EvenOdd, "W*")]
    public void PushClip_WritesQPathClipAndN(FillRule rule, string clipOperator)
    {
        string text = Render(w =>
        {
            Assert.IsTrue(w.TryPushClip(s_clip, rule));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopClip();
        });

        Assert.AreEqual("q\n0 0 10 10 re\n" + clipOperator + "\nn\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-052")]
    public void Clip_TakesTheTransformBelowIntoItsQ_AndTheTransformReturnsAfterThePop()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            _ = w.TryPushClip(s_clip, FillRule.NonZero);
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopClip();
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
        });

        Assert.AreEqual(
            "q\n1 0 0 1 10 20 cm\n0 0 10 10 re\nW\nn\n" + RectFill + "Q\n" +
            "q\n1 0 0 1 10 20 cm\n" + RectFill + "Q\n",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-052")]
    public void TransformInsideClip_GetsItsOwnQ_SoTheClipIsNeverWrittenTwice()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushClip(s_clip, FillRule.NonZero);
            _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopTransform();
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopClip();
        });

        Assert.AreEqual("q\n0 0 10 10 re\nW\nn\nq\n1 0 0 1 10 20 cm\n" + RectFill + "Q\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-052")]
    public void EmptyClipPath_ClipsWithAnEmptyRectangle()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushClip(Path.Empty, FillRule.NonZero);
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.PopClip();
        });

        Assert.AreEqual("q\n0 0 0 0 re\nW\nn\n" + RectFill + "Q\n", text);
    }

    [TestMethod]
    [Requirement("SR-PDF-024")]
    public void SaveScope_WithClipCmAndRawOperator_WritesTheShadingForm()
    {
        string text = Render(static w =>
        {
            Assert.IsTrue(w.TrySaveState());
            w.ClipPath(s_clip, FillRule.EvenOdd);
            w.Concatenate(Matrix3x2.CreateScale(2));
            w.WriteNameOperand("Sh1"u8);
            w.WriteOperator("sh"u8);
            w.RestoreState();
        });

        Assert.AreEqual("q\n0 0 10 10 re\nW*\nn\n2 0 0 2 0 0 cm\n/Sh1 sh\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-051")]
    public void RawOperator_InsidePendingTransform_WritesTheScopeFirst()
    {
        string text = Render(static w =>
        {
            _ = w.TryPushTransform(new Matrix3x2(100, 0, 0, 50, 5, 6));
            w.WriteNameOperand("Im1"u8);
            w.WriteOperator("Do"u8);
            w.PopTransform();
        });

        Assert.AreEqual("q\n100 0 0 50 5 6 cm\n/Im1 Do\nQ\n", text);
    }

    // Paths ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void PathVerbs_MapToMoveLineCurveAndClose()
    {
        var path = new PathBuilder()
            .MoveTo(new Vector2(1, 2))
            .LineTo(new Vector2(3, 4))
            .CubicTo(new Vector2(5, 6), new Vector2(7, 8), new Vector2(9, 10))
            .Close()
            .MoveTo(new Vector2(-1.5f, 0.25f))
            .LineTo(new Vector2(2, 2))
            .ToPath();

        string text = Render(w => w.FillPath(path, FillRule.NonZero, new ColorF(0, 0, 0, 1)));
        Assert.AreEqual("0 0 0 rg\n1 2 m\n3 4 l\n5 6 7 8 9 10 c\nh\n-1.5 0.25 m\n2 2 l\nf\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void QuadTo_BecomesTheDegreeElevatedCubic()
    {
        // Control points (P0 + 2Q) / 3 and (P2 + 2Q) / 3: (0, 0), (3, 6), (9, 0) give (2, 4) and (5, 4) exactly.
        var exact = new PathBuilder().MoveTo(new Vector2(0, 0)).QuadTo(new Vector2(3, 6), new Vector2(9, 0)).ToPath();
        Assert.AreEqual("0 0 m\n2 4 5 4 9 0 c\nS\n", Render(w => w.StrokePath(exact, new StrokeStyle(1), s_blue))[9..]);

        // (0, 0), (1, 1), (2, 0) give (2/3, 2/3) and (4/3, 2/3), rounded to four decimals.
        var thirds = new PathBuilder().MoveTo(new Vector2(0, 0)).QuadTo(new Vector2(1, 1), new Vector2(2, 0)).ToPath();
        Assert.AreEqual("0 0 m\n0.6667 0.6667 1.3333 0.6667 2 0 c\nS\n", Render(w => w.StrokePath(thirds, new StrokeStyle(1), s_blue))[9..]);

        // The quadratic starts at the current point of the previous segment: (3, 3), (6, 6), (9, 3) give (5, 5) and (7, 5).
        var chained = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(3, 3)).QuadTo(new Vector2(6, 6), new Vector2(9, 3)).ToPath();
        Assert.AreEqual("0 0 m\n3 3 l\n5 5 7 5 9 3 c\nS\n", Render(w => w.StrokePath(chained, new StrokeStyle(1), s_blue))[9..]);
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    [DataRow(false, "0 0 10 5 re\nf\n")]
    [DataRow(true, "0 0 10 5 re\nS\n")]
    public void HorizontalFirstRectangle_IsWrittenAsRe(bool stroke, string expected)
    {
        Path path = Polygon(true, 0, 0, 10, 0, 10, 5, 0, 5);
        Assert.AreEqual(expected, PaintBody(path, stroke));
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void RectangleWithNegativeExtent_KeepsItsDirection()
    {
        Path path = Polygon(true, 10, 0, 0, 0, 0, 5, 10, 5);
        Assert.AreEqual("10 0 -10 5 re\nS\n", PaintBody(path, stroke: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void VerticalFirstRectangle_IsReForFillsButKeepsItsStartPointForStrokes()
    {
        // Filled, the cycle p0 (0,0), p1 (0,10), p2 (20,10), p3 (20,0) is written from p3: (20,0) → (0,0) → (0,10) → (20,10).
        Path path = Polygon(true, 0, 0, 0, 10, 20, 10, 20, 0);
        Assert.AreEqual("20 0 -20 10 re\nf\n", PaintBody(path, stroke: false));
        Assert.AreEqual("0 0 m\n0 10 l\n20 10 l\n20 0 l\nh\nS\n", PaintBody(path, stroke: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void RectangleWithExplicitReturn_IsReForFillsOnly()
    {
        Path path = Polygon(true, 0, 0, 10, 0, 10, 5, 0, 5, 0, 0);
        Assert.AreEqual("0 0 10 5 re\nf\n", PaintBody(path, stroke: false));
        Assert.AreEqual("0 0 m\n10 0 l\n10 5 l\n0 5 l\n0 0 l\nh\nS\n", PaintBody(path, stroke: true));
    }

    [TestMethod]
    [Requirement("FR-PDF-053")]
    public void OpenOrSlantedQuadrilaterals_AreNotRectangles()
    {
        Assert.AreEqual("0 0 m\n10 0 l\n10 5 l\n0 5 l\nf\n", PaintBody(Polygon(false, 0, 0, 10, 0, 10, 5, 0, 5), stroke: false));
        Assert.AreEqual("5 0 m\n10 5 l\n5 10 l\n0 5 l\nh\nf\n", PaintBody(Polygon(true, 5, 0, 10, 5, 5, 10, 0, 5), stroke: false));
    }

    [TestMethod]
    [Requirement("FR-PDF-054")]
    public void EmptyPath_DrawsNothing()
    {
        Assert.AreEqual(string.Empty, Render(static w =>
        {
            w.FillPath(Path.Empty, FillRule.NonZero, s_red);
            w.StrokePath(Path.Empty, new StrokeStyle(3), s_red);
            w.FillAndStrokePath(Path.Empty, FillRule.NonZero, s_red, new StrokeStyle(3), s_blue);
        }));
    }

    // Fills and strokes ------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-054")]
    [Requirement("SR-PDF-024")]
    public void FillPath_WritesColorPathAndFillOperator()
    {
        Assert.AreEqual(RectFill, Render(static w => w.FillPath(s_rect, FillRule.NonZero, s_red)));
        Assert.AreEqual(
            "0.5 0.25 0.125 rg\n0 0 100 50 re\nf*\n",
            Render(static w => w.FillPath(s_rect, FillRule.EvenOdd, new ColorF(0.5f, 0.25f, 0.125f, 0.3f))));

        // Components outside [0, 1] are clipped.
        Assert.AreEqual("1 0 0.3333 rg\n0 0 100 50 re\nf\n", Render(static w => w.FillPath(s_rect, FillRule.NonZero, new ColorF(1.5f, -2f, 1f / 3f, 1))));
    }

    [TestMethod]
    [Requirement("FR-PDF-055")]
    [Requirement("SR-PDF-025")]
    public void StrokePath_WritesTheChangedLineParametersColorPathAndS()
    {
        var style = new StrokeStyle(2, StrokeCap.Round, StrokeJoin.Bevel, 4, [3, 2], 1);
        Assert.AreEqual(
            "2 w\n1 J\n2 j\n4 M\n[3 2] 1 d\n0 0 1 RG\n0 0 m\n10 0 l\nS\n",
            Render(w => w.StrokePath(s_line, style, s_blue)));

        // The defaults of a new page (width 1, butt caps, miter joins, limit 10, solid) are not written.
        Assert.AreEqual("0 0 1 RG\n0 0 m\n10 0 l\nS\n", Render(static w => w.StrokePath(s_line, new StrokeStyle(1), s_blue)));
        Assert.AreEqual("2 J\n1 j\n0 0 1 RG\n0 0 m\n10 0 l\nS\n", Render(static w => w.StrokePath(s_line, new StrokeStyle(1, StrokeCap.Square, StrokeJoin.Round), s_blue)));
    }

    [TestMethod]
    [Requirement("FR-PDF-055")]
    public void Hairline_IsWrittenAsZeroWidth()
    {
        Assert.AreEqual("0 w\n0 0 1 RG\n0 0 m\n10 0 l\nS\n", Render(static w => w.StrokePath(s_line, StrokeStyle.Hairline, s_blue)));
    }

    [TestMethod]
    [Requirement("SR-PDF-025")]
    [DataRow(-1f, "[3 2] 4 d")]
    [DataRow(6f, "[3 2] 1 d")]
    [DataRow(0.5f, "[3 2] 0.5 d")]
    public void DashPhase_IsReducedIntoThePatternLength(float offset, string expected)
    {
        var style = new StrokeStyle(1, dashArray: [3, 2], dashOffset: offset);
        Assert.AreEqual(expected + "\n0 0 1 RG\n0 0 m\n10 0 l\nS\n", Render(w => w.StrokePath(s_line, style, s_blue)));
    }

    [TestMethod]
    [Requirement("FR-PDF-058")]
    [DataRow(FillRule.NonZero, "B")]
    [DataRow(FillRule.EvenOdd, "B*")]
    public void FillAndStrokePath_WritesOneMergedOperation(FillRule rule, string paintOperator)
    {
        Path path = Rect(0, 0, 10, 5);
        string text = Render(w => w.FillAndStrokePath(path, rule, s_red, new StrokeStyle(2), s_blue));
        Assert.AreEqual("2 w\n1 0 0 rg\n0 0 1 RG\n0 0 10 5 re\n" + paintOperator + "\n", text);
    }

    // Graphics-state tracking ------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void RepeatedState_IsNotWrittenAgain()
    {
        var style = new StrokeStyle(2, StrokeCap.Round, StrokeJoin.Bevel, 4, [3, 2], 1);
        string text = Render(w =>
        {
            w.StrokePath(s_line, style, s_blue);
            w.StrokePath(s_line, new StrokeStyle(2, StrokeCap.Round, StrokeJoin.Bevel, 4, [3, 2], 1), s_blue);
            w.FillPath(s_rect, FillRule.NonZero, s_red);
            w.FillPath(s_rect, FillRule.NonZero, s_red);
        });

        Assert.AreEqual(
            "2 w\n1 J\n2 j\n4 M\n[3 2] 1 d\n0 0 1 RG\n0 0 m\n10 0 l\nS\n" +
            "0 0 m\n10 0 l\nS\n" +
            RectFill +
            "0 0 100 50 re\nf\n",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void ValuesThatPrintTheSame_AreTheSameState()
    {
        string text = Render(static w =>
        {
            w.SetFillColor(new ColorF(0.50001f, 0, 0, 1));
            w.SetFillColor(new ColorF(0.49999f, 0, 0, 1));
            w.SetFillColor(new ColorF(0.4999f, 0, 0, 1));
        });

        Assert.AreEqual("0.5 0 0 rg\n0.4999 0 0 rg\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void StateSetInsideQ_IsForgottenAfterQ()
    {
        var wide = new StrokeStyle(2);
        string text = Render(w =>
        {
            Assert.IsTrue(w.TrySaveState());
            w.StrokePath(s_line, wide, s_blue);
            w.RestoreState();
            w.StrokePath(s_line, wide, s_blue);
            w.StrokePath(s_line, new StrokeStyle(1), s_blue);
        });

        Assert.AreEqual(
            "q\n2 w\n0 0 1 RG\n0 0 m\n10 0 l\nS\nQ\n" +
            "2 w\n0 0 1 RG\n0 0 m\n10 0 l\nS\n" +
            "1 w\n0 0 m\n10 0 l\nS\n",
            text);
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void FormStream_StartsWithUnknownState()
    {
        var settings = new PdfContentWriterSettings { OneOperatorPerLine = true, InheritsGraphicsState = true };
        Assert.AreEqual(
            "1 w\n0 J\n0 j\n10 M\n[] 0 d\n0 0 1 RG\n0 0 m\n10 0 l\nS\n",
            Render(static w => w.StrokePath(s_line, new StrokeStyle(1), s_blue), settings));
    }

    [TestMethod]
    [Requirement("FR-PDF-057")]
    public void ExtGState_IsWrittenOnlyWhenItChanges()
    {
        string text = Render(static w =>
        {
            w.SetExtGState("GS1");
            w.SetExtGState("GS1");
            w.SetExtGState("GS2");
            w.SetExtGState("GS1");
            _ = w.TrySaveState();
            w.SetExtGState("GS3");
            w.RestoreState();
            w.SetExtGState("GS1");
            w.SetExtGState("GS3");
        });

        Assert.AreEqual("/GS1 gs\n/GS2 gs\n/GS1 gs\nq\n/GS3 gs\nQ\n/GS3 gs\n", text);
    }

    // Depth limit ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-066")]
    public void PushBeyondTheDepthLimit_ReturnsFalseAndOpensNothing()
    {
        var settings = new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 2 };
        string text = Render(
            static w =>
            {
                Assert.IsTrue(w.TryPushClip(s_clip, FillRule.NonZero));
                Assert.IsTrue(w.TryPushClip(s_clip, FillRule.NonZero));
                Assert.IsFalse(w.TryPushClip(s_clip, FillRule.NonZero));
                Assert.IsFalse(w.TryPushTransform(Matrix3x2.CreateTranslation(1, 1)));
                Assert.IsFalse(w.TrySaveState());
                Assert.AreEqual(2, w.ScopeDepth);
                w.FillPath(s_rect, FillRule.NonZero, s_red);
                Assert.AreEqual(2, w.SaveDepth);
                w.PopClip();
                w.PopClip();
            },
            settings);

        Assert.AreEqual("q\n0 0 10 10 re\nW\nn\nq\n0 0 10 10 re\nW\nn\n" + RectFill + "Q\nQ\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-066")]
    public void FoldedTransforms_UseOneLevelOfTheDepthLimit()
    {
        var settings = new PdfContentWriterSettings { OneOperatorPerLine = true, MaxSaveDepth = 1 };
        string text = Render(
            static w =>
            {
                for (int index = 0; index < 40; index++)
                {
                    Assert.IsTrue(w.TryPushTransform(Matrix3x2.CreateTranslation(1, 0)));
                }

                w.FillPath(s_rect, FillRule.NonZero, s_red);
                Assert.AreEqual(1, w.SaveDepth);

                // Another q inside the written one would be level 2.
                Assert.IsFalse(w.TryPushClip(s_clip, FillRule.NonZero));
                Assert.IsFalse(w.TryPushTransform(Matrix3x2.CreateTranslation(1, 0)));
                for (int index = 0; index < 40; index++)
                {
                    w.PopTransform();
                }
            },
            settings);

        Assert.AreEqual("q\n1 0 0 1 40 0 cm\n" + RectFill + "Q\n", text);
    }

    // Dashed-stroke outline conversion ---------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-056")]
    public void DashedStrokeWithoutCapsOnDashes_IsFilledAsItsOutline()
    {
        // Dashes of 4 with gaps of 4 along x = 0..20: [0, 4], [8, 12], [16, 20]. Round caps of radius 1 only at the subpath ends.
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(20, 0)).ToPath();
        var style = new StrokeStyle(2, StrokeCap.Round, dashArray: [4, 4], capsOnDashes: false);
        Assert.IsTrue(PdfContentWriter.NeedsOutline(path, style));

        string text = Render(w => w.StrokePath(path, style, s_blue));
        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.AreEqual("0 0 1 rg", lines[0], "The outline is filled with the stroke color.");
        Assert.AreEqual("f", lines[^1]);
        CollectionAssert.DoesNotContain(lines, "S");
        Assert.IsFalse(lines.Any(static line => line.EndsWith(" d", StringComparison.Ordinal)), "No dash pattern is set.");

        List<double> xs = [];
        foreach (string line in lines)
        {
            string[] tokens = line.Split(' ');
            if (tokens[^1] is "m" or "l")
            {
                xs.Add(double.Parse(tokens[0], CultureInfo.InvariantCulture));
            }
        }

        Assert.IsTrue(xs.Count > 8);
        Assert.IsTrue(xs.Min() < -0.99 && xs.Min() > -1.0001, "The round cap at the start reaches x = -1.");
        Assert.IsTrue(xs.Max() > 20.99 && xs.Max() < 21.0001, "The round cap at the end reaches x = 21.");
        Assert.IsFalse(xs.Any(static x => x is > 4.001 and < 7.999), "The first dash ends flat at x = 4.");
        Assert.IsFalse(xs.Any(static x => x is > 12.001 and < 15.999), "The second dash ends flat at x = 12.");
    }

    [TestMethod]
    [Requirement("FR-PDF-056")]
    public void DashedStrokes_ThatPdfCapsTheSameWay_KeepTheDashOperator()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(20, 0)).ToPath();

        var capsOnDashes = new StrokeStyle(2, StrokeCap.Round, dashArray: [4, 4]);
        Assert.AreEqual("2 w\n1 J\n[4 4] 0 d\n0 0 1 RG\n0 0 m\n20 0 l\nS\n", Render(w => w.StrokePath(path, capsOnDashes, s_blue)));

        var flat = new StrokeStyle(2, StrokeCap.Flat, dashArray: [4, 4], capsOnDashes: false);
        Assert.IsFalse(PdfContentWriter.NeedsOutline(path, flat));
        Assert.AreEqual("2 w\n[4 4] 0 d\n0 0 1 RG\n0 0 m\n20 0 l\nS\n", Render(w => w.StrokePath(path, flat, s_blue)));

        var hairline = new StrokeStyle(0, StrokeCap.Round, dashArray: [4, 4], capsOnDashes: false);
        Assert.IsFalse(PdfContentWriter.NeedsOutline(path, hairline));
        Assert.AreEqual("0 w\n1 J\n[4 4] 0 d\n0 0 1 RG\n0 0 m\n20 0 l\nS\n", Render(w => w.StrokePath(path, hairline, s_blue)));
    }

    [TestMethod]
    [Requirement("FR-PDF-055")]
    public void SquareCappedZeroLengthSubpath_IsFilledAsASquare()
    {
        var dot = new PathBuilder().MoveTo(new Vector2(5, 5)).LineTo(new Vector2(5, 5)).ToPath();
        Assert.IsTrue(PdfContentWriter.NeedsOutline(dot, new StrokeStyle(2, StrokeCap.Square)));
        Assert.IsFalse(PdfContentWriter.NeedsOutline(dot, new StrokeStyle(2, StrokeCap.Round)));
        Assert.IsFalse(PdfContentWriter.NeedsOutline(s_line, new StrokeStyle(2, StrokeCap.Square)));

        string text = Render(w => w.StrokePath(dot, new StrokeStyle(2, StrokeCap.Square), s_blue));
        Assert.StartsWith("0 0 1 rg\n", text);
        Assert.EndsWith("\nf\n", text);
        Assert.DoesNotContain("\nS\n", text);
        Assert.Contains("4", text);
        Assert.Contains("6", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-056")]
    public void FillAndStroke_WithOutlinedStroke_IsWrittenAsTwoFills()
    {
        var path = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(20, 0)).LineTo(new Vector2(20, 20)).Close().ToPath();
        var style = new StrokeStyle(2, StrokeCap.Round, dashArray: [4, 4], capsOnDashes: false);
        string text = Render(w => w.FillAndStrokePath(path, FillRule.NonZero, s_red, style, s_blue));
        Assert.StartsWith("1 0 0 rg\n0 0 m\n20 0 l\n20 20 l\nh\nf\n0 0 1 rg\n", text);
        Assert.DoesNotContain("B", text);
    }

    // Output format ----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [Requirement("FR-PDF-067")]
    public void CompactMode_SeparatesOperatorsWithSpaces()
    {
        string text = Render(
            static w =>
            {
                w.BeginPage(792);
                _ = w.TryPushTransform(Matrix3x2.CreateTranslation(10, 20));
                w.FillPath(s_rect, FillRule.NonZero, s_red);
                w.PopTransform();
            },
            PdfContentWriterSettings.Default);

        Assert.AreEqual("1 0 0 -1 0 792 cm q 1 0 0 1 10 20 cm 1 0 0 rg 0 0 100 50 re f Q\n", text);
    }

    [TestMethod]
    [Requirement("FR-PDF-067")]
    public void CompactMode_BreaksLongLinesAfterAnOperator()
    {
        string text = Render(
            static w =>
            {
                for (int index = 0; index < 100; index++)
                {
                    w.FillPath(s_rect, FillRule.NonZero, s_red);
                }
            },
            PdfContentWriterSettings.Default);

        string[] lines = text.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.IsTrue(lines.Length > 5);
        foreach (string line in lines)
        {
            Assert.IsTrue(line.Length <= 220, line);
            Assert.IsTrue(line.EndsWith(" f", StringComparison.Ordinal) || line.EndsWith(" rg", StringComparison.Ordinal) || line.EndsWith(" re", StringComparison.Ordinal), line);
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-043")]
    public void ValuesBeyondTheRealLimit_AreClampedAndCounted()
    {
        var settings = new PdfContentWriterSettings { OneOperatorPerLine = true, MaxRealMagnitude = PdfContentWriterSettings.Pdf14MaxRealMagnitude };
        using PooledBufferWriter output = new();
        var writer = new PdfContentWriter(output, settings);
        writer.FillPath(Rect(-40000, 0, 80000, 10), FillRule.NonZero, s_red);
        Assert.AreEqual("1 0 0 rg\n-32767 0 32767 10 re\nf\n", Encoding.ASCII.GetString(output.WrittenSpan));
        Assert.AreEqual(2, writer.ClampedValueCount);
    }

    [TestMethod]
    [Requirement("FR-PDF-007")]
    public void Output_DoesNotDependOnTheCulture()
    {
        static string Draw()
        {
            return Render(static w =>
            {
                w.BeginPage(595.5);
                w.StrokePath(Rect(0.5f, 1.25f, 10.75f, -3.5f), new StrokeStyle(0.75f, dashArray: [1.5f, 0.5f]), new ColorF(0.25f, 0.5f, 0.75f, 1));
            });
        }

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            // The tests run with invariant globalization, so the foreign culture is a modified clone of the invariant one.
            var foreign = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            foreign.NumberFormat.NegativeSign = "−";
            foreign.NumberFormat.NumberDecimalSeparator = ",";
            foreign.NumberFormat.NumberGroupSeparator = ".";
            CultureInfo.CurrentCulture = foreign;
            string german = Draw();
            CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
            Assert.AreEqual(Draw(), german);
            Assert.AreEqual("1 0 0 -1 0 595.5 cm\n0.75 w\n[1.5 0.5] 0 d\n0.25 0.5 0.75 RG\n0.5 1.25 10.75 -3.5 re\nS\n", german);
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    // Misuse -----------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnbalancedOrMismatchedScopes_Throw()
    {
        using PooledBufferWriter output = new();
        var writer = new PdfContentWriter(output, s_lines);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.PopTransform);
        _ = writer.TryPushClip(s_clip, FillRule.NonZero);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.PopTransform);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.RestoreState);
        _ = Assert.ThrowsExactly<InvalidOperationException>(writer.Finish);
        writer.PopClip();
        writer.Finish();
    }

    [TestMethod]
    public void InvalidSettings_AreRejected()
    {
        using PooledBufferWriter output = new();
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PdfContentWriter(output, new PdfContentWriterSettings { MaxSaveDepth = 0 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PdfContentWriter(output, new PdfContentWriterSettings { MaxRealMagnitude = 1e12 }));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new PdfContentWriter(output, new PdfContentWriterSettings { OutlineTolerance = 0 }));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new PdfContentWriter(null!));
    }

    private static string PaintBody(Path path, bool stroke)
    {
        // Strip the color line, which is the same for every case.
        string text = Render(w =>
        {
            if (stroke)
            {
                w.StrokePath(path, new StrokeStyle(1), s_blue);
            }
            else
            {
                w.FillPath(path, FillRule.NonZero, s_red);
            }
        });

        return text[(text.IndexOf('\n', StringComparison.Ordinal) + 1)..];
    }
}
