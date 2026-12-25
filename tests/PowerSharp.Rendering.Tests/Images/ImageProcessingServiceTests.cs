// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Rendering.Images;
using PowerSharp.Rendering.Tests.Images.Compression;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.Images;

/// <summary>The image processing service (T14.16.01, IR-IMG-007).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-IMG-007")]
[Requirement("FR-IMG-091")]
public sealed class ImageProcessingServiceTests
{
    [TestMethod]
    public void Default_HasTheService()
    {
        Assert.IsNotNull(RenderingLayoutServices.Default.Images);
    }

    [TestMethod]
    public void ValidateDecodable_AcceptsGoodAndRefusesCorruptImages()
    {
        IImageProcessingService service = RenderingLayoutServices.Default.Images!;
        byte[] png = CompressionDeck.Png(6, 4);

        ImageInfo info = service.ValidateDecodable(png, CancellationToken.None);

        Assert.AreEqual((ImageFormat.Png, 6, 4), (info.Format, info.PixelWidth, info.PixelHeight));
        _ = Assert.Throws<PowerSharpException>(() => service.ValidateDecodable(png.AsMemory(0, 40), CancellationToken.None));
        _ = Assert.Throws<PowerSharpException>(() => service.ValidateDecodable("not an image"u8.ToArray(), CancellationToken.None));
    }

    [TestMethod]
    [Requirement("FR-IMG-384")]
    public void Picture_OfQuickDraw_IsAcceptedAndDrawn()
    {
        // A frame of 40 by 20, the version, a header, the foreground color red, a painted rectangle that fills the frame, and the end.
        byte[] picture = Convert.FromHexString(
            "0000" + "0000000000140028" + "001102FF" + "0C00FFFFFFFF" + new string('0', 40) + "001AFFFF00000000" + "00310000000000140028" + "00FF");
        IImageProcessingService service = RenderingLayoutServices.Default.Images!;

        Assert.AreEqual(ImageFormat.Pict, service.ValidateDecodable(picture, CancellationToken.None).Format);

        using var deck = new CompressionDeck();
        DominantColor only = deck.Add(picture).GetDominantColors().Single();
        Assert.AreEqual(new Rgba32(255, 0, 0, 255), only.Color);
    }

    [TestMethod]
    public void CropAndRecode_RecodesAJpegRegion()
    {
        using RasterImage source = CompressionDeck.Pattern(64, 48);
        using var deck = new CompressionDeck();
        PresentationImage image = deck.Add(CompressionDeck.Encode(source, new JpegEncoderOptions(95)));

        byte[] result = RenderingLayoutServices.Default.Images!.CropAndRecode(image, new ImagePixelRect(8, 4, 30, 20), new RecodeOptions(), CancellationToken.None).ToArray();

        Assert.AreEqual(ImageFormat.Jpeg, ImageSniffer.DetectFormat(result));
        using var decoded = RasterImage.Decode(result);
        Assert.AreEqual((30, 20), (decoded.Width, decoded.Height));
    }
}
