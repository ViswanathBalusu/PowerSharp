// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-050")]
[Requirement("FR-DLS-051")]
[Requirement("FR-DLS-011")]
public sealed class ImageResourceTests
{
    private static readonly BlobId s_blob = BlobId.Compute("image"u8);
    private static readonly BlobId s_otherBlob = BlobId.Compute("other image"u8);
    private static readonly BlobId s_profile = BlobId.Compute("profile"u8);
    private static readonly Size2I s_size = new(640, 480);

    private static ImageResource Raster()
    {
        return ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size);
    }

    private static ImageResource Vector()
    {
        return ImageResource.CreateVector(s_blob, ImageFormat.Emf, new SubListId(2), new SizeF(144f, 72f));
    }

    [TestMethod]
    public void CreateRaster_HoldsEveryField()
    {
        var crop = new RectangleF(0.1f, 0.2f, 0.5f, 0.6f);
        var image = ImageResource.CreateRaster(
            s_blob, ImageFormat.Jpeg, s_size, 96f, 72f, ImageColorSpace.ProfiledRgb, s_profile, crop);

        Assert.AreEqual(s_blob, image.Source);
        Assert.AreEqual(ImageFormat.Jpeg, image.Format);
        Assert.AreEqual(s_size, image.PixelSize);
        Assert.AreEqual(96f, image.DpiX);
        Assert.AreEqual(72f, image.DpiY);
        Assert.AreEqual(ImageColorSpace.ProfiledRgb, image.ColorSpace);
        Assert.AreEqual(s_profile, image.IccProfile);
        Assert.AreEqual(crop, image.Crop);
        Assert.AreSame(ImageEffectChain.Empty, image.Effects);
        Assert.IsFalse(image.IsVector);
        Assert.IsNull(image.VectorContent);
        Assert.IsNull(image.VectorSize);
    }

    [TestMethod]
    public void CreateRaster_Defaults_AreUnknownDpiSrgbFullCropNoEffects()
    {
        ImageResource image = Raster();

        Assert.AreEqual(0f, image.DpiX);
        Assert.AreEqual(0f, image.DpiY);
        Assert.AreEqual(ImageColorSpace.Srgb, image.ColorSpace);
        Assert.IsNull(image.IccProfile);
        Assert.AreEqual(new RectangleF(0f, 0f, 1f, 1f), image.Crop);
        Assert.IsTrue(image.Effects.IsEmpty);
    }

    [TestMethod]
    public void CreateRaster_AcceptsEveryRasterFormat()
    {
        foreach (ImageFormat format in new[] { ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Gif, ImageFormat.Bmp, ImageFormat.Tiff, ImageFormat.WebP, ImageFormat.Other })
        {
            Assert.AreEqual(format, ImageResource.CreateRaster(s_blob, format, s_size).Format);
        }
    }

    [TestMethod]
    public void CreateRaster_RejectsVectorAndUndefinedFormats()
    {
        foreach (ImageFormat format in new[] { ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Svg, (ImageFormat)10, (ImageFormat)(-1) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, format, s_size), format.ToString());
        }
    }

    [TestMethod]
    public void CreateRaster_RejectsEmptyPixelSize()
    {
        foreach (Size2I size in new[] { default, new Size2I(0, 10), new Size2I(10, 0), new Size2I(-1, 10), new Size2I(10, -1) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, size), size.ToString());
        }
    }

    [TestMethod]
    public void CreateRaster_RejectsBadDpi()
    {
        foreach (float dpi in new[] { -1f, float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiX: dpi), "x " + dpi);
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiY: dpi), "y " + dpi);
        }
    }

    [TestMethod]
    public void CreateRaster_RejectsDefaultBlobIds()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ImageResource.CreateRaster(default, ImageFormat.Png, s_size));
        Assert.ThrowsExactly<ArgumentException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, iccProfile: default(BlobId)));
    }

    [TestMethod]
    public void CreateRaster_ProfiledRgbNeedsAProfile_AndColorSpaceMustBeDefined()
    {
        Assert.ThrowsExactly<ArgumentException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, colorSpace: ImageColorSpace.ProfiledRgb));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, colorSpace: (ImageColorSpace)5));

        var cmyk = ImageResource.CreateRaster(s_blob, ImageFormat.Tiff, s_size, colorSpace: ImageColorSpace.Cmyk, iccProfile: s_profile);
        Assert.AreEqual(s_profile, cmyk.IccProfile);
    }

    [TestMethod]
    public void Crop_MayExtendBeyondTheUnitSquareForTransparentPadding()
    {
        var crop = new RectangleF(-0.25f, -0.5f, 1.75f, 2f);
        var image = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: crop);

        Assert.AreEqual(crop, image.Crop);
        Assert.IsTrue(image.Crop.Left < 0f && image.Crop.Right > 1f && image.Crop.Top < 0f && image.Crop.Bottom > 1f);
    }

    [TestMethod]
    public void Crop_RejectsNonFiniteAndNonPositiveRectangles()
    {
        RectangleF[] bad =
        [
            new(0f, 0f, 0f, 1f),
            new(0f, 0f, 1f, 0f),
            new(0f, 0f, -1f, 1f),
            new(float.NaN, 0f, 1f, 1f),
            new(0f, float.PositiveInfinity, 1f, 1f),
            new(0f, 0f, float.NaN, 1f),
            new(0f, 0f, 1f, float.PositiveInfinity),
        ];
        foreach (RectangleF crop in bad)
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: crop), crop.ToString());
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, ImageFormat.Svg, new SubListId(0), new SizeF(1f, 1f), crop), crop.ToString());
        }
    }

    [TestMethod]
    public void CreateVector_HasNoPixelSizeButASubListAndPointSize()
    {
        ImageResource image = Vector();

        Assert.IsTrue(image.IsVector);
        Assert.AreEqual(new SubListId(2), image.VectorContent);
        Assert.AreEqual(new SizeF(144f, 72f), image.VectorSize);
        Assert.AreEqual(default, image.PixelSize);
        Assert.IsTrue(image.PixelSize.IsEmpty);
        Assert.AreEqual(0f, image.DpiX);
        Assert.AreEqual(ImageColorSpace.Srgb, image.ColorSpace);
        Assert.IsNull(image.IccProfile);
    }

    [TestMethod]
    public void CreateVector_AcceptsEveryVectorFormat_AndAStatedPixelSize()
    {
        foreach (ImageFormat format in new[] { ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Svg })
        {
            var image = ImageResource.CreateVector(s_blob, format, new SubListId(0), new SizeF(10f, 20f), pixelSize: new Size2I(100, 200));
            Assert.AreEqual(format, image.Format);
            Assert.AreEqual(new Size2I(100, 200), image.PixelSize);
        }
    }

    [TestMethod]
    public void CreateVector_RejectsInvalidArguments()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, ImageFormat.Png, new SubListId(0), new SizeF(1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, (ImageFormat)99, new SubListId(0), new SizeF(1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, ImageFormat.Svg, new SubListId(-1), new SizeF(1f, 1f)));
        Assert.ThrowsExactly<ArgumentException>(() => ImageResource.CreateVector(default, ImageFormat.Svg, new SubListId(0), new SizeF(1f, 1f)));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, ImageFormat.Svg, new SubListId(0), new SizeF(1f, 1f), pixelSize: new Size2I(-1, 0)));

        foreach (SizeF size in new SizeF[] { default, new(0f, 1f), new(1f, 0f), new(-1f, 1f), new(float.NaN, 1f), new(1f, float.PositiveInfinity) })
        {
            Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageResource.CreateVector(s_blob, ImageFormat.Svg, new SubListId(0), size), size.ToString());
        }
    }

    [TestMethod]
    public void Equality_ComparesEveryField()
    {
        ImageResource baseline = Raster();
        var crop = new RectangleF(0f, 0f, 0.5f, 1f);
        ImageResource[] different =
        [
            ImageResource.CreateRaster(s_otherBlob, ImageFormat.Png, s_size),
            ImageResource.CreateRaster(s_blob, ImageFormat.Gif, s_size),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, new Size2I(641, 480)),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiX: 96f),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiY: 96f),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, colorSpace: ImageColorSpace.Gray),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, iccProfile: s_profile),
            ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: crop),
            Vector(),
        ];

        ImageResource same = Raster();
        Assert.AreNotSame(baseline, same);
        Assert.AreEqual(baseline, same);
        Assert.IsTrue(baseline == same);
        Assert.IsFalse(baseline != same);
        Assert.IsTrue(baseline.Equals((object)same));
        Assert.AreEqual(baseline.GetHashCode(), same.GetHashCode());
        Assert.AreEqual(baseline.ToString(), same.ToString());

        foreach (ImageResource other in different)
        {
            Assert.AreNotEqual(baseline, other, other.ToString());
            Assert.IsTrue(baseline != other, other.ToString());
        }

        Assert.IsFalse(baseline.Equals((object?)null));
        Assert.IsFalse(baseline == null);
        Assert.IsTrue((ImageResource?)null == null);
    }

    [TestMethod]
    public void Equality_ExplicitFullCropEqualsOmittedCrop()
    {
        var explicitCrop = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: new RectangleF(0f, 0f, 1f, 1f));

        Assert.AreEqual(Raster(), explicitCrop);
        Assert.AreEqual(Raster().GetHashCode(), explicitCrop.GetHashCode());
    }

    [TestMethod]
    public void Equality_ComparesFloatsByBitPattern()
    {
        var positive = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: new RectangleF(0f, 0f, 1f, 1f));
        var negative = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, crop: new RectangleF(-0f, 0f, 1f, 1f));
        var dpiPositive = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiX: 0f);
        var dpiNegative = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, dpiX: -0f);

        Assert.AreNotEqual(positive, negative);
        Assert.AreNotEqual(dpiPositive, dpiNegative);
    }

    [TestMethod]
    public void Equality_VectorFieldsDecide()
    {
        ImageResource baseline = Vector();

        Assert.AreEqual(baseline, Vector());
        Assert.AreEqual(baseline.GetHashCode(), Vector().GetHashCode());
        Assert.AreNotEqual(baseline, ImageResource.CreateVector(s_blob, ImageFormat.Emf, new SubListId(3), new SizeF(144f, 72f)));
        Assert.AreNotEqual(baseline, ImageResource.CreateVector(s_blob, ImageFormat.Emf, new SubListId(2), new SizeF(144f, 73f)));
        Assert.AreNotEqual(baseline, ImageResource.CreateVector(s_blob, ImageFormat.Wmf, new SubListId(2), new SizeF(144f, 72f)));
        Assert.AreNotEqual(baseline, ImageResource.CreateVector(s_blob, ImageFormat.Emf, new SubListId(2), new SizeF(144f, 72f), pixelSize: new Size2I(1, 1)));
    }

    [TestMethod]
    public void EqualResources_ShareOneHashSetEntry()
    {
        var set = new HashSet<ImageResource> { Raster(), Raster(), Vector(), Vector() };

        Assert.HasCount(2, set);
    }

    [TestMethod]
    public void NullEffects_AreNormalizedToTheEmptyChain_AndEqualEmpty()
    {
        var withNull = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, effects: null);
        var withEmpty = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, effects: ImageEffectChain.Empty);
        var withCreatedEmpty = ImageResource.CreateRaster(s_blob, ImageFormat.Png, s_size, effects: ImageEffectChain.Create([]));

        Assert.AreSame(ImageEffectChain.Empty, withNull.Effects);
        Assert.AreEqual(withNull, withEmpty);
        Assert.AreEqual(withNull, withCreatedEmpty);
    }

    [TestMethod]
    public void ToString_UsesTheInvariantCulture()
    {
        Assert.AreEqual("ImageResource Png " + s_blob.ToShortString() + " 640 x 480, crop (0, 0, 1, 1)", Raster().ToString());
        Assert.AreEqual(
            "ImageResource Emf " + s_blob.ToShortString() + " 0 x 0, crop (0, 0, 1, 1), vector sub-list 2 (144 x 72 pt)",
            Vector().ToString());
    }

    [TestMethod]
    public void FormatAndColorSpace_HaveStableValues()
    {
        ImageFormat[] formats = [ImageFormat.Png, ImageFormat.Jpeg, ImageFormat.Gif, ImageFormat.Bmp, ImageFormat.Tiff, ImageFormat.WebP, ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Svg, ImageFormat.Other];
        for (int i = 0; i < formats.Length; i++)
        {
            Assert.AreEqual(i, (int)formats[i]);
        }

        Assert.AreEqual(0, (int)ImageColorSpace.Srgb);
        Assert.AreEqual(4, (int)ImageColorSpace.ProfiledRgb);
    }
}
