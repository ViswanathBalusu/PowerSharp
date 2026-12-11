// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

// The intrinsic space of the test image is 144 x 72 points. Expected points are worked out by hand: the visible rectangle of the image
// (the crop scaled to the intrinsic size) maps to the unit square, and the matrix of the command maps the unit square to the page.
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-051")]
[Requirement("FR-DLS-055")]
public sealed class VectorImageTests
{
    private const float Epsilon = 1e-4f;

    private static readonly BlobId s_blob = BlobId.Compute("metafile"u8);
    private static readonly SizeF s_size = new(144f, 72f);

    private static ImageResource Vector(RectangleF? crop = null, ImageEffectChain? effects = null)
    {
        return ImageResource.CreateVector(s_blob, ImageFormat.Emf, new SubListId(2), s_size, crop, effects);
    }

    private static void AssertPoint(float x, float y, Matrix3x2 matrix, float inputX, float inputY, string message)
    {
        var actual = Vector2.Transform(new Vector2(inputX, inputY), matrix);
        Assert.AreEqual(x, actual.X, Epsilon, message + " x, actual " + actual);
        Assert.AreEqual(y, actual.Y, Epsilon, message + " y, actual " + actual);
    }

    // ------------------------------------------------------------------ visible bounds

    [TestMethod]
    public void VisibleBounds_WithoutCrop_IsTheIntrinsicExtent()
    {
        Assert.AreEqual(new RectangleF(0f, 0f, 144f, 72f), VectorImage.VisibleBounds(Vector()));
    }

    [TestMethod]
    public void VisibleBounds_WithCrop_ScalesTheCropToPoints()
    {
        Assert.AreEqual(new RectangleF(36f, 18f, 72f, 36f), VectorImage.VisibleBounds(Vector(new RectangleF(0.25f, 0.25f, 0.5f, 0.5f))));
    }

    [TestMethod]
    public void VisibleBounds_WithPadding_ExtendsBeyondTheIntrinsicExtent()
    {
        Assert.AreEqual(new RectangleF(-72f, -36f, 288f, 144f), VectorImage.VisibleBounds(Vector(new RectangleF(-0.5f, -0.5f, 2f, 2f))));
    }

    // ------------------------------------------------------------------ destination transform

    [TestMethod]
    public void DestinationTransform_WithoutCrop_MapsTheIntrinsicExtentToTheDestination()
    {
        // Destination (10, 20, 288, 144): the picture is shown at twice its intrinsic size.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(10f, 20f, 288f, 144f));

        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(), draw);

