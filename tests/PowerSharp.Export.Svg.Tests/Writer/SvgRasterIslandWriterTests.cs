// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Tests.Images;
using PowerSharp.Export.Svg.Tests.Text;
using PowerSharp.Export.Svg.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Backends;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Testing;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Tests.Writer;

[TestClass]
public sealed class SvgRasterIslandWriterTests
{
    private static readonly ColorF s_red = new(1f, 0f, 0f, 1f);
    private static readonly GradientStops s_stops = GradientStops.Create([new GradientStop(0f, s_red), new GradientStop(1f, new ColorF(0f, 0f, 1f, 1f))]);

    [TestMethod]
    [Requirement("FR-SVG-049")]
    [DataRow(SvgProfile.Svg11, SvgTextMode.Text, SvgEffectsMode.Filters, BackendCapabilities.TextAsGlyphs | BackendCapabilities.Effects)]
    [DataRow(SvgProfile.Svg11, SvgTextMode.Outlines, SvgEffectsMode.RasterIslands, BackendCapabilities.None)]
    [DataRow(SvgProfile.Svg2, SvgTextMode.Outlines, SvgEffectsMode.Drop, BackendCapabilities.BlendModes)]
    public void TheCapabilities_FollowTheOptions(SvgProfile profile, SvgTextMode text, SvgEffectsMode effects, BackendCapabilities extra)
    {
        BackendCapabilities always = BackendCapabilities.RectGradients | BackendCapabilities.PatternPaint | BackendCapabilities.ImageTiling | BackendCapabilities.Links
            | BackendCapabilities.Isolation | BackendCapabilities.SoftMasks;
        Assert.AreEqual(always | extra, SvgBackendCapabilities.For(profile, text, effects));
    }

    [TestMethod]
    [Requirement("FR-SVG-030")]
    public void AShapeGradient_IsThePictureOfItsFill_AndTheStrokeStaysAShape()
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        PathId path = builder.AddPath(SvgPictureScene.Rectangle(10f, 20f, 30f, 40f));
        builder.FillPath(path, builder.AddPaint(new ShapeGradientPaint(path, new RectangleF(24f, 39f, 2f, 2f), s_stops)));
        builder.StrokePath(path, builder.AddStroke(new Graphics.Paths.StrokeStyle(1f)), builder.AddPaint(new SolidPaint(s_red)));

        string svg = scene.Emit();

        Assert.Contains("<use transform=\"matrix(30 0 0 40 10 20)\" xlink:href=\"#im1\" />", svg);
        Assert.Contains("stroke=\"#ff0000\"", svg);
        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.AreEqual((30, 40), (width, height));
        Assert.IsGreaterThan(200, pixels[(4 * 19 * 30) + (4 * 14)], "The focus is red.");
        Assert.IsGreaterThan(200, pixels[2], "The corner is blue.");
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    [DataRow(false)]
    [DataRow(true)]
    public void APictureInAStretchedSpace_HasThePixelsOfThePageThatItCovers(bool isList)
    {
        // Content that is stretched 1,000 times in one direction and not in the other: with the resolution of the first in both, the picture had 200 x 100,000 pixels.
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        builder.PushTransform(Matrix3x2.CreateScale(1000f, 1f));
        if (isList)
        {
            DisplayListBuilder content = builder.BeginSubList();
            content.PushLayer(new Graphics.Layers.LayerParams(1f, isolated: true, composite: Graphics.Layers.CompositeOperator.SourceOver));
            SvgPictureScene.Fill(content, 0.01f, 10f, 0.05f, 40f, s_red);
            content.PushLayer(new Graphics.Layers.LayerParams(1f, composite: Graphics.Layers.CompositeOperator.DestinationOut));
            SvgPictureScene.Fill(content, 0.03f, 10f, 0.03f, 40f, s_red);
            content.PopLayer();
            content.PopLayer();
            builder.DrawList(content.EndSubList(), Matrix3x2.Identity);
        }
        else
        {
            builder.FillPath(
                builder.AddPath(SvgPictureScene.Rectangle(0.01f, 10f, 0.02f, 40f)),
                builder.AddPaint(new SweepGradientPaint(new PointF(0.02f, 30f), 0f, 360f, s_stops)));
        }

        builder.PopTransform();

        _ = scene.Emit();

        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.IsTrue(width <= 200 && height <= 100, $"The picture has {width} x {height} pixels.");
        Assert.IsTrue(Enumerable.Range(0, width * height).Any(i => pixels[(4 * i) + 3] == 255), "The picture shows the content.");
    }

