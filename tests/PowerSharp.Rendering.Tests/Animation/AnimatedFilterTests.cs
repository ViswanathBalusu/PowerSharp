// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Graphics.Commands;
using PowerSharp.Imaging;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Animation;

/// <summary>The filters on a red box of 210 by 126 points. The alpha is compared with the measured rule, a front of 1/7 of the way.</summary>
[TestClass]
[Requirement("RR-ANI-006")]
[Requirement("RR-ANI-013")]
public sealed class AnimatedFilterTests
{
    private const double Left = 100;
    private const double Top = 150;
    private const double Width = 210;
    private const double Height = 126;

    [TestMethod]
    [DataRow(FilterKind.Wipe, FilterParameter.Left)]
    [DataRow(FilterKind.Wipe, FilterParameter.Right)]
    [DataRow(FilterKind.Wipe, FilterParameter.Up)]
    [DataRow(FilterKind.Wipe, FilterParameter.Down)]
    [DataRow(FilterKind.Barn, FilterParameter.InVertical)]
    [DataRow(FilterKind.Barn, FilterParameter.OutHorizontal)]
    [DataRow(FilterKind.Box, FilterParameter.In)]
    [DataRow(FilterKind.Box, FilterParameter.Out)]
    [DataRow(FilterKind.Circle, FilterParameter.In)]
    [DataRow(FilterKind.Circle, FilterParameter.Out)]
    [DataRow(FilterKind.Diamond, FilterParameter.In)]
    [DataRow(FilterKind.Diamond, FilterParameter.Out)]
    [DataRow(FilterKind.Plus, FilterParameter.In)]
    [DataRow(FilterKind.Plus, FilterParameter.Out)]
    [DataRow(FilterKind.Blinds, FilterParameter.Horizontal)]
    [DataRow(FilterKind.Blinds, FilterParameter.Vertical)]
    [DataRow(FilterKind.Checkerboard, FilterParameter.Across)]
    [DataRow(FilterKind.Checkerboard, FilterParameter.Down)]
    [DataRow(FilterKind.Strips, FilterParameter.DownLeft)]
    [DataRow(FilterKind.Strips, FilterParameter.UpRight)]
    [DataRow(FilterKind.Wedge, null)]
    [DataRow(FilterKind.Wheel, null)]
    public void Filter_HasASoftFrontInEntranceAndExit(FilterKind kind, FilterParameter? parameter)
    {
        // PowerPoint plays the entrance backwards for the exits with many parts; their mask is then that of the same part shown.
        bool isBackwards = kind is FilterKind.Blinds or FilterKind.Checkerboard or FilterKind.Strips;
        foreach (double done in (double[])[0.15, 0.5, 0.8])
        {
            using RasterImage entrance = Draw(new FilterState(kind, parameter, kind == FilterKind.Wheel ? 1 : null, done, IsOut: false, 7));
            using RasterImage exit = Draw(new FilterState(kind, parameter, kind == FilterKind.Wheel ? 1 : null, isBackwards ? done : 1 - done, IsOut: true, 7));
            int wrong = 0;
            int count = 0;
            for (double y = 1.5; y < Height; y += 3)
            {
                for (double x = 1.5; x < Width; x += 3)
                {
                    double expected = Alpha(kind, parameter, x / Width, y / Height, done);
                    count++;
                    wrong += Math.Abs(entrance.AlphaOfRed(Left + x, Top + y) - expected) > 0.06 ? 1 : 0;
                    double shown = entrance.AlphaOfRed(Left + x, Top + y);
                    Assert.AreEqual(isBackwards ? shown : 1 - shown, exit.AlphaOfRed(Left + x, Top + y), 0.02, $"{done}: ({x}, {y})");
                }
            }

            // A point next to a jump, for example between two blinds, can have the alpha of the other side.
            Assert.IsLessThan(count * 0.03, wrong, $"{done}: {wrong} of {count}");
        }
    }

    [TestMethod]
    public void Fade_IsAnOpacity()
    {
        using RasterImage image = Draw(new FilterState(FilterKind.Fade, null, null, 0.25, IsOut: false, 7));

        Assert.AreEqual(0.25, image.AlphaOfRed(Left + 5, Top + 5), 0.01);
        Assert.AreEqual(0.25, image.AlphaOfRed(Left + 100, Top + 60), 0.01);
    }

    [TestMethod]
    [DataRow(FilterKind.RandomBar, 0.3, 0.216)]
    [DataRow(FilterKind.RandomBar, 0.7, 0.784)]
    [DataRow(FilterKind.Dissolve, 0.5, 0.5)]
    [DataRow(FilterKind.Dissolve, 0.4, 0.284)]
    public void RandomParts_ShowTheMeasuredShare(FilterKind kind, double progress, double share)
    {
        // Random bars grow as s(p) and the squares of a dissolve as s(s(p)), with s(p) = 3p^2 - 2p^3.
        using RasterImage image = Draw(new FilterState(kind, kind == FilterKind.RandomBar ? FilterParameter.Vertical : null, null, progress, IsOut: false, 7));
        double sum = 0;
        for (int y = 0; y < (int)Height; y++)
        {
            for (int x = 0; x < (int)Width; x++)
            {
                sum += image.AlphaOfRed(Left + x, Top + y);
            }
        }

        // 140 bars or 64 by 39 squares: the share of random parts has a standard deviation below 0.04.
        Assert.AreEqual(share, sum / ((int)Width * (int)Height), 0.1);
    }

