// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Geometry;

/// <summary>Where the corners of shapes come to lie (T24.02.01, FR-SCN-090, spec 24 section 6.2). The expected points were worked out by hand.</summary>
[TestClass]
public sealed class SceneTransformsTests
{
    private const float Tolerance = 1e-4f;

    /// <summary>A box of 200 × 100 at (100, 50), so its center is (200, 100).</summary>
    [TestMethod]
    [DataRow(0, false, false, 100, 50, 300, 50)]
    [DataRow(30, false, false, 138.39746, 6.69873, 311.60254, 106.69873)]
    [DataRow(0, true, false, 300, 50, 100, 50)]
    [DataRow(0, false, true, 100, 150, 300, 150)]
    [DataRow(0, true, true, 300, 150, 100, 150)]
    [DataRow(30, true, false, 311.60254, 106.69873, 138.39746, 6.69873)]
    [DataRow(30, false, true, 88.39746, 93.30127, 261.60254, 193.30127)]
    public void Shape_RotationAndFlips_MoveTheTopCorners(double degrees, bool flipHorizontal, bool flipVertical, double leftX, double leftY, double rightX, double rightY)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = TestSceneEnvironment.AddBox(scene.Presentation.Slides[0].Shapes.Shapes, "box");
        shape.Transform = Frame(100, 50, 200, 100, degrees, flipHorizontal, flipVertical);

        Matrix3x2 matrix = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);

        Assert.AreEqual(new SizeF(200, 100), size);
        AssertPoint(leftX, leftY, matrix, 0, 0);
        AssertPoint(rightX, rightY, matrix, 200, 0);
    }

    [TestMethod]
    public void Group_ScaleTwoWithChildOffset_ScalesTheBoxAndNotTheMatrix()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        GroupShape group = AddGroup(scene.Presentation.Slides[0].Shapes.Shapes, (100, 100, 400, 200), (50, 20, 200, 100));
        AutoShape shape = TestSceneEnvironment.AddBox(group.Shapes, "child");
        shape.Transform = Frame(100, 45, 60, 30);

        Matrix3x2 matrix = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);

        Assert.AreEqual(new SizeF(120, 60), size);
        Assert.AreEqual(Matrix3x2.CreateTranslation(200, 150), matrix);
    }

    /// <summary>A group of twice the size holds one turned by 90°, which holds one that holds a mirrored shape; the scales multiply to 4.</summary>
    [TestMethod]
    public void Group_ThreeNested_ComposesScaleRotationAndFlip()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        GroupShape outer = AddGroup(scene.Presentation.Slides[0].Shapes.Shapes, (0, 0, 200, 200), (0, 0, 100, 100));
        GroupShape middle = AddGroup(outer.Shapes, (10, 10, 40, 40), (0, 0, 20, 20), degrees: 90);
        GroupShape inner = AddGroup(middle.Shapes, (0, 0, 10, 10), (0, 0, 10, 10));
        AutoShape shape = TestSceneEnvironment.AddBox(inner.Shapes, "leaf");
        shape.Transform = Frame(0, 0, 5, 5, flipHorizontal: true);

        Matrix3x2 matrix = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);

        Assert.AreEqual(new SizeF(20, 20), size);
        AssertPoint(100, 40, matrix, 0, 0);
        AssertPoint(80, 20, matrix, 20, 20);
    }

    /// <summary>
    /// A group of 3 : 1 around a child of 100 × 20 at (0, 40), whose center goes to (150, 50): on its side the child is stretched across its height, as the
    /// picture of PowerPoint shows it. The local corner (0, 0) is then the upper right one.
    /// </summary>
    [TestMethod]
    [DataRow(0, false, 300, 20, 0, 40)]
    [DataRow(90, false, 100, 60, 180, 0)]
    [DataRow(270, false, 100, 60, 120, 100)]
    [DataRow(90, true, 100, 60, 180, 100)]
    public void Group_ScaleOfAChildOnItsSide_ChangesPlaces(double degrees, bool flipHorizontal, double width, double height, double x, double y)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        GroupShape group = AddGroup(scene.Presentation.Slides[0].Shapes.Shapes, (0, 0, 300, 100), (0, 0, 100, 100));
        AutoShape shape = TestSceneEnvironment.AddBox(group.Shapes, "child");
        shape.Transform = Frame(0, 40, 100, 20, degrees, flipHorizontal);

        Matrix3x2 matrix = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);

        Assert.AreEqual(new SizeF((float)width, (float)height), size);
        AssertPoint(x, y, matrix, 0, 0);
    }

    [TestMethod]
    public void Group_ZeroChildExtent_UsesScaleOneAndReportsItOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Builder = new SceneBuilder(TestPart.Boxes) };
        GroupShape group = AddGroup(scene.Presentation.Slides[0].Shapes.Shapes, (10, 10, 100, 50), (0, 0, 0, 25));
        AutoShape shape = TestSceneEnvironment.AddBox(group.Shapes, "child");
        shape.Transform = Frame(5, 5, 20, 10);

        Matrix3x2 matrix = SlideSpaceTransforms.Instance.GetShapeTransform(shape, out SizeF size);
        _ = scene.BuildSlide(0);

        Assert.AreEqual(new SizeF(20, 20), size);
        Assert.AreEqual(Matrix3x2.CreateTranslation(15, 20), matrix);
        scene.Sink.AssertCodes("PS0904");
    }

    internal static DeclaredTransform Frame(double x, double y, double width, double height, double degrees = 0, bool flipHorizontal = false, bool flipVertical = false)
    {
        Rect2D box = TestSceneEnvironment.Box(x, y, width, height);
        return new DeclaredTransform(new Point2D(box.X, box.Y), new Size2D(box.Width, box.Height), Angle.FromDegrees(degrees), flipHorizontal, flipVertical);
    }

    private static GroupShape AddGroup(ShapeCollection shapes, (double X, double Y, double W, double H) frame, (double X, double Y, double W, double H) children, double degrees = 0)
    {
        var group = new GroupShape();
        shapes.Add(group);
        Rect2D outer = TestSceneEnvironment.Box(frame.X, frame.Y, frame.W, frame.H);
        Rect2D inner = TestSceneEnvironment.Box(children.X, children.Y, children.W, children.H);
        group.Transform = new DeclaredGroupTransform(
            new Point2D(outer.X, outer.Y),
            new Size2D(outer.Width, outer.Height),
            new Point2D(inner.X, inner.Y),
            new Size2D(inner.Width, inner.Height),
            Angle.FromDegrees(degrees),
            null,
            null);
        return group;
    }

    private static void AssertPoint(double x, double y, Matrix3x2 matrix, float localX, float localY)
    {
        var point = Vector2.Transform(new Vector2(localX, localY), matrix);
        Assert.AreEqual(x, point.X, Tolerance);
        Assert.AreEqual(y, point.Y, Tolerance);
    }
}
