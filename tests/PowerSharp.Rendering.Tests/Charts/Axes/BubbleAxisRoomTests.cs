// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Tests.Charts.Axes;

/// <summary>The room of bubbles on their axes (spec 17 section 6.3.2). The bounds are those that PowerPoint 16.0 build 20625 gave for the data.</summary>
[TestClass]
public sealed class BubbleAxisRoomTests
{
    [TestMethod]
    [DataRow(100, 0.8, 2.7, 0.5, 0.0, 3.5)]
    [DataRow(100, 1.5, 3.6, 0.5, 0.0, 4.5)]
    [DataRow(10, 0.8, 2.7, 0.5, 0.0, 3.0)]
    [DataRow(10, 1.5, 3.6, 0.5, 0.0, 4.0)]
    [DataRow(30, 0.8, 2.7, 0.5, 0.0, 3.0)]
    [DataRow(30, 1.5, 3.6, 0.5, 0.0, 4.0)]
    [DataRow(200, 0.8, 2.7, 0.5, -0.5, 4.0)]
    [DataRow(200, 1.5, 3.6, 0.5, 0.0, 5.0)]
    [DataRow(300, 0.8, 2.7, 0.5, -1.0, 4.5)]
    [DataRow(300, 1.5, 3.6, 1.0, -1.0, 6.0)]
    [DataRow(100, 1.0, 10.0, 2.0, -2.0, 12.0)]
    [DataRow(100, 10.0, 100.0, 20.0, -20.0, 120.0)]
    [DataRow(10, 1.0, 10.0, 2.0, 0.0, 12.0)]
    [DataRow(10, 10.0, 100.0, 20.0, 0.0, 120.0)]
    [DataRow(100, -10.0, 10.0, 5.0, -15.0, 15.0)]
    [DataRow(100, -100.0, 100.0, 50.0, -150.0, 150.0)]
    [DataRow(100, 90.0, 100.0, 2.0, 88.0, 102.0)]
    [DataRow(100, 900.0, 1000.0, 20.0, 880.0, 1020.0)]
    [DataRow(30, 90.0, 100.0, 2.0, 88.0, 102.0)]
    [DataRow(30, 900.0, 1000.0, 20.0, 880.0, 1020.0)]
    [DataRow(300, 1.0, 10.0, 2.0, -4.0, 16.0)]
    [DataRow(300, 10.0, 100.0, 20.0, -40.0, 160.0)]
    public void Scale_Bubbles_HaveTheMeasuredBounds(int scale, double low, double high, double unit, double minimum, double maximum)
    {
        var defaults = new AxisScalingParameters();
        AxisScalingParameters parameters = defaults with { BubbleHeadroom = defaults.BubbleHeadroomPerScale * scale / 100 };

        AxisScale found = LinearAxisScaler.Scale(new DataRange(low, high), new AxisScaleOptions { MajorUnit = unit }, new AxisExtent(400, 12, false, 10), parameters, AxisRangeKind.Coordinates);

        Assert.AreEqual(minimum, found.Minimum, 1e-9);
        Assert.AreEqual(maximum, found.Maximum, 1e-9);
    }
}