    [TestMethod]
    public void Filter_GoesWithTheScaleOfTheShape()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 200, 200, 100, 100);
        var state = new TargetAnimationState { ScaleX = 2, Filter = new FilterState(FilterKind.Wipe, FilterParameter.Left, null, 0.5, IsOut: false, 7) };

        using RasterImage image = AnimatedSceneProbe.Draw(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, state))));

        // The scaled box runs from 150 to 350, and half way the front is in its middle.
        Assert.AreEqual(1, image.AlphaOfRed(220, 250), 0.01);
        Assert.AreEqual(0.5, image.AlphaOfRed(250, 250), 0.03);
        Assert.AreEqual(0, image.AlphaOfRed(280, 250), 0.01);
    }

    [TestMethod]
    public void FilterOfATurnedShape_RunsAlongTheSlide()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, 200, 200, 100, 100);
        shape.DeclaredTransform = shape.DeclaredTransform! with { Rotation = Angle.FromDegrees(45) };

        using RasterImage image = AnimatedSceneProbe.Draw(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Filter = new FilterState(FilterKind.Wipe, FilterParameter.Left, null, 0.5, IsOut: false, 7) }))));

        // The front is upright at every height.
        Assert.AreEqual(0.5, image.AlphaOfRed(250, 220), 0.05);
        Assert.AreEqual(0.5, image.AlphaOfRed(250, 280), 0.05);
        Assert.AreEqual(1, image.AlphaOfRed(225, 250), 0.01);
        Assert.AreEqual(0, image.AlphaOfRed(275, 250), 0.01);
    }

    [TestMethod]
    public void FilterOfAGroup_RunsOverAllItsShapes()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        ShapeCollection shapes = scene.Presentation.Slides[0].Shapes.Shapes;
        AutoShape first = AnimatedSceneProbe.AddFilled(shapes, 100, 100, 100, 100);
        AutoShape second = AnimatedSceneProbe.AddFilled(shapes, 300, 100, 100, 100);
        GroupShape group = scene.Presentation.Slides[0].Shapes.Group([first, second]);

        ScenePage page = scene.BuildSlide(0, AnimatedSceneProbe.Options((group, new TargetAnimationState { Filter = new FilterState(FilterKind.Wipe, FilterParameter.Left, null, 0.5, IsOut: false, 7) })));

        using RasterImage image = AnimatedSceneProbe.Draw(page);
        Assert.AreEqual(1, AnimatedSceneProbe.Count(page, Opcode.PushLayer));
        Assert.AreEqual(1, image.AlphaOfRed(190, 150), 0.01);
        Assert.AreEqual(0, image.AlphaOfRed(310, 150), 0.01);
    }

    private static double Alpha(FilterKind kind, FilterParameter? parameter, double u, double v, double q)
    {
        double x = Math.Abs((2 * u) - 1);
        double y = Math.Abs((2 * v) - 1);
        double angle = Math.Atan2(u - 0.5, 0.5 - v) / (2 * Math.PI);
        angle = angle < 0 ? angle + 1 : angle;
        return (kind, parameter) switch
        {
            (FilterKind.Wipe, FilterParameter.Left) => At(u),
            (FilterKind.Wipe, FilterParameter.Right) => At(1 - u),
            (FilterKind.Wipe, FilterParameter.Up) => At(v),
            (FilterKind.Wipe, _) => At(1 - v),
            (FilterKind.Barn, FilterParameter.InVertical) => At(1 - x),
            (FilterKind.Barn, _) => At(y),
            (FilterKind.Box, FilterParameter.In) => At(1 - Math.Max(x, y)),
            (FilterKind.Box, _) => At(Math.Max(x, y)),
            (FilterKind.Circle, FilterParameter.In) => At(1 - Math.Sqrt(((x * x) + (y * y)) / 2)),
            (FilterKind.Circle, _) => At(Math.Sqrt(((x * x) + (y * y)) / 2)),
            (FilterKind.Diamond, FilterParameter.In) => At(1 - ((x + y) / 2)),
            (FilterKind.Diamond, _) => At((x + y) / 2),
            (FilterKind.Plus, FilterParameter.In) => At(1 - x) * At(1 - y),
            (FilterKind.Plus, _) => 1 - ((1 - At(x)) * (1 - At(y))),
            (FilterKind.Blinds, FilterParameter.Vertical) => At(u * 6 % 1),
            (FilterKind.Blinds, _) => At(v * 6 % 1),
            (FilterKind.Checkerboard, FilterParameter.Down) => At(((v * 6) + 1 - ((int)(u * 6) % 2 * 0.5)) % 1),
            (FilterKind.Checkerboard, _) => At(((u * 6) + 1 - ((int)(v * 6) % 2 * 0.5)) % 1),
            (FilterKind.Strips, FilterParameter.DownLeft) => At((15 - (int)(u * 16) + (int)(v * 16)) / 30.0),
            (FilterKind.Strips, _) => At(((int)(u * 16) + 15 - (int)(v * 16)) / 30.0),
            (FilterKind.Wedge, _) => At(2 * Math.Min(angle, 1 - angle)),
            _ => At(angle),
        };

        double At(double distance)
        {
            return Math.Clamp(((8 * q / 7) - distance) * 7, 0, 1);
        }
    }

    private static RasterImage Draw(FilterState filter)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        AutoShape shape = AnimatedSceneProbe.AddFilled(scene.Presentation.Slides[0].Shapes.Shapes, Left, Top, Width, Height);
        return AnimatedSceneProbe.Draw(scene.BuildSlide(0, AnimatedSceneProbe.Options((shape, new TargetAnimationState { Filter = filter }))));
    }
}
