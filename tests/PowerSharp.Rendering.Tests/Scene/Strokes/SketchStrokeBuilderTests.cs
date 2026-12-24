// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Rendering.Tests.Scene.Strokes;

/// <summary>Sketched lines (T10.13.03). How alike they are to those of PowerPoint is not measured: there is no reference picture.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-025")]
[Requirement("FR-SCN-107")]
public sealed class SketchStrokeBuilderTests
{
    private static readonly GraphicsPath s_box = new PathBuilder().MoveTo(default).LineTo(new(200, 0)).LineTo(new(200, 100)).LineTo(new(0, 100)).Close().ToPath();
    private static readonly GraphicsPath s_line = new PathBuilder().MoveTo(new(10, 20)).LineTo(new(310, 20)).ToPath();

    private static GraphicsPath Build(GraphicsPath path, LineSketchType type, uint? seed = 7, float width = 2, uint shapeId = 4)
    {
        return SketchStrokeBuilder.Build(path, new LineSketch(type, seed), width, shapeId);
    }

    private static Vector2[] Flatten(GraphicsPath path)
    {
        var points = new ArrayBufferWriter<Vector2>();
        Flattener.Flatten(path, 0.05f, points, new ArrayBufferWriter<FlatSubpath>());
        return points.WrittenSpan.ToArray();
    }

    [TestMethod]
    [DataRow(LineSketchType.Curved, 1.5f, 1)]
    [DataRow(LineSketchType.Freehand, 4f, 1)]
    [DataRow(LineSketchType.Scribble, 4f, 2)]
    public void TheLine_LeavesTheOutlineByAtMostTheAmplitude(LineSketchType type, float amplitude, int passes)
    {
        GraphicsPath sketched = Build(s_line, type);

        float[] distances = [.. Flatten(sketched).Select(static point => Math.Abs(point.Y - 20))];
        Assert.IsLessThanOrEqualTo(amplitude * 1.05f, distances.Max());
        Assert.IsGreaterThan(amplitude * 0.15f, distances.Max());
        Assert.AreEqual(passes, sketched.Verbs.ToArray().Count(static verb => verb == PathVerb.MoveTo));
    }

    [TestMethod]
    public void TheSameSeed_GivesTheSameLine()
    {
        foreach (LineSketchType type in new[] { LineSketchType.Curved, LineSketchType.Freehand, LineSketchType.Scribble })
        {
            Vector2[] first = Build(s_box, type).Points.ToArray();

            CollectionAssert.AreEqual(first, Build(s_box, type, shapeId: 99).Points.ToArray());
            CollectionAssert.AreNotEqual(first, Build(s_box, type, seed: 8).Points.ToArray());
        }
    }

    [TestMethod]
    public void WithoutASeed_TheShapeGivesIt()
    {
        CollectionAssert.AreEqual(Build(s_box, LineSketchType.Freehand, seed: 4).Points.ToArray(), Build(s_box, LineSketchType.Freehand, seed: null, shapeId: 4).Points.ToArray());
        Assert.IsFalse(Build(s_box, LineSketchType.Freehand, seed: 0).IsEmpty);
    }

    /// <summary>The numbers of the generator are fixed, so that a deck looks the same with every version.</summary>
    [TestMethod]
    public void TheNoise_IsThatOfTheSeed()
    {
        float[] heights = [.. Build(s_line, LineSketchType.Freehand, seed: 1).Points.ToArray().Where(static (_, index) => index % 60 == 0).Select(static point => MathF.Round(point.Y, 2))];

        CollectionAssert.AreEqual(Expected, heights, string.Join(", ", heights));
    }

    private static float[] Expected => [20f, 20.96f, 16.42f, 18.14f];

    [TestMethod]
    public void TheEndsOfAnOpenLine_Stay()
    {
        GraphicsPath sketched = Build(s_line, LineSketchType.Scribble);

        Assert.AreEqual(2, sketched.Points.ToArray().Count(static point => point == new Vector2(10, 20)));
        Assert.AreEqual(new Vector2(310, 20), sketched.Points[^1]);
    }

    [TestMethod]
    public void AClosedOutline_StaysClosed()
    {
        GraphicsPath circle = ShapeOutline.Of(new PresetGeometry(PresetShape.Ellipse, []), new SizeF(100, 100)).Paths[0].Path;

        GraphicsPath sketched = Build(circle, LineSketchType.Freehand);

        Assert.AreEqual(PathVerb.Close, sketched.Verbs[^1]);
        Assert.IsLessThan(1e-3f, Vector2.Distance(sketched.Points[0], sketched.Points[^1]));
        Assert.IsTrue(Flatten(sketched).All(static point => Math.Abs(Vector2.Distance(point, new Vector2(50, 50)) - 50) < 4.6f));
    }

    [TestMethod]
    public void ALineWithoutSketch_IsThePathItself()
    {
        Assert.AreSame(s_box, SketchStrokeBuilder.Build(s_box, null, 2, 4));
        Assert.AreSame(s_box, Build(s_box, LineSketchType.None));
    }

    [TestMethod]
    public void VeryLongAndVeryShortOutlines_AreDrawn()
    {
        var far = new PathBuilder().MoveTo(default).LineTo(new(4_000_000, 0)).ToPath();
        var dot = new PathBuilder().MoveTo(new(5, 5)).LineTo(new(5, 5)).ToPath();

        Assert.IsLessThan(61_000, Build(far, LineSketchType.Freehand).Points.Length);
        Assert.IsTrue(Build(dot, LineSketchType.Freehand).Points.ToArray().All(static point => point == new Vector2(5, 5)));
    }

    [TestMethod]
    public void AShape_IsDrawnWithItsSketchedLine_AndMeasuredWithIt()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 100, 200, 100);
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(width: Length.FromPoints(2), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)), join: new RoundJoin(), sketch: new LineSketch(LineSketchType.Freehand, 7), alignment: PenAlignment.Inset);

        ScenePage page = scene.BuildSlide(0);

        GraphicsPath drawn = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath).Single().AsStrokePath().Path];
        Assert.IsGreaterThan(100, drawn.Points.Length);
        RectangleF visual = page.Metrics.Find(ElementRef.Of(shape))!.VisualBounds;
        Assert.AreEqual(95, visual.X, 0.01);
        Assert.AreEqual(210, visual.Width, 0.01);
        Assert.AreEqual(TestSceneEnvironment.Text(page), TestSceneEnvironment.Text(scene.BuildSlide(0)));
        scene.Sink.AssertNone();
    }
}