        AssertPoint(10f, 20f, matrix, 0f, 0f, "top-left");
        AssertPoint(298f, 20f, matrix, 144f, 0f, "top-right");
        AssertPoint(298f, 164f, matrix, 144f, 72f, "bottom-right");
        AssertPoint(10f, 164f, matrix, 0f, 72f, "bottom-left");
        AssertPoint(154f, 92f, matrix, 72f, 36f, "center");
        Assert.AreEqual(new Matrix3x2(2f, 0f, 0f, 2f, 10f, 20f), matrix);
    }

    [TestMethod]
    public void DestinationTransform_IdentityDrawMatrix_NormalizesToTheUnitSquare()
    {
        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(), Matrix3x2.Identity);

        AssertPoint(0f, 0f, matrix, 0f, 0f, "origin");
        AssertPoint(1f, 1f, matrix, 144f, 72f, "far corner");
        AssertPoint(0.5f, 0.25f, matrix, 72f, 18f, "inside");
    }

    [TestMethod]
    public void DestinationTransform_WithCrop_MapsTheVisibleRectangleToTheDestination()
    {
        // The crop shows the middle half: intrinsic (36, 18)-(108, 54) fills the destination.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(10f, 20f, 288f, 144f));

        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(new RectangleF(0.25f, 0.25f, 0.5f, 0.5f)), draw);

        AssertPoint(10f, 20f, matrix, 36f, 18f, "top-left of the crop");
        AssertPoint(298f, 164f, matrix, 108f, 54f, "bottom-right of the crop");
        AssertPoint(154f, 92f, matrix, 72f, 36f, "center");
        AssertPoint(-134f, -52f, matrix, 0f, 0f, "the image origin lies outside the destination");
    }

    [TestMethod]
    public void DestinationTransform_WithPadding_PlacesTheImageInsideTheDestination()
    {
        // The crop doubles the extent around the image: the image fills the middle quarter of the destination.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(0f, 0f, 288f, 144f));

        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(new RectangleF(-0.5f, -0.5f, 2f, 2f)), draw);

        AssertPoint(0f, 0f, matrix, -72f, -36f, "top-left of the padding");
        AssertPoint(72f, 36f, matrix, 0f, 0f, "image origin");
        AssertPoint(216f, 108f, matrix, 144f, 72f, "image far corner");
        AssertPoint(288f, 144f, matrix, 216f, 108f, "bottom-right of the padding");
    }

    [TestMethod]
    public void DestinationTransform_ComposesWithRotationAndFlips()
    {
        // Destination (10, 20, 100, 50) turned a quarter clockwise about (60, 45): its corners are (85,-5) (85,95) (35,95) (35,-5) for the unit corners,
        // and mirrored left to right first they are (85,95) (85,-5) (35,-5) (35,95).
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(10f, 20f, 100f, 50f), Angle.Quarter, flipHorizontal: true);

        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(), draw);

        AssertPoint(85f, 95f, matrix, 0f, 0f, "top-left");
        AssertPoint(85f, -5f, matrix, 144f, 0f, "top-right");
        AssertPoint(35f, -5f, matrix, 144f, 72f, "bottom-right");
        AssertPoint(35f, 95f, matrix, 0f, 72f, "bottom-left");
    }

    [TestMethod]
    public void DestinationTransform_EqualsTheCropMatrixFollowedByTheDrawMatrix()
    {
        // The documented composition: intrinsic -> unit square of the crop -> destination.
        var crop = new RectangleF(0.1f, 0.2f, 0.6f, 0.5f);
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(3f, 4f, 50f, 25f), Angle.FromDegrees(20));
        var toUnit = new Matrix3x2(1f / (0.6f * 144f), 0f, 0f, 1f / (0.5f * 72f), -(0.1f * 144f) / (0.6f * 144f), -(0.2f * 72f) / (0.5f * 72f));
        Matrix3x2 expected = toUnit * draw;

        Matrix3x2 actual = VectorImage.DestinationTransform(Vector(crop), draw);

        Assert.AreEqual(expected.M11, actual.M11, Epsilon);
        Assert.AreEqual(expected.M12, actual.M12, Epsilon);
        Assert.AreEqual(expected.M21, actual.M21, Epsilon);
        Assert.AreEqual(expected.M22, actual.M22, Epsilon);
        Assert.AreEqual(expected.M31, actual.M31, Epsilon);
        Assert.AreEqual(expected.M32, actual.M32, Epsilon);
    }

    [TestMethod]
    public void DestinationTransform_WithSourceRectangle_MapsThatPartOfTheCroppedImage()
    {
        // The right half of the whole image: intrinsic x from 72 to 144 fills the unit square.
        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(), Matrix3x2.Identity, new RectangleF(0.5f, 0f, 0.5f, 1f));

        AssertPoint(0f, 0f, matrix, 72f, 0f, "top-left of the part");
        AssertPoint(1f, 1f, matrix, 144f, 72f, "bottom-right of the part");

        // The source rectangle is relative to the crop: the right half of the crop (0.25, 0, 0.5, 1) is intrinsic x from 72 to 108.
        Matrix3x2 cropped = VectorImage.DestinationTransform(Vector(new RectangleF(0.25f, 0f, 0.5f, 1f)), Matrix3x2.Identity, new RectangleF(0.5f, 0f, 0.5f, 1f));

        AssertPoint(0f, 0f, cropped, 72f, 0f, "top-left of the part of the crop");
        AssertPoint(1f, 1f, cropped, 108f, 72f, "bottom-right of the part of the crop");
    }

    [TestMethod]
    public void DestinationTransform_FullSourceRectangle_EqualsTheTwoArgumentForm()
    {
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(1f, 2f, 30f, 40f), Angle.Quarter);

        Assert.AreEqual(
            VectorImage.DestinationTransform(Vector(new RectangleF(0.1f, 0.1f, 0.8f, 0.8f)), draw),
            VectorImage.DestinationTransform(Vector(new RectangleF(0.1f, 0.1f, 0.8f, 0.8f)), draw, new RectangleF(0f, 0f, 1f, 1f)));
    }

    [TestMethod]
    public void DestinationTransform_SingularDrawMatrix_IsAccepted()
    {
        Matrix3x2 matrix = VectorImage.DestinationTransform(Vector(), new Matrix3x2(0f, 0f, 0f, 0f, 5f, 6f));

        Assert.AreEqual(new Matrix3x2(0f, 0f, 0f, 0f, 5f, 6f), matrix);
    }

    [TestMethod]
    public void DestinationTransform_NoEntryIsNegativeZero()
    {
        Matrix3x2 m = VectorImage.DestinationTransform(Vector(), ImagePlacement.Map(new RectangleF(0f, 0f, 144f, 72f), Angle.Quarter, flipHorizontal: true));
        float[] entries = [m.M11, m.M12, m.M21, m.M22, m.M31, m.M32];

        foreach (float entry in entries)
        {
            Assert.IsFalse(entry == 0f && float.IsNegative(entry), m.ToString());
        }
    }

    [TestMethod]
    public void DestinationTransform_RejectsInvalidArguments()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => VectorImage.DestinationTransform(null!, Matrix3x2.Identity));
        Assert.ThrowsExactly<ArgumentNullException>(() => VectorImage.VisibleBounds(null!));

        var raster = ImageResource.CreateRaster(s_blob, ImageFormat.Png, new Size2I(10, 10));
        Assert.ThrowsExactly<ArgumentException>(() => VectorImage.DestinationTransform(raster, Matrix3x2.Identity));
        Assert.ThrowsExactly<ArgumentException>(() => VectorImage.VisibleBounds(raster));

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VectorImage.DestinationTransform(Vector(), new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VectorImage.DestinationTransform(Vector(), new Matrix3x2(1f, 0f, 0f, 1f, float.PositiveInfinity, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VectorImage.DestinationTransform(Vector(), Matrix3x2.Identity, new RectangleF(0f, 0f, 0f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VectorImage.DestinationTransform(Vector(), Matrix3x2.Identity, new RectangleF(float.NaN, 0f, 1f, 1f)));
    }

    [TestMethod]
    public void DestinationTransform_IgnoresTheEffectsOfTheResource()
    {
        // Effects apply to the rendering of the sub-list; the geometry is the same.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(10f, 20f, 288f, 144f));

        Assert.AreEqual(
            VectorImage.DestinationTransform(Vector(), draw),
            VectorImage.DestinationTransform(Vector(effects: ImageEffectChain.Create(new GrayscaleEffect())), draw));
    }

    // ------------------------------------------------------------------ raster fallback

    [TestMethod]
    public void RasterFallbackSize_IsTheDestinationSizeInDevicePixels()
    {
        // 288 x 144 points drawn at 1.5 device pixels per point.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(10f, 20f, 288f, 144f));
        Matrix3x2 toDevice = draw * Matrix3x2.CreateScale(1.5f);

        Assert.AreEqual(new Size2I(432, 216), VectorImage.RasterFallbackSize(toDevice));
    }

    [TestMethod]
    public void RasterFallbackSize_RoundsUp()
    {
        Assert.AreEqual(new Size2I(101, 51), VectorImage.RasterFallbackSize(new Matrix3x2(100.4f, 0f, 0f, 50.01f, 0f, 0f)));
        Assert.AreEqual(new Size2I(1, 1), VectorImage.RasterFallbackSize(new Matrix3x2(0.3f, 0f, 0f, 0.7f, 0f, 0f)));
    }

    [TestMethod]
    public void RasterFallbackSize_AbsorbsFloatingPointNoiseAboveAWholeNumber()
    {
        Assert.AreEqual(new Size2I(100, 50), VectorImage.RasterFallbackSize(new Matrix3x2(100.0004f, 0f, 0f, 50.0005f, 0f, 0f)));
        Assert.AreEqual(new Size2I(101, 51), VectorImage.RasterFallbackSize(new Matrix3x2(100.002f, 0f, 0f, 50.002f, 0f, 0f)));
    }

    [TestMethod]
    public void RasterFallbackSize_DoesNotChangeUnderRotationOrFlip()
    {
        var rect = new RectangleF(10f, 20f, 100f, 50f);

        Assert.AreEqual(new Size2I(100, 50), VectorImage.RasterFallbackSize(ImagePlacement.Map(rect, Angle.Quarter)));
        Assert.AreEqual(new Size2I(100, 50), VectorImage.RasterFallbackSize(ImagePlacement.Map(rect, Angle.Quarter, flipHorizontal: true)));
        Assert.AreEqual(new Size2I(100, 50), VectorImage.RasterFallbackSize(ImagePlacement.Map(rect, Angle.FromDegrees(30), flipVertical: true)));
    }

    [TestMethod]
    public void RasterFallbackSize_OfASkew_UsesTheSideLengths()
    {
        // The x side is the vector (3, 4) of length 5; the y side is (0, 2) of length 2.
        Assert.AreEqual(new Size2I(5, 2), VectorImage.RasterFallbackSize(new Matrix3x2(3f, 4f, 0f, 2f, 0f, 0f)));
    }

    [TestMethod]
    public void RasterFallbackSize_OfADegenerateDestination_IsEmpty()
    {
        Size2I size = VectorImage.RasterFallbackSize(new Matrix3x2(0f, 0f, 0f, 20f, 0f, 0f));

        Assert.AreEqual(new Size2I(0, 20), size);
        Assert.IsTrue(size.IsEmpty);
    }

    [TestMethod]
    public void RasterFallbackSize_SaturatesAndRejectsNonFiniteMatrices()
    {
        Assert.AreEqual(new Size2I(int.MaxValue, 1), VectorImage.RasterFallbackSize(new Matrix3x2(1e12f, 0f, 0f, 1f, 0f, 0f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => VectorImage.RasterFallbackSize(new Matrix3x2(float.NaN, 0f, 0f, 1f, 0f, 0f)));
    }

    [TestMethod]
    public void RasterFallbackSize_OfADestinationFromDestinationTransform_MatchesTheRequestedBucket()
    {
        // The fallback is requested at the size of the destination, whatever the crop of the resource is: the crop is part of the resource that the
        // materializer receives, and the target is the size of the cropped result.
        Matrix3x2 draw = ImagePlacement.Map(new RectangleF(0f, 0f, 200f, 100f));

        Assert.AreEqual(new Size2I(200, 100), VectorImage.RasterFallbackSize(draw));
    }
}
