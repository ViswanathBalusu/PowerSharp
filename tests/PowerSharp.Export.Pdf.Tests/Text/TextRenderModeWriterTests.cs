// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Export.Pdf.Text;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;
using Path = PowerSharp.Graphics.Paths.Path;
using System;
using System.Linq;

namespace PowerSharp.Export.Pdf.Tests.Text;

/// <summary>T27.10.03: rendering modes, synthetic bold and glyph clips.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TextRenderModeWriterTests
{
    private static readonly SolidPaint s_clear = new(new ColorF(1f, 0f, 0f, 0f));
    private static readonly SolidPaint s_half = new(new ColorF(1f, 0f, 0f, 0.5f));
    private static readonly SolidPaint s_blue = new(new ColorF(0f, 0f, 1f, 1f));
    private static readonly StrokeStyle s_line = new(2f, StrokeCap.Flat, StrokeJoin.Round);

    private static LinearGradientPaint Gradient()
    {
        return new LinearGradientPaint(
            new PointF(50f, 0f),
            new PointF(70f, 0f),
            GradientStops.Create([new GradientStop(0f, new ColorF(1f, 0f, 0f, 1f)), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]));
    }

    [TestMethod]
    [Requirement("FR-PDF-206")]
    public void Choose_GivesTheModeOfThePaints()
    {
        Check(TextFiles.Red, null, false, TextRenderMode.Fill);
        Check(null, s_blue, false, TextRenderMode.Stroke);
        Check(TextFiles.Red, s_blue, false, TextRenderMode.FillStroke);
        Check(null, null, false, TextRenderMode.Invisible);
        Check(Gradient(), null, false, TextRenderMode.Clip);
        Check(Gradient(), s_blue, false, TextRenderMode.Clip, strokeAfter: true);
        Check(TextFiles.Red, null, true, TextRenderMode.FillStroke);

        // The fill must not show through the stroke, or the stroke through the fill.
        Check(s_half, s_blue, false, TextRenderMode.Fill, strokeAfter: true);
        Assert.IsTrue(TextRenderModeWriter.Choose(s_half, null, null, 1f, isBold: true).AsOutline);
        Assert.IsTrue(TextRenderModeWriter.Choose(Gradient(), null, null, 1f, isBold: true).AsOutline);

        static void Check(Paint? fill, Paint? strokePaint, bool isBold, TextRenderMode mode, bool strokeAfter = false)
        {
            Assert.AreEqual(new TextPaintPlan(false, mode, strokeAfter), TextRenderModeWriter.Choose(fill, strokePaint is null ? null : s_line, strokePaint, 1f, isBold));
        }
    }

    [TestMethod]
    [Requirement("FR-PDF-198")]
    public void SyntheticBold_StrokesInTheColorOfTheFill()
    {
        // 0.03 em at size 10.
        string content = Content(TextFiles.Run([1, 2], "AB", style: new SyntheticStyle(0.03f, 0f)), TextFiles.Red);
        Assert.Contains("1 0 0 rg\n", content);
        Assert.Contains("1 0 0 RG\n", content);
        Assert.Contains("\n0.3 w\n", content);
        Assert.Contains("\n1 j\n", content);
        Assert.Contains("2 Tr\nBT\n", content);
    }

    [TestMethod]
    public void OutlinedText_StrokesTheGlyphs()
    {
        string content = Content(TextFiles.Run([1, 2], "AB"), null, s_line, s_blue);
        Assert.Contains("0 0 1 RG\n", content);
        Assert.Contains("1 Tr\nBT\n", content);
    }

    [TestMethod]
    [Requirement("FR-PDF-207")]
    public void TransparentText_IsInvisibleAndExtracts()
    {
        byte[] file = TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 2], "AB"), s_clear));
        Assert.Contains("3 Tr\nBT\n", TextFiles.Content(file));
        Assert.AreEqual("AB", TextFiles.Extract(file).Text.Trim());
    }

    [TestMethod]
    [Requirement("FR-PDF-206")]
    public void GradientText_ClipsAndExtractsOnce()
    {
        byte[] file = TextFiles.Write(TextFiles.Page(TextFiles.Run([1, 2], "AB"), Gradient()));
        PageText page = TextFiles.Extract(file);
        Assert.AreEqual("AB", page.Text.Trim());
        Assert.IsTrue(page.Codes.All(static code => code.Mode == 7));
        Assert.Contains("\nsh\n", TextFiles.Content(file).Replace(" sh\n", "\nsh\n", StringComparison.Ordinal));
    }

    [TestMethod]
    [Requirement("SR-PDF-022")]
    public void GlyphClip_LastsUntilItsRestore()
    {
        GlyphRun run = TextFiles.Run([1, 2], "AB");
        byte[] file = TextFiles.Write(TextFiles.Page(builder =>
        {
            builder.PushClipGlyphs(builder.AddGlyphRun(run));
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(s_blue));
            builder.PopClip();
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(TextFiles.Red));
        }));
        string content = TextFiles.Content(file);
        int clip = content.IndexOf("q\n7 Tr\nBT\n", StringComparison.Ordinal);
        int blue = content.IndexOf("0 0 1 rg", StringComparison.Ordinal);
        int restore = content.IndexOf("\nQ\n", blue, StringComparison.Ordinal);
        int red = content.IndexOf("1 0 0 rg", StringComparison.Ordinal);
        Assert.IsTrue(clip >= 0 && clip < blue && blue < restore && restore < red, content);
        Assert.AreEqual("AB", TextFiles.Extract(file).Text.Trim());
    }

    [TestMethod]
    [Requirement("SR-PDF-022")]
    public void GlyphClipWithTheSameRunDrawnInside_HasTheTextOnce()
    {
        GlyphRun run = TextFiles.Run([1, 2], "AB");
        byte[] file = TextFiles.Write(TextFiles.Page(builder =>
        {
            GlyphRunId id = builder.AddGlyphRun(run);
            builder.PushClipGlyphs(id);
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(s_blue));
            builder.PopClip();
            builder.DrawGlyphRun(id, null, builder.AddStroke(s_line), builder.AddPaint(TextFiles.Red));
        }));
        Assert.AreEqual("AB", TextFiles.Extract(file).Text.Trim());
    }

    [TestMethod]
    public void GlyphClipWithoutOutlines_LetsNothingThrough()
    {
        // A viewer that finds no outline in a clipping text object would not clip at all.
        string content = TextFiles.Content(TextFiles.Write(TextFiles.Page(builder =>
        {
            builder.PushClipGlyphs(builder.AddGlyphRun(TextFiles.Run([5], " ")));
            builder.FillPath(builder.AddPath(Square()), builder.AddPaint(s_blue));
            builder.PopClip();
        })));
        Assert.DoesNotContain("7 Tr", content);
        Assert.Contains("W n", content.Replace("W\nn", "W n", StringComparison.Ordinal));
    }

    private static string Content(GlyphRun run, Paint? fill, StrokeStyle? stroke = null, Paint? strokePaint = null)
    {
        return TextFiles.Content(TextFiles.Write(TextFiles.Page(run, fill, stroke, strokePaint)));
    }

    private static Path Square()
    {
        return new PathBuilder().MoveTo(new(40, 80)).LineTo(new(90, 80)).LineTo(new(90, 110)).LineTo(new(40, 110)).Close().ToPath();
    }
}
