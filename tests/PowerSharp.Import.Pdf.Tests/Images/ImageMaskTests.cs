// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Images;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Images;

/// <summary>Tests of <see cref="ImageMasks"/> (T31.09.03): the opacity that each kind of mask gives.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-162")]
[Requirement("FR-IMP-163")]
public sealed class ImageMaskTests
{
    private const string Gray = "/Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8";
    private static readonly byte[] s_gray = [10, 20, 30, 40];

    [TestMethod]
    [DataRow("", "FF000000 FF0000FF/FF0000FF FF000000")]
    [DataRow("/Decode [0 1]", "FF000000 FF0000FF/FF0000FF FF000000")]
    [DataRow("/Decode [1 0]", "FF0000FF FF000000/FF000000 FF0000FF")]
    public void Stencils_ArePaintedWithTheFill(string decode, string expected)
    {
        using var run = new PdfImageRun("1 0 0 rg /I5 Do", null, ($"<< /Subtype /Image /ImageMask true /Width 2 /Height 2 {decode} >>", [0b10000000, 0b01000000]));
        Assert.AreEqual(expected, run.Pixels(run.Store()));
        run.Content.AssertReported();
    }

    [TestMethod]
    public void Stencils_KeepTheirPattern()
    {
        using var run = new PdfContentRun(
            "/Pattern cs /P scn BI /W 1 /H 1 /IM true ID \0 EI", "/Pattern << /P 5 0 R >>", null, ("<< /PatternType 1 /PaintType 1 /BBox [0 0 1 1] /XStep 1 /YStep 1 >>", []));
        using var blobs = new Primitives.Blobs.BlobStore();
        StoredImage? image = new ImageStore(run.Document.Document, run.Interpreter.Spaces, blobs).Store((Import.Pdf.Content.ImageMark)run.Page.Marks[0]);
        Assert.AreEqual(5, image!.Pattern!.Reference!.ObjectNumber);
    }

    [TestMethod]
    public void ExplicitMasks_HideWhereTheyAreSet()
    {
        Assert.AreEqual(
            "0A0A0AFF 14141400/1E1E1EFF 282828FF",
            PdfImageRun.PixelsOf(Gray + " /Mask 6 0 R", s_gray, ("<< /Subtype /Image /ImageMask true /Width 2 /Height 2 >>", [0b01000000, 0])));

        // A mask of one row for two rows, and one that is four times as fine: each pixel gets the share that is visible.
        Assert.AreEqual(
            "0A0A0A00 141414FF/1E1E1E00 282828FF",
            PdfImageRun.PixelsOf(Gray + " /Mask 6 0 R", s_gray, ("<< /Subtype /Image /ImageMask true /Width 2 /Height 1 >>", [0b10000000])));
        Assert.AreEqual(
            "0A0A0A80 141414FF/1E1E1EFF 28282800",
            PdfImageRun.PixelsOf(Gray + " /Mask 6 0 R", s_gray, ("<< /Subtype /Image /ImageMask true /Width 4 /Height 4 >>", [0b10000000, 0b01000000, 0b00110000, 0b00110000])));
    }

    [TestMethod]
    [DataRow("[20 30]", "0A0A0AFF 14141400/1E1E1E00 282828FF")]
    [DataRow("[40 300]", "0A0A0AFF 141414FF/1E1E1EFF 28282800")]
    [DataRow("[30 20]", "0A0A0AFF 141414FF/1E1E1EFF 282828FF")]
    public void ColorKeys_HideTheirRange(string mask, string expected)
    {
        Assert.AreEqual(expected, PdfImageRun.PixelsOf(Gray + " /Mask " + mask, s_gray));
    }

    [TestMethod]
    public void ColorKeys_CompareSamplesBeforeTheDecodeArray()
    {
        Assert.AreEqual("F5F5F500 EBEBEBFF/E1E1E1FF D7D7D7FF", PdfImageRun.PixelsOf(Gray + " /Decode [1 0] /Mask [10 10]", s_gray));
        Assert.AreEqual(
            "010203FF 01020400",
            PdfImageRun.PixelsOf("/Width 2 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Mask [1 1 2 2 4 4]", [1, 2, 3, 1, 2, 4]), "All components have to match.");
    }

    [TestMethod]
    public void SoftMasks_GiveTheOpacity()
    {
        Assert.AreEqual(
            "0A0A0A00 14141440/1E1E1E80 282828FF",
            PdfImageRun.PixelsOf(Gray + " /SMask 6 0 R /Mask [10 10]", s_gray, ("<< /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceGray /BitsPerComponent 8 >>", [0, 64, 128, 255])));
        Assert.AreEqual(
            "0A0A0AFF 14141400/1E1E1EFF 28282800",
            PdfImageRun.PixelsOf(Gray + " /SMask 6 0 R", s_gray, ("<< /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Decode [1 0] >>", [0, 255])));
    }

    [TestMethod]
    public void Matte_IsTakenOut()
    {
        // 100 * 255 / 128 = 199 over the matte 0, and 255 - (255 - 227) * 255 / 128 = 199 over the matte 1.
        const string One = "/Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /SMask 6 0 R";
        Assert.AreEqual("C7C7C780", PdfImageRun.PixelsOf(One, [100], ("<< /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte [0] >>", [128])));
        Assert.AreEqual("C7C7C780", PdfImageRun.PixelsOf(One, [227], ("<< /Subtype /Image /Width 1 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 /Matte [1] >>", [128])));
    }

    [TestMethod]
    [DataRow("/SMask 6 0 R", "<< /Subtype /Image /Width 0 /Height 1 /ColorSpace /DeviceGray /BitsPerComponent 8 >>")]
    [DataRow("/Mask [1]", "<< >>")]
    [DataRow("/Mask [1 /x]", "<< >>")]
    public void UnusableMasks_LeaveTheImage(string entry, string mask)
    {
        using var run = new PdfImageRun("/I5 Do", null, ($"<< /Subtype /Image {Gray} {entry} >>", s_gray), (mask, [0]));
        Assert.AreEqual("0A0A0AFF 141414FF/1E1E1EFF 282828FF", run.Pixels(run.Store()));
        run.Content.AssertReported(("PS3104", 1));
    }
}
