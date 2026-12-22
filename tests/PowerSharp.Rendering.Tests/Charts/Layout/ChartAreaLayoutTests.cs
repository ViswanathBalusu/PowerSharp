// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.Layout;

[TestClass]
public sealed class ChartAreaLayoutTests
{
    [TestMethod]
    [DataRow(500.0, 300.0)]
    [DataRow(100.0, 100.0)]
    public void Create_Content_IsInsideByThePadding(double width, double height)
    {
        var area = ChartAreaLayout.Create(width, height, false, new ChartLayoutParameters { ChartAreaPadding = 6 });

        ChartTestDeck.AssertRect(area.Area, 0, 0, width, height);
        ChartTestDeck.AssertRect(area.Content, 6, 6, width - 12, height - 12);
        Assert.HasCount(4, area.Outline.Points.ToArray());
    }

    // Measured in PowerPoint: 9 pt for every size of the chart.
    [TestMethod]
    [DataRow(100.0, 100.0, 9.0)]
    [DataRow(800.0, 450.0, 9.0)]
    [DataRow(10.0, 400.0, 5.0)]
    public void Create_RoundedCorners_HaveTheSameRadius(double width, double height, double radius)
    {
        var area = ChartAreaLayout.Create(width, height, true, new ChartLayoutParameters());

        Assert.AreEqual(radius, area.Outline.Points[0].X, 1e-4);
        Assert.AreEqual(0, area.Outline.Points[0].Y, 1e-4);
        Assert.AreEqual(width, area.Outline.Bounds.Width, 1e-3);
        Assert.AreEqual(height, area.Outline.Bounds.Height, 1e-3);
    }

    [TestMethod]
    public void Create_FrameSmallerThanThePadding_HasEmptyContent()
    {
        ChartRect content = ChartAreaLayout.Create(8, 300, false, new ChartLayoutParameters()).Content;

        Assert.IsTrue(content.IsEmpty);
        Assert.AreEqual(0, content.Width);
    }
}
