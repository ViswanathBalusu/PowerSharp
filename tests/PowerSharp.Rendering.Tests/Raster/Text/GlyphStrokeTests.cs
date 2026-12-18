// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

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
using PowerSharp.Testing;
using static PowerSharp.Rendering.Tests.Raster.Text.GlyphTestScenes;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Raster.Text;

/// <summary>
/// Glyph strokes and runs without paint (T25.10.04, FR-RAS-092, FR-RAS-095): the glyph outlines, placed with the quantized transforms of the
/// fill, are stroked with the run's stroke style and paint through the stroke pipeline after the fill; a stroke-only run draws only the
/// stroke; a run with neither fill nor stroke draws nothing and looks up no outline. The expected pixels come from <c>FillPath</c> and
/// <c>StrokePath</c> commands of box outlines placed by hand at the quantized origins.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-RAS-092")]
[Requirement("FR-RAS-095")]
public sealed class GlyphStrokeTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);

    private static readonly ColorF s_translucentBlue = new(0f, 0.2f, 1f, 0.5f);

    private static readonly StrokeStyle s_stroke = new(2f, StrokeCap.Flat, StrokeJoin.Miter);

    // Glyphs whose boxes, 20 pixels wide on an advance of 30, leave room for the stroke between them.
    private static readonly uint[] s_glyphs = [0xA5A5, 0x1234, 0x0F0F];

    private static GlyphRun Run(float originX, float originY, float emSize = EmSize, float advance = 30f, IFontFaceRef? face = null)
    {
        return HorizontalRun(face ?? BoxGlyphFontFace.Default, emSize, originX, originY, advance, s_glyphs);
    }

    private static DisplayList GlyphPage(GlyphRun run, ColorF? fill, StrokeStyle? stroke, ColorF? strokeColor, Matrix3x2? transform = null)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        builder.PushTransform(transform ?? Matrix3x2.Identity);
        PaintId? fillPaint = fill is { } f ? builder.AddPaint(new SolidPaint(f)) : null;
        StrokeId? strokeId = stroke is { } s ? builder.AddStroke(s) : null;
        PaintId? strokePaint = strokeColor is { } c ? builder.AddPaint(new SolidPaint(c)) : null;
        builder.DrawGlyphRun(builder.AddGlyphRun(run), fillPaint, strokeId, strokePaint);
        builder.PopTransform();
        return builder.Build();
    }

    // The hand-made equivalent: every glyph box filled at its quantized device origin, then the boxes stroked as one path, in the space of a
    // transform when one is given (the boxes then placed at the quantized origins carried back into that space).
    private static DisplayList PathPage(double[] originsX, double originY, ColorF? fill, StrokeStyle? stroke, ColorF? strokeColor, double scale = 1d)
    {
        var builder = new DisplayListBuilder(new SizeF(SurfaceSize, SurfaceSize));
        if (fill is { } f)
        {
            PaintId paint = builder.AddPaint(new SolidPaint(f));
            for (int i = 0; i < s_glyphs.Length; i++)
            {
                builder.FillPath(builder.AddPath(PlacedUpright(s_glyphs[i], originsX[i], originY)), paint);
            }
        }

        if (stroke is { } s && strokeColor is { } c)
        {
            var centreline = new PathBuilder();
            for (int i = 0; i < s_glyphs.Length; i++)
            {
                Append(centreline, PlacedUpright(s_glyphs[i], originsX[i] / scale, originY / scale, EmSize / scale));
            }

            builder.PushTransform(Matrix3x2.CreateScale((float)scale));
            builder.StrokePath(builder.AddPath(centreline.ToPath()), builder.AddStroke(s), builder.AddPaint(new SolidPaint(c)));
            builder.PopTransform();
        }

        return builder.Build();
    }

    // Appends a path of lines to a builder.
    private static void Append(PathBuilder builder, Path path)
    {
        int point = 0;
        foreach (PathVerb verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.MoveTo:
                    builder.MoveTo(path.Points[point++]);
                    break;
                case PathVerb.LineTo:
                    builder.LineTo(path.Points[point++]);
                    break;
                default:
                    builder.Close();
                    break;
            }
        }
    }

    [TestMethod]
    public void TheStroke_IsCompositedOverTheFill_AfterEveryGlyphIsFilled()
    {
        using var byRun = new GlyphHarness();
        using var byPaths = new GlyphHarness();

        byRun.Render(GlyphPage(Run(20f, 70f), s_red, s_stroke, s_translucentBlue));
        byPaths.Render(PathPage([20d, 50d, 80d], 70d, s_red, s_stroke, s_translucentBlue));
        byte[] pixels = byRun.Snapshot();

        CollectionAssert.AreEqual(byPaths.Snapshot(), pixels);

        // The inner half of the stroke, column 22 of the first box (its left side), is the translucent blue over the red fill, not red.
        int inner = (((55 * SurfaceSize) + 22) * 4);
        Assert.AreEqual(255, pixels[inner + 3]);
        Assert.IsTrue(pixels[inner + 2] > 0 && pixels[inner + 2] < 255, "Blue was blended over the red fill.");
        int middle = (((55 * SurfaceSize) + 32) * 4);
        Assert.AreEqual(0, pixels[middle + 2], "The inside of the box is the fill alone.");
    }

    [TestMethod]
    public void AStrokeOnlyRun_DrawsOnlyTheStroke()
    {
        using var byRun = new GlyphHarness();
        using var byPaths = new GlyphHarness();

        byRun.Render(GlyphPage(Run(20f, 70f), fill: null, s_stroke, s_red));
        byPaths.Render(PathPage([20d, 50d, 80d], 70d, fill: null, s_stroke, s_red));
        byte[] pixels = byRun.Snapshot();

        CollectionAssert.AreEqual(byPaths.Snapshot(), pixels);
        Assert.AreEqual(0, Alpha(pixels, 32, 55), "The inside of the box is not filled.");
        Assert.AreEqual(255, Alpha(pixels, 22, 55), "The stroke is centred on the side of the box at x = 22.");
        Assert.AreEqual(255, Alpha(pixels, 21, 55));
        Assert.AreEqual(0, Alpha(pixels, 20, 55));
    }

    [TestMethod]
    public void StrokeAndFill_AreAlignedAtTheQuantizedOrigin()
    {
        // The run at (20.3, 70.6) is drawn at the quantized origins 20.25, 50.25 and 80.25 across and 70.5 down, fill and stroke alike.
        using var byRun = new GlyphHarness();
        using var byPaths = new GlyphHarness();

        byRun.Render(GlyphPage(Run(20.3f, 70.6f), s_red, s_stroke, s_translucentBlue));
        byPaths.Render(PathPage([20.25d, 50.25d, 80.25d], 70.5d, s_red, s_stroke, s_translucentBlue));

        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void UnderAScale_TheStrokeWidthIsInTheSpaceOfTheCommand_AndTheGlyphsStayOnTheirQuantizedOrigins()
    {
        // A run of em size 20 at (10.15, 35.3) with advances of 15, under a scale of 2: on the device the glyphs have an em size of 40 at
        // (20.3, 70.6), (50.3, 70.6) and (80.3, 70.6), quantized to 20.25, 50.25 and 80.25 across and 70.5 down; the stroke of width 1 in the
        // space of the command is 2 pixels wide.
        var halfStroke = new StrokeStyle(1f, StrokeCap.Flat, StrokeJoin.Miter);
        using var byRun = new GlyphHarness();
        using var byPaths = new GlyphHarness();

        byRun.Render(GlyphPage(Run(10.15f, 35.3f, emSize: 20f, advance: 15f), s_red, halfStroke, s_translucentBlue, Matrix3x2.CreateScale(2f)));
        byPaths.Render(PathPage([20.25d, 50.25d, 80.25d], 70.5d, s_red, halfStroke, s_translucentBlue, scale: 2d));

        CollectionAssert.AreEqual(byPaths.Snapshot(), byRun.Snapshot());
    }

    [TestMethod]
    public void ARunWithoutPaint_TouchesNoPixelAndLooksUpNoOutline()
    {
        var face = new CountingBoxFace();
        DisplayList page = GlyphPage(Run(20f, 70f, face: face), fill: null, stroke: null, strokeColor: null);
        face.Lookups.Clear();
        using var harness = new GlyphHarness();

        harness.Render(page);

        Assert.AreEqual(0, harness.CountPainted());
        Assert.IsEmpty(face.Lookups);
    }

    [TestMethod]
    public void ARunWhosePaintsDrawNothing_LooksUpNoOutline()
    {
        // A transparent fill and a transparent stroke, and a hairline stroke, which the glyph strokes do not draw yet (T25.02.02).
        var face = new CountingBoxFace();
        GlyphRun run = Run(20f, 70f, face: face);
        var clear = new ColorF(1f, 0f, 0f, 0f);
        DisplayList transparent = GlyphPage(run, clear, s_stroke, clear);
        DisplayList hairline = GlyphPage(run, fill: null, StrokeStyle.Hairline, s_red);
        face.Lookups.Clear();
        using var harness = new GlyphHarness();

        harness.Render(transparent);
        harness.Render(hairline);

        Assert.AreEqual(0, harness.CountPainted());
        Assert.IsEmpty(face.Lookups);
    }

    [TestMethod]
    public void AStrokedRun_LooksUpEachGlyphOnce()
    {
        var face = new CountingBoxFace();
        DisplayList page = GlyphPage(Run(20f, 70f, face: face), s_red, s_stroke, s_translucentBlue);
        face.Lookups.Clear();
        using var harness = new GlyphHarness();

        harness.Render(page);

        Assert.HasCount(3, face.Lookups);
        foreach (int lookups in face.Lookups.Values)
        {
            Assert.AreEqual(1, lookups, "The fill and the stroke share the outlines of the page.");
        }
    }
}
