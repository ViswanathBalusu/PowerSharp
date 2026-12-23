// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Tests.Shapes;

/// <summary>Whether a point is on a shape (T09.19.08, FR-SHP-057). Lengths are points.</summary>
[TestClass]
public sealed class ShapeHitTesterTests
{
    /// <summary>A box of 200 × 100 about (200, 150). At 90° it reaches from 150 to 250 and from 50 to 250.</summary>
    [TestMethod]
    [DataRow(0, 101, 101, true)]
    [DataRow(0, 99, 150, false)]
    [DataRow(0, 299, 199, true)]
    [DataRow(90, 101, 150, false)]
    [DataRow(90, 151, 51, true)]
    [DataRow(90, 249, 249, true)]
    [DataRow(90, 251, 150, false)]
    public void Fill_OfATurnedBox(double degrees, double x, double y, bool expected)
    {
        using var deck = Presentation.Create();
        AutoShape shape = Add(deck, PresetShape.Rectangle, 100, 100, 200, 100, degrees);
        shape.Format.Line = new LineProperties(fill: Fill.None);

        Assert.AreEqual(expected, shape.HitTest(Point(x, y)));
    }

    /// <summary>An ellipse does not fill the corners of its box, a ring not its middle, and a right triangle, whose square corner is at the lower left, follows its flips.</summary>
    [TestMethod]
    [DataRow(PresetShape.Ellipse, false, 105, 105, false)]
    [DataRow(PresetShape.Ellipse, false, 200, 105, true)]
    [DataRow(PresetShape.Donut, false, 200, 150, false)]
    [DataRow(PresetShape.Donut, false, 105, 150, true)]
    [DataRow(PresetShape.RightTriangle, false, 110, 190, true)]
    [DataRow(PresetShape.RightTriangle, false, 290, 190, false)]
    [DataRow(PresetShape.RightTriangle, true, 110, 190, false)]
    [DataRow(PresetShape.RightTriangle, true, 290, 190, true)]
    public void Fill_FollowsTheGeometry(PresetShape preset, bool flipHorizontal, double x, double y, bool expected)
    {
        using var deck = Presentation.Create();
        AutoShape shape = Add(deck, preset, 100, 100, 200, 100, flipHorizontal: flipHorizontal);
        shape.Format.Line = new LineProperties(fill: Fill.None);

        Assert.AreEqual(expected, shape.HitTest(Point(x, y)));
    }

    /// <summary>A line of 1 point is hit within 1.5 points and one of 10 within 5; without a fill it has no width.</summary>
    [TestMethod]
    [DataRow(1, true, 1.4, true)]
    [DataRow(1, true, 1.6, false)]
    [DataRow(10, true, 4.9, true)]
    [DataRow(10, true, 5.1, false)]
    [DataRow(10, false, 1, false)]
    public void Line_IsAtLeastThreePointsWide(double width, bool isVisible, double distance, bool expected)
    {
        using var deck = Presentation.Create();
        AutoShape shape = Add(deck, PresetShape.Rectangle, 100, 100, 200, 100);
        shape.Format.Line = new LineProperties(Length.FromPoints(width), fill: isVisible ? Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)) : Fill.None);

        Assert.AreEqual(expected, shape.HitTest(Point(100 - distance, 150)));
        Assert.IsTrue(shape.HitTest(Point(101, 150)));
    }

    /// <summary>A connector from (100, 100) to (200, 200): (152, 148) is 2.83 points away from it. Its ends are round and its box is not filled.</summary>
    [TestMethod]
    [DataRow(152, 148, false)]
    [DataRow(151, 149, true)]
    [DataRow(110, 190, false)]
    [DataRow(99, 99, true)]
    [DataRow(98, 98, false)]
    public void Connector_IsHitOnItsLine(double x, double y, bool expected)
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        Connector line = slide.Shapes.Shapes.AddConnector(ConnectorRouting.Straight, ConnectorEndpoint.At(Point(100, 100)), ConnectorEndpoint.At(Point(200, 200)));
        line.Format.Line = new LineProperties(Length.FromPoints(1), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        Assert.AreEqual(expected, line.HitTest(Point(x, y)));
    }

    [TestMethod]
    public void Options_ChangeTheLineAndTheEmptyInside()
    {
        using var deck = Presentation.Create();
        AutoShape shape = Add(deck, PresetShape.Rectangle, 100, 100, 200, 100);
        shape.Format.Fill = Fill.None;
        shape.Format.Line = new LineProperties(Length.FromPoints(1), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 0)));

        Assert.IsTrue(shape.HitTest(Point(200, 150)));
        Assert.IsFalse(shape.HitTest(Point(200, 150), new HitTestOptions { RequiresVisibleFill = true }));
        Assert.IsTrue(shape.HitTest(Point(200, 101), new HitTestOptions { RequiresVisibleFill = true }));
        Assert.IsTrue(shape.HitTest(Point(94, 150), new HitTestOptions { MinimumLineWidth = Length.FromPoints(13) }));
        Assert.IsFalse(shape.HitTest(Point(99, 150), new HitTestOptions { MinimumLineWidth = new Length(-1) }));
        Assert.AreEqual(Length.FromPoints(3), HitTestOptions.Default.MinimumLineWidth);
    }

    /// <summary>A group of twice the size: its child of 50 × 50 at (0, 0) covers 100 × 100 from (100, 100) on. The gap beside it is no part of the group.</summary>
    [TestMethod]
    public void Group_IsHitWhereAVisibleChildIs()
    {
        using var deck = Presentation.Create();
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        var group = new GroupShape();
        slide.Shapes.Shapes.Add(group);
        group.Transform = new DeclaredGroupTransform(Point(100, 100), Size(400, 200), Point(0, 0), Size(200, 100), default, null, null);
        AutoShape child = group.Shapes.AddAutoShape(PresetShape.Rectangle, new Rect2D(default, default, Length.FromPoints(50), Length.FromPoints(50)));

        Assert.IsTrue(group.HitTest(Point(190, 190)));
        Assert.IsTrue(child.HitTest(Point(190, 190)));
        Assert.IsFalse(group.HitTest(Point(300, 150)));
        child.IsHidden = true;
        Assert.IsFalse(group.HitTest(Point(190, 190)));
        Assert.IsTrue(child.HitTest(Point(190, 190)));
    }

    private static AutoShape Add(Presentation deck, PresetShape preset, double x, double y, double width, double height, double degrees = 0, bool flipHorizontal = false)
    {
        Slide slide = deck.Slides.Add(deck.Layouts[0]);
        AutoShape shape = slide.Shapes.Shapes.AddAutoShape(preset, new Rect2D(Length.FromPoints(x), Length.FromPoints(y), Length.FromPoints(width), Length.FromPoints(height)));
        shape.Transform = new DeclaredTransform(Point(x, y), Size(width, height), Angle.FromDegrees(degrees), flipHorizontal, null);
        return shape;
    }

    private static Point2D Point(double x, double y)
    {
        return new Point2D(Length.FromPoints(x), Length.FromPoints(y));
    }

    private static Size2D Size(double width, double height)
    {
        return new Size2D(Length.FromPoints(width), Length.FromPoints(height));
    }
}
