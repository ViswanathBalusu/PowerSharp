// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;
using PowerSharp.Rendering.Charts;

namespace PowerSharp.Rendering.Tests.Charts.ThreeD;

/// <summary>The view of a 3D chart whose file leaves out members of <c>c:view3D</c> or all of it, as measured in PowerPoint 16.0 build 20625 (spec 17 section 6.10.2).</summary>
[TestClass]
public sealed class ChartSpaceInputTests
{
    [TestMethod]
    public void Take_MissingElement_HasAViewOfItsOwn()
    {
        AssertView(new Chart(ChartKind.Classic), ChartGroupKind.Bar3D, 15, 20, isRightAngle: false);
        AssertView(new Chart(ChartKind.Classic), ChartGroupKind.Pie3D, 15, 0, isRightAngle: false);
    }

    [TestMethod]
    public void Take_EmptyElement_HasRightAnglesAndNoRotation()
    {
        var chart = new Chart(ChartKind.Classic);
        chart.View3D.WasPresent = true;

        AssertView(chart, ChartGroupKind.Bar3D, 0, 0, isRightAngle: true);
        AssertView(chart, ChartGroupKind.Pie3D, 0, 0, isRightAngle: false);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void Take_OnlyASize_IsAnElementToo(bool isHeight)
    {
        var chart = new Chart(ChartKind.Classic);
        chart.View3D.HeightPercent = isHeight ? 100 : null;
        chart.View3D.DepthPercent = isHeight ? null : 100;

        AssertView(chart, ChartGroupKind.Line3D, 0, 0, isRightAngle: true);
        Assert.AreEqual(isHeight ? 100.0 : default(double?), ChartSpaceInput.Take(chart, ChartGroupKind.Line3D)!.HeightPercent);
    }

    private static void AssertView(Chart chart, ChartGroupKind kind, double elevation, double rotation, bool isRightAngle)
    {
        ChartView view = ChartSpaceInput.Take(chart, kind)!.View;
        Assert.AreEqual((elevation, rotation, isRightAngle), (view.RotationX, view.RotationY, view.IsRightAngle));
    }
}
