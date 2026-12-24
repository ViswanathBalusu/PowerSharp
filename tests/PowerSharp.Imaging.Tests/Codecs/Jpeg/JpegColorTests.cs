// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the pixels that the JPEG decoder produces (T14.03.04, FR-IMG-252, FR-IMG-255..257, FR-IMG-192): upsampling for 4:4:4, 4:2:2,
/// 4:2:0, 4:1:1, 3 × 1 and mixed sampling, the choice of the colour transform from Adobe APP14, JFIF, component identifiers and component
/// count, YCbCr, RGB, CMYK and YCCK against golden pixels, the pixel formats, the metadata of the image and damaged data.
/// </summary>
/// <remarks>
/// The images are built with <see cref="TestBaselineEncoder"/> from components that are constant in every 8 × 8 block and a quantization
/// table whose DC entry is 8, so that every sample of the decoded planes is known exactly (a block of the value v has the DC coefficient
/// v − 128 and no other coefficient); the expected pixels then come from <see cref="JpegColorReference"/> and from golden values that were
/// computed by hand from spec 14 sections 6.4.6 and 6.4.7.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-255")]
public sealed class JpegColorTests
{
    // Three components, eight blocks of each: (Y, Cb, Cr) and the expected (R, G, B) of section 6.4.6.
    private static readonly int[] s_luma = [100, 0, 255, 76, 150, 128, 50, 255];
    private static readonly int[] s_blue = [90, 128, 255, 85, 44, 128, 220, 0];
    private static readonly int[] s_red = [200, 128, 255, 255, 21, 128, 40, 0];
    private static readonly (int R, int G, int B)[] s_ycbcrGolden = [(201, 62, 33), (0, 0, 0), (255, 121, 255), (254, 0, 0), (0, 255, 1), (128, 128, 128), (0, 81, 213), (76, 255, 28)];

    private static readonly string[] s_ps1402 = ["PS1402"];
    private static readonly string[] s_ps1404 = ["PS1404"];
    private static readonly string[] s_ps1407 = ["PS1407"];

    private static Func<int, int, int> Blocks(int seed)
    {
        return (x, y) => 2 + ((((x / 8) * 97) + ((y / 8) * 61) + (seed * 131) + 17) % 251);
    }

    private static Func<int, int, int> Row(int[] values)
    {
        return (x, _) => values[(x / 8) % values.Length];
    }

    private static TestComponent Component(byte id, int horizontal, int vertical, Func<int, int, int> sample)
    {
        return new TestComponent(id, horizontal, vertical, 0, 0, 0, sample);
    }

    private static byte[] Build(int width, int height, byte[][] segments, params TestComponent[] components)
    {
        ushort[] quantization = TestBaselineEncoder.DefaultTable();
        quantization[0] = 8;
        var encoder = new TestBaselineEncoder
        {
            Width = width,
            Height = height,
            Components = components,
            QuantizationTables = [quantization, null, null, null],
        };
        byte[] encoded = encoder.Encode().Bytes;
        return JpegBytes.Concat(JpegBytes.Soi, JpegBytes.Concat(segments), encoded[2..]);
    }

    private static byte[] BuildRow(byte[][] segments, byte[] ids, params int[][] channels)
    {
        TestComponent[] components = [.. channels.Select((values, i) => Component(ids[i], 1, 1, Row(values)))];
        return Build(8 * channels[0].Length, 8, segments, components);
    }

