// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ThreeD;

/// <summary>Contours (T10.14.02), as measured in PowerPoint 16.0 build 20625: centered on the edge of the shape, in their own color.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-036")]
public sealed class ContourBuilderTests
{
    private static readonly (byte R, byte G, byte B) s_blue = (0, 0, 255);
    private static readonly (byte R, byte G, byte B) s_white = (255, 255, 255);

    /// <summary>A contour of 8 on an edge at 100 reaches from 96 to 104.</summary>
    [TestMethod]
    public void Contour_IsCenteredOnTheEdge()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(contour: 8);
        ScenePage page = scene.Build();

        Assert.AreEqual(s_white, scene.Pixel(95, 130));
        Assert.AreEqual(s_blue, scene.Pixel(96, 130));
        Assert.AreEqual(s_blue, scene.Pixel(103, 130));
        Assert.AreEqual(ThreeDScene.Lit(ThreeDScene.LightOn(0, 1)), scene.Pixel(105, 130).R, 1.1);

        // Its corners are round.
        Assert.AreEqual(s_white, scene.Pixel(96, 96));
        Assert.IsNotNull(page);
        scene.Environment.Sink.AssertNone();
    }

    /// <summary>A bevel is in front of the contour and hides its inner half.</summary>
    [TestMethod]
    public void Bevel_CoversTheInnerHalf()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle, contour: 8);
        scene.Build();

        Assert.AreEqual(s_blue, scene.Pixel(98, 130));
        Assert.AreNotEqual(s_blue, scene.Pixel(101, 130));
    }

    /// <summary>The contour lies around the line, and a shape with neither fill nor line still has one.</summary>
    [TestMethod]
    public void Contour_LiesAroundTheLine_AndNeedsNoFill()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Line = new LineProperties(Length.FromPoints(10), fill: Fill.Solid(ThreeDScene.Gray));
        scene.Shape.Format.Shape3D = ThreeDScene.Format(contour: 4);
        scene.Build();
        Assert.AreEqual(s_blue, scene.Pixel(93, 130));
        Assert.AreEqual(s_blue, scene.Pixel(96, 130));
        Assert.AreNotEqual(s_blue, scene.Pixel(98, 130));

        scene.Shape.Format.Line = new LineProperties(fill: Fill.None);
        scene.Shape.Format.Fill = Fill.None;
        scene.Build();
        Assert.AreEqual(s_blue, scene.Pixel(98, 130));
        Assert.AreEqual(s_white, scene.Pixel(110, 130));
    }

    [TestMethod]
    [Requirement("FR-FMT-134")]
    public void Bounds_HoldTheContour()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(contour: 8);

        RectangleF bounds = scene.Build().Metrics.Elements[0].VisualBounds;

        Assert.AreEqual(new RectangleF(96, 96, 108, 68), bounds);
    }

    [TestMethod]
    public void WithoutAWidthOrAColor_ThereIsNone()
    {
        Shape3D format = ThreeDScene.Format(contour: 8);

        Assert.AreEqual(4f, ContourBuilder.GetReach(format));
        Assert.AreEqual(0f, ContourBuilder.GetReach(format with { ContourColor = null }));
        Assert.AreEqual(0f, ContourBuilder.GetReach(format with { ContourWidth = Length.Zero }));
        Assert.AreEqual(0f, ContourBuilder.GetReach(null));
    }
}
