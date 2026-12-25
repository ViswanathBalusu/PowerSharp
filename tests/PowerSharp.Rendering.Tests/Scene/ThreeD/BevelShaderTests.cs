// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Commands;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Pictures;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Scene.ThreeD;

/// <summary>Top bevels (T10.14.01). Expected colors come from the light of the rig and the angle of the surface; what is not computed was measured in PowerPoint 16.0 build 20625.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("RR-FMT-036")]
[Requirement("FR-FMT-187")]
public sealed class BevelShaderTests
{
    private static readonly double s_diagonal = Math.Sqrt(0.5);

    /// <summary>The bevel "angle" of equal width and height is a plane of 45 degrees on every side.</summary>
    [TestMethod]
    public void Angle_LightsEverySideAsAPlane()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        scene.Build();

        AssertPixel(scene, 150, 130, ThreeDScene.LightOn(0, 1));
        AssertPixel(scene, 104, 130, ThreeDScene.LightOn(-s_diagonal, s_diagonal));
        AssertPixel(scene, 195, 130, ThreeDScene.LightOn(s_diagonal, s_diagonal));
        AssertPixel(scene, 150, 104, ThreeDScene.LightOn(0, s_diagonal));
        AssertPixel(scene, 150, 155, ThreeDScene.LightOn(0, s_diagonal));