    private static RasterImage Decode(byte[] file, CollectingDiagnosticsSink sink, PixelFormat? preferred = null, ColorConversion color = ColorConversion.ToSrgb)
    {
        return RasterImage.Decode(file, new DecodeOptions { Diagnostics = sink, PreferredFormat = preferred, Color = color });
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    private static byte[] Pixel(RasterImage image, int x, int y)
    {
        int step = image.PixelFormat.GetBytesPerPixel();
        return image.GetRowSpan(y).Slice(x * step, step).ToArray();
    }

    private static (int R, int G, int B) Rgb(RasterImage image, int x, int y)
    {
        byte[] pixel = Pixel(image, x, y);
        return (pixel[0], pixel[1], pixel[2]);
    }

    // The pixel of the first row at the middle of block `block` of an image built by BuildRow.
    private static (int R, int G, int B) AtBlock(RasterImage image, int block)
    {
        return Rgb(image, (8 * block) + 3, 4);
    }

    private static void AssertBlocks(RasterImage image, (int R, int G, int B)[] expected, string context)
    {
        Assert.AreEqual(8 * expected.Length, image.Width);
        for (int block = 0; block < expected.Length; block++)
        {
            Assert.AreEqual(expected[block], AtBlock(image, block), $"{context}, block {block}");
            Assert.AreEqual(expected[block], Rgb(image, 8 * block, 0), $"{context}, block {block} first pixel");
            Assert.AreEqual(expected[block], Rgb(image, (8 * block) + 7, 7), $"{context}, block {block} last pixel");
        }
    }

    // ---- Upsampling and the YCbCr conversion over the sampling schemes ----

    [TestMethod]
    [Requirement("FR-IMG-252")]
    [DataRow("1x1,1x1,1x1", 24, 16)]
    [DataRow("1x1,1x1,1x1", 33, 9)]
    [DataRow("2x1,1x1,1x1", 40, 16)]
    [DataRow("2x1,1x1,1x1", 37, 11)]
    [DataRow("2x2,1x1,1x1", 40, 24)]
    [DataRow("2x2,1x1,1x1", 47, 39)]
    [DataRow("2x2,1x1,1x1", 1, 1)]
    [DataRow("1x2,1x1,1x1", 21, 40)]
    [DataRow("4x1,1x1,1x1", 70, 10)]
    [DataRow("4x1,1x1,1x1", 5, 8)]
    [DataRow("3x1,1x1,1x1", 50, 9)]
    [DataRow("3x1,2x1,1x1", 61, 17)]
    [DataRow("4x1,2x1,1x1", 77, 13)]
    [DataRow("4x2,1x1,1x1", 70, 33)]
    [DataRow("1x4,1x1,1x1", 17, 70)]
    [DataRow("2x2,2x1,1x2", 45, 38)]
    [DataRow("2x1,1x1,2x1", 39, 17)]
    [DataRow("1x1,2x2,1x1", 41, 35)]
    public void Decode_YCbCr_UpsamplesEveryComponentToTheImage(string sampling, int width, int height)
    {
        (int H, int V)[] factors = [.. sampling.Split(',').Select(static s => (int.Parse(s[..1], CultureInfo.InvariantCulture), int.Parse(s[2..], CultureInfo.InvariantCulture)))];
        int hmax = factors.Max(static f => f.H);
        int vmax = factors.Max(static f => f.V);
        Func<int, int, int>[] samples = [Blocks(0), Blocks(1), Blocks(2)];
        byte[] file = Build(
            width,
            height,
            [JpegBytes.Jfif(1, 96, 96)],
            [.. factors.Select((f, i) => Component((byte)(i + 1), f.H, f.V, samples[i]))]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
        Assert.AreEqual(width, image.Width);
        Assert.AreEqual(height, image.Height);
        Assert.IsEmpty(Codes(sink));
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int[] c = new int[3];
                for (int i = 0; i < 3; i++)
                {
                    int componentWidth = ((width * factors[i].H) + hmax - 1) / hmax;
                    int componentHeight = ((height * factors[i].V) + vmax - 1) / vmax;
                    c[i] = JpegColorReference.Sample(samples[i], componentWidth, componentHeight, factors[i].H, factors[i].V, hmax, vmax, x, y);
                }

                Assert.AreEqual(JpegColorReference.YCbCr(c[0], c[1], c[2]), Rgb(image, x, y), $"{sampling} {width}x{height}, pixel ({x}, {y})");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-256")]
    public void Decode_YCbCr_MatchesTheGoldenPixels()
    {
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96)], [1, 2, 3], s_luma, s_blue, s_red);

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        AssertBlocks(image, s_ycbcrGolden, "YCbCr golden");
    }

    // ---- The choice of the colour transform ----

    private static byte[][] Segments(string key)
    {
        return key switch
        {
            "none" => [],
            "jfif" => [JpegBytes.Jfif(1, 96, 96)],
            "adobe0" => [JpegBytes.Adobe(0)],
            "adobe1" => [JpegBytes.Adobe(1)],
            "jfif+adobe0" => [JpegBytes.Jfif(1, 96, 96), JpegBytes.Adobe(0)],
            "adobe1+jfif" => [JpegBytes.Adobe(1), JpegBytes.Jfif(1, 96, 96)],
            _ => throw new ArgumentException("Unknown segments.", nameof(key)),
        };
    }

