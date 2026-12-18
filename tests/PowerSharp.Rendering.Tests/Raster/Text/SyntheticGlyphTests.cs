// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Testing;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Clipping;
using PowerSharp.Rendering.Raster.Text;
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Raster.Text.GlyphTestScenes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// Synthetic bold and oblique glyphs (T25.10.03, FR-RAS-091, FR-RAS-090): an emboldened glyph is its outline together with a round-joined
/// stroke of the bold width w, so it grows by w ÷ 2 on every side; the oblique skew is part of the glyph matrix about the baseline origin, so
/// a point h pixels above the baseline moves h × tan(angle) to the right; both enter the glyph mask key.
/// </summary>
/// <remarks>
/// Glyph 0 of the box-glyph face has no notches: at an em size of 40 with its origin at (20, 70) it is the box from (22, 42) to (42, 70),
/// 20 × 28 pixels. Most tests draw an unstyled run with <see cref="StyledGlyphExecutor"/>, which gives the renderer the style as a parameter;
/// the tests of T03.07.07 build a run that carries its <see cref="GlyphRun.SyntheticStyle"/> and draw it from the display list with the
/// ordinary executor, as every backend does.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-091")]
[Requirement("FR-RAS-090")]
[Requirement("FR-DLS-063")]
public sealed class SyntheticGlyphTests
{
    // 0.05 em at 40 points: a stroke 2 pixels wide, 1 pixel on each side.
    private const float BoldWidth = 0.05f;

    private static readonly float s_twelveDegrees = (float)(12d * Math.PI / 180d);

    private static readonly double s_tan12 = Math.Tan(s_twelveDegrees);

    private static readonly ColorF s_white = new(1f, 1f, 1f, 1f);

    private static byte[] Draw(SyntheticStyle style, params uint[] glyphs)
    {
        return Draw(style, 20f, 70f, out _, glyphs);
    }

