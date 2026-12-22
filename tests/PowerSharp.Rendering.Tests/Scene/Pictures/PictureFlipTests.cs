// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Tests.Scene.Paints;
using PowerSharp.Rendering.Tests.Scene.Testing;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Tests.Scene.Pictures;

/// <summary>Flipped and rotated pictures (T24.05.06, FR-SCN-216).</summary>
[TestClass]
public sealed class PictureFlipTests
{
    [TestMethod]
    [DataRow(false, false, 0)]
    [DataRow(true, false, 0)]
    [DataRow(false, true, 0)]
    [DataRow(true, true, 0)]
    [DataRow(true, false, 30)]
    [DataRow(false, true, 30)]
    [DataRow(true, true, 30)]
    public void FlipAndRotation_MoveTheCroppedImageWithTheFrame(bool flipH, bool flipV, int degrees)
    {
        using var scene = new TestSceneEnvironment(slides: 1);
        var fill = new PictureFill(new Blip(PictureScene.AddImage(scene)), PictureScene.Percent(10, 0, 0, 0), new StretchMode(null));
        PictureFrame picture = PictureScene.AddPicture(scene, fill, x: 40, y: 30, width: 90, height: 50);
        DeclaredTransform box = picture.DeclaredTransform!;
        picture.DeclaredTransform = box with { Rotation = Angle.FromDegrees(degrees), FlipHorizontal = flipH, FlipVertical = flipV };

        ScenePage page = scene.BuildSlide(0);

        // The part of the picture that the crop leaves fills the box of the frame; the box is then mirrored and turned about its centre.
        var centre = new Vector2(45, 25);
        Matrix3x2 expected = new Matrix3x2(90, 0, 0, 50, 0, 0)
            * Matrix3x2.CreateScale(flipH ? -1 : 1, flipV ? -1 : 1, centre)
            * Matrix3x2.CreateRotation(degrees * MathF.PI / 180, centre)
            * Matrix3x2.CreateTranslation(40, 30);
        GradientScene.AssertMatrix(expected, PictureScene.ImageToPage(page));
    }
}
