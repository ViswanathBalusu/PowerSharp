// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Metrics;

/// <summary>The visual bounds of shapes with lines, arrowheads and effects (T10.09.04, FR-FMT-134, FR-SHP-056).</summary>
[TestClass]
public sealed class FormattingExtentProviderTests
{
    private static readonly ColorSpec s_color = ColorSpec.FromSrgb(200, 0, 0);

    [TestMethod]
    public void WithoutTheCall_TheLineDoesNotCount()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AddBox(scene, new LineProperties(Length.FromPoints(8), fill: Fill.Solid(s_color)));

        AssertBounds(100, 100, 200, 100, shape);
        scene.Presentation.UseVisualExtents();
        scene.Presentation.UseVisualExtents();
        AssertBounds(96, 96, 208, 108, shape);
        Assert.HasCount(1, scene.Presentation.VisualExtentProviders);
        Assert.ThrowsExactly<ArgumentNullException>(static () => RenderingExtensions.UseVisualExtents(null!));
    }

    /// <summary>Half of 8 points, times the miter limit; an inset line lies inside and a line without a fill is none.</summary>
    [TestMethod]
    [DataRow(PenAlignment.Center, 3.0, true, 12)]
    [DataRow(PenAlignment.Inset, 3.0, true, 0)]
    [DataRow(PenAlignment.Center, 3.0, false, 0)]
    public void Line_ReachesOut(PenAlignment alignment, double miterLimit, bool isVisible, double around)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.UseVisualExtents();
        AutoShape shape = AddBox(scene, new LineProperties(
            Length.FromPoints(8),
            alignment: alignment,
            fill: isVisible ? Fill.Solid(s_color) : Fill.None,
            join: LineJoin.Miter(Ratio.FromFraction(miterLimit))));

        AssertBounds(100 - around, 100 - around, 200 + (2 * around), 100 + (2 * around), shape);
    }

    /// <summary>The line turns with its shape: at 90° the box of 200 × 100 about (200, 150) stands upright.</summary>
    [TestMethod]
    public void Rotation_TurnsTheExtents()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.UseVisualExtents();
        AutoShape shape = AddBox(scene, new LineProperties(Length.FromPoints(8), fill: Fill.Solid(s_color), join: LineJoin.Round));
        shape.Transform = SceneTransformsTests.Frame(100, 100, 200, 100, 90);

        AssertBounds(146, 46, 108, 208, shape);
    }

    /// <summary>A large head of a 6 point line is 30 points wide; the round join of the line reaches out by 3 points.</summary>
    [TestMethod]
    public void Arrowhead_WidensALevelLine()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.UseVisualExtents();
        Connector line = scene.Presentation.Slides[0].Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(Point(100, 100)), ConnectorEndpoint.At(Point(300, 100)));
        line.Format.Line = new LineProperties(Length.FromPoints(6), fill: Fill.Solid(s_color), join: LineJoin.Round, tail: new LineEnd(LineEndType.Triangle, LineEndSize.Large, LineEndSize.Large));

        AssertBounds(97, 85, 206, 30, line);
    }

    /// <summary>A shadow without blur 50 points to the right; the tip of the callout, which lies outside of its box, counts as well.</summary>
    [TestMethod]
    public void ShadowAndGeometry_CountOutsideOfTheBox()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.UseVisualExtents();
        AutoShape shape = AddBox(scene, new LineProperties(fill: Fill.None));
        shape.Format.Effects = new EffectList(OuterShadow: new OuterShadow(s_color, default, Length.FromPoints(50), default, Ratio.FromPercent(100), Ratio.FromPercent(100), default, default, RectAlignment.TopLeft, false));
        AssertBounds(100, 100, 250, 100, shape);

        // The default tip is 20,833/100,000 of the width left of the center and 62,500/100,000 of the height below it.
        AutoShape callout = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.WedgeRectangleCallout, TestSceneEnvironment.Box(100, 100, 200, 100));
        callout.Format.Line = new LineProperties(fill: Fill.None);
        AssertBounds(100, 100, 200, 112.5, callout);
    }

    [TestMethod]
    public void Group_ReachesAsFarAsItsVisibleChildren()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        scene.Presentation.UseVisualExtents();
        var group = new GroupShape();
        scene.Presentation.Slides[0].Shapes.Shapes.Add(group);
        Rect2D box = TestSceneEnvironment.Box(0, 0, 400, 300);
        group.Transform = new DeclaredGroupTransform(new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), default, null, null);
        AutoShape child = TestSceneEnvironment.AddBox(group.Shapes, "child", 0, 0, 400, 300);
        child.Format.Line = new LineProperties(Length.FromPoints(20), fill: Fill.Solid(s_color), join: LineJoin.Round);

        AssertBounds(-10, -10, 420, 320, group);
        child.IsHidden = true;
        AssertBounds(0, 0, 400, 300, group);
    }

    private static AutoShape AddBox(TestSceneEnvironment scene, LineProperties line)
    {
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box", 100, 100, 200, 100);
        shape.Format.Line = line;
        return shape;
    }

    private static Point2D Point(double x, double y)
    {
        return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
    }

    private static void AssertBounds(double x, double y, double width, double height, Shape shape)
    {
        Rect2D bounds = shape.GetSlideBounds(BoundsKind.Visual);
        Assert.AreEqual(x, bounds.X.ToPoints(), 0.01);
        Assert.AreEqual(y, bounds.Y.ToPoints(), 0.01);
        Assert.AreEqual(width, bounds.Width.ToPoints(), 0.01);
        Assert.AreEqual(height, bounds.Height.ToPoints(), 0.01);
    }
}