    private static byte[] Draw(SyntheticStyle style, float originX, float originY, out Path clipOutline, params uint[] glyphs)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        GlyphRun run = HorizontalRun(BoxGlyphFontFace.Default, EmSize, originX, originY, 40f, glyphs);
        builder.DrawGlyphRun(builder.AddGlyphRun(run), builder.AddPaint(new SolidPaint(s_white)));
        var executor = new StyledGlyphExecutor(style);
        using var harness = new GlyphHarness();
        harness.Render(builder.Build(), executor);
        clipOutline = executor.ClipOutline!;
        return harness.Snapshot();
    }

    [TestMethod]
    public void TheRegularBox_CoversItsTwentyByTwentyEightPixels()
    {
        byte[] pixels = Draw(SyntheticStyle.None, 0u);

        Assert.AreEqual(560d, Area(pixels), 0.01);
        Assert.AreEqual(20d, Row(pixels, 55).Width, 0.01);
        Assert.AreEqual(32d, Row(pixels, 55).Centre, 0.001);
    }

    [TestMethod]
    public void AnEmboldenedBoxGlyph_GrowsByHalfTheBoldWidthOnEachSide()
    {
        byte[] pixels = Draw(new SyntheticStyle(BoldWidth, 0f), 0u);

        // Across the middle row and down the middle column the box now spans 21..43 and 41..71: one more pixel on each side.
        for (int x = 18; x < 47; x++)
        {
            Assert.AreEqual(x is >= 21 and < 43 ? 255d : 0d, Alpha(pixels, x, 55), 1d, $"Column {x} of row 55.");
        }

        for (int y = 38; y < 74; y++)
        {
            Assert.AreEqual(y is >= 41 and < 71 ? 255d : 0d, Alpha(pixels, 32, y), 1d, $"Row {y} of column 32.");
        }

        // The round joins make quarter discs of radius 1 at the corners: the corner pixel is π/4 covered, and the area is
        // 22 × 30 − (4 − π) square pixels.
        Assert.AreEqual(255d * Math.PI / 4d, Alpha(pixels, 21, 41), 3d, "The corner pixel is covered by a quarter disc.");
        Assert.AreEqual((22d * 30d) - (4d - Math.PI), Area(pixels), 0.5);
    }

    [TestMethod]
    public void ATwelveDegreeObliqueSkew_ShiftsTheTopEdgeByTanTimesTheHeight()
    {
        byte[] pixels = Draw(new SyntheticStyle(0f, s_twelveDegrees), 0u);

        // Row 69 spans the heights 0 to 1 above the baseline and row 43 the heights 26 to 27 (row 42, the top row, is left out: the
        // quantized em size may move the top edge by a few thousandths of a pixel); the centre of each row moves by its mid height times
        // tan 12°, so the box leans by tan 12° per pixel and its top edge, 28 pixels up, is 28 tan 12° ≈ 5.95 pixels to the right.
        (double bottomWidth, double bottom) = Row(pixels, 69);
        (double topWidth, double top) = Row(pixels, 43);
        double slope = (top - bottom) / 26d;

        Assert.AreEqual(20d, bottomWidth, 0.02, "A horizontal skew keeps the width of every row.");
        Assert.AreEqual(20d, topWidth, 0.02);
        Assert.AreEqual(32d + (0.5 * s_tan12), bottom, 0.02);
        Assert.AreEqual(32d + (26.5 * s_tan12), top, 0.03);
        Assert.AreEqual(28d * s_tan12, 28d * slope, 0.03);
        Assert.AreEqual(560d, Area(pixels), 0.5, "A skew keeps the area.");
    }

    [TestMethod]
    public void BoldAndOblique_Combine()
    {
        byte[] pixels = Draw(new SyntheticStyle(BoldWidth, s_twelveDegrees), 0u);

        // The emboldened box, 22 × 30 with rounded corners, skewed about the baseline: the rows keep their width of 22 pixels and lean by
        // tan 12° per pixel; the area is that of the emboldened box.
        (double lowWidth, double low) = Row(pixels, 65);
        (double highWidth, double high) = Row(pixels, 45);

        Assert.AreEqual(22d, lowWidth, 0.02);
        Assert.AreEqual(22d, highWidth, 0.02);
        Assert.AreEqual(32d + (4.5 * s_tan12), low, 0.02);
        Assert.AreEqual(20d * s_tan12, high - low, 0.03);
        Assert.AreEqual((22d * 30d) - (4d - Math.PI), Area(pixels), 0.5);
        Assert.AreEqual(0, Alpha(pixels, 32, 72), "The bold glyph grows one pixel below the baseline, not two.");
        Assert.AreNotEqual(0, Alpha(pixels, 32, 70));
    }

    [TestMethod]
    public void TheGlyphClipOfAStyledRun_CoversExactlyThePixelsOfItsFill()
    {
        // Three glyphs from an origin off the pixel grid, bold and oblique: the clip outline that PushClipGlyphs fills is made of the same
        // quantized vertices as the glyph fills, so filling it gives the same pixels.
        byte[] filled = Draw(new SyntheticStyle(BoldWidth, s_twelveDegrees), 20.3f, 70.6f, out Path outline, 0xA5A5, 0x1234, 0x0F0F);
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.FillPath(builder.AddPath(outline), builder.AddPaint(new SolidPaint(s_white)));
        using var clipped = new GlyphHarness();
        clipped.Render(builder.Build());

        Assert.IsTrue(Area(filled) > 3 * 500);
        CollectionAssert.AreEqual(filled, clipped.Snapshot());
    }

    // A run of the glyphs with the given style, built the way the text engine hands it over; the pen of the first glyph is at (20, 70).
    private static GlyphRun StyledRun(SyntheticStyle style, params uint[] glyphs)
    {
        float[] advances = new float[glyphs.Length];
        Array.Fill(advances, 40f);
        return GlyphRun.Create(
            BoxGlyphFontFace.Default,
            EmSize,
            glyphs,
            GlyphPositions.FromAdvances(advances),
            new PointF(20f, 70f),
            GlyphOrientation.Horizontal,
            0,
            null,
            new string('x', glyphs.Length),
            [.. glyphs.Select(static (_, i) => new GlyphCluster(i, 1))],
            new VerticalGlyphForm[glyphs.Length],
            style);
    }

    [TestMethod]
    public void AStyledRun_DrawnFromTheDisplayList_IsEmboldenedAndSkewedWithoutAParameter()
    {
        var style = new SyntheticStyle(BoldWidth, s_twelveDegrees);
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.DrawGlyphRun(builder.AddGlyphRun(StyledRun(style, 0u)), builder.AddPaint(new SolidPaint(s_white)));
        using var harness = new GlyphHarness();

        harness.Render(builder.Build());
        byte[] pixels = harness.Snapshot();

        // The pixels are those of the plain run drawn with the style given to the renderer, and those of the bold and oblique box: 22 × 30
        // pixels with rounded corners, leaning by tan 12° per pixel.
        CollectionAssert.AreEqual(Draw(style, 0u), pixels);
        Assert.AreEqual((22d * 30d) - (4d - Math.PI), Area(pixels), 0.5);
        Assert.AreEqual(22d, Row(pixels, 65).Width, 0.02);
        Assert.AreEqual(32d + (4.5 * s_tan12), Row(pixels, 65).Centre, 0.02);
        Assert.AreNotEqual(Area(Draw(SyntheticStyle.None, 0u)), Area(pixels));
    }

    [TestMethod]
    public void ARunWithoutAStyle_IsDrawnAsItsFaceHasIt()
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.DrawGlyphRun(builder.AddGlyphRun(StyledRun(SyntheticStyle.None, 0u)), builder.AddPaint(new SolidPaint(s_white)));
        using var harness = new GlyphHarness();

        harness.Render(builder.Build());

        CollectionAssert.AreEqual(Draw(SyntheticStyle.None, 0u), harness.Snapshot());
    }

    [TestMethod]
    public void TheGlyphClipOfAStyledRun_ComesFromTheStyleOfTheRun()
    {
        var style = new SyntheticStyle(BoldWidth, s_twelveDegrees);
        GlyphRun styled = StyledRun(style, 0u);
        Assert.AreEqual(style, GlyphClipBuilder.StyleOf(styled));
        Assert.AreEqual(SyntheticStyle.None, GlyphClipBuilder.StyleOf(StyledRun(SyntheticStyle.None, 0u)));

        // A fill of the whole surface under the clip of the run covers the pixels that the run itself covers.
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        PaintId white = builder.AddPaint(new SolidPaint(s_white));
        using (builder.ClipGlyphs(builder.AddGlyphRun(styled)))
        {
            builder.FillPath(builder.AddPath(Everything()), white);
        }

        using var clipped = new GlyphHarness();
        clipped.Render(builder.Build());
        byte[] pixels = clipped.Snapshot();

        CollectionAssert.AreEqual(Draw(style, 0u), pixels);
        Assert.AreEqual((22d * 30d) - (4d - Math.PI), Area(pixels), 0.5);
    }

    private static Path Everything()
    {
        return new PathBuilder()
            .MoveTo(new Vector2(0f, 0f))
            .LineTo(new Vector2(SurfaceSize, 0f))
            .LineTo(new Vector2(SurfaceSize, SurfaceSize))
            .LineTo(new Vector2(0f, SurfaceSize))
            .Close()
            .ToPath();
    }

    [TestMethod]
    public void MaskOutline_IsTheGlyphItself_OrItsEmboldenedOutline()
    {
        Path outline = BoxGlyphFontFace.Default.GetOutline(0x1234);

        Assert.AreSame(outline, SyntheticGlyphs.MaskOutline(outline, 0f));
        Assert.AreEqual(SyntheticStyle.EmboldenOutline(outline, BoldWidth), SyntheticGlyphs.MaskOutline(outline, BoldWidth));
    }

    [TestMethod]
    public void MaskKeys_DifferBetweenBoldAndRegularGlyphs_AndBetweenSkewedAndUprightOnes()
    {
        var upright = new Matrix3x2(40f, 0f, 0f, -40f, 20.3f, 70.6f);
        var skewed = new Matrix3x2(40f, 0f, (float)(40d * s_tan12), -40f, 20.3f, 70.6f);
        Assert.IsTrue(GlyphPlacement.TryCreate(in upright, Matrix3x2.Identity, out GlyphPlacement plain));
        Assert.IsTrue(GlyphPlacement.TryCreate(in skewed, Matrix3x2.Identity, out GlyphPlacement leaning));
        var bold = new SyntheticStyle(BoldWidth, 0f);
        BoxGlyphFontFace face = BoxGlyphFontFace.Default;

        GlyphMaskKey regular = SyntheticGlyphs.MaskKey(face, 7u, SyntheticStyle.None, in plain);
        GlyphMaskKey emboldened = SyntheticGlyphs.MaskKey(face, 7u, bold, in plain);
        GlyphMaskKey slanted = SyntheticGlyphs.MaskKey(face, 7u, new SyntheticStyle(0f, s_twelveDegrees), in leaning);

        Assert.AreNotEqual(regular, emboldened);
        Assert.AreEqual(BoldWidth, emboldened.BoldWidth);
        Assert.AreEqual(0f, regular.BoldWidth);
        Assert.AreNotEqual(regular, slanted);
        Assert.AreNotEqual(regular.M21, slanted.M21, "The skew reaches the key through the normalized matrix.");

        // Equal inputs give equal keys, also for a different face object with the same identity.
        Assert.AreEqual(regular, SyntheticGlyphs.MaskKey(new BoxGlyphFontFace(), 7u, SyntheticStyle.None, in plain));
        Assert.AreNotEqual(regular, SyntheticGlyphs.MaskKey(new BoxGlyphFontFace("Other"), 7u, SyntheticStyle.None, in plain));
        Assert.AreNotEqual(regular, SyntheticGlyphs.MaskKey(face, 8u, SyntheticStyle.None, in plain));

        // The quantities of the placement in their steps: em size 40 is 2,560 sixty-fourths, the matrix diag(1, -1) is ±4,096 and the origin
        // (20.3, 70.6) has the phases 1 and 2 quarters.
        Assert.AreEqual(2560L, regular.EmSize);
        Assert.AreEqual(4096, regular.M11);
        Assert.AreEqual(-4096, regular.M22);
        Assert.AreEqual(0, regular.M12);
        Assert.AreEqual(0, regular.M21);
        Assert.AreEqual(1, regular.PhaseX);
        Assert.AreEqual(2, regular.PhaseY);
    }
}
