// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using System.Threading;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using PowerSharp.Testing;
using PowerSharp.Export.Pdf.Images;
using PowerSharp.Export.Pdf.Tests.EndToEnd;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Pdf.Tests.Images;

[TestClass]
public sealed class PdfImageRegistryTests
{
    [TestMethod]
    [Requirement("FR-PDF-140")]
    [Requirement("FR-PDF-141")]
    public void SameImageOnThreePages_IsStoredOnce_AtTheLargestSizeOfItsUses()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(400, 200, static (x, y) => ((byte)x, (byte)y, 128, 255));

        // 36 x 18, 72 x 36 and 144 x 72 points at 72 dpi: the largest use needs 144 x 72 pixels.
        byte[] file = pictures.Export(72f, image, new Matrix3x2(36, 0, 0, 18, 0, 0), new Matrix3x2(144, 0, 0, 72, 0, 0), new Matrix3x2(72, 0, 0, 36, 0, 0));

        string text = TestDeck.ExportedPdfText(file);
        Assert.HasCount(1, Regex.Matches(text, "/Subtype/Image"));
        Assert.Contains("/Width 144/Height 72/", text);
        ReachabilityCheck.AssertAllReachable(file);
    }

    [TestMethod]
    [Requirement("FR-PDF-142")]
    [Requirement("FR-PDF-143")]
    public void Jpeg_IsPassedThroughByteForByte_AndNeverDecoded()
    {
        using var pictures = new PictureDeck();
        byte[] jpeg = PictureDeck.Encode(64, 32, static (x, y) => ((byte)(4 * x), (byte)(8 * y), 0, 255), new Imaging.JpegEncoderOptions(90));
        ImageResource image = pictures.Add(jpeg, ImageFormat.Jpeg, 64, 32);
        pictures.Decoding = false;

        byte[] file = pictures.Export(300f, image, new Matrix3x2(64, 0, 0, 32, 0, 0));

        (int _, string dictionary, byte[] data) = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal));
        Assert.Contains("/Width 64/Height 32/ColorSpace/DeviceRGB/BitsPerComponent 8", dictionary);
        Assert.Contains("/Filter/DCTDecode", dictionary);
        CollectionAssert.AreEqual(jpeg, data);
    }

    [TestMethod]
    [Requirement("FR-PDF-144")]
    [Requirement("FR-PDF-145")]
    public void Transparency_IsAGrayImageReferencedAsSMask()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(20, 10, static (x, y) => ((byte)(12 * x), (byte)(25 * y), 7, (byte)(12 * x)));

        byte[] file = pictures.Export(null, image, new Matrix3x2(200, 0, 0, 100, 0, 0));

        var streams = ExportedPdf.TopLevelStreams(file).Where(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal)).ToList();
        Assert.HasCount(2, streams);
        int mask = streams.Single(static s => !s.Dictionary.Contains("/SMask", StringComparison.Ordinal)).Number;
        Assert.Contains("/SMask " + mask + " 0 R", streams.Single(static s => s.Dictionary.Contains("/SMask", StringComparison.Ordinal)).Dictionary);
        Assert.Contains("/ColorSpace/DeviceGray/BitsPerComponent 8", streams.Single(s => s.Number == mask).Dictionary);
        Assert.Contains("/S/Transparency", TestDeck.ExportedPdfText(file));
        Assert.DoesNotContain("/Matte", TestDeck.ExportedPdfText(file));
    }

    [TestMethod]
    [Requirement("FR-PDF-157")]
    public void ImageDictionaries_HaveNoIntentAlternatesOpiOrName()
    {
        using var pictures = new PictureDeck();
        ImageResource image = pictures.Png(8, 8, static (x, y) => ((byte)x, (byte)y, 0, 255));

        byte[] file = pictures.Export(null, image, new Matrix3x2(80, 0, 0, 80, 0, 0));

        string dictionary = ExportedPdf.TopLevelStreams(file).Single(static s => s.Dictionary.Contains("/Subtype/Image", StringComparison.Ordinal)).Dictionary;
        foreach (string key in new[] { "/Intent", "/Alternates", "/OPI", "/Name" })
        {
            Assert.DoesNotContain(key, dictionary);
        }
    }
}
