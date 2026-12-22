// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Formatting;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Images.Compression;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images.Compression;

/// <summary>The format rules and compression states (T14.17.03, FR-IMG-135, FR-IMG-077).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-135")]
[Requirement("FR-IMG-077")]
public sealed class PictureCompressorTests
{
    [TestMethod]
    [DataRow("jpeg", true, ImageFormat.Jpeg)]
    [DataRow("png", true, ImageFormat.Png)]
    [DataRow("alpha", true, ImageFormat.Png)]
    [DataRow("bmp", true, ImageFormat.Png)]
    [DataRow("bmp", false, ImageFormat.Bmp)]
    [DataRow("tiff", true, ImageFormat.Png)]
    [DataRow("tiff", false, ImageFormat.Tiff)]
    [DataRow("deflate", true, ImageFormat.Tiff)]
    [DataRow("gif", true, ImageFormat.Gif)]
    [DataRow("webp", true, ImageFormat.WebP)]
    public void Downsample_KeepsTheFormat(string kind, bool convert, ImageFormat expected)
    {
        using RasterImage source = CompressionDeck.Pattern(40, 20, kind == "alpha" ? PixelFormat.Rgba32 : PixelFormat.Rgb24);
        EncoderOptions encoder = kind switch
        {
            "jpeg" => new JpegEncoderOptions(90),
            "bmp" => new BmpEncoderOptions(),
            "tiff" => new TiffEncoderOptions(TiffCompression.None, HorizontalPredictor: false),
            "deflate" => new TiffEncoderOptions(TiffCompression.Deflate),
            "gif" => new GifEncoderOptions(),
            "webp" => new WebPEncoderOptions(),
            _ => new PngEncoderOptions(),
        };
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Encode(source, encoder));

        byte[] result = new ImageProcessingService().Downsample(image, 10, 5, new RecodeOptions(ConvertUncompressedToPng: convert), CancellationToken.None).ToArray();

        Assert.AreEqual(expected, ImageSniffer.DetectFormat(result));
        using var decoded = RasterImage.Decode(result);
        Assert.AreEqual((10, 5), (decoded.Width, decoded.Height));
        if (kind == "alpha")
        {
            Assert.AreEqual(PixelFormat.Rgba32, decoded.PixelFormat);
        }
    }

    [TestMethod]
    [DataRow(PictureResolution.Ppi330, null, BlipCompression.HighQualityPrint)]
    [DataRow(PictureResolution.Ppi220, null, BlipCompression.Print)]
    [DataRow(PictureResolution.Ppi150, null, BlipCompression.Screen)]
    [DataRow(PictureResolution.Ppi96, null, BlipCompression.Email)]
    [DataRow(PictureResolution.Ppi72, null, BlipCompression.Email)]
    [DataRow(PictureResolution.Document, null, BlipCompression.Print)]
    [DataRow(PictureResolution.Custom, 300, BlipCompression.HighQualityPrint)]
    [DataRow(PictureResolution.Custom, 130, BlipCompression.Screen)]
    public void CompressImages_SetsTheCompressionState(PictureResolution resolution, int? custom, BlipCompression expected)
    {
        using var deck = new CompressionDeck();
        PictureFrame frame = deck.Picture(deck.Add(CompressionDeck.Png(400, 400)), CompressionDeck.Inch / 2, CompressionDeck.Inch / 2);

        _ = deck.Presentation.CompressImages(new PictureCompressionOptions(resolution, custom));

        Assert.AreEqual(expected, frame.Fill.Blip.Compression);
    }

    [TestMethod]
    public void CompressImages_KeepsTheBytesAndStateOfASmallImage()
    {
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Png(20, 20));
        PictureFrame frame = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);

        Assert.IsEmpty(deck.Presentation.CompressImages().Images);

        Assert.AreSame(image, deck.ImageOf(frame));
        Assert.IsNull(frame.Fill.Blip.Compression);
    }

    [TestMethod]
    public void CompressImages_NeverEnlargesAnImage()
    {
        // One colour: the small file is shorter than any scaled JPEG with its tables.
        using var source = RasterImage.Create(300, 300, PixelFormat.Gray8);
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Encode(source, new PngEncoderOptions()));
        PictureFrame frame = deck.Picture(image, CompressionDeck.Inch, CompressionDeck.Inch);

        CompressionReport report = deck.Presentation.CompressImages(new PictureCompressionOptions(PictureResolution.Ppi220));

        Assert.IsTrue(report.BytesAfter <= report.BytesBefore);
        Assert.IsTrue(deck.ImageOf(frame).ByteLength <= image.ByteLength);
    }
}
