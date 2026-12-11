// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Images.Effects;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Graphics.Tests.Images;

/// <summary>Tests of the pass-through eligibility of an image resource (T03.06.04, FR-DLS-054).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DLS-050")]
[Requirement("FR-DLS-054")]
public sealed class PassThroughTests
{
    private static readonly BlobId s_blob = BlobId.Compute("image"u8);
    private static readonly BlobId s_profile = BlobId.Compute("profile"u8);
    private static readonly Size2I s_size = new(640, 480);

    private static ImageEffectChain OneEffect => ImageEffectChain.Create(new GrayscaleEffect());

    private static ImageResource Raster(
        ImageFormat format = ImageFormat.Png,
        ImageColorSpace colorSpace = ImageColorSpace.Srgb,
        RectangleF? crop = null,
        ImageEffectChain? effects = null,
        BlobId? profile = null)
    {
        BlobId? icc = profile ?? (colorSpace == ImageColorSpace.ProfiledRgb ? s_profile : null);
        return ImageResource.CreateRaster(s_blob, format, s_size, colorSpace: colorSpace, iccProfile: icc, crop: crop, effects: effects);
    }

    private static ImageResource Vector(ImageFormat format = ImageFormat.Svg, RectangleF? crop = null, ImageEffectChain? effects = null)
    {
        return ImageResource.CreateVector(s_blob, format, new SubListId(0), new SizeF(100f, 50f), crop, effects);
    }

    // ---- The truth table of the five conditions ----

    [TestMethod]
    public void TruthTable_RasterImages_AreEligibleOnlyWhenAllFiveConditionsHold()
    {
        PassThroughFormats[] sets = [PassThroughFormats.Png, PassThroughFormats.Jpeg];
        int rows = 0;
        for (int bits = 0; bits < 16; bits++)
        {
            bool noEffects = (bits & 1) == 0;
            bool fullCrop = (bits & 2) == 0;
            bool noConversion = (bits & 4) == 0;
            bool inSet = (bits & 8) == 0;

            ImageResource image = Raster(
                colorSpace: noConversion ? ImageColorSpace.Srgb : ImageColorSpace.Cmyk,
                crop: fullCrop ? null : new RectangleF(0.25f, 0f, 0.5f, 1f),
                effects: noEffects ? null : OneEffect);
            PassThroughFormats set = inSet ? sets[0] : sets[1];

            bool expectedWithoutSet = noEffects && fullCrop && noConversion;
            Assert.AreEqual(expectedWithoutSet, image.IsPassThroughEligible, $"row {bits}");
            Assert.AreEqual(expectedWithoutSet && inSet, image.IsPassThroughEligibleFor(set), $"row {bits}, set");
            rows++;
        }

        Assert.AreEqual(16, rows);
    }

