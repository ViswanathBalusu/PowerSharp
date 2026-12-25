// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Export.Svg.Images;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Export.Svg.Tests.Images;

[TestClass]
public sealed class SvgCropPolicyTests
{
    private static readonly RectangleF s_rightHalf = new(0.5f, 0f, 0.5f, 1f);

    [TestMethod]
    [Requirement("FR-SVG-054")]
    public void ByDefault_TheHiddenPixelsAreNotInTheFile()
    {
        var scene = new SvgPictureScene();
        scene.Draw(scene.Png(8, 4, s_rightHalf), 0f, 0f, 20f, 20f);

        Assert.DoesNotContain("clip", scene.Emit());

        byte[] pixels = SvgPictureScene.Pixels(scene.Written.Single(), out int width, out int height);
        Assert.AreEqual((4, 4), (width, height));
        for (int x = 0; x < width; x++)
        {
            Assert.AreEqual(10 * (4 + x), pixels[4 * x]);
        }
    }

    [TestMethod]
    [Requirement("FR-SVG-054")]
    public void WithoutDeletion_TheWholeImageIsWritten_AndClipped()
    {
        var scene = new SvgPictureScene { DeleteCroppedAreas = false };
        ImageResource image = scene.Png(8, 4, s_rightHalf);
        scene.Draw(image, 100f, 0f, 20f, 20f);

        string svg = scene.Emit();

        // The visible half is 20 points wide, so the whole is 40 and starts 20 to the left.
        Assert.Contains("<g clip-path=\"url(#cp1)\"><image ", svg);
        Assert.Contains("transform=\"matrix(40 0 0 20 80 0)\"", svg);
        CollectionAssert.AreEqual(scene.File(image), scene.Written.Single());
    }

    [TestMethod]
    [Requirement("FR-SVG-054")]
    public void TheSourceRectangle_IsAPartOfTheCrop()
    {
        var scene = new SvgPictureScene();
        SvgImagePlacement placement = SvgCropPolicy.Resolve(scene.Png(8, 4, s_rightHalf), new RectangleF(0f, 0.25f, 0.5f, 0.5f), Matrix3x2.Identity, deleteCroppedAreas: true);

        Assert.AreEqual(new RectangleF(0.5f, 0.25f, 0.25f, 0.5f), placement.Image.Crop);
        Assert.AreEqual(Matrix3x2.Identity, placement.Transform);
        Assert.IsNull(placement.Clip);
    }
}
