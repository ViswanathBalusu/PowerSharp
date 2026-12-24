// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Fonts;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>Text with 3D formatting of its own (T24.06.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-146")]
[Requirement("FR-SCN-145")]
public sealed class Text3DTests
{
    private const float Depth = 12;

    private static TestSceneEnvironment New(out AutoShape shape, string text = "ABC", PresetCamera camera = PresetCamera.IsometricTopUp, Shape3D? format = null, Action<RunProperties>? change = null)
    {
        var scene = new TestSceneEnvironment(slides: 1) { Fonts = TestFonts.Provider };
        shape = TextFixtures.AddBox(scene.Presentation.Slides[0], "text", 100, 100, 200, 100);
        RunProperties properties = TextFixtures.Format(0x808080);
        change?.Invoke(properties);
        _ = shape.TextBody!.Paragraphs[0].AppendRun(text, properties);
        shape.TextBody.Properties.Scene3D = new Scene3D(new Camera3D(camera, null, null, null), ThreeDScene.Front.LightRig, null);
        shape.TextBody.Properties.Text3D = new Text3DSpec.Extruded(format ?? Extruded());
        return scene;
    }

    private static Shape3D Extruded(double contour = 0, BevelPreset? bevel = null)
    {
        return ThreeDScene.Format(bevel, 1, 1, contour) with { ExtrusionHeight = Length.FromPoints(Depth) };
    }

    private static Path[] Fills(ScenePage page)
    {
        return [.. page.Commands(Opcode.FillPath).Select(command => page.DisplayList.Resources.Paths[command.AsFillPath().Path])];
    }

    private static void AssertInvisible(ScenePage page, string expected)
    {
        Command[] runs = page.Commands(Opcode.DrawGlyphRun);
        Assert.IsTrue(runs.All(command => command.AsDrawGlyphRun(page.DisplayList.Payloads) is { FillPaint: null, StrokePaint: null }));
        Assert.AreEqual(expected, string.Concat(runs.Select(command => ((GlyphRun)page.DisplayList.Resources.GlyphRuns[command.AsDrawGlyphRun(page.DisplayList.Payloads).GlyphRun]).SourceText)));
    }

    [TestMethod]
    public void ExtrudedLetters_AreOutlinesWithSidesBelowThem_AndInvisibleGlyphs()
    {
        // Letters without curves, whose control points would widen the bounds of the front.
        using TestSceneEnvironment scene = New(out AutoShape shape, text: "AHE");

        ScenePage page = scene.BuildSlide(0);

        // The mean color of all sides, the sides, and one front with the outer and inner edge of A and the edges of H and E.
        Path[] fills = Fills(page);
        Assert.IsGreaterThan(3, fills.Length);
        Assert.AreEqual(4, fills[^1].Verbs.ToArray().Count(static verb => verb == PathVerb.MoveTo));
        Assert.IsTrue(fills[..^1].All(path => path.Bounds.Height <= fills[0].Bounds.Height + 0.01f));
        Vector2 depth = AffineCameraProjector.GetDepth(shape.TextBody!.Properties.Scene3D, Extruded(), new SizeF(200, 100))!.Value;
        Assert.AreEqual(fills[^1].Bounds.Width + Math.Abs(depth.X), fills[0].Bounds.Width, 0.05);
        Assert.AreEqual(fills[^1].Bounds.Height + Math.Abs(depth.Y), fills[0].Bounds.Height, 0.05);
        AssertInvisible(page, "AHE");
        scene.Sink.AssertCodes("PS2403", "PS1005");
    }

    [TestMethod]
    public void TwoTexts_AreReportedOnce()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        AutoShape second = TextFixtures.AddBox(scene.Presentation.Slides[0], "second", 400, 100, 200, 100);
        _ = second.TextBody!.Paragraphs[0].AppendRun("D", TextFixtures.Format());
        second.TextBody.Properties.Scene3D = shape.TextBody!.Properties.Scene3D;
        second.TextBody.Properties.Text3D = shape.TextBody.Properties.Text3D;

        _ = scene.BuildSlide(0);

