// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the PNG decoder (T14.02.05): inflate of the IDAT stream up to the IHDR-implied size, the five filters, Adam7, every colour
/// type at every bit depth, palette and tRNS expansion, sample scaling, the nearest pixel format and the partial decode of damaged data
/// (FR-IMG-211, FR-IMG-213..217, FR-IMG-225, FR-IMG-192, FR-IMG-193, FR-IMG-701). The files are encoded in code by
/// <see cref="PngTestImage"/>, which shares no code with the decoder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-211")]
public sealed class PngDecoderTests
{
    private static readonly string[] s_ps1402 = ["PS1402"];

    private static readonly string[] s_ps1403 = ["PS1403"];

    private static readonly string[] s_ps1404 = ["PS1404"];

    private static RasterImage Decode(byte[] file, CollectingDiagnosticsSink? sink = null, PixelFormat? preferred = null, ImageLimits? limits = null)
    {
        var options = new DecodeOptions { Diagnostics = sink, PreferredFormat = preferred, Limits = limits ?? ImageLimits.Default };
        return RasterImage.Decode(file, options);
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static PngTestImage ImageOf(byte colorType, byte depth, int width = 13, int height = 11)
    {
        return colorType == 3 ? PngTestImage.Indexed(width, height, depth, Math.Min(1 << depth, 200)) : new PngTestImage(width, height, colorType, depth);
    }

    private static byte[] Pixels(RasterImage image)
    {
        List<byte> all = [];
        for (int y = 0; y < image.Height; y++)
        {
            all.AddRange(image.GetRowSpan(y).ToArray());
        }

        return [.. all];
    }

    // ---- The codec table ----

    [TestMethod]
    [Requirement("FR-IMG-190")]
    public void CodecTable_DecodesAndEncodesPng()
    {
        Assert.IsTrue(ImageCodecs.CanDecode(ImageFormat.Png));
        Assert.IsTrue(ImageCodecs.CanEncode(ImageFormat.Png));
    }

    // ---- Colour types, bit depths and the nearest format (FR-IMG-211, FR-IMG-192, FR-IMG-225) ----

    [TestMethod]
    [DataRow((byte)0, (byte)1, PixelFormat.Gray8)]
    [DataRow((byte)0, (byte)2, PixelFormat.Gray8)]
    [DataRow((byte)0, (byte)4, PixelFormat.Gray8)]
    [DataRow((byte)0, (byte)8, PixelFormat.Gray8)]
    [DataRow((byte)0, (byte)16, PixelFormat.Gray16)]
    [DataRow((byte)2, (byte)8, PixelFormat.Rgb24)]
    [DataRow((byte)2, (byte)16, PixelFormat.Rgb48)]
    [DataRow((byte)3, (byte)1, PixelFormat.Rgb24)]
    [DataRow((byte)3, (byte)2, PixelFormat.Rgb24)]
    [DataRow((byte)3, (byte)4, PixelFormat.Rgb24)]
    [DataRow((byte)3, (byte)8, PixelFormat.Rgb24)]
    [DataRow((byte)4, (byte)8, PixelFormat.GrayAlpha16)]
    [DataRow((byte)4, (byte)16, PixelFormat.Rgba64)]
    [DataRow((byte)6, (byte)8, PixelFormat.Rgba32)]
    [DataRow((byte)6, (byte)16, PixelFormat.Rgba64)]
    [Requirement("FR-IMG-192")]
    [Requirement("FR-IMG-225")]
    public void EveryColourTypeAndDepth_DecodesToTheNearestFormat(byte colorType, byte depth, PixelFormat expected)
    {
        PngTestImage source = ImageOf(colorType, depth);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(source.Encode(), sink);

        Assert.AreEqual(expected, image.PixelFormat);
        source.AssertPixels(image);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [DataRow((byte)0, (byte)1)]
    [DataRow((byte)0, (byte)2)]
    [DataRow((byte)0, (byte)4)]
    [DataRow((byte)0, (byte)8)]
    [DataRow((byte)0, (byte)16)]
    [DataRow((byte)2, (byte)8)]
    [DataRow((byte)2, (byte)16)]
    [DataRow((byte)3, (byte)1)]
    [DataRow((byte)3, (byte)2)]
    [DataRow((byte)3, (byte)4)]
    [DataRow((byte)3, (byte)8)]
    [DataRow((byte)4, (byte)8)]
    [DataRow((byte)4, (byte)16)]
    [DataRow((byte)6, (byte)8)]
    [DataRow((byte)6, (byte)16)]
    [Requirement("FR-IMG-215")]
    public void Interlaced_GivesTheSamePixelsAsPlain(byte colorType, byte depth)
    {
        foreach ((int width, int height) in new[] { (13, 11), (1, 1), (2, 3), (5, 1), (1, 9), (8, 8), (33, 17) })
        {
            PngTestImage source = ImageOf(colorType, depth, width, height);

            using RasterImage plain = Decode(source.Encode());
            using RasterImage interlaced = Decode(source.Encode(interlaced: true));

            source.AssertPixels(interlaced);
            Assert.AreEqual(plain.PixelFormat, interlaced.PixelFormat);
            CollectionAssert.AreEqual(Pixels(plain), Pixels(interlaced), $"{width} x {height}");
        }
    }

    [TestMethod]
    [DataRow((byte)0)]
    [DataRow((byte)1)]
    [DataRow((byte)2)]
    [DataRow((byte)3)]
    [DataRow((byte)4)]
    [Requirement("FR-IMG-214")]
    public void EachFilterType_IsReversed(byte filter)
    {
        // Filter units 1 (sub-byte and gray 8), 2 (gray and alpha 8), 3 (RGB 8), 4 (RGBA 8), 6 (RGB 16) and 8 (RGBA 16).
        foreach ((byte colorType, byte depth) in new[] { ((byte)0, (byte)2), ((byte)0, (byte)8), ((byte)4, (byte)8), ((byte)2, (byte)8), ((byte)6, (byte)8), ((byte)2, (byte)16), ((byte)6, (byte)16) })
        {
            PngTestImage source = ImageOf(colorType, depth, 37, 9);

            using RasterImage image = Decode(source.Encode(filter: (_, _) => filter));
            using RasterImage interlaced = Decode(source.Encode(interlaced: true, filter: (_, _) => filter));

            source.AssertPixels(image);
            source.AssertPixels(interlaced);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-213")]
    public void ImageData_SplitOverManyChunks_IsConcatenated()
    {
        PngTestImage source = ImageOf(6, 8, 40, 30);

        using RasterImage image = Decode(source.Encode(idatChunkBytes: 7));

        source.AssertPixels(image);
    }

    [TestMethod]
    public void WideImage_UsesTheVectorPathOfUpAndMatchesTheSamples()
    {
        PngTestImage source = ImageOf(6, 16, 301, 5);

        using RasterImage image = Decode(source.Encode(filter: (_, _) => 2));

        source.AssertPixels(image);
    }

    // ---- Palette and tRNS (FR-IMG-216, FR-IMG-217) ----

    [TestMethod]
    [Requirement("FR-IMG-216")]
    public void PaletteIndexBeyondThePalette_IsOpaqueBlack()
    {
        var source = PngTestImage.Indexed(4, 2, 8, 3);
        source.Samples[0][1] = 3;
        source.Samples[1][3] = 255;

        using RasterImage image = Decode(source.Encode());

        source.AssertPixels(image);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0 }, image.GetRowSpan(0).Slice(3, 3).ToArray());
    }

    [TestMethod]
    [Requirement("FR-IMG-217")]
    public void PaletteAlpha_AppliesToTheFirstEntriesAndTheRestIsOpaque()
    {
        var source = PngTestImage.Indexed(9, 4, 4, 9);
        source.Transparency = [0, 128, 255, 7];

        using RasterImage image = Decode(source.Encode());

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        source.AssertPixels(image);
    }

    [TestMethod]
    [DataRow((byte)0, (byte)1)]
    [DataRow((byte)0, (byte)4)]
    [DataRow((byte)0, (byte)8)]
    [DataRow((byte)0, (byte)16)]
    [DataRow((byte)2, (byte)8)]
    [DataRow((byte)2, (byte)16)]
    [Requirement("FR-IMG-217")]
    public void ColourKey_MakesThatColourTransparent(byte colorType, byte depth)
    {
        PngTestImage source = ImageOf(colorType, depth, 16, 6);
        int[] keyed = source.Samples[2][..source.SamplesPerPixel];
        source.Transparency = [.. keyed.SelectMany(static value => new[] { (byte)(value >> 8), (byte)value })];

        using RasterImage image = Decode(source.Encode());

        PixelFormat expected = (colorType, depth) switch
        {
            (0, 16) or (2, 16) => PixelFormat.Rgba64,
            (0, _) => PixelFormat.GrayAlpha16,
            _ => PixelFormat.Rgba32,
        };
        Assert.AreEqual(expected, image.PixelFormat);
        source.AssertPixels(image);
        Assert.AreEqual(0, image.GetRowSpan(2)[image.PixelFormat.GetBytesPerPixel() - 1], "The keyed pixel is transparent.");
    }

    // ---- 16-bit scaling and the preferred format (FR-IMG-225, FR-IMG-192) ----

    [TestMethod]
    [Requirement("FR-IMG-225")]
    public void SixteenBitSamples_ReduceTo8BitsByRounding_WhenAn8BitFormatIsAskedFor()
    {
        PngTestImage source = ImageOf(6, 16, 4, 1);
        int[] values = [0x0000, 0x007F, 0x0080, 0x0101, 0x7F7F, 0x8080, 0x80FF, 0xFEFF, 0xFF7F, 0xFF80, 0xFFFF, 0x1234, 0xABCD, 0x00FF, 0xFF00, 0x7FFF];
        values.CopyTo(source.Samples[0], 0);

        using RasterImage image = Decode(source.Encode(), preferred: PixelFormat.Rgba32);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        byte[] expected = [.. values.Select(static value => (byte)Math.Round(value * 255.0 / 65535.0, MidpointRounding.AwayFromZero))];
        CollectionAssert.AreEqual(expected, image.GetRowSpan(0).ToArray());
    }

    [TestMethod]
    [DataRow(PixelFormat.Gray8)]
    [DataRow(PixelFormat.Gray16)]
    [DataRow(PixelFormat.GrayAlpha16)]
    [DataRow(PixelFormat.Rgb24)]
    [DataRow(PixelFormat.Rgb48)]
    [DataRow(PixelFormat.Rgba32)]
    [DataRow(PixelFormat.Rgba64)]
    [DataRow(PixelFormat.Rgba32Premultiplied)]
    [DataRow(PixelFormat.Bgra32Premultiplied)]
    [Requirement("FR-IMG-192")]
    public void PreferredFormat_IsProducedFromEveryColourType(PixelFormat preferred)
    {
        foreach ((byte colorType, byte depth) in new[] { ((byte)0, (byte)2), ((byte)0, (byte)16), ((byte)2, (byte)8), ((byte)3, (byte)4), ((byte)4, (byte)16), ((byte)6, (byte)8), ((byte)6, (byte)16) })
        {
            PngTestImage source = ImageOf(colorType, depth, 11, 5);
            var sink = new CollectingDiagnosticsSink();

            using RasterImage image = Decode(source.Encode(interlaced: colorType == 6), sink, preferred);

            Assert.AreEqual(preferred, image.PixelFormat);
            source.AssertPixels(image);
            Assert.IsEmpty(sink.Diagnostics);
        }
    }

    [TestMethod]
    [DataRow((byte)1, PixelFormat.Indexed1)]
    [DataRow((byte)1, PixelFormat.Indexed8)]
    [DataRow((byte)2, PixelFormat.Indexed2)]
    [DataRow((byte)2, PixelFormat.Indexed4)]
    [DataRow((byte)4, PixelFormat.Indexed4)]
    [DataRow((byte)8, PixelFormat.Indexed8)]
    [Requirement("FR-IMG-192")]
    public void IndexedFormat_ReceivesThePaletteIndices(byte depth, PixelFormat preferred)
    {
        var source = PngTestImage.Indexed(13, 9, depth, 1 << depth);

        using RasterImage plain = Decode(source.Encode(), preferred: preferred);
        using RasterImage interlaced = Decode(source.Encode(interlaced: true), preferred: preferred);

        int bits = preferred.GetBitsPerPixel();
        foreach (RasterImage image in new[] { plain, interlaced })
        {
            Assert.AreEqual(preferred, image.PixelFormat);
            for (int y = 0; y < source.Height; y++)
            {
                ReadOnlySpan<byte> row = image.GetRowSpan(y);
                for (int x = 0; x < source.Width; x++)
                {
                    int bit = x * bits;
                    int index = (row[bit / 8] >> (8 - bits - (bit % 8))) & ((1 << bits) - 1);
                    Assert.AreEqual(source.Samples[y][x], index, $"({x}, {y})");
                }
            }
        }
    }

    [TestMethod]
    [DataRow((byte)3, (byte)8, PixelFormat.Indexed4, PixelFormat.Rgb24)]
    [DataRow((byte)2, (byte)8, PixelFormat.Indexed8, PixelFormat.Rgb24)]
    [DataRow((byte)6, (byte)8, PixelFormat.Cmyk32, PixelFormat.Rgba32)]
    [Requirement("FR-IMG-192")]
    public void PreferredFormatTheImageCannotGive_FallsBackToTheNearestWithPS1404(byte colorType, byte depth, PixelFormat preferred, PixelFormat expected)
    {
        PngTestImage source = ImageOf(colorType, depth, 7, 3);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(source.Encode(), sink, preferred);

        Assert.AreEqual(expected, image.PixelFormat);
        source.AssertPixels(image);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- Reduction under the Clamp limit action ----

    [TestMethod]
    [Requirement("FR-IMG-700")]
    public void ImageAboveTheDimensionLimit_IsSubsampled_PlainAndInterlacedAlike()
    {
        PngTestImage source = ImageOf(2, 8, 37, 21);
        var limits = new ImageLimits { MaxDimension = 10 };

        using RasterImage plain = Decode(source.Encode(), limits: limits);
        using RasterImage interlaced = Decode(source.Encode(interlaced: true), limits: limits);

        // 37 x 21 halved twice gives 10 x 6: pixel (x, y) of the result is pixel (4x, 4y) of the source.
        foreach (RasterImage image in new[] { plain, interlaced })
        {
            Assert.AreEqual(10, image.Width);
            Assert.AreEqual(6, image.Height);
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    CollectionAssert.AreEqual(source.Expected(4 * x, 4 * y, PixelFormat.Rgb24), image.GetRowSpan(y).Slice(x * 3, 3).ToArray(), $"({x}, {y})");
                }
            }
        }
    }

    // ---- Damage (FR-IMG-193, FR-IMG-213, FR-IMG-214) ----

    [TestMethod]
    [Requirement("FR-IMG-193")]
    [Requirement("FR-IMG-213")]
    public void TruncatedImageData_KeepsTheRowsDecodedAndFillsTheRestTransparent()
    {
        var source = new PngTestImage(16, 64, 6, 8);
        foreach (int[] row in source.Samples)
        {
            for (int index = 3; index < row.Length; index += 4)
            {
                row[index] = 255;
            }
        }

        // The samples are noise and barely compress, so cutting the file in the middle of the IDAT data cuts the image near the middle.
        byte[] full = source.Encode(filter: (_, _) => 0);
        byte[] cut = full[..(full.Length / 2)];
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(cut, sink);

        Assert.AreEqual(16, image.Width);
        Assert.AreEqual(64, image.Height);
        CollectionAssert.Contains(Codes(sink), "PS1402");
        int complete = 0;
        while (complete < 64 && image.GetRowSpan(complete)[3] == 255)
        {
            complete++;
        }

        Assert.IsGreaterThan(0, complete);
        Assert.IsLessThan(64, complete);
        for (int y = 0; y < 64; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                byte[] expected = y < complete ? source.Expected(x, y, PixelFormat.Rgba32) : [0, 0, 0, 0];
                CollectionAssert.AreEqual(expected, image.GetRowSpan(y).Slice(x * 4, 4).ToArray(), $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void TruncatedInterlacedImage_KeepsTheRowsThatEveryPassDelivered()
    {
        var source = new PngTestImage(16, 32, 0, 8);
        foreach (int[] row in source.Samples)
        {
            for (int index = 0; index < row.Length; index++)
            {
                row[index] = 1 + (row[index] % 255);
            }
        }

        // Cut the scanlines inside pass 7, which holds the odd rows: rows 0 to 2r are complete when r rows of pass 7 arrived.
        byte[] scanlines = source.Scanlines(interlaced: true, filter: (_, _) => 0);
        int pass7Start = scanlines.Length - (16 * 17);
        byte[] partial = scanlines[..(pass7Start + (5 * 17) + 3)];
        byte[] file = PngBytes.File(
            PngBytes.Ihdr(16, 32, 8, 0, interlace: 1),
            PngBytes.Chunk("IDAT", PngTestImage.Compress(partial)),
            PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        CollectionAssert.Contains(Codes(sink), "PS1402");
        for (int y = 0; y < 32; y++)
        {
            for (int x = 0; x < 16; x++)
            {
                byte expected = y < 11 ? source.Expected(x, y, PixelFormat.Gray8)[0] : (byte)0;
                Assert.AreEqual(expected, image.GetRowSpan(y)[x], $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-214")]
    public void UndefinedFilterType_EndsTheDecodeAtThatScanline()
    {
        var source = new PngTestImage(8, 10, 0, 8);
        foreach (int[] row in source.Samples)
        {
            for (int index = 0; index < row.Length; index++)
            {
                row[index] = 1 + (row[index] % 255);
            }
        }

        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(source.Encode(filter: (_, row) => row == 6 ? (byte)5 : (byte)1), sink);

        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
        for (int y = 0; y < 10; y++)
        {
            for (int x = 0; x < 8; x++)
            {
                Assert.AreEqual(y < 6 ? source.Expected(x, y, PixelFormat.Gray8)[0] : (byte)0, image.GetRowSpan(y)[x], $"({x}, {y})");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void CorruptZlibStream_KeepsWhatWasInflated()
    {
        var source = new PngTestImage(8, 8, 0, 8);
        byte[] compressed = PngTestImage.Compress(source.Scanlines());
        byte[] broken = [.. compressed[..2], 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF];
        byte[] file = PngBytes.File(PngBytes.Ihdr(8, 8, 8, 0), PngBytes.Chunk("IDAT", broken), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Decode(file, sink));

        Assert.AreEqual(ImageFormat.Png, exception.Format);
        CollectionAssert.Contains(Codes(sink), "PS1402");
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void DataEndingBeforeTheFirstRow_Throws()
    {
        var source = new PngTestImage(64, 4, 2, 8);
        byte[] partial = source.Scanlines(filter: (_, _) => 0)[..100];
        byte[] file = PngBytes.File(PngBytes.Ihdr(64, 4, 8, 2), PngBytes.Chunk("IDAT", PngTestImage.Compress(partial)), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<ImageDecodeException>(() => Decode(file, sink));

        CollectionAssert.Contains(Codes(sink), "PS1402");
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void FileWithoutImageData_Throws()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Iend());

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Decode(file));

        Assert.AreEqual(ImageFormat.Png, exception.Format);
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void FileEndingAfterTheImageDataWithoutIend_DecodesEveryRowAndReportsPS1402()
    {
        PngTestImage source = ImageOf(2, 8, 9, 7);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(source.Encode(withEnd: false), sink);

        source.AssertPixels(image);
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-212")]
    public void ImageDataWithABadCrc_IsUsedWithPS1403()
    {
        PngTestImage source = ImageOf(0, 8, 6, 6);
        byte[] compressed = PngTestImage.Compress(source.Scanlines());
        byte[] file = PngBytes.File(PngBytes.Ihdr(6, 6, 8, 0), PngBytes.Chunk("IDAT", compressed, badCrc: true), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        source.AssertPixels(image);
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    // ---- Decompression bombs (FR-IMG-701) ----

    [TestMethod]
    [Requirement("FR-IMG-701")]
    public void CompressedBomb_IsInflatedOnlyUpToTheSizeThatIhdrImplies()
    {
        // 128 MiB of zeros compress to well under 1 MiB, a ratio far above anything an image needs. The decoder asks the inflater for
        // the 2 bytes that a 1 x 1 gray image implies and stops there: the image is right, nothing beyond is produced or reported, and
        // no buffer of the claimed size is ever allocated.
        byte[] compressed;
        using (var output = new MemoryStream())
        {
            using (var zlib = new System.IO.Compression.ZLibStream(output, System.IO.Compression.CompressionLevel.Optimal, leaveOpen: true))
            {
                byte[] zeros = new byte[1 << 20];
                for (int index = 0; index < 128; index++)
                {
                    zlib.Write(zeros);
                }
            }

            compressed = output.ToArray();
        }

        byte[] file = PngBytes.File(PngBytes.Ihdr(1, 1, 8, 0), PngBytes.Chunk("IDAT", compressed), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        Assert.IsLessThan(1 << 20, compressed.Length);
        Assert.AreEqual(1, image.Width);
        Assert.AreEqual(1, image.Height);
        Assert.AreEqual(0, image.GetRowSpan(0)[0]);
        Assert.IsEmpty(sink.Diagnostics);
    }

    [TestMethod]
    [Requirement("FR-IMG-700")]
    public void HugeHeaderWithTinyData_IsRefusedBeforeAllocatingUnderStrictLimits()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(100_000, 100_000, 16, 6), PngBytes.Chunk("IDAT", PngTestImage.Compress([0])), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        Assert.ThrowsExactly<ResourceLimitExceededException>(() => Decode(file, sink, limits: new ImageLimits { Action = LimitAction.Fail }));

        CollectionAssert.Contains(Codes(sink), "PS1416");
    }

    // ---- Streams and cancellation (FR-IMG-191) ----

    [TestMethod]
    [Requirement("FR-IMG-191")]
    public void Stream_GivesTheSamePixelsAsTheSpan()
    {
        PngTestImage source = ImageOf(3, 2, 70, 40);
        byte[] file = source.Encode(interlaced: true, idatChunkBytes: 100);
        using var stream = new NonSeekableStream(file);

        using var image = RasterImage.Decode(stream);

        source.AssertPixels(image);
    }

    [TestMethod]
    [Requirement("FR-IMG-191")]
    public void CancelledToken_StopsTheDecode()
    {
        PngTestImage source = ImageOf(6, 8, 50, 300);
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => RasterImage.Decode(source.Encode(), null, cancel.Token));
    }

    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            // Short reads, to exercise the buffering of the decoder.
            return _inner.Read(buffer, offset, Math.Min(count, 37));
        }

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin)
        {
            throw new NotSupportedException();
        }

        public override void SetLength(long value)
        {
            throw new NotSupportedException();
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