    [TestMethod]
    public void TruthTable_VectorImages_AreNeverEligible()
    {
        foreach (ImageFormat format in new[] { ImageFormat.Emf, ImageFormat.Wmf, ImageFormat.Svg })
        {
            for (int bits = 0; bits < 4; bits++)
            {
                ImageResource image = Vector(
                    format,
                    crop: (bits & 1) == 0 ? null : new RectangleF(0f, 0f, 0.5f, 1f),
                    effects: (bits & 2) == 0 ? null : OneEffect);

                Assert.IsFalse(image.IsPassThroughEligible, $"{format} {bits}");
                Assert.IsFalse(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster), $"{format} {bits}, set");
            }
        }
    }

    [TestMethod]
    public void PlainRaster_IsEligible()
    {
        ImageResource image = Raster();

        Assert.IsTrue(image.IsPassThroughEligible);
        Assert.IsTrue(image.IsPassThroughEligibleFor(PassThroughFormats.Png));
        Assert.IsTrue(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster));
    }

    // ---- Each condition on its own ----

    [TestMethod]
    public void Effects_AnyEffectBlocksPassThrough_EvenOneThatChangesNothing()
    {
        ImageResource image = Raster(effects: ImageEffectChain.Create(new LuminanceEffect(0f, 0f)));

        Assert.IsFalse(image.IsPassThroughEligible);
        Assert.IsFalse(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster));
    }

    [TestMethod]
    [DataRow(0.1f, 0f, 0.9f, 1f)]
    [DataRow(0f, 0.1f, 1f, 0.9f)]
    [DataRow(0f, 0f, 0.99f, 1f)]
    [DataRow(0f, 0f, 1f, 0.5f)]
    [DataRow(-0.1f, 0f, 1.2f, 1f)]
    [DataRow(0f, 0f, 1.5f, 1.5f)]
    [DataRow(-0.25f, -0.25f, 1.5f, 1.5f)]
    public void Crop_AnythingButTheWholeImage_BlocksPassThrough_IncludingPadding(float x, float y, float width, float height)
    {
        ImageResource image = Raster(crop: new RectangleF(x, y, width, height));

        Assert.IsFalse(image.IsPassThroughEligible);
        Assert.IsFalse(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster));
    }

    [TestMethod]
    public void Crop_ExplicitWholeImage_IsFullCrop()
    {
        ImageResource image = Raster(crop: new RectangleF(0f, 0f, 1f, 1f));

        Assert.IsTrue(image.IsPassThroughEligible);
    }

    [TestMethod]
    public void Crop_NegativeZeroOrigin_IsStillTheWholeImage()
    {
        ImageResource image = Raster(crop: new RectangleF(-0f, -0f, 1f, 1f));

        Assert.IsTrue(image.IsPassThroughEligible);
    }

    [TestMethod]
    [DataRow(ImageColorSpace.Srgb, true)]
    [DataRow(ImageColorSpace.Gray, true)]
    [DataRow(ImageColorSpace.Cmyk, false)]
    [DataRow(ImageColorSpace.Lab, false)]
    [DataRow(ImageColorSpace.ProfiledRgb, false)]
    public void ColorSpace_OnlyThoseThatNeedAConversionBlockPassThrough(ImageColorSpace colorSpace, bool eligible)
    {
        ImageResource image = Raster(colorSpace: colorSpace);

        Assert.AreEqual(eligible, image.IsPassThroughEligible);
        Assert.AreEqual(eligible, image.IsPassThroughEligibleFor(PassThroughFormats.Png));
    }

    [TestMethod]
    public void ColorSpace_SrgbThatNamesAProfile_NeedsNoConversion()
    {
        ImageResource image = Raster(profile: s_profile);

        Assert.AreEqual(s_profile, image.IccProfile);
        Assert.IsTrue(image.IsPassThroughEligible);
    }

    [TestMethod]
    public void DpiAndPixelSize_DoNotMatter()
    {
        var image = ImageResource.CreateRaster(s_blob, ImageFormat.Jpeg, new Size2I(1, 1), 300f, 150f);

        Assert.IsTrue(image.IsPassThroughEligibleFor(PassThroughFormats.Jpeg));
    }

    // ---- The set of the backend ----

    [TestMethod]
    [DataRow(ImageFormat.Png, PassThroughFormats.Png)]
    [DataRow(ImageFormat.Jpeg, PassThroughFormats.Jpeg)]
    [DataRow(ImageFormat.Gif, PassThroughFormats.Gif)]
    [DataRow(ImageFormat.Bmp, PassThroughFormats.Bmp)]
    [DataRow(ImageFormat.Tiff, PassThroughFormats.Tiff)]
    [DataRow(ImageFormat.WebP, PassThroughFormats.WebP)]
    public void Set_EachRasterFormat_IsAcceptedOnlyByItsOwnFlag(ImageFormat format, PassThroughFormats own)
    {
        ImageResource image = Raster(format);

        foreach (PassThroughFormats flag in new[] { PassThroughFormats.Png, PassThroughFormats.Jpeg, PassThroughFormats.Gif, PassThroughFormats.Bmp, PassThroughFormats.Tiff, PassThroughFormats.WebP })
        {
            Assert.AreEqual(flag == own, image.IsPassThroughEligibleFor(flag), $"{format} against {flag}");
            Assert.AreEqual(flag == own, flag.Contains(format), $"{format} contains {flag}");
        }

        Assert.IsTrue(image.IsPassThroughEligibleFor(own | PassThroughFormats.Gif | PassThroughFormats.Png));
        Assert.IsTrue(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster));
        Assert.IsFalse(image.IsPassThroughEligibleFor(PassThroughFormats.None));
        Assert.IsTrue(image.IsPassThroughEligible);
    }

    [TestMethod]
    public void Set_OtherFormat_IsEligibleAsRasterButNeverInASet()
    {
        ImageResource image = Raster(ImageFormat.Other);

        Assert.IsTrue(image.IsPassThroughEligible);
        Assert.IsFalse(image.IsPassThroughEligibleFor(PassThroughFormats.AllNamedRaster));
        Assert.IsFalse(PassThroughFormats.AllNamedRaster.Contains(ImageFormat.Other));
        Assert.IsFalse(((PassThroughFormats)int.MaxValue).Contains(ImageFormat.Other));
    }

    [TestMethod]
    public void Set_VectorFormatsAndUndefinedValues_AreNeverContained()
    {
        var everything = (PassThroughFormats)int.MaxValue;

        Assert.IsFalse(everything.Contains(ImageFormat.Emf));
        Assert.IsFalse(everything.Contains(ImageFormat.Wmf));
        Assert.IsFalse(everything.Contains(ImageFormat.Svg));
        Assert.IsFalse(everything.Contains((ImageFormat)99));
        Assert.IsFalse(everything.Contains((ImageFormat)(-1)));
    }

    [TestMethod]
    public void Set_NoneContainsNothing_AndAllNamedRasterIsTheUnionOfTheSix()
    {
        foreach (ImageFormat format in Enum.GetValues<ImageFormat>())
        {
            Assert.IsFalse(PassThroughFormats.None.Contains(format), format.ToString());
        }

        PassThroughFormats union = PassThroughFormats.None;
        foreach (PassThroughFormats flag in Enum.GetValues<PassThroughFormats>())
        {
            if (flag is not (PassThroughFormats.None or PassThroughFormats.AllNamedRaster))
            {
                union |= flag;
            }
        }

        Assert.AreEqual(PassThroughFormats.AllNamedRaster, union);
    }

    [TestMethod]
    public void Set_MultipleFlags_ContainEachMember()
    {
        PassThroughFormats set = PassThroughFormats.Jpeg | PassThroughFormats.Png;

        Assert.IsTrue(set.Contains(ImageFormat.Jpeg));
        Assert.IsTrue(set.Contains(ImageFormat.Png));
        Assert.IsFalse(set.Contains(ImageFormat.Gif));
    }
}