        // The corner is mitered: beside the diagonal from (100, 100) lie the left and the upper side.
        AssertPixel(scene, 103, 106, ThreeDScene.LightOn(-s_diagonal, s_diagonal));
        AssertPixel(scene, 106, 103, ThreeDScene.LightOn(0, s_diagonal));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), scene.Pixel(98, 130));
        scene.Environment.Sink.AssertNone();
    }

    /// <summary>The bands of a curve lie on each other, so that the lighter face does not show between them.</summary>
    [TestMethod]
    public void TheBandOfAnEllipse_HasNoSeams()
    {
        using ThreeDScene scene = Ellipse(BevelPreset.Slope);

        // Down the dark inner slope on the left and the dark edge on the right, where the outline is nearly upright.
        foreach (int x in new[] { 111, 159 })
        {
            int[] column = [.. Enumerable.Range(143, 25).Select(y => (int)scene.Pixel(x, y).G)];
            Assert.IsLessThan(90, column[12], "The column is not in a dark part.");
            for (int i = 1; i < column.Length - 1; i++)
            {
                Assert.IsLessThanOrEqualTo(8, Math.Abs(column[i - 1] - (2 * column[i]) + column[i + 1]), $"column {x}, row {143 + i}: {string.Join(' ', column)}");
            }
        }
    }

    /// <summary>The step of the preset cross is narrower than a pixel here. It is a line around the shape, not a row of dots.</summary>
    [TestMethod]
    public void AStepNarrowerThanAPixel_IsALine()
    {
        using ThreeDScene scene = Ellipse(BevelPreset.Cross);

        // The darkest pixel of the step in each row on the right side.
        int[] darkest = [.. Enumerable.Range(125, 61).Select(y => Enumerable.Range(144, 15).Min(x => (int)scene.Pixel(x, y).G))];

        Assert.IsLessThan(110, darkest.Max(), string.Join(' ', darkest));
        Assert.IsLessThan(50, darkest.Max() - darkest.Min(), string.Join(' ', darkest));
    }

    private static ThreeDScene Ellipse(BevelPreset preset)
    {
        var scene = new ThreeDScene(PresetShape.Ellipse);
        scene.Shape.Transform = scene.Shape.Transform! with { Extent = new Size2D(Length.FromPoints(62), Length.FromPoints(110)) };
        scene.Shape.Format.Fill = Fill.Solid(ColorSpec.FromSrgb(0x3C, 0x78, 0xB8));
        scene.Shape.Format.Scene3D = ThreeDScene.Front with { LightRig = new LightRig3D(LightRigType.ThreePoint, LightRigDirection.Top, null) };
        scene.Shape.Format.Shape3D = ThreeDScene.Format(preset, 14, 10, material: PresetMaterial.WarmMatte);
        _ = scene.Build();
        return scene;
    }

    /// <summary>A bevel wider than the shape allows keeps its slope, here 40 / 120, and ends where opposite sides meet.</summary>
    [TestMethod]
    public void WideBevel_IsCutOffInTheMiddle()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle, 120, 40);
        scene.Build();

        double length = Math.Sqrt(10);
        AssertPixel(scene, 125, 130, ThreeDScene.LightOn(-1 / length, 3 / length));
        AssertPixel(scene, 150, 125, ThreeDScene.LightOn(0, 3 / length));
        AssertPixel(scene, 175, 130, ThreeDScene.LightOn(1 / length, 3 / length));
    }

    /// <summary>A translucent fill is lit in its own color and stays as translucent: the byte 128 · light over white at one half.</summary>
    [TestMethod]
    public void TranslucentFill_StaysTranslucent()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Fill = Fill.Solid(ThreeDScene.Gray.WithAlpha(Ratio.FromPercent(50)));
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        scene.Build();

        double left = ThreeDScene.Lit(ThreeDScene.LightOn(-s_diagonal, s_diagonal));
        Assert.AreEqual((255 + left) / 2, scene.Pixel(104, 130).R, 1.6);
    }

    /// <summary>The material "clear" is nearly transparent from the front, 0.095, and opaque at the sides: under a vertical normal white shows through.</summary>
    [TestMethod]
    public void Clear_IsMoreOpaqueAtItsSides()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Circle, material: PresetMaterial.Clear);
        scene.Build();

        Assert.IsGreaterThan(235, (int)scene.Pixel(150, 130).R);
        Assert.IsLessThan(200, (int)scene.Pixel(199, 130).R);
    }

    /// <summary>Measured: the line of a picture lies outside of it, but centered on its edge when it has a bevel.</summary>
    [TestMethod]
    public void LineOfAPicture_IsCenteredWithABevel()
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        PictureFrame picture = PictureScene.AddPicture(scene, new PictureFill(new Blip(PictureScene.AddImage(scene)), mode: new StretchMode(null)));
        picture.Format.Line = new LineProperties(Length.FromPoints(8), fill: Fill.Solid(ThreeDScene.Gray));
        AssertReach(scene, 8);

        picture.Format.Scene3D = ThreeDScene.Front;
        picture.Format.Shape3D = ThreeDScene.Format(BevelPreset.Circle);
        AssertReach(scene, 4);

        static void AssertReach(TestSceneEnvironment scene, float reach)
        {
            // In the space of the picture, whose edge is at 0, the middle of the line lies half of its width inside of its outer edge.
            ScenePage page = scene.BuildSlide(0);
            RectangleF center = page.DisplayList.Resources.Paths[page.Commands(Opcode.StrokePath)[0].AsStrokePath().Path].Bounds;
            Assert.AreEqual(4 - reach, center.X, 0.01f);
        }
    }

    /// <summary>A rotation turns the lights with the shape, a flip leaves them where they are.</summary>
    [TestMethod]
    public void Lights_TurnWithTheShape_AndDoNotFlip()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        double left = ThreeDScene.LightOn(-s_diagonal, s_diagonal);

        scene.Shape.Transform = scene.Shape.Transform! with { FlipHorizontal = true };
        scene.Build();
        AssertPixel(scene, 104, 130, left);

        // Turned clockwise by 90 degrees about (150, 130) the left side is above, at 80.
        scene.Shape.Transform = scene.Shape.Transform! with { FlipHorizontal = false, Rotation = Angle.FromDegrees(90) };
        scene.Build();
        AssertPixel(scene, 150, 84, left);
    }

    /// <summary>The line is part of the shape: the bevel starts at its outer edge, and both have their colors.</summary>
    [TestMethod]
    public void Line_IsBeveledWithTheShape()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Line = new LineProperties(Length.FromPoints(8), fill: Fill.Solid(ColorSpec.FromSrgb(0, 128, 0)));
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        scene.Build();

        // The line reaches from 96 to 104, the bevel to 106.
        double left = ThreeDScene.LightOn(-s_diagonal, s_diagonal);
        (byte r, byte g, byte b) = scene.Pixel(100, 130);
        Assert.AreEqual((0, 0), (r, b));
        Assert.AreEqual(ThreeDScene.Lit(left), g, 1.1);
        AssertPixel(scene, 105, 130, left);
        AssertPixel(scene, 108, 130, ThreeDScene.LightOn(0, 1));
    }

    /// <summary>Without a fill the line has a bevel on both of its edges.</summary>
    [TestMethod]
    public void LineAlone_IsBeveledOnBothSides()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Fill = Fill.None;
        scene.Shape.Format.Line = new LineProperties(Length.FromPoints(12), fill: Fill.Solid(ThreeDScene.Gray));
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle, 4, 4);
        scene.Build();

        // The line reaches from 94 to 106.
        AssertPixel(scene, 96, 130, ThreeDScene.LightOn(-s_diagonal, s_diagonal));
        AssertPixel(scene, 99, 130, ThreeDScene.LightOn(0, 1));
        AssertPixel(scene, 104, 130, ThreeDScene.LightOn(s_diagonal, s_diagonal));
        Assert.AreEqual(((byte)255, (byte)255, (byte)255), scene.Pixel(120, 130));
    }

    /// <summary>A gradient is lit by layers with blend modes; the result is that of a plain color.</summary>
    [TestMethod]
    [DataRow(PresetMaterial.Matte)]
    [DataRow(PresetMaterial.Plastic)]
    [DataRow(PresetMaterial.Metal)]
    [DataRow(PresetMaterial.Powder)]
    public void OtherFills_AreLitLikePlainOnes(PresetMaterial material)
    {
        using var plain = new ThreeDScene();
        plain.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Circle, material: material);
        plain.Build();
        using var other = new ThreeDScene();
        other.Shape.Format.Fill = new PatternFill(PresetPattern.Percent50, ThreeDScene.Gray, ThreeDScene.Gray);
        other.Shape.Format.Shape3D = plain.Shape.Format.Shape3D;
        ScenePage page = other.Build();

        Assert.IsTrue(page.Commands(Opcode.PushLayer).Length > 0);
        foreach ((int x, int y) in new[] { (150, 130), (102, 130), (106, 130), (194, 130), (150, 103), (150, 157), (104, 102) })
        {
            Assert.AreEqual(plain.Pixel(x, y).R, other.Pixel(x, y).R, 3.0, $"{x} {y}");
        }
    }

    /// <summary>Measured: shapes of several filled parts, as the cylinder, have the light of their front and no bevel.</summary>
    [TestMethod]
    public void ShapeOfSeveralParts_HasNoBevel()
    {
        using var scene = new ThreeDScene(PresetShape.Can);
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        scene.Build();

        AssertPixel(scene, 102, 140, ThreeDScene.LightOn(0, 1));
        scene.Environment.Sink.AssertCodes("PS1005");
    }

    [TestMethod]
    public void WithoutAScene_NothingIsLit()
    {
        using var scene = new ThreeDScene();
        scene.Shape.Format.Scene3D = null;
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        scene.Build();

        Assert.AreEqual((byte)128, scene.Pixel(104, 130).R);
        Assert.AreEqual((byte)128, scene.Pixel(150, 130).R);
    }

    /// <summary>What is not drawn is reported once for the whole presentation.</summary>
    [TestMethod]
    public void OtherParts_AreReportedOnce()
    {
        using var scene = new ThreeDScene();
        var turned = new Scene3D(new Camera3D(PresetCamera.PerspectiveFront, null, null, null), ThreeDScene.Front.LightRig, null);
        scene.Shape.Format.Scene3D = turned;
        scene.Shape.Format.Shape3D = ThreeDScene.Format(BevelPreset.Angle);
        AutoShape second = TestSceneEnvironment.AddBox(scene.Environment.Presentation.Slides[0].Shapes.Shapes, "second", 300, 10);
        second.Format.Fill = Fill.Solid(ThreeDScene.Gray);
        second.Format.Scene3D = turned;
        second.Format.Shape3D = ThreeDScene.Format() with { ExtrusionHeight = Length.FromPoints(20) };

        scene.Build();

        scene.Environment.Sink.AssertCodes("PS1005");
    }

    /// <summary>
    /// The inscribed circle of a triangle with the sides 30, 40 and 50 has the radius 10, that of a rectangle half of its height, and that of a frame
    /// half of its thickness.
    /// </summary>
    [TestMethod]
    public void Inradius_IsThatOfTheLargestCircle()
    {
        var triangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(40, 0)).LineTo(new Vector2(0, 30)).Close().ToPath();
        var rectangle = new PathBuilder().MoveTo(new Vector2(0, 0)).LineTo(new Vector2(0, 20)).LineTo(new Vector2(90, 20)).LineTo(new Vector2(90, 0)).Close().ToPath();
        var frame = new PathBuilder()
            .MoveTo(new Vector2(0, 0)).LineTo(new Vector2(90, 0)).LineTo(new Vector2(90, 60)).LineTo(new Vector2(0, 60)).Close()
            .MoveTo(new Vector2(6, 6)).LineTo(new Vector2(84, 6)).LineTo(new Vector2(84, 54)).LineTo(new Vector2(6, 54)).Close()
            .ToPath();

        Assert.AreEqual(10, Silhouette.Of(triangle, 0).GetInradius(CancellationToken.None), 0.3);
        Assert.AreEqual(10, Silhouette.Of(rectangle, 0).GetInradius(CancellationToken.None), 0.01);

        // At a corner of a frame there is room for a circle that is a little larger: r = 6 * sqrt(2) / (1 + sqrt(2)).
        Assert.AreEqual(3, Silhouette.Of(frame, 0).GetInradius(CancellationToken.None), 0.55);
    }

    [TestMethod]
    public void EveryPreset_HasAProfile_ThatEndsFlat()
    {
        foreach (BevelPreset preset in Enum.GetValues<BevelPreset>())
        {
            double[] profile = BevelProfiles.Get(preset).ToArray();
            Assert.HasCount(BevelProfiles.SampleCount, profile, preset.ToString());
            Assert.IsTrue(profile.All(static tilt => Math.Abs(tilt) < 90), preset.ToString());
            Assert.IsTrue(preset == BevelPreset.Angle || Math.Abs(profile[^1]) < 8, preset.ToString());
        }
    }

    private static void AssertPixel(ThreeDScene scene, int x, int y, double light)
    {
        (byte r, byte g, byte b) = scene.Pixel(x, y);
        Assert.AreEqual((r, r), (g, b));
        Assert.AreEqual(ThreeDScene.Lit(light), r, 1.1, $"{x} {y}");
    }
}