    [TestMethod]
    [Requirement("FR-IMG-255")]
    [DataRow("none", 1, 2, 3, false)]
    [DataRow("none", 82, 71, 66, true)]
    [DataRow("none", 82, 71, 67, false)]
    [DataRow("none", 114, 103, 98, false)]
    [DataRow("jfif", 1, 2, 3, false)]
    [DataRow("jfif", 82, 71, 66, false)]
    [DataRow("adobe0", 1, 2, 3, true)]
    [DataRow("adobe0", 82, 71, 66, true)]
    [DataRow("adobe1", 1, 2, 3, false)]
    [DataRow("adobe1", 82, 71, 66, false)]
    [DataRow("jfif+adobe0", 1, 2, 3, true)]
    [DataRow("adobe1+jfif", 1, 2, 3, false)]
    public void Decode_ThreeComponents_ChoosesTheTransformFromAdobeJfifIdsOrDefault(string key, int id0, int id1, int id2, bool isRgb)
    {
        byte[] file = BuildRow(Segments(key), [(byte)id0, (byte)id1, (byte)id2], s_luma, s_blue, s_red);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        (int R, int G, int B)[] expected = isRgb
            ? [.. Enumerable.Range(0, 8).Select(static i => (s_luma[i], s_blue[i], s_red[i]))]
            : s_ycbcrGolden;
        AssertBlocks(image, expected, key);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-255")]
    public void Decode_ThreeComponentsWithAnAdobeTransformOfTwo_AreYCbCrAndReportPS1404()
    {
        byte[] file = BuildRow([JpegBytes.Adobe(2)], [1, 2, 3], s_luma, s_blue, s_red);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        AssertBlocks(image, s_ycbcrGolden, "Adobe 2 on three components");
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- RGB with subsampled components ----

    [TestMethod]
    [Requirement("FR-IMG-252")]
    public void Decode_RgbById_IsNotConvertedAndStillUpsampled()
    {
        Func<int, int, int>[] samples = [Blocks(5), Blocks(6), Blocks(7)];
        byte[] file = Build(
            45,
            20,
            [],
            Component((byte)'R', 2, 2, samples[0]),
            Component((byte)'G', 1, 1, samples[1]),
            Component((byte)'B', 1, 2, samples[2]));

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        for (int y = 0; y < 20; y++)
        {
            for (int x = 0; x < 45; x++)
            {
                int green = JpegColorReference.Sample(samples[1], 23, 10, 1, 1, 2, 2, x, y);
                int blue = JpegColorReference.Sample(samples[2], 23, 20, 1, 2, 2, 2, x, y);
                Assert.AreEqual((samples[0](x, y), green, blue), Rgb(image, x, y), $"pixel ({x}, {y})");
            }
        }
    }

    // ---- CMYK and YCCK ----

    private static readonly int[] s_cyan = [200, 255, 10, 0, 123, 7, 255, 90];
    private static readonly int[] s_magenta = [100, 255, 20, 0, 45, 250, 255, 180];
    private static readonly int[] s_yellow = [50, 255, 30, 0, 222, 1, 255, 33];
    private static readonly int[] s_key = [255, 128, 40, 0, 99, 254, 255, 177];

    [TestMethod]
    [Requirement("FR-IMG-257")]
    public void Decode_CmykWithAdobe_UsesTheInvertedValues()
    {
        byte[] file = BuildRow([JpegBytes.Adobe(0)], [1, 2, 3, 4], s_cyan, s_magenta, s_yellow, s_key);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        // The first three blocks are golden values of section 6.4.7: R = C K / 255 rounded.
        Assert.AreEqual((200, 100, 50), AtBlock(image, 0));
        Assert.AreEqual((128, 128, 128), AtBlock(image, 1));
        Assert.AreEqual((2, 3, 5), AtBlock(image, 2));
        Assert.AreEqual((0, 0, 0), AtBlock(image, 3));
        AssertBlocks(
            image,
            [.. Enumerable.Range(0, 8).Select(static i => JpegColorReference.AdobeCmyk(s_cyan[i], s_magenta[i], s_yellow[i], s_key[i]))],
            "Adobe CMYK");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-257")]
    [Requirement("FR-IMG-615")]
    [DataRow(true)]
    [DataRow(false)]
    public void Decode_CmykWithItsProfile_ConvertsTheInksThroughTheTable(bool adobe)
    {
        byte[] profile = Color.IccTestLut.Printer("CMYK", 4, 5, wide: false);
        byte[] icc = JpegBytes.IccSegment(1, 1, profile);
        byte[] file = BuildRow(adobe ? [JpegBytes.Adobe(0), icc] : [icc], [1, 2, 3, 4], s_cyan, s_magenta, s_yellow, s_key);
        var transform = IccTransform.ToSrgb(IccProfile.Parse(profile));
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        Assert.IsEmpty(Codes(sink));
        Assert.AreEqual(PixelFormat.Rgb24, image.PixelFormat);
        for (int i = 0; i < 8; i++)
        {
            int[] stored = [s_cyan[i], s_magenta[i], s_yellow[i], s_key[i]];
            Primitives.Colors.ColorF color = transform.ConvertColor([.. stored.Select(value => (adobe ? 255 - value : value) / 255f)]);
            (int r, int g, int b) = AtBlock(image, i);
            Assert.AreEqual(color.R * 255, r, 1.5, $"block {i}");
            Assert.AreEqual(color.G * 255, g, 1.5, $"block {i}");
            Assert.AreEqual(color.B * 255, b, 1.5, $"block {i}");
        }

        // The inks themselves stay available, and without colour conversion the naive formula applies.
        using var naive = RasterImage.Decode(file, new DecodeOptions { Color = ColorConversion.None });
        Assert.AreEqual(
            adobe ? JpegColorReference.AdobeCmyk(s_cyan[0], s_magenta[0], s_yellow[0], s_key[0]) : JpegColorReference.PlainCmyk(s_cyan[0], s_magenta[0], s_yellow[0], s_key[0]),
            AtBlock(naive, 0));
    }

    [TestMethod]
    [Requirement("FR-IMG-257")]
    public void Decode_CmykWithoutAdobe_UsesInkAmounts()
    {
        int[] c = [0, 255, 100, 255, 0, 17, 200, 90];
        int[] m = [0, 0, 50, 255, 255, 18, 9, 80];
        int[] y = [0, 0, 20, 255, 0, 19, 8, 70];
        int[] k = [0, 0, 30, 255, 10, 20, 7, 60];
        byte[] file = BuildRow([], [1, 2, 3, 4], c, m, y, k);

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        Assert.AreEqual((255, 255, 255), AtBlock(image, 0));
        Assert.AreEqual((0, 255, 255), AtBlock(image, 1));
        Assert.AreEqual((137, 181, 207), AtBlock(image, 2));
        Assert.AreEqual((0, 0, 0), AtBlock(image, 3));
        AssertBlocks(
            image,
            [.. Enumerable.Range(0, 8).Select(i => JpegColorReference.PlainCmyk(c[i], m[i], y[i], k[i]))],
            "plain CMYK");
    }

    [TestMethod]
    [Requirement("FR-IMG-255")]
    public void Decode_FourComponentsWithJfifButNoAdobe_AreCmyk()
    {
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96)], [1, 2, 3, 4], [100], [50], [20], [30]);

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        Assert.AreEqual((137, 181, 207), AtBlock(image, 0));
    }

