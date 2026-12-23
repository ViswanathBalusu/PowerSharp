// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

[TestClass]
[Requirement("RR-ANI-003")]
[Requirement("RR-ANI-004")]
[Requirement("RR-ANI-010")]
public sealed class AnimatedTransformTests
{
    [TestMethod]
    [DataRow(2, 1, 0, 0, 0)]
    [DataRow(1, 1, 90, 0, 0)]
    [DataRow(1, 1, 0, 0.25, -0.125)]
    [DataRow(2, 0.5, 30, 0.125, 0.25)]
    [DataRow(-1.5, 1, 45, 0, 0)]
    public void ScaleRotationAndMotion_ApplyInThisOrderAboutTheCenter(double scaleX, double scaleY, double degrees, double offsetX, double offsetY)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 400, 200, 120, 80);

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { ScaleX = scaleX, ScaleY = scaleY, Rotation = Angle.FromDegrees(degrees), Offset = new SlidePoint(offsetX, offsetY) })));

        using RasterImage image = AnimatedSceneProbe.Draw(page);
        double turn = degrees * Math.PI / 180;
        AssertRegion(image, (x, y) =>
        {
            // Back from the slide to the box: without the motion, then the turn, then the scale.
            double dx = x - (460 + (offsetX * image.Width));
            double dy = y - (240 + (offsetY * image.Height));
            double u = ((dx * Math.Cos(turn)) + (dy * Math.Sin(turn))) / scaleX;
            double v = ((dy * Math.Cos(turn)) - (dx * Math.Sin(turn))) / scaleY;
            return Math.Min((60 - Math.Abs(u)) * Math.Abs(scaleX), (40 - Math.Abs(v)) * Math.Abs(scaleY));
        });
    }

    [TestMethod]
    public void ScaleOfATurnedShape_RunsAlongTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 400, 200, 100, 100);
        shape.DeclaredTransform = shape.DeclaredTransform! with { Rotation = Angle.FromDegrees(45) };

        using RasterImage image = AnimatedSceneProbe.Draw(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { ScaleX = 2 }))));

        // The square stands on its corner, 70.7 points from the center; only its width doubles.
        double half = 100 / Math.Sqrt(2);
        AssertRegion(image, (x, y) => (half - (Math.Abs(x - 450) / 2) - Math.Abs(y - 250)) / Math.Sqrt(1.25));
    }

    [TestMethod]
    public void Group_MovesItsShapesAndTheirOwnAnimationsAddToIt()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape first = AnimatedSceneProbe.AddFilled(shapes, 100, 100, 100, 100);
        AutoShape second = AnimatedSceneProbe.AddFilled(shapes, 300, 100, 100, 100, red: 0, blue: 255);
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([first, second]);

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((group, new TargetAnimationState { ScaleX = 0.5, ScaleY = 0.5 }), (second, new TargetAnimationState { Offset = new SlidePoint(0, 0.5) })));

        // The group runs from 100 to 400 and has its center at (250, 150). The motion of the member is halved with the group.
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(((byte)255, (byte)0, (byte)0), image.At(200, 150));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At(170, 150));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), image.At(300, 150));
        Assert.AreEqual(((byte)0, (byte)0, (byte)255), image.At(300, 150 + (image.Height / 4)));
        RectangleF bounds = page.Metrics.Find(AgentInterface.ElementRef.Of(second))!.GeometryBounds;
        Assert.AreEqual(275, bounds.X, 0.01);
        Assert.AreEqual(125 + (image.Height / 4.0), bounds.Y, 0.01);
        Assert.AreEqual(50, bounds.Width, 0.01);
    }

    [TestMethod]
    public void Opacity_CoversTheWholeShapeOnce()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 100);
        shape.Format.Line = new LineProperties(Length.FromPoints(20), fill: Fill.Solid(ColorSpec.FromSrgb(0, 0, 255)));

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Opacity = 0.5 })));

        // Under the inner half of the line is the fill, which must not shine through.
        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        AssertColor((255, 128, 128), image.At(150, 150));
        AssertColor((128, 128, 255), image.At(105, 150));
        AssertColor((128, 128, 255), image.At(95, 150));
    }

    [TestMethod]
    public void DisplayList_MatchesItsSnapshot()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 100, 100, 100, 50);

        TestSceneEnvironment.AssertSnapshot(
            scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { ScaleX = 2, Rotation = Angle.FromDegrees(90), Offset = new SlidePoint(0.25, 0), Opacity = 0.25 }))),
            "moved");
    }

    private static void AssertColor((int Red, int Green, int Blue) expected, (byte Red, byte Green, byte Blue) actual)
    {
        Assert.AreEqual(expected.Red, actual.Red, 2);
        Assert.AreEqual(expected.Green, actual.Green, 2);
        Assert.AreEqual(expected.Blue, actual.Blue, 2);
    }

    // Compares a red shape with the distance of each point from its edge, positive inside.
    private static void AssertRegion(RasterImage image, Func<double, double, double> inside)
    {
        int found = 0;
        for (int y = 0; y < image.Height; y += 3)
        {
            for (int x = 0; x < image.Width; x += 3)
            {
                double distance = inside(x + 0.5, y + 0.5);
                if (Math.Abs(distance) > 1.5)
                {
                    Assert.AreEqual(distance > 0 ? 1 : 0, image.AlphaOfRed(x, y), 0.01, $"({x}, {y})");
                    found += distance > 0 ? 1 : 0;
                }
            }
        }

        Assert.IsGreaterThan(100, found);
    }
}
