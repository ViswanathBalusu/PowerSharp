// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Sketched lines of shapes on a page (T24.23.02). <see cref="SketchStrokeBuilderTests"/> has the line itself.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-107")]
public sealed class SketchStrokeTests
{
    private const float Width = 3;

    private static readonly LineSketchType[] s_styles = [LineSketchType.Curved, LineSketchType.Freehand, LineSketchType.Scribble];
    private static readonly ColorSpec s_black = ColorSpec.FromSrgb(0, 0, 0);

    /// <summary>A rectangle in each style.</summary>
    [TestMethod]
    [Requirement("TR-SCN-006")]
    public void Rectangles_MatchTheirSnapshots()
    {
        SuiteRunner.Run(
            "lines",
            [.. s_styles.Select(static style => new SceneFixture($"sketch-{style}", scene =>
            {
                Slide slide = scene.AddSlide();
                Add(slide, PresetShape.Rectangle, Line(style), 60, 30);
                return slide;
            }))]);
    }

    /// <summary>The middle of a line leaves the outline by 0.5 W + 0.5 pt or 1.5 W + 1 pt at most.</summary>
    [TestMethod]
    [DataRow(LineSketchType.Curved, 2f, 1)]
    [DataRow(LineSketchType.Freehand, 5.5f, 1)]
    [DataRow(LineSketchType.Scribble, 5.5f, 2)]
    public void ARectangle_IsLeftByTheAmplitudeAtMost(LineSketchType style, float amplitude, int passes)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, Line(style), 200, 100);

        ScenePage page = scene.BuildSlide(0);

        StrokePathView stroke = Assert.ContainsSingle(page.Commands(Opcode.StrokePath)).AsStrokePath();
        Assert.AreEqual(Width, page.DisplayList.Resources.Strokes[stroke.Stroke].Width);
        var points = new System.Buffers.ArrayBufferWriter<Vector2>();
        var figures = new System.Buffers.ArrayBufferWriter<FlatSubpath>();
        Flattener.Flatten(page.DisplayList.Resources.Paths[stroke.Path], 0.05f, points, figures);
        Assert.AreEqual(passes, figures.WrittenCount);
        float largest = 0;
        foreach (Vector2 point in points.WrittenSpan)
        {
            largest = Math.Max(largest, DistanceToBox(point, 200, 100));
        }

        // The smooth line through the samples can pass one of them by a little.
        Assert.IsLessThan(amplitude * 1.05f, largest);
        Assert.IsGreaterThan(amplitude * 0.3f, largest);
    }

    /// <summary>The heads sit on the ends of the sketched line and look along it, not along the straight one.</summary>
    [TestMethod]
    public void Arrowheads_FollowTheSketchedLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        LineProperties line = Line(LineSketchType.Freehand) with { Tail = new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large) };
        Add(scene.Presentation.Slides[0], PresetShape.Line, line, 300, 0);

        ScenePage page = scene.BuildSlide(0);

        Graphics.Paths.Path head = page.DisplayList.Resources.Paths[Assert.ContainsSingle(page.Commands(Opcode.FillPath)).AsFillPath().Path];
        Vector2 tip = head.Points.ToArray().MinBy(static point => Vector2.Distance(point, new Vector2(300, 0)));
        Assert.IsLessThan(0.01f, Vector2.Distance(tip, new Vector2(300, 0)));
        Graphics.Paths.Path stroke = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Vector2 end = stroke.Points[^1];
        Vector2 back = head.Points.ToArray().Where(point => point != tip).Aggregate(Vector2.Zero, static (sum, point) => sum + point) / head.Points.ToArray().Count(point => point != tip);
        Assert.IsGreaterThan(0.999f, Vector2.Dot(Vector2.Normalize(end - tip), Vector2.Normalize(back - tip)));
        Assert.IsGreaterThan(0.01f, Math.Abs(end.Y), "The end of the line lies on the straight line, so the test shows nothing.");
    }

    [TestMethod]
    public void WithoutASeed_TwoShapesDiffer_AndEachStaysTheSame()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        LineProperties line = Line(LineSketchType.Freehand) with { Sketch = new LineSketch(LineSketchType.Freehand, null) };
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, line, 100, 50);
        Add(scene.Presentation.Slides[0], PresetShape.Rectangle, line, 100, 50);

        ScenePage page = scene.BuildSlide(0);

        PathId[] drawn = [.. page.Commands(Opcode.StrokePath).Select(static command => command.AsStrokePath().Path)];
        Assert.HasCount(2, drawn);
        Assert.AreNotEqual(drawn[0], drawn[1]);
        Assert.AreEqual(TestSceneEnvironment.Text(page), TestSceneEnvironment.Text(scene.BuildSlide(0)));
    }

    /// <summary>The picture has ink where the scene has the sketched line and none where only the straight one would be.</summary>
    [TestMethod]
    public void ThePixels_ShowTheSketchedLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        Add(scene.Presentation.Slides[0], PresetShape.Line, Line(LineSketchType.Freehand) with { Width = Length.FromPoints(2) }, 300, 0);

        using RenderedImage image = scene.Presentation.Slides[0].RenderToImage(new RasterOptions { Dpi = 144 });

        var middles = new List<double>();
        for (int x = 140; x < 700; x += 20)
        {
            double weight = 0;
            double sum = 0;
            for (int y = 160; y < 240; y++)
            {
                ReadOnlySpan<byte> row = image.Pixels.GetRowSpan(y);
                double ink = 255 - row[x * (row.Length / image.Pixels.Width)];
                weight += ink;
                sum += ink * y;
            }

            Assert.IsGreaterThan(200.0, weight, $"nothing at {x}");
            middles.Add(sum / weight);
        }

        Assert.IsGreaterThan(3.0, middles.Max() - middles.Min());
    }

    private static LineProperties Line(LineSketchType style)
    {
        return new LineProperties(Length.FromPoints(Width), fill: Fill.Solid(s_black), join: new RoundJoin(), sketch: new LineSketch(style, 7));
    }

    private static void Add(Slide slide, PresetShape preset, LineProperties line, float width, float height)
    {
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, TestSceneEnvironment.Box(50, 100, width, height));
        shape.Format.Fill = Fill.None;
        shape.Format.Line = line;
    }

    private static float DistanceToBox(Vector2 point, float width, float height)
    {
        var inside = new Vector2(Math.Clamp(point.X, 0, width), Math.Clamp(point.Y, 0, height));
        float outside = Vector2.Distance(point, inside);
        return outside > 0 ? outside : Math.Min(Math.Min(point.X, width - point.X), Math.Min(point.Y, height - point.Y));
    }
}