    [TestMethod]
    [Requirement("FR-IMG-257")]
    public void Decode_YcckWithAdobe_ConvertsThroughInvertedCmyk()
    {
        int[] luma = [100, 150, 0, 255, 128, 77, 200, 31];
        int[] blue = [90, 44, 128, 255, 128, 190, 12, 240];
        int[] red = [200, 21, 128, 255, 128, 66, 250, 3];
        int[] key = [200, 90, 255, 255, 128, 0, 17, 254];
        byte[] file = BuildRow([JpegBytes.Adobe(2)], [1, 2, 3, 4], luma, blue, red, key);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        // Golden values of section 6.4.7: (100, 90, 200) is (201, 62, 33) in RGB, so C M Y are 54, 193, 222 and R = 54 × 200 / 255 = 42.
        Assert.AreEqual((42, 151, 174), AtBlock(image, 0));
        Assert.AreEqual((90, 0, 90), AtBlock(image, 1));
        AssertBlocks(
            image,
            [
                .. Enumerable.Range(0, 8).Select(i =>
                {
                    (int r, int g, int b) = JpegColorReference.YCbCr(luma[i], blue[i], red[i]);
                    return JpegColorReference.AdobeCmyk(255 - r, 255 - g, 255 - b, key[i]);
                }),
            ],
            "YCCK");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-257")]
    public void Decode_YcckWithSubsampledChroma_UpsamplesBeforeTheConversion()
    {
        Func<int, int, int>[] samples = [Blocks(1), Blocks(2), Blocks(3), Blocks(4)];
        byte[] file = Build(
            38,
            27,
            [JpegBytes.Adobe(2)],
            Component(1, 2, 2, samples[0]),
            Component(2, 1, 1, samples[1]),
            Component(3, 1, 1, samples[2]),
            Component(4, 2, 2, samples[3]));

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        for (int y = 0; y < 27; y++)
        {
            for (int x = 0; x < 38; x++)
            {
                int cb = JpegColorReference.Sample(samples[1], 19, 14, 1, 1, 2, 2, x, y);
                int cr = JpegColorReference.Sample(samples[2], 19, 14, 1, 1, 2, 2, x, y);
                (int r, int g, int b) = JpegColorReference.YCbCr(samples[0](x, y), cb, cr);
                Assert.AreEqual(JpegColorReference.AdobeCmyk(255 - r, 255 - g, 255 - b, samples[3](x, y)), Rgb(image, x, y), $"pixel ({x}, {y})");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-255")]
    public void Decode_FourComponentsWithAnAdobeTransformOfOne_AreYcckAndReportPS1404()
    {
        byte[] file = BuildRow([JpegBytes.Adobe(1)], [1, 2, 3, 4], [100], [90], [200], [200]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        Assert.AreEqual((42, 151, 174), AtBlock(image, 0));
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- Pixel formats ----

    [TestMethod]
    [Requirement("FR-IMG-192")]
    public void Decode_Gray_GivesGray8AndOtherFormatsOnRequest()
    {
        byte[] file = BuildRow([], [1], s_luma);

        using RasterImage gray = Decode(file, new CollectingDiagnosticsSink());
        using RasterImage rgb = Decode(file, new CollectingDiagnosticsSink(), PixelFormat.Rgb24);
        using RasterImage rgba = Decode(file, new CollectingDiagnosticsSink(), PixelFormat.Rgba32);

        Assert.AreEqual(PixelFormat.Gray8, gray.PixelFormat);
        Assert.AreEqual(PixelFormat.Rgb24, rgb.PixelFormat);
        Assert.AreEqual(PixelFormat.Rgba32, rgba.PixelFormat);
        for (int block = 0; block < 8; block++)
        {
            int x = (8 * block) + 2;
            Assert.AreEqual(s_luma[block], gray.GetRowSpan(3)[x]);
            CollectionAssert.AreEqual(new[] { (byte)s_luma[block], (byte)s_luma[block], (byte)s_luma[block] }, Pixel(rgb, x, 3));
            CollectionAssert.AreEqual(new[] { (byte)s_luma[block], (byte)s_luma[block], (byte)s_luma[block], (byte)255 }, Pixel(rgba, x, 3));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-192")]
    public void Decode_PreferredRgba32_IsOpaque()
    {
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96)], [1, 2, 3], s_luma, s_blue, s_red);

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink(), PixelFormat.Rgba32);

        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        for (int block = 0; block < 8; block++)
        {
            (int r, int g, int b) = s_ycbcrGolden[block];
            CollectionAssert.AreEqual(new[] { (byte)r, (byte)g, (byte)b, (byte)255 }, Pixel(image, (8 * block) + 1, 6));
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-192")]
    [DataRow(3, PixelFormat.Gray8)]
    [DataRow(3, PixelFormat.Cmyk32)]
    [DataRow(1, PixelFormat.Cmyk32)]
    [DataRow(4, PixelFormat.Gray8)]
    [DataRow(3, PixelFormat.Rgba64)]
    [DataRow(1, PixelFormat.Indexed8)]
    public void Decode_PreferredFormatThatTheFrameCannotGive_IsReportedOnceAndTheNearestIsUsed(int components, PixelFormat preferred)
    {
        int[][] channels = [[100], [90], [200], [60]];
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96)], [1, 2, 3, 4], [.. channels.Take(components)]);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink, preferred);

        Assert.AreEqual(components == 1 ? PixelFormat.Gray8 : PixelFormat.Rgb24, image.PixelFormat);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    [Requirement("FR-IMG-257")]
    public void Decode_PreferredCmyk32_GivesInkAmounts()
    {
        using RasterImage adobe = Decode(BuildRow([JpegBytes.Adobe(0)], [1, 2, 3, 4], s_cyan, s_magenta, s_yellow, s_key), new CollectingDiagnosticsSink(), PixelFormat.Cmyk32);
        using RasterImage plain = Decode(BuildRow([], [1, 2, 3, 4], s_cyan, s_magenta, s_yellow, s_key), new CollectingDiagnosticsSink(), PixelFormat.Cmyk32);
        using RasterImage ycck = Decode(BuildRow([JpegBytes.Adobe(2)], [1, 2, 3, 4], [100], [90], [200], [200]), new CollectingDiagnosticsSink(), PixelFormat.Cmyk32);

        Assert.AreEqual(PixelFormat.Cmyk32, adobe.PixelFormat);
        for (int block = 0; block < 8; block++)
        {
            int x = (8 * block) + 5;
            CollectionAssert.AreEqual(
                new[] { (byte)(255 - s_cyan[block]), (byte)(255 - s_magenta[block]), (byte)(255 - s_yellow[block]), (byte)(255 - s_key[block]) },
                Pixel(adobe, x, 2));
            CollectionAssert.AreEqual(new[] { (byte)s_cyan[block], (byte)s_magenta[block], (byte)s_yellow[block], (byte)s_key[block] }, Pixel(plain, x, 2));
        }

        // R' G' B' of (100, 90, 200) are (201, 62, 33): the ink amounts of YCCK, and 255 - K.
        CollectionAssert.AreEqual(new byte[] { 201, 62, 33, 55 }, Pixel(ycck, 3, 3));
    }

    [TestMethod]
    [Requirement("FR-IMG-192")]
    public void Decode_PreferredRgbaOnCmyk_IsOpaqueRgb()
    {
        using RasterImage image = Decode(BuildRow([JpegBytes.Adobe(0)], [1, 2, 3, 4], [200], [100], [50], [255]), new CollectingDiagnosticsSink(), PixelFormat.Rgba32);

        CollectionAssert.AreEqual(new byte[] { 200, 100, 50, 255 }, Pixel(image, 4, 4));
    }

    // ---- Metadata ----

    private static byte[] RgbProfile(string space)
    {
        byte[] profile = new byte[200];
        System.Text.Encoding.ASCII.GetBytes(space).CopyTo(profile, 16);
        profile[0] = 0;
        profile[3] = 200;
        profile[8] = 4;
        "acsp"u8.CopyTo(profile.AsSpan(36));
        return profile;
    }

    [TestMethod]
    [Requirement("FR-IMG-262")]
    public void Decode_SetsTheResolutionTheCommentsAndTheOrientation()
    {
        byte[][] segments =
        [
            JpegBytes.Jfif(1, 300, 150),
            JpegBytes.ExifSegment(JpegBytes.Tiff(false, 6, null, null, null)),
            JpegBytes.Com("first"),
            JpegBytes.Com("second"),
        ];
        byte[] file = BuildRow(segments, [1, 2, 3], s_luma, s_blue, s_red);

        using RasterImage image = Decode(file, new CollectingDiagnosticsSink());

        Assert.AreEqual(300.0, image.DpiX);
        Assert.AreEqual(150.0, image.DpiY);
        Assert.AreEqual(ExifOrientation.Rotate90, image.Metadata.Orientation);
        Assert.AreEqual("first|second", string.Join('|', image.Metadata.TextEntries.Select(static e => e.Text)));
        Assert.IsTrue(image.Profile is null);
    }

    [TestMethod]
    [Requirement("FR-IMG-617")]
    public void Decode_KeepProfile_AttachesAProfileOfTheColourSpaceOfThePixels()
    {
        byte[] profile = RgbProfile("RGB ");
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96), JpegBytes.IccSegment(1, 1, profile)], [1, 2, 3], s_luma, s_blue, s_red);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink, color: ColorConversion.KeepProfile);

