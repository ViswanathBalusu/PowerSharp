// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.AgentInterface;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Rendering.Tests.Scene.ThreeD;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.Effects3D;

/// <summary>What the camera of a shape does to the page (T24.06.03, spec 24 section 6.8.1). The shape is at (100, 100), 100 by 60 points, with its middle at (150, 130).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SCN-185")]
[Requirement("FR-SCN-187")]
public sealed class CameraSceneTests
{
    private static Scene3D Turned(double latitude, double longitude, double revolution, PresetCamera preset = PresetCamera.OrthographicFront)
    {
        var rotation = new Rotation3D(Angle.FromDegrees(latitude), Angle.FromDegrees(longitude), Angle.FromDegrees(revolution));
        return new Scene3D(new Camera3D(preset, null, null, rotation), ThreeDScene.Front.LightRig, null);
    }

    private static RectangleF Bounds(ThreeDScene scene, ScenePage page)
    {
        return page.Metrics.Find(ElementRef.Of(scene.Shape))!.GeometryBounds;
    }

    private static void AssertBounds(double x, double y, double width, double height, RectangleF actual)
    {
        Assert.AreEqual(x, actual.X, 0.05);
        Assert.AreEqual(y, actual.Y, 0.05);
        Assert.AreEqual(width, actual.Width, 0.05);
        Assert.AreEqual(height, actual.Height, 0.05);
    }

    [TestMethod]
    public void AFlatShape_IsDrawnAsTheCameraSeesIt()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = Turned(0, 0, 90);

        ScenePage page = scene.Build();

        Assert.AreEqual((128, 128, 128), scene.Pixel(150, 85));
        Assert.AreEqual((255, 255, 255), scene.Pixel(105, 130));
        AssertBounds(120, 80, 60, 100, Bounds(scene, page));
        scene.Environment.Sink.AssertNone();
    }

    [TestMethod]
    public void ALongitude_MakesTheShapeNarrower()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = Turned(0, 60, 0);

        AssertBounds(125, 100, 50, 60, Bounds(scene, scene.Build()));
    }

    /// <summary>The camera sees the shape before it is turned on the slide: 100 by 30 points, then a quarter turn.</summary>
    [TestMethod]
    public void TheRotationOfTheShape_FollowsTheCamera()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = Turned(60, 0, 0);
        scene.Shape.DeclaredTransform = scene.Shape.DeclaredTransform! with { Rotation = Angle.FromDegrees(90) };

        AssertBounds(135, 80, 30, 100, Bounds(scene, scene.Build()));
    }

    /// <summary>The first corner of a mirrored shape is where the second one of the shape is without the flip.</summary>
    [TestMethod]
    public void AFlip_ComesBeforeTheCamera()
    {
        using var scene = new ThreeDScene(PresetShape.RightTriangle);
        scene.Shape.Format.Scene3D = Turned(0, 0, 90);
        scene.Build();
        (byte, byte, byte) corner = scene.Pixel(150, 90);
        (byte, byte, byte) opposite = scene.Pixel(150, 169);

        scene.Shape.DeclaredTransform = scene.Shape.DeclaredTransform! with { FlipHorizontal = true };
        scene.Build();

        Assert.AreNotEqual(corner, opposite);
        Assert.AreEqual(corner, scene.Pixel(150, 169));
        Assert.AreEqual(opposite, scene.Pixel(150, 90));
    }

    [TestMethod]
    public void ACameraAtTheEdgeOfTheShape_ShowsNothingAndDoesNotFail()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = Turned(0, 90, 0);

        ScenePage page = scene.Build();

        Assert.AreEqual((255, 255, 255), scene.Pixel(130, 130));
        Assert.IsLessThan(0.1f, Bounds(scene, page).Width);
    }

    [TestMethod]
    [DataRow(PresetCamera.OrthographicFront)]
    [DataRow(PresetCamera.LegacyObliqueFront)]
    public void ACameraInFront_AddsNoCommand(PresetCamera preset)
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = null;
        int without = scene.Build().DisplayList.Commands.Length;
        scene.Shape.Format.Scene3D = new Scene3D(new Camera3D(preset, null, null, null), ThreeDScene.Front.LightRig, null);

        Assert.AreEqual(without, scene.Build().DisplayList.Commands.Length);
        scene.Environment.Sink.AssertNone();
    }

    /// <summary>Parallel edges stay parallel here, which only a parallel camera does.</summary>
    [TestMethod]
    public void AFittedPerspective_IsReported()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = new Scene3D(new Camera3D(PresetCamera.PerspectiveLeft, null, null, null), ThreeDScene.Front.LightRig, null);

        ScenePage page = scene.Build();

        scene.Environment.Sink.AssertCodes("PS1005");
        Assert.IsLessThan(100f, Bounds(scene, page).Width);
    }

    [TestMethod]
    public void TheTextOfTheShape_IsSeenByTheSameCamera()
    {
        using var scene = new TestSceneEnvironment(slides: 1) { Fonts = PowerSharp.Testing.Fonts.TestFonts.Provider };
        PowerSharp.Shapes.AutoShape shape = scene.Presentation.Slides[0].Shapes.Shapes.AddAutoShape(PresetShape.Rectangle, TestSceneEnvironment.Box(100, 100, 100, 60), "Text");
        shape.Format.Scene3D = Turned(0, 0, 180);

        ScenePage page = scene.BuildSlide(0);

        Matrix3x2 current = Matrix3x2.Identity;
        var open = new Stack<Matrix3x2>();
        foreach (Command command in page.DisplayList.Commands)
        {
            switch (command.Opcode)
            {
                case Opcode.PushTransform:
                    open.Push(current);
                    current = command.AsPushTransform(page.DisplayList.Payloads).Transform * current;
                    break;
                case Opcode.PopTransform:
                    current = open.Pop();
                    break;
                case Opcode.DrawGlyphRun:
                    Assert.AreEqual(-1f, current.M11, 0.001f);
                    Assert.AreEqual(-1f, current.M22, 0.001f);
                    return;
                default:
                    break;
            }
        }

        Assert.Fail("There is no text on the page.");
    }
}
