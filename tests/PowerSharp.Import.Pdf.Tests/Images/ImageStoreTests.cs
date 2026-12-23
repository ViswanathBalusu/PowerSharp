// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp.Imaging;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="ImageStore"/> (T31.09.05): JPEG files that are kept, the rules for them, and equal images.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-165")]
[Requirement("FR-IMP-166")]
[Requirement("FR-IMP-167")]
public sealed class ImageStoreTests
{
    private const string Rgb = "/Width 8 /Height 8 /BitsPerComponent 8 /ColorSpace /DeviceRGB /Filter /DCTDecode";

    private static byte[] Jpeg(PixelFormat format)
    {
        using var image = RasterImage.Create(8, 8, format);
        for (int y = 0; y < 8; y++)
        {
            image.GetRowSpan(y)[..(8 * (format == PixelFormat.Gray8 ? 1 : 3))].Fill((byte)(20 * y));
        }

        using var stream = new MemoryStream();
        image.Encode(stream, new JpegEncoderOptions());
        return stream.ToArray();
    }

    private static (string, byte[]?) Object(string entries, byte[] data)
    {
        return ($"<< /Subtype /Image {entries} >>", data);
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("/Decode [0 1 0 1 0 1]")]
    [DataRow("/DecodeParms << /ColorTransform 1 >>")]
    [DataRow("/Interpolate true /Alternates [] /OPI << >>")]
    public void EligibleJpegFiles_KeepTheirBytes(string more)
    {
        byte[] file = Jpeg(PixelFormat.Rgb24);
        using var run = new PdfImageRun("/I5 Do", null, Object(Rgb + more, file));
        StoredImage image = run.Store();
        Assert.AreEqual((ImageFormat.Jpeg, 8, 8), (image.Format, image.Width, image.Height));
        CollectionAssert.AreEqual(file, run.File(image));
        run.Content.AssertReported();
    }

    [TestMethod]
    public void GrayAndIccJpegFiles_KeepTheirBytes()
    {
        byte[] gray = Jpeg(PixelFormat.Gray8);
        byte[] rgb = Jpeg(PixelFormat.Rgb24);
        using var run = new PdfImageRun(
            "/I5 Do /I6 Do /I7 Do",
            null,
            Object("/Width 8 /Height 8 /BitsPerComponent 8 /ColorSpace /DeviceGray /Filter [/DCTDecode]", gray),
            Object("/Width 8 /Height 8 /BitsPerComponent 8 /ColorSpace [/ICCBased 8 0 R] /Filter /DCTDecode", rgb),
            Object("/Width 8 /Height 8 /BitsPerComponent 8 /ColorSpace [/ICCBased 9 0 R] /Filter /DCTDecode", gray),
            ("<< /N 3 >>", PowerSharp.Imaging.IccProfile.Srgb.Data.ToArray()),
            ("<< /N 1 >>", []));
        CollectionAssert.AreEqual(gray, run.File(run.Store(0)));
        CollectionAssert.AreEqual(rgb, run.File(run.Store(1)));
        CollectionAssert.AreEqual(gray, run.File(run.Store(2)));
        Assert.AreEqual(2, run.Blobs.Count);
    }

    [TestMethod]
    [DataRow("/Decode [1 0 1 0 1 0]")]
    [DataRow("/Mask [0 0 0 0 0 0]")]
    [DataRow("/Mask 6 0 R")]
    [DataRow("/SMask 7 0 R")]
    [DataRow("/DecodeParms << /ColorTransform 0 >>")]
    public void OtherJpegFiles_BecomePng(string more)
    {
        using var run = new PdfImageRun(
            "/I5 Do",
            null,
            Object(Rgb + more, Jpeg(PixelFormat.Rgb24)),
            Object("/ImageMask true /Width 1 /Height 1", [0]),
            Object("/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8", [255]));
        StoredImage image = run.Store();
        Assert.AreEqual((ImageFormat.Png, 8, 8, false), (image.Format, image.Width, image.Height, image.IsPlaceholder));
    }

    [TestMethod]
    public void JpegFilesOfOtherSpacesOrFilters_BecomePng()
    {
        byte[] file = Jpeg(PixelFormat.Rgb24);
        string lab = Rgb.Replace("/DeviceRGB", "[/Lab << /WhitePoint [0.9642 1 0.8249] >>]", StringComparison.Ordinal);
        string two = Rgb.Replace("/DCTDecode", "[/ASCIIHexDecode /DCTDecode]", StringComparison.Ordinal);
        using var run = new PdfImageRun("/I5 Do /I6 Do", null, Object(lab, file), Object(two, System.Text.Encoding.ASCII.GetBytes(Convert.ToHexString(file) + ">")));
        Assert.AreEqual(ImageFormat.Png, run.Store(0).Format);
        Assert.AreEqual(ImageFormat.Png, run.Store(1).Format);
        run.Content.AssertReported();
    }

    [TestMethod]
    public void EqualImages_AreStoredOnce()
    {
        const string Gray = "/Width 2 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray";
        using var run = new PdfImageRun(
            "/I5 Do /I5 Do /I6 Do /I7 Do /I8 Do",
            null,
            Object(Gray, [0, 255]),
            Object(Gray, [0, 255]),
            Object("/Width 2 /Height 1 /BitsPerComponent 1 /ColorSpace /DeviceGray", [0b01000000]),
            Object(Gray, [255, 0]));
        StoredImage[] images = [.. Enumerable.Range(0, 5).Select(run.Store)];

        Assert.AreSame(images[0], images[1]);
        Assert.AreEqual(images[0].Blob, images[2].Blob);
        Assert.AreEqual(images[0].Blob, images[3].Blob, "The same pixels from other samples.");
        Assert.AreNotEqual(images[0].Blob, images[4].Blob);
        Assert.AreEqual(2, run.Blobs.Count);
        Assert.AreEqual(4, run.Images.DecodedCount);
    }

    [TestMethod]
    public void AStencil_IsStoredForEachColor()
    {
        using var run = new PdfImageRun("1 0 0 rg /I5 Do 0 0 1 rg /I5 Do 1 0 0 rg /I5 Do", null, Object("/ImageMask true /Width 1 /Height 1", [0]));
        Assert.AreEqual("FF0000FF", run.Pixels(run.Store(0)));
        Assert.AreEqual("0000FFFF", run.Pixels(run.Store(1)));
        Assert.AreEqual(run.Store(0).Blob, run.Store(2).Blob);
        Assert.AreEqual(2, run.Images.DecodedCount);
    }

    [TestMethod]
    public void OpaqueImages_HaveNoAlphaChannel()
    {
        using var run = new PdfImageRun("/I5 Do", null, Object("/Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceRGB /SMask 6 0 R", [1, 2, 3]), Object("/Width 1 /Height 1 /BitsPerComponent 8 /ColorSpace /DeviceGray", [255]));
        Assert.IsTrue(ImageSniffer.TryIdentify(run.File(run.Store()), out ImageInfo? info));
        Assert.AreNotEqual(true, info.HasAlpha);
    }

    [TestMethod]
    public void AnUprightPicture_IsStoredAndPlaced()
    {
        using var run = new PdfImageRun("20 0 0 10 5 5 cm /I5 Do", null, Object(Rgb, Jpeg(PixelFormat.Rgb24)));
        PlacedImage picture = run.Images.Place(run.Mark(), new PdfMatrix(1, 0, 0, -1, 0, 100))!;
        Assert.AreEqual(ImageFormat.Jpeg, picture.Image.Format);
        Assert.AreEqual((5.0, 85.0), (picture.Placement.X, picture.Placement.Y));
    }
}