        CollectionAssert.AreEqual(profile, image.Profile!.Data.ToArray());
        CollectionAssert.AreEqual(profile, image.Metadata.IccProfile.ToArray());
        Assert.IsEmpty(Codes(sink));
        AssertBlocks(image, s_ycbcrGolden, "KeepProfile leaves the pixels as decoded");
    }

    [TestMethod]
    [Requirement("FR-IMG-616")]
    [DataRow(ColorConversion.ToSrgb, "RGB ", "PS1407")]
    [DataRow(ColorConversion.KeepProfile, "CMYK", "PS1407")]
    [DataRow(ColorConversion.KeepProfile, "GRAY", "PS1407")]
    [DataRow(ColorConversion.None, "RGB ", null)]
    public void Decode_AProfileThatIsNotAppliedOrDoesNotFit_IsIgnored(ColorConversion color, string space, string? code)
    {
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96), JpegBytes.IccSegment(1, 1, RgbProfile(space))], [1, 2, 3], s_luma, s_blue, s_red);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink, color: color);

        Assert.IsTrue(image.Profile is null);
        CollectionAssert.AreEqual(code is null ? Array.Empty<string>() : new[] { code }, Codes(sink));
        AssertBlocks(image, s_ycbcrGolden, "the pixels stay as decoded");
    }

    [TestMethod]
    [Requirement("FR-IMG-617")]
    public void Decode_KeepProfileWithACmykProfile_AttachesItOnlyToCmykPixels()
    {
        byte[] profile = RgbProfile("CMYK");
        byte[] file = BuildRow([JpegBytes.Adobe(0), JpegBytes.IccSegment(1, 1, profile)], [1, 2, 3, 4], [200], [100], [50], [255]);
        var rgbSink = new CollectingDiagnosticsSink();
        var cmykSink = new CollectingDiagnosticsSink();

        using RasterImage rgb = Decode(file, rgbSink, color: ColorConversion.KeepProfile);
        using RasterImage cmyk = Decode(file, cmykSink, PixelFormat.Cmyk32, ColorConversion.KeepProfile);

        Assert.IsTrue(rgb.Profile is null);
        CollectionAssert.AreEqual(s_ps1407, Codes(rgbSink));
        CollectionAssert.AreEqual(profile, cmyk.Profile!.Data.ToArray());
        Assert.IsEmpty(Codes(cmykSink));
    }

    // ---- Damage, registration and streams ----

    [TestMethod]
    [Requirement("FR-IMG-263")]
    public void Decode_TruncatedData_KeepsMidGrayAndReportsPS1402Once()
    {
        var encoder = new TestBaselineEncoder
        {
            Width = 48,
            Height = 48,
            Components =
            [
                Component(1, 2, 2, Blocks(0)),
                Component(2, 1, 1, Blocks(1)),
                Component(3, 1, 1, Blocks(2)),
            ],
            QuantizationTables = [TestBaselineEncoder.DefaultTable(), null, null, null],
        };
        TestEncodedImage encoded = encoder.Encode();
        byte[] file = encoded.Bytes[..encoded.McuBytes[0][6].First];
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(file, sink);

        Assert.AreEqual(48, image.Height);
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
        for (int x = 0; x < 48; x += 5)
        {
            Assert.AreEqual((128, 128, 128), Rgb(image, x, 47));
            Assert.AreEqual((128, 128, 128), Rgb(image, x, 40));
        }

        Assert.AreNotEqual((128, 128, 128), Rgb(image, 3, 3));
    }

    [TestMethod]
    [Requirement("FR-IMG-190")]
    public void Decode_IsRegisteredInTheCodecTableAndReadsStreams()
    {
        byte[] file = BuildRow([JpegBytes.Jfif(1, 96, 96)], [1, 2, 3], s_luma, s_blue, s_red);
        using var stream = new MemoryStream(file);

        using var image = RasterImage.Decode(stream);

        Assert.IsTrue(ImageCodecs.CanDecode(ImageFormat.Jpeg));
        Assert.IsTrue(ImageCodecs.CanEncode(ImageFormat.Jpeg));
        AssertBlocks(image, s_ycbcrGolden, "stream");
    }
}
