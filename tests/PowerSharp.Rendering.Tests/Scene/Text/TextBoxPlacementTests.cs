// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Geometry;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Rendering.Tests.Scene.Text;

/// <summary>
/// Where the text of a shape of 200 × 100 at (0, 0) lies (T24.03.01, FR-SCN-131, FR-SCN-132). Its text rectangle is (20, 10) to (120, 60), so its center is
/// (70, 35). The rules were checked against slides that PowerPoint exported.
/// </summary>
[TestClass]
public sealed class TextBoxPlacementTests
{
    private static readonly RectangleF s_rectangle = new(20, 10, 100, 50);

    /// <summary>The page position of the top left corner of the text and the direction of its lines, which are never mirrored.</summary>
    [TestMethod]
    [DataRow(false, false, 0, 20, 10, 0)]
    [DataRow(true, false, 0, 80, 10, 0)]
    [DataRow(false, true, 0, 120, 90, 180)]
    [DataRow(true, true, 0, 180, 90, 180)]
    [DataRow(false, false, 90, 140, -30, 90)]
    [DataRow(false, true, 90, 60, 70, 270)]
    [DataRow(true, false, 90, 140, 30, 90)]
    public void Shape_FlipsAndRotation(bool flipHorizontal, bool flipVertical, double degrees, double x, double y, double direction)
    {
        FillRotation place = GradientScene.Place(0, 0, 200, 100, degrees, flipHorizontal, flipVertical);

        var text = TextBoxPlacement.Create(place.BoxToPage, s_rectangle, VerticalTextKind.Horizontal, 0, false);

        Assert.AreEqual(new SizeF(100, 50), text.Size);
        Assert.AreEqual(text.RectangleTransform, text.FrameTransform);
        AssertFrame(x, y, direction, text.FrameTransform);
    }

    [TestMethod]
    [DataRow(false, 95, -15, 90)]
    [DataRow(true, 105, 115, 270)]
    public void Body_Rotation_TurnsAboutTheCenterOfTheRectangle(bool flipVertical, double x, double y, double direction)
    {
        FillRotation place = GradientScene.Place(0, 0, 200, 100, flipVertical: flipVertical);

        var text = TextBoxPlacement.Create(place.BoxToPage, s_rectangle, VerticalTextKind.Horizontal, 90, false);

        Assert.AreEqual(new SizeF(100, 50), text.Size);
        AssertFrame(flipVertical ? 45 : x, y, direction, text.FrameTransform);
    }

    /// <summary>The center of the text rectangle is (−30, −15) from that of the shape; upright text keeps it and drops the turn and the flips.</summary>
    [TestMethod]
    [DataRow(30, false, 100, 50, 31.51924, -2.99038)]
    [DataRow(30, true, 100, 50, 16.51924, 22.99038)]
    [DataRow(44.9, false, 100, 50, 39.33873, -6.80105)]
    [DataRow(45, false, 50, 100, 64.39340, -31.81981)]
    [DataRow(90, false, 50, 100, 90, -30)]
    [DataRow(134.9, false, 50, 100, 106.80126, -10.66212)]
    [DataRow(135, false, 100, 50, 81.81981, 14.39340)]
    [DataRow(270, false, 50, 100, 60, 30)]
    public void Upright_IsLaidOutInTheUprightRectangle(double degrees, bool flipVertical, float width, float height, double x, double y)
    {
        FillRotation place = GradientScene.Place(0, 0, 200, 100, degrees, flipVertical: flipVertical);

        var text = TextBoxPlacement.Create(place.BoxToPage, s_rectangle, VerticalTextKind.Horizontal, 0, true);

        Assert.AreEqual(new SizeF(width, height), text.Size);
        AssertFrame(x, y, 0, text.FrameTransform);
    }

    /// <summary>The frame of vertical text is 50 wide and 100 high; its lines run down from the top right or up from the bottom left.</summary>
    [TestMethod]
    [DataRow(VerticalTextKind.Vertical, 120, 10, 90)]
    [DataRow(VerticalTextKind.EastAsianVertical, 120, 10, 90)]
    [DataRow(VerticalTextKind.Vertical270, 20, 60, 270)]
    public void Vertical_TurnsTheFrame(VerticalTextKind kind, double x, double y, double direction)
    {
        var text = TextBoxPlacement.Create(Matrix3x2.Identity, s_rectangle, kind, 0, false);

        Assert.AreEqual(new SizeF(100, 50), text.Size);
        AssertFrame(20, 10, 0, text.RectangleTransform);
        AssertFrame(x, y, direction, text.FrameTransform);
    }

    [TestMethod]
    public void Of_UsesTheTextRectangleAndTheEffectiveValues()
    {
        TextBoxPlacement? text = null;
        SceneComponents components = TestPart.Boxes with { Text = new TestPart(element => text = TextBoxPlacement.Of(element)) };
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(components) };
        AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Pentagon, TestSceneEnvironment.Box(0, 0, 200, 100), "text");
        shape.Geometry = PresetGeometry.Create(PresetShape.Rectangle);
        shape.Transform = SceneTransformsTests.Frame(0, 0, 200, 100, flipVertical: true);
        shape.TextBody!.Properties.Rotation = Angle.FromDegrees(90);

        _ = scene.BuildSlide(0);

        Assert.AreEqual(new SizeF(200, 100), text!.Value.Size);
        AssertFrame(200, 100, 180, text.Value.RectangleTransform);
        AssertFrame(50, 150, 270, text.Value.FrameTransform);
    }

    private static void AssertFrame(double x, double y, double direction, Matrix3x2 frame)
    {
        GradientScene.AssertPoint(x, y, new PointF(frame.M31, frame.M32));
        (double sin, double cos) = Math.SinCos(direction * Math.PI / 180);
        Assert.AreEqual(cos, frame.M11, 1e-5);
        Assert.AreEqual(sin, frame.M12, 1e-5);
        Assert.AreEqual(-sin, frame.M21, 1e-5);
        Assert.AreEqual(cos, frame.M22, 1e-5);
    }
}