// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;
using CorpusApi = PowerSharp.Testing.Corpus.Corpus;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the PNG encoder (T14.02.07, FR-IMG-196, FR-IMG-230..233, NFR-IMG-010): the colour model that Auto chooses for synthetic
/// images, the explicit modes, the order of the chunks, the size of the IDAT chunks, the filters, the resolution and profile, the
/// determinism of the bytes, and the round trip of the PngSuite through the decoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-230")]
public sealed class PngEncoderTests
{
    private const string ArchiveId = "public-web/pngsuite-2017jul19.zip";

    private const int Side = 32;

    private static readonly string[] s_paletteOrder = ["IHDR", "sRGB", "pHYs", "PLTE", "tRNS", "IDAT", "IEND"];

    private static readonly string[] s_minimalOrder = ["IHDR", "IDAT", "IEND"];

    private static readonly string[] s_srgbOrder = ["IHDR", "sRGB", "IDAT", "IEND"];

    private static readonly string[] s_iccpOrder = ["IHDR", "iCCP", "IDAT", "IEND"];

    private static readonly string[] s_allowedChunks = ["IHDR", "sRGB", "iCCP", "pHYs", "PLTE", "tRNS", "IDAT", "IEND"];

    // The SHA-256 of the bytes that the encoder wrote on a runtime of that version (NFR-IMG-010): the Deflate bytes come from the zlib
    // of the runtime, so the golden hash is kept per runtime major.minor version.
    private static readonly Dictionary<string, (string Default, string Stored)> s_goldenHashes = new(StringComparer.Ordinal)
    {
        ["10.0"] = ("8b678477b9a0d3585805ef8a56c1510b49c2db8dde4c23df4b57e0c2e560c973", "0ad25ac22543b195bc40fcb71ba527969ec7e9905654cec97588729b9cd917f4"),
    };

    public static IEnumerable<object[]> AutoCases =>
    [
        ["gray-2-levels", (byte)0, (byte)1],
        ["gray-4-levels", (byte)0, (byte)2],
        ["gray-16-levels", (byte)0, (byte)4],
        ["gray-3-levels", (byte)3, (byte)2],
        ["gray-many-levels", (byte)0, (byte)8],
        ["rgb-2-colors", (byte)3, (byte)1],
        ["rgb-many", (byte)2, (byte)8],
        ["rgb-gray", (byte)0, (byte)8],
        ["rgba-opaque-many", (byte)2, (byte)8],
        ["rgba-alpha-many", (byte)6, (byte)8],
        ["rgba-5-colors", (byte)3, (byte)4],
        ["grayalpha-many", (byte)4, (byte)8],
        ["gray16-arbitrary", (byte)0, (byte)16],
        ["gray16-from-8", (byte)0, (byte)8],
        ["gray16-two-levels", (byte)0, (byte)1],
        ["rgb48-arbitrary", (byte)2, (byte)16],
        ["rgba64-arbitrary", (byte)6, (byte)16],
        ["rgba32-premultiplied", (byte)3, (byte)2],
    ];

    // ---- Images ----

