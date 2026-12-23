// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts;
using PowerSharp.Rendering.Scene;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Charts.Labels;

/// <summary>T17.17.05: the pointer of a callout ends at the point, whatever the shape and the size of its box.</summary>
[TestClass]
public sealed class CalloutLabelTests
{
    [TestMethod]
    [DataRow(PresetShape.WedgeRectangleCallout)]
    [DataRow(PresetShape.WedgeRoundRectangleCallout)]
    [DataRow(PresetShape.WedgeEllipseCallout)]
    [DataRow(PresetShape.CloudCallout)]
    public void Create_Pointer_EndsAtThePoint(PresetShape shape)
    {
        var box = new ChartRect(100, 50, 60, 30);
        foreach ((double x, double y) in new[] { (20.0, 200.0), (180.0, 10.0), (130.0, 140.0), (300.0, 65.0) })
        {
            PresetGeometry geometry = CalloutLabel.Create(shape, box, new ChartPlace(x, y));
            var outline = ShapeOutline.Of(geometry, new((float)box.Width, (float)box.Height), CancellationToken.None);

            // The pointer of a cloud ends with a circle around the point.
            double tolerance = shape == PresetShape.CloudCallout ? 3 : 0.01;
            double nearest = outline.Paths.SelectMany(static path => path.Path.Points.ToArray()).Min(point => Math.Sqrt(Math.Pow(point.X + box.X - x, 2) + Math.Pow(point.Y + box.Y - y, 2)));
            Assert.IsLessThanOrEqualTo(tolerance, nearest, $"{shape} to {x}, {y}");
        }
    }

    [TestMethod]
    public void Create_LineCallout_EndsAtThePoint()
    {
        var box = new ChartRect(100, 50, 60, 30);

        var outline = ShapeOutline.Of(CalloutLabel.Create(PresetShape.BorderCallout1, box, new ChartPlace(20, 200)), new(60, 30), CancellationToken.None);

        Assert.IsTrue(outline.Paths.SelectMany(static path => path.Path.Points.ToArray()).Any(static point => Math.Abs(point.X + 80) < 0.01 && Math.Abs(point.Y - 150) < 0.01));
    }

    [TestMethod]
    public void Enlarge_Ellipse_HoldsTheText()
    {
        (double width, double height) = CalloutLabel.Enlarge(PresetShape.WedgeEllipseCallout, 30, 15, CancellationToken.None);

        // The largest rectangle in an ellipse is 1 / √2 of its sides.
        Assert.AreEqual(30 * Math.Sqrt(2), width, 0.05);
        Assert.AreEqual(15 * Math.Sqrt(2), height, 0.05);
    }
}