        scene.Sink.AssertCodes("PS2403", "PS1005");
    }

    [TestMethod]
    public void TheCamera_TurnsTheTextAroundTheMiddleOfItsShape_AndNotTheShape()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        ScenePage page = scene.BuildSlide(0);
        shape.TextBody!.Properties.Scene3D = null;
        ScenePage flat = scene.BuildSlide(0);

        var reference = ElementRef.Of(shape);
        Assert.AreEqual(flat.Metrics.Find(reference)!.GeometryBounds, page.Metrics.Find(reference)!.GeometryBounds);
        Matrix3x2 view = CameraTransform.Create(PresetCamera.IsometricTopUp).GetAffine(new SizeF(200, 100));
        var toBox = Matrix3x2.CreateTranslation(-100, -100);
        Assert.IsTrue(Matrix3x2.Invert(toBox, out Matrix3x2 toPage));
        RectangleF expected = AffineCameraProjector.Project(flat.Metrics.Find(reference)!.Text!.ContentBounds, toBox * view * toPage);
        RectangleF actual = page.Metrics.Find(reference)!.Text!.ContentBounds;
        Assert.AreEqual(expected.X, actual.X, 0.05);
        Assert.AreEqual(expected.Y, actual.Y, 0.05);
        Assert.AreEqual(expected.Width, actual.Width, 0.05);
        Assert.AreEqual(expected.Height, actual.Height, 0.05);
    }

    [TestMethod]
    public void ACameraWithoutA3DFormat_LeavesGlyphRuns()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        shape.TextBody!.Properties.Text3D = null;

        ScenePage page = scene.BuildSlide(0);

        Assert.IsEmpty(Fills(page));
        Assert.IsNotNull(Assert.ContainsSingle(page.Commands(Opcode.DrawGlyphRun)).AsDrawGlyphRun(page.DisplayList.Payloads).FillPaint);
        scene.Sink.AssertCodes("PS2403");
    }

    /// <summary>A 3D format without a scene and flat text draw nothing in 3D.</summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void WithoutAScene_OrAsFlatText_NothingChanges(bool isFlat)
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        shape.TextBody!.Properties.Scene3D = isFlat ? shape.TextBody.Properties.Scene3D : null;
        shape.TextBody.Properties.Text3D = isFlat ? new Text3DSpec.Flat() : shape.TextBody.Properties.Text3D;
        string actual = TestSceneEnvironment.Text(scene.BuildSlide(0));
        shape.TextBody.Properties.Scene3D = null;
        shape.TextBody.Properties.Text3D = null;

        Assert.AreEqual(TestSceneEnvironment.Text(scene.BuildSlide(0)), actual);
        scene.Sink.AssertNone();
    }

    [TestMethod]
    public void TheFront_HasTheLightOfItsScene()
    {
        using TestSceneEnvironment scene = New(out _, camera: PresetCamera.OrthographicFront);

        ScenePage page = scene.BuildSlide(0);

        FillPathView fill = Assert.ContainsSingle(page.Commands(Opcode.FillPath)).AsFillPath();
        Assert.AreEqual(128 / 255.0 * ThreeDScene.LightOn(0, 1), ((SolidPaint)page.DisplayList.Resources.Paints[fill.Paint]).Color.R, 0.005);
        scene.Sink.AssertCodes("PS2403");
    }

    [TestMethod]
    public void ABevel_IsShadedAlongEveryLetter_AndAContourLiesAroundThem()
    {
        using TestSceneEnvironment scene = New(out _, camera: PresetCamera.OrthographicFront, format: Extruded(contour: 2, BevelPreset.Circle));

        ScenePage page = scene.BuildSlide(0);

        Assert.IsGreaterThan(20, page.Paints<LinearGradientPaint>().Length);
        StrokePathView contour = Assert.ContainsSingle(page.Commands(Opcode.StrokePath)).AsStrokePath();
        Assert.AreEqual(2, page.DisplayList.Resources.Strokes[contour.Stroke].Width, 0.01);
        AssertInvisible(page, "ABC");
    }

    [TestMethod]
    public void ManyColors_AreDrawnAsUsualUnderTheLight()
    {
        using TestSceneEnvironment scene = New(out _, change: static run => run.Fill = Fill.LinearGradient(Angle.Zero, new PowerSharp.Formatting.GradientStop(Ratio.Zero, SceneDeckFactory.Rgb(0xFF0000)), new PowerSharp.Formatting.GradientStop(Ratio.One, SceneDeckFactory.Rgb(0x0000FF))));

        ScenePage page = scene.BuildSlide(0);

        Assert.ContainsSingle(page.Paints<LinearGradientPaint>());
        Assert.IsNotEmpty(page.Commands(Opcode.PushLayer));
        AssertInvisible(page, "ABC");
    }

    /// <summary>A shadow is a layer around the sides and the fronts, and wide enough for both.</summary>
    [TestMethod]
    public void AShadow_IsAroundTheDepth()
    {
        using TestSceneEnvironment scene = New(out _, change: static run => run.Effects = new EffectList { Glow = new Glow(SceneDeckFactory.Rgb(0xFF0000), Length.FromPoints(3)) });

        ScenePage page = scene.BuildSlide(0);

        Opcode[] order = [.. page.DisplayList.Commands.ToArray().Select(static command => command.Opcode)];
        Assert.IsLessThan(Array.IndexOf(order, Opcode.FillPath), Array.IndexOf(order, Opcode.PushLayer));
        Assert.HasCount(1, page.Commands(Opcode.PushLayer));
    }

    [TestMethod]
    [DataRow(TextWarpPreset.Plain)]
    [DataRow(TextWarpPreset.ArchUp)]
    public void BentText_HasDepthToo(TextWarpPreset preset)
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        shape.TextBody!.Properties.Warp = new TextWarp(preset);

        ScenePage page = scene.BuildSlide(0);

        Path[] fills = Fills(page);
        Assert.IsGreaterThan(3, fills.Length);
        Assert.IsGreaterThan(fills[^1].Bounds.Width, fills[0].Bounds.Width);
        AssertInvisible(page, "ABC");
        scene.Sink.AssertCodes("PS2403", "PS1005");
    }

    [TestMethod]
    [DataRow(VerticalTextKind.Vertical)]
    [DataRow(VerticalTextKind.EastAsianVertical)]
    [DataRow(VerticalTextKind.WordArtVertical)]
    public void VerticalText_IsWhereItsGlyphsAre(VerticalTextKind kind)
    {
        using TestSceneEnvironment scene = New(out AutoShape shape, text: "AB" + TextFixtures.Cjk, camera: PresetCamera.OrthographicFront);
        shape.TextBody!.Properties.VerticalType = kind;
        scene.BuildSlide(0);
        RectangleF outlines = Ink(scene.BuildSlide(0));
        shape.TextBody.Properties.Text3D = null;
        RectangleF glyphs = Ink(scene.BuildSlide(0));

        Assert.AreEqual(glyphs.X, outlines.X, 0.05);
        Assert.AreEqual(glyphs.Y, outlines.Y, 0.05);
        Assert.AreEqual(glyphs.Width, outlines.Width, 0.05);
        Assert.AreEqual(glyphs.Height, outlines.Height, 0.05);
    }

    [TestMethod]
    [DataRow(ElementMarkerLevel.Paragraph)]
    [DataRow(ElementMarkerLevel.Word)]
    [DataRow(ElementMarkerLevel.Letter)]
    [Requirement("FR-SCN-502")]
    public void MarkersOfUnits_HaveTheOutlinesAndTheGlyphsInside(ElementMarkerLevel level)
    {
        using TestSceneEnvironment scene = New(out _, text: "AB C");

        ScenePage page = scene.BuildSlide(0, new RenderOptions { ElementMarkers = level });

        // Inside of each innermost marker with a letter there are outlines and glyph runs, and outside of markers of the text there is neither.
        int units = 0;
        bool hasOutline = false;
        bool hasGlyphs = false;
        foreach (Command command in page.DisplayList.Commands.ToArray())
        {
            switch (command.Opcode)
            {
                case Opcode.BeginElement:
                    hasOutline = hasGlyphs = false;
                    break;
                case Opcode.EndElement:
                    units += hasOutline && hasGlyphs ? 1 : 0;
                    hasOutline = hasGlyphs = false;
                    break;
                case Opcode.FillPath:
                    hasOutline = true;
                    break;
                case Opcode.DrawGlyphRun:
                    hasGlyphs = true;
                    break;
                default:
                    break;
            }
        }

        Assert.AreEqual(level switch { ElementMarkerLevel.Word => 2, ElementMarkerLevel.Letter => 3, _ => 0 }, units);
        AssertInvisible(page, "AB C");
    }

    [TestMethod]
    public void OnATaggedPage_TheOutlinesAreAnArtifact_AndTheGlyphsAreInTheirParagraphs()
    {
        using TestSceneEnvironment scene = New(out AutoShape shape);
        _ = shape.TextBody!.AddParagraph().AppendRun("D", TextFixtures.Format());

        ScenePage page = scene.BuildSlide(0, new RenderOptions { Structure = StructureMode.Tagged });

        Assert.AreEqual("Sect title=\"Slide 1\"\n  Artifact Layout\n  P lang=\"en-US\" [ABC]\n  P lang=\"en-US\" [D]\n", StructureDump.Of(page.DisplayList, text: true));
    }

    // The box of what is drawn, seen as a picture of one pixel for each quarter of a point.
    private static RectangleF Ink(ScenePage page)
    {
        using PowerSharp.Imaging.RasterImage image = new PowerSharp.Rendering.Raster.ManagedRasterBackend().Rasterize(page.DisplayList, new PowerSharp.Imaging.PixelSize(3840, 2160), CancellationToken.None);
        (int left, int top, int right, int bottom) = (int.MaxValue, int.MaxValue, 0, 0);
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < image.Width; x++)
            {
                if (row[(4 * x) + 3] > 127)
                {
                    (left, top, right, bottom) = (Math.Min(left, x), Math.Min(top, y), Math.Max(right, x + 1), Math.Max(bottom, y + 1));
                }
            }
        }

        return RectangleF.FromEdges(left / 4f, top / 4f, right / 4f, bottom / 4f);
    }
}