    [TestMethod]
    [Requirement("FR-SVG-031")]
    [Requirement("FR-SVG-047")]
    public void ATileTooSmallToWrite_IsAPictureOfItsPattern()
    {
        // The left half of the tile is red, so every pixel is half red.
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        DisplayListBuilder tile = builder.BeginSubList();
        SvgPictureScene.Fill(tile, 0f, 0f, 0.00005f, 5f, s_red);
        PaintId paint = builder.AddPaint(PatternPaint.FromSubList(tile.EndSubList(), new RectangleF(0f, 0f, 0.0001f, 5f)));
        builder.FillPath(builder.AddPath(SvgPictureScene.Rectangle(10f, 20f, 30f, 40f)), paint);

        string svg = scene.Emit();

        Assert.DoesNotContain("<pattern", svg);
        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.AreEqual((30, 40), (width, height));
        int middle = 4 * ((20 * 30) + 15);
        Assert.AreEqual(255, pixels[middle]);
        Assert.IsTrue(pixels[middle + 3] is > 0 and < 255, "Some of the pixel is not painted.");
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    public void AnIsland_InsideAScale_HasTheResolutionOfThePage()
    {
        var scene = new SvgPictureScene { SplitRectGradients = false };
        DisplayListBuilder builder = scene.Builder;
        builder.PushTransform(Matrix3x2.CreateScale(4f));
        PathId path = builder.AddPath(SvgPictureScene.Rectangle(0f, 0f, 10f, 5f));
        builder.FillPath(path, builder.AddPaint(new RectGradientPaint(new RectangleF(5f, 2f, 1f, 1f), new RectangleF(0f, 0f, 10f, 5f), s_stops)));
        builder.PopTransform();

        _ = scene.Emit();

        _ = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.AreEqual((40, 20), (width, height));
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    public void EqualIslands_AreOneDefinition()
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        PathId path = builder.AddPath(SvgPictureScene.Rectangle(0f, 0f, 10f, 10f));
        PaintId paint = builder.AddPaint(new ShapeGradientPaint(path, new RectangleF(4f, 4f, 2f, 2f), s_stops));
        for (int i = 0; i < 2; i++)
        {
            builder.PushTransform(Matrix3x2.CreateTranslation(20f * i, 0f));
            builder.FillPath(path, paint);
            builder.PopTransform();
        }

        string svg = scene.Emit();

        Assert.HasCount(1, scene.Written);
        Assert.AreEqual(2, scene.Islands!.Count);
        Assert.DoesNotContain("im2", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    public void AnIslandOverThePixelLimit_IsReducedAndReported()
    {
        var sink = new CollectingDiagnosticsSink();
        var scene = new SvgPictureScene { PixelLimit = 100, Reporter = new DiagnosticsReporter(sink) };
        DisplayListBuilder builder = scene.Builder;
        PathId path = builder.AddPath(SvgPictureScene.Rectangle(0f, 0f, 40f, 40f));
        builder.FillPath(path, builder.AddPaint(new ShapeGradientPaint(path, new RectangleF(19f, 19f, 2f, 2f), s_stops)));

        _ = scene.Emit();

        _ = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.IsLessThanOrEqualTo(100, width * height);
        Assert.AreEqual("PS2905", sink.Diagnostics.Single().Code.Value);
    }

    [TestMethod]
    [Requirement("FR-SVG-047")]
    public void UnderSvg11_AnIsolatedLayerWithABlend_IsAnIsland()
    {
        var scene = new SvgPictureScene();
        DisplayListBuilder builder = scene.Builder;
        builder.PushLayer(new LayerParams(1f, isolated: true));
        SvgPictureScene.Fill(builder, 10f, 10f, 10f, 10f, new ColorF(1f, 1f, 0f, 1f));
        builder.PushLayer(new LayerParams(1f, BlendMode.Multiply));
        SvgPictureScene.Fill(builder, 10f, 10f, 10f, 10f, new ColorF(0f, 1f, 1f, 1f));
        builder.PopLayer();
        builder.PopLayer();

        _ = scene.Emit();

        // Yellow times cyan is green.
        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out _);
        int center = 4 * ((5 * width) + 5);
        Assert.AreEqual((0, 255, 0, 255), (pixels[center], pixels[center + 1], pixels[center + 2], pixels[center + 3]));
    }

    [TestMethod]
    [Requirement("FR-SVG-045")]
    public void InIslandMode_ALayerWithEffectsInASubList_IsRendered()
    {
        var scene = new SvgPictureScene { Effects = SvgEffectsMode.RasterIslands };
        DisplayListBuilder content = scene.Builder.BeginSubList();
        content.PushLayer(new LayerParams(1f, effects: EffectStack.Create(new GlowEffect(s_red, 4f))));
        SvgPictureScene.Fill(content, 20f, 20f, 10f, 10f, s_red);
        content.PopLayer();
        SubListId id = content.EndSubList();
        scene.Builder.DrawList(id, Matrix3x2.CreateTranslation(30f, 0f));

        string svg = scene.Emit();

        Assert.AreEqual(1, scene.Islands!.Count);
        Assert.DoesNotContain("<filter", svg);
        Assert.DoesNotContain("<rect", svg);
    }

    [TestMethod]
    [Requirement("FR-SVG-048")]
    public void TheTextOfAnIsland_IsFoundWithItsPlace()
    {
        GlyphRun run = SvgTextScene.Run(SvgTextScene.Face(), "AB", [1, 2]);
        var builder = new DisplayListBuilder(new SizeF(200f, 100f));
        PaintId paint = builder.AddPaint(new SolidPaint(s_red));
        DisplayListBuilder content = builder.BeginSubList();
        content.DrawGlyphRun(content.AddGlyphRun(run), paint);
        SubListId id = content.EndSubList();
        builder.PushTransform(Matrix3x2.CreateScale(2f));
        builder.PushLayer(new LayerParams(0.5f));
        builder.DrawList(id, Matrix3x2.CreateTranslation(3f, 4f));
        builder.PopLayer();
        builder.PopTransform();
        DisplayList page = builder.Build();

        List<(GlyphRun Run, Matrix3x2 Transform)> runs = SvgRasterIslandWriter.FindGlyphRuns(IslandRequest.ForCommandRange(page, 1, 3, new RectangleF(0f, 0f, 10f, 10f), 72f));

        Assert.AreEqual("AB", runs.Single().Run.SourceText);
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 6f, 8f), runs.Single().Transform);
    }
}