    private static RasterImage Make(PixelFormat format, Func<int, int, int[]> pixel, int width = Side, int height = Side)
    {
        var image = RasterImage.Create(width, height, format);
        bool wide = format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64;
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y);
            for (int x = 0; x < width; x++)
            {
                int[] channels = pixel(x, y);
                for (int channel = 0; channel < channels.Length; channel++)
                {
                    if (wide)
                    {
                        BinaryPrimitives.WriteUInt16LittleEndian(row[(((x * channels.Length) + channel) * 2)..], (ushort)channels[channel]);
                    }
                    else
                    {
                        row[(x * channels.Length) + channel] = (byte)channels[channel];
                    }
                }
            }
        }

        return image;
    }

    private static RasterImage CreateCase(string name)
    {
        return name switch
        {
            "gray-2-levels" => Make(PixelFormat.Gray8, static (x, y) => [((x + y) & 1) * 255]),
            "gray-4-levels" => Make(PixelFormat.Gray8, static (x, y) => [((x + y) % 4) * 85]),
            "gray-16-levels" => Make(PixelFormat.Gray8, static (x, y) => [((x + y) % 16) * 17]),
            "gray-3-levels" => Make(PixelFormat.Gray8, static (x, y) => [((x + y) % 3) * 100]),
            "gray-many-levels" => Make(PixelFormat.Gray8, static (x, y) => [((x * 8) + y) & 255]),
            "rgb-2-colors" => Make(PixelFormat.Rgb24, static (x, y) => ((x + y) & 1) == 0 ? [10, 200, 30] : [250, 20, 90]),
            "rgb-many" => Make(PixelFormat.Rgb24, static (x, y) => [x * 8, y * 8, (x + y) * 4]),
            "rgb-gray" => Make(PixelFormat.Rgb24, static (x, y) => [(x * 8) + y & 255, (x * 8) + y & 255, (x * 8) + y & 255]),
            "rgba-opaque-many" => Make(PixelFormat.Rgba32, static (x, y) => [x * 8, y * 8, (x + y) * 4, 255]),
            "rgba-alpha-many" => Make(PixelFormat.Rgba32, static (x, y) => [x * 8, y * 8, (x + y) * 4, 255 - ((x * y) % 200)]),
            "rgba-5-colors" => Make(PixelFormat.Rgba32, static (x, y) => ((x + y) % 5) switch
            {
                0 => [255, 0, 0, 255],
                1 => [0, 255, 0, 255],
                2 => [0, 0, 255, 128],
                3 => [0, 0, 0, 0],
                _ => [9, 9, 9, 255],
            }),
            "grayalpha-many" => Make(PixelFormat.GrayAlpha16, static (x, y) => [x * 8, y * 8]),
            "gray16-arbitrary" => Make(PixelFormat.Gray16, static (x, y) => [(x * 2000) + y]),
            "gray16-from-8" => Make(PixelFormat.Gray16, static (x, y) => [(((x * 8) + y) & 255) * 257]),
            "gray16-two-levels" => Make(PixelFormat.Gray16, static (x, y) => [((x + y) & 1) * 65535]),
            "rgb48-arbitrary" => Make(PixelFormat.Rgb48, static (x, y) => [(x * 2001) + 3, (y * 1999) + 5, (x * y * 7) + 11]),
            "rgba64-arbitrary" => Make(PixelFormat.Rgba64, static (x, y) => [(x * 2001) + 3, (y * 1999) + 5, (x * y * 7) + 11, 65535 - (x * 17)]),
            "rgba32-premultiplied" => Make(PixelFormat.Rgba32Premultiplied, static (x, y) => ((x + y) % 3) switch
            {
                0 => [128, 0, 0, 128],
                1 => [0, 0, 0, 0],
                _ => [0, 50, 0, 255],
            }),
            _ => throw new ArgumentOutOfRangeException(nameof(name)),
        };
    }

    // A noisy image that does not compress: every sample comes from a hash of its position.
    private static RasterImage Noise(int width, int height, PixelFormat format = PixelFormat.Rgb24)
    {
        int channels = format switch
        {
            PixelFormat.GrayAlpha16 => 2,
            PixelFormat.Rgb24 or PixelFormat.Rgb48 => 3,
            PixelFormat.Rgba32 or PixelFormat.Rgba64 => 4,
            _ => 1,
        };
        int shift = format is PixelFormat.Gray16 or PixelFormat.Rgb48 or PixelFormat.Rgba64 ? 16 : 24;
        return Make(
            format,
            (x, y) =>
            {
                int[] pixel = new int[channels];
                for (int channel = 0; channel < channels; channel++)
                {
                    uint hash = (uint)((x * 7919) + (y * 104_729) + (channel * 31)) * 2_654_435_761u;
                    pixel[channel] = (int)(hash >> shift);
                }

                return pixel;
            },
            width,
            height);
    }

    private static byte[] Encode(RasterImage image, PngEncoderOptions? options = null)
    {
        using var output = new MemoryStream();
        image.Encode(output, options ?? new PngEncoderOptions());
        return output.ToArray();
    }

    private static RasterImage Decode(byte[] file, DecodeOptions? options = null)
    {
        return RasterImage.Decode(file, options ?? new DecodeOptions { ApplyPngGamma = false });
    }

    private static (byte ColorType, byte Depth) Header(byte[] file)
    {
        Assert.IsGreaterThanOrEqualTo(26, file.Length);
        return (file[25], file[24]);
    }

    private static string[] ChunkOrder(byte[] file)
    {
        return [.. PngTestChunks.Parse(file).Select(static chunk => chunk.Type)];
    }

    private static ushort[] Wide(RasterImage image)
    {
        ushort[] all = new ushort[image.Width * image.Height * 4];
        for (int y = 0; y < image.Height; y++)
        {
            PngPixels.ReadRow(image, y, all.AsSpan(y * image.Width * 4, image.Width * 4));
        }

        return all;
    }

    private static string Hex(byte[] bytes)
    {
        return Convert.ToHexStringLower(SHA256.HashData(bytes));
    }

    // The inflated image data of a file written by the encoder: the filter byte and the bytes of every scanline.
    private static byte[] Inflated(byte[] file)
    {
        using var compressed = new MemoryStream();
        foreach ((string type, byte[] data) in PngTestChunks.Parse(file))
        {
            if (type == "IDAT")
            {
                compressed.Write(data);
            }
        }

        compressed.Position = 0;
        using var inflater = new ZLibStream(compressed, CompressionMode.Decompress);
        using var output = new MemoryStream();
        inflater.CopyTo(output);
        return output.ToArray();
    }

    // ---- Options ----

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Options_Defaults_FollowTheSpec()
    {
        var options = new PngEncoderOptions();

        Assert.AreEqual(PngColorMode.Auto, options.ColorMode);
        Assert.AreEqual(8, options.BitDepth);
        Assert.AreEqual(CompressionLevel.Optimal, options.Level);
        Assert.AreEqual(PngFilterStrategy.Adaptive, options.Filter);
        Assert.IsTrue(options.WriteSrgbChunk);
        Assert.IsNull(options.Dpi);
        Assert.AreEqual(ImageFormat.Png, options.Format);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Options_InvalidValues_AreRejectedWhenSet()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions(BitDepth: 12));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions { BitDepth = 4 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions(ColorMode: (PngColorMode)99));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions { Filter = (PngFilterStrategy)99 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions(Level: (CompressionLevel)9));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions { Dpi = 0.5 });
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions(Dpi: double.NaN));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new PngEncoderOptions { Dpi = 100_001 });
        Assert.AreEqual(16, new PngEncoderOptions { BitDepth = 16 }.BitDepth);
    }

    [TestMethod]
    public void Encoder_IsRegistered()
    {
        Assert.IsTrue(ImageCodecs.CanEncode(ImageFormat.Png));
        Assert.IsTrue(ImageCodecs.Get(ImageFormat.Png).CanEncode);
    }

    // ---- Auto (FR-IMG-230) ----

    [TestMethod]
    [DynamicData(nameof(AutoCases))]
    [Requirement("FR-IMG-230")]
    public void Auto_ChoosesTheSmallestLosslessMode_AndRoundTrips(string name, byte colorType, byte depth)
    {
        using RasterImage image = CreateCase(name);

        byte[] file = Encode(image);

        (byte actualType, byte actualDepth) = Header(file);
        Assert.AreEqual(colorType, actualType, name + " colour type");
        Assert.AreEqual(depth, actualDepth, name + " bit depth");
        using RasterImage decoded = Decode(file);
        CollectionAssert.AreEqual(Wide(image), Wide(decoded), name);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Auto_Palette_PutsTranslucentEntriesFirstInOrderOfAppearance()
    {
        using RasterImage image = CreateCase("rgba-5-colors");

        byte[] file = Encode(image);

        List<(string Type, byte[] Data)> chunks = PngTestChunks.Parse(file);
        byte[] plte = chunks.Single(static chunk => chunk.Type == "PLTE").Data;
        byte[] trns = chunks.Single(static chunk => chunk.Type == "tRNS").Data;
        // Pixel order is red, green, translucent blue, transparent, gray; the translucent ones (blue, transparent) come first.
        CollectionAssert.AreEqual(new byte[] { 0, 0, 255, 0, 0, 0, 255, 0, 0, 0, 255, 0, 9, 9, 9 }, plte);
        CollectionAssert.AreEqual(new byte[] { 128, 0 }, trns);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Auto_PremultipliedSource_IsWrittenWithStraightAlpha()
    {
        using RasterImage image = Make(PixelFormat.Rgba32Premultiplied, static (x, y) => [64, 0, 0, 128], 4, 4);

        using RasterImage decoded = Decode(Encode(image));

        ReadOnlySpan<byte> row = decoded.GetRowSpan(0);
        Assert.AreEqual(PixelFormat.Rgba32, decoded.PixelFormat);
        Assert.AreEqual(128, row[0]);
        Assert.AreEqual(0, row[1]);
        Assert.AreEqual(128, row[3]);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Auto_SingleColourImages_UseOneBitPalettesOrGray()
    {
        using RasterImage blank = Make(PixelFormat.Rgb24, static (x, y) => [10, 20, 30], 5, 5);
        using RasterImage white = Make(PixelFormat.Gray8, static (x, y) => [255], 5, 5);

        Assert.AreEqual(((byte)3, (byte)1), Header(Encode(blank)));
        Assert.AreEqual(((byte)0, (byte)1), Header(Encode(white)));
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void Auto_OneByOneImage_Works()
    {
        using RasterImage image = Make(PixelFormat.Rgba32, static (x, y) => [1, 2, 3, 4], 1, 1);

        using RasterImage decoded = Decode(Encode(image));

        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 4 }, decoded.GetRowSpan(0)[..4].ToArray());
    }

    // ---- Explicit modes ----

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ExplicitModes_WriteTheRequestedColourType()
    {
        using RasterImage image = CreateCase("rgba-5-colors");

        Assert.AreEqual(((byte)6, (byte)8), Header(Encode(image, new PngEncoderOptions(PngColorMode.Rgba))));
        Assert.AreEqual(((byte)2, (byte)8), Header(Encode(image, new PngEncoderOptions(PngColorMode.Rgb))));
        Assert.AreEqual(((byte)4, (byte)8), Header(Encode(image, new PngEncoderOptions(PngColorMode.GrayAlpha))));
        Assert.AreEqual(((byte)0, (byte)8), Header(Encode(image, new PngEncoderOptions(PngColorMode.Gray))));
        Assert.AreEqual(((byte)3, (byte)4), Header(Encode(image, new PngEncoderOptions(PngColorMode.Palette))));
        Assert.AreEqual(((byte)6, (byte)16), Header(Encode(image, new PngEncoderOptions(PngColorMode.Rgba, BitDepth: 16))));
        Assert.AreEqual(((byte)0, (byte)16), Header(Encode(image, new PngEncoderOptions(PngColorMode.Gray, BitDepth: 16))));
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ExplicitRgba16_IsLosslessForAnySource()
    {
        foreach (string name in new[] { "gray-3-levels", "rgb-many", "rgba-alpha-many", "rgb48-arbitrary", "rgba64-arbitrary", "grayalpha-many" })
        {
            using RasterImage image = CreateCase(name);

            using RasterImage decoded = Decode(Encode(image, new PngEncoderOptions(PngColorMode.Rgba, BitDepth: 16)));

            CollectionAssert.AreEqual(Wide(image), Wide(decoded), name);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ExplicitGray_ConvertsColourToLuminance()
    {
        using RasterImage image = Make(PixelFormat.Rgb24, static (x, y) => [200, 100, 50], 4, 4);

        using RasterImage decoded = Decode(Encode(image, new PngEncoderOptions(PngColorMode.Gray)));

        Assert.AreEqual(PixelFormat.Gray8, decoded.PixelFormat);
        double expected = (0.299 * 200) + (0.587 * 100) + (0.114 * 50);
        Assert.AreEqual(expected, decoded.GetRowSpan(0)[0], 1.5);
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ExplicitPalette_WithTooManyColours_FallsBackToDirectColour()
    {
        using RasterImage opaque = CreateCase("rgb-many");
        using RasterImage translucent = CreateCase("rgba-alpha-many");

        Assert.AreEqual(((byte)2, (byte)8), Header(Encode(opaque, new PngEncoderOptions(PngColorMode.Palette))));
        Assert.AreEqual(((byte)6, (byte)8), Header(Encode(translucent, new PngEncoderOptions(PngColorMode.Palette))));
    }

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void ExplicitRgb_DropsTheAlphaChannel()
    {
        using RasterImage image = Make(PixelFormat.Rgba32, static (x, y) => [10, 20, 30, 40], 3, 3);

        using RasterImage decoded = Decode(Encode(image, new PngEncoderOptions(PngColorMode.Rgb)));

        Assert.AreEqual(PixelFormat.Rgb24, decoded.PixelFormat);
        CollectionAssert.AreEqual(new byte[] { 10, 20, 30 }, decoded.GetRowSpan(0)[..3].ToArray());
    }

    // ---- Chunks (FR-IMG-231) ----

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_FollowTheSpecifiedOrder_ForAPaletteImage()
    {
        using RasterImage image = CreateCase("rgba-5-colors");

        byte[] file = Encode(image, new PngEncoderOptions { Dpi = 300 });

        CollectionAssert.AreEqual(s_paletteOrder, ChunkOrder(file));
    }

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_WithoutSrgbOrResolution_AreMinimal()
    {
        using RasterImage image = CreateCase("rgb-many");

        byte[] plain = Encode(image, new PngEncoderOptions(WriteSrgbChunk: false));
        byte[] withSrgb = Encode(image);

        CollectionAssert.AreEqual(s_minimalOrder, ChunkOrder(plain));
        CollectionAssert.AreEqual(s_srgbOrder, ChunkOrder(withSrgb));
        CollectionAssert.AreEqual(new byte[] { 0 }, PngTestChunks.Parse(withSrgb).Single(static chunk => chunk.Type == "sRGB").Data);
    }

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_NeverIncludeTimeOrText()
    {
        foreach (string name in new[] { "gray-2-levels", "rgb-many", "rgba-5-colors", "rgba64-arbitrary" })
        {
            using RasterImage image = CreateCase(name);
            image.SetDpi(300, 300);

            string[] order = ChunkOrder(Encode(image));

            CollectionAssert.IsSubsetOf(order, s_allowedChunks, name);
            Assert.AreEqual("IHDR", order[0]);
            Assert.AreEqual("IEND", order[^1]);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_IdatPiecesStayWithin256KiB()
    {
        using RasterImage image = Noise(600, 600);

        byte[] file = Encode(image, new PngEncoderOptions(Level: CompressionLevel.NoCompression));

        int[] sizes = [.. PngTestChunks.Parse(file).Where(static chunk => chunk.Type == "IDAT").Select(static chunk => chunk.Data.Length)];
        Assert.IsGreaterThanOrEqualTo(4, sizes.Length);
        Assert.IsTrue(sizes.All(static size => size is > 0 and <= 262_144));
        Assert.IsTrue(sizes[..^1].All(static size => size == 262_144));
        using RasterImage decoded = Decode(file);
        CollectionAssert.AreEqual(Wide(image), Wide(decoded));
    }

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_ProfileOfTheImage_IsWrittenAsIccpInPlaceOfSrgb()
    {
        byte[] profile = PngTestChunks.Profile("RGB ", 300);
        using RasterImage image = CreateCase("rgb-many");
        image.SetProfile(IccProfile.Parse(profile));

        byte[] file = Encode(image);

        CollectionAssert.AreEqual(s_iccpOrder, ChunkOrder(file));
        using RasterImage decoded = Decode(file, new DecodeOptions { Color = ColorConversion.KeepProfile });
        CollectionAssert.AreEqual(profile, decoded.Profile!.Data.ToArray());
        CollectionAssert.AreEqual(profile, decoded.Metadata.IccProfile.ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMG-231")]
    public void Chunks_ProfileOfAnotherColourSpace_IsNotWritten()
    {
        using RasterImage rgb = CreateCase("rgb-many");
        rgb.SetProfile(IccProfile.Parse(PngTestChunks.Profile("GRAY")));
        using RasterImage gray = CreateCase("gray-many-levels");
        gray.SetProfile(IccProfile.Parse(PngTestChunks.Profile("RGB ")));
        using RasterImage matching = CreateCase("gray-many-levels");
        matching.SetProfile(IccProfile.Parse(PngTestChunks.Profile("GRAY")));
        using RasterImage cmyk = CreateCase("rgb-many");
        cmyk.SetProfile(IccProfile.Parse(PngTestChunks.Profile("CMYK")));

        CollectionAssert.AreEqual(s_srgbOrder, ChunkOrder(Encode(rgb)), "rgb image, gray profile: " + string.Join(",", ChunkOrder(Encode(rgb))));
        // An RGB profile on a gray image keeps the profile: the image is written with colour (a palette or RGB), not as gray.
        byte[] grayFile = Encode(gray);
        Assert.Contains("iCCP", ChunkOrder(grayFile));
        Assert.DoesNotContain("sRGB", ChunkOrder(grayFile));
        Assert.AreNotEqual(0, Header(grayFile).ColorType);
        Assert.AreNotEqual(4, Header(grayFile).ColorType);
        CollectionAssert.AreEqual(s_iccpOrder, ChunkOrder(Encode(matching)), "matching: " + string.Join(",", ChunkOrder(Encode(matching))));
        CollectionAssert.AreEqual(s_srgbOrder, ChunkOrder(Encode(cmyk)), "cmyk: " + string.Join(",", ChunkOrder(Encode(cmyk))));
    }

    // ---- Resolution (FR-IMG-233) ----

    [TestMethod]
    [Requirement("FR-IMG-233")]
    public void Resolution_FromTheOption_IsWrittenInPixelsPerMetre()
    {
        using RasterImage image = CreateCase("rgb-many");
        image.SetDpi(72, 72);

        byte[] file = Encode(image, new PngEncoderOptions { Dpi = 300 });

        byte[] phys = PngTestChunks.Parse(file).Single(static chunk => chunk.Type == "pHYs").Data;
        Assert.AreEqual(11_811u, BinaryPrimitives.ReadUInt32BigEndian(phys));
        Assert.AreEqual(11_811u, BinaryPrimitives.ReadUInt32BigEndian(phys.AsSpan(4)));
        Assert.AreEqual((byte)1, phys[8]);
        using RasterImage decoded = Decode(file);
        Assert.AreEqual(300.0, decoded.DpiX, 0.01);
    }

    [TestMethod]
    [Requirement("FR-IMG-233")]
    public void Resolution_OfTheImage_IsWrittenWhenNotTheDefault()
    {
        using RasterImage image = CreateCase("rgb-many");
        image.SetDpi(300, 150);

        using RasterImage decoded = Decode(Encode(image));

        Assert.AreEqual(300.0, decoded.DpiX, 0.01);
        Assert.AreEqual(150.0, decoded.DpiY, 0.02);
    }

    [TestMethod]
    [Requirement("FR-IMG-233")]
    public void Resolution_DefaultAndNoOption_WritesNoPhys()
    {
        using RasterImage image = CreateCase("rgb-many");

        Assert.DoesNotContain("pHYs", ChunkOrder(Encode(image)));
    }

    // ---- Filters (FR-IMG-232) ----

    [TestMethod]
    [Requirement("FR-IMG-232")]
    [DataRow(PngFilterStrategy.Adaptive)]
    [DataRow(PngFilterStrategy.None)]
    [DataRow(PngFilterStrategy.Sub)]
    [DataRow(PngFilterStrategy.Up)]
    [DataRow(PngFilterStrategy.Average)]
    [DataRow(PngFilterStrategy.Paeth)]
    public void Filters_EveryStrategy_RoundTripsThroughTheDecoder(PngFilterStrategy strategy)
    {
        foreach (PixelFormat format in new[] { PixelFormat.Rgb24, PixelFormat.Rgba32, PixelFormat.Gray8, PixelFormat.Rgb48, PixelFormat.GrayAlpha16 })
        {
            using RasterImage image = Noise(37, 23, format);

            using RasterImage decoded = Decode(Encode(image, new PngEncoderOptions(Filter: strategy)));

            CollectionAssert.AreEqual(Wide(image), Wide(decoded), strategy + " " + format);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-232")]
    [DataRow(PngFilterStrategy.None, (byte)0)]
    [DataRow(PngFilterStrategy.Sub, (byte)1)]
    [DataRow(PngFilterStrategy.Up, (byte)2)]
    [DataRow(PngFilterStrategy.Average, (byte)3)]
    [DataRow(PngFilterStrategy.Paeth, (byte)4)]
    public void Filters_FixedStrategy_UsesThatTypeOnEveryRow(PngFilterStrategy strategy, byte type)
    {
        using RasterImage image = Noise(20, 9);

        byte[] data = Inflated(Encode(image, new PngEncoderOptions(Filter: strategy)));

        int stride = 1 + (20 * 3);
        Assert.AreEqual(9 * stride, data.Length);
        for (int row = 0; row < 9; row++)
        {
            Assert.AreEqual(type, data[row * stride], "row " + row);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-232")]
    public void Filters_Adaptive_PicksPerRow()
    {
        // Row 0 is a horizontal ramp (Sub is the cheapest); every other row repeats it (Up gives zeros).
        using RasterImage image = Make(PixelFormat.Gray8, static (x, y) => [x], 200, 4);

        byte[] data = Inflated(Encode(image, new PngEncoderOptions(ColorMode: PngColorMode.Gray)));

        int stride = 1 + 200;
        Assert.AreEqual(1, data[0]);
        Assert.AreEqual(2, data[stride]);
        Assert.AreEqual(2, data[2 * stride]);
        Assert.AreEqual(2, data[3 * stride]);
    }

    [TestMethod]
    [Requirement("FR-IMG-232")]
    public void Filters_PaletteAndSubByteImages_UseFilterZero()
    {
        foreach (string name in new[] { "rgba-5-colors", "gray-2-levels", "gray-4-levels", "rgb-2-colors" })
        {
            using RasterImage image = CreateCase(name);

            byte[] data = Inflated(Encode(image));

            (byte colorType, byte depth) = Header(Encode(image));
            Assert.IsTrue(colorType == 3 || depth < 8, name);
            int stride = data.Length / Side;
            for (int row = 0; row < Side; row++)
            {
                Assert.AreEqual(0, data[row * stride], name + " row " + row);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-232")]
    public void FilterSelector_TieGoesToTheLowerType_AndSumsReadBytesAsSigned()
    {
        byte[] raw = new byte[8];
        byte[] above = new byte[8];
        byte[] line = new byte[9];
        byte[] scratch = new byte[8];

        // All zeros: every filter gives zeros, the lowest type wins.
        Assert.AreEqual(0, PngFilterSelector.Apply(PngFilterStrategy.Adaptive, 1, raw, above, line, scratch));
        Assert.AreEqual(2, PngFilterSelector.AbsoluteSum([0x01, 0xFF, 0x00]));
        Assert.AreEqual(128, PngFilterSelector.AbsoluteSum([0x80]));
        Assert.AreEqual(4, PngFilterSelector.FixedType(PngFilterStrategy.Paeth));
        Assert.AreEqual(0, PngFilterSelector.FixedType(PngFilterStrategy.None));
    }

    // ---- Determinism (FR-IMG-196, NFR-IMG-010) ----

    [TestMethod]
    [Requirement("FR-IMG-196")]
    [Requirement("NFR-IMG-010")]
    public void Output_IsByteIdenticalAcrossRuns()
    {
        foreach (string name in new[] { "rgba-alpha-many", "rgba-5-colors", "gray16-arbitrary", "rgb-many" })
        {
            using RasterImage image = CreateCase(name);

            byte[] first = Encode(image);
            byte[] second = Encode(image);
            using RasterImage again = CreateCase(name);
            byte[] third = Encode(again);

            CollectionAssert.AreEqual(first, second, name);
            CollectionAssert.AreEqual(first, third, name);
        }
    }

    [TestMethod]
    [Requirement("NFR-IMG-010")]
    public void Output_MatchesTheGoldenHashOfTheRuntimeVersion()
    {
        string version = Environment.Version.Major.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + Environment.Version.Minor.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!s_goldenHashes.TryGetValue(version, out (string Default, string Stored) golden))
        {
            Assert.Inconclusive($"No golden hash is recorded for .NET {version}: the Deflate bytes come from the runtime's zlib. Record the hashes of this runtime to enable the check.");
            return;
        }

        using RasterImage image = Make(PixelFormat.Rgba32, static (x, y) => [(x * 5) & 255, (y * 3) & 255, ((x * y) >> 2) & 255, 255 - ((x + y) % 64)], 96, 64);

        string actualDefault = Hex(Encode(image));
        string actualStored = Hex(Encode(image, new PngEncoderOptions(Level: CompressionLevel.NoCompression)));

        Assert.AreEqual(golden.Default, actualDefault, "default options");
        Assert.AreEqual(golden.Stored, actualStored, "stored blocks");
    }

    // ---- Refusals ----

    [TestMethod]
    [Requirement("FR-IMG-230")]
    public void UnsupportedPixelFormats_AreRefusedWithPS1404()
    {
        foreach (PixelFormat format in new[] { PixelFormat.Cmyk32, PixelFormat.Indexed8 })
        {
            using var image = RasterImage.Create(4, 4, format);
            using var output = new MemoryStream();

            UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => image.Encode(output, new PngEncoderOptions()));

            Assert.AreEqual("PS1404", exception.Code.Value, format.ToString());
        }
    }

    [TestMethod]
    public void Cancelled_Token_StopsTheEncoder()
    {
        using RasterImage image = Noise(64, 64);
        using var output = new MemoryStream();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => image.Encode(output, new PngEncoderOptions(), cancel.Token));
    }

    // ---- PngSuite round trip (TR-IMG-001) ----

    [TestMethod]
    [Requirement("TR-IMG-001")]
    public void PngSuite_RoundTripsLosslesslyThroughTheEncoder()
    {
        using Stream archiveStream = CorpusApi.Default.Get(ArchiveId).OpenRead();
        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read);
        int checkedImages = 0;
        foreach (ZipArchiveEntry entry in archive.Entries)
        {
            // The files whose name starts with "x" are the corrupt ones.
            if (entry.FullName.Contains('/', StringComparison.Ordinal) || !entry.Name.EndsWith(".png", StringComparison.Ordinal) || entry.Name.StartsWith('x'))
            {
                continue;
            }

            byte[] file = new byte[(int)entry.Length];
            using (Stream stream = entry.Open())
            {
                stream.ReadExactly(file);
            }

            using RasterImage source = Decode(file);
            ushort[] expected = Wide(source);

            using RasterImage auto = Decode(Encode(source));
            CollectionAssert.AreEqual(expected, Wide(auto), entry.Name + " (Auto)");

            using RasterImage direct = Decode(Encode(source, new PngEncoderOptions(PngColorMode.Rgba, BitDepth: 16, Filter: PngFilterStrategy.Paeth)));
            CollectionAssert.AreEqual(expected, Wide(direct), entry.Name + " (Rgba16)");

            // Encoding the result again gives the same bytes: the choice depends on the pixels alone.
            CollectionAssert.AreEqual(Encode(source), Encode(auto), entry.Name + " (second pass)");
            checkedImages++;
        }

        Assert.AreEqual(162, checkedImages);
    }
}
