// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Runtime.InteropServices;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Resources;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Jpeg;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Jpeg;

/// <summary>
/// Tests of the arithmetic-coded and 12-bit frames (T14.22.05, FR-IMG-264): files of libjpeg-turbo against its own decodes and, for the
/// arithmetic files, against the Huffman-coded twin with the same coefficients; damaged data; and lossless frames, which are refused.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-264")]
public sealed class JpegArithmeticTests
{
    // The decoders differ in the rounding of the IDCT and of the upsampling only.
    private const int Tolerance = 3;

    private static readonly string[] s_corrupt = ["PS1402"];

    private static byte[] Inflate(string base64)
    {
        using var input = new MemoryStream(Convert.FromBase64String(base64));
        using var deflate = new DeflateStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        deflate.CopyTo(output);
        return output.ToArray();
    }

    private static byte[] Decode(byte[] file, out string[] codes, out PixelFormat format, DecodeOptions? options = null)
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create((options ?? new DecodeOptions()) with { Diagnostics = sink }, CancellationToken.None);
        using RasterImage image = new JpegDecoder().Decode(file, request);
        int stride = image.Width * image.PixelFormat.GetBytesPerPixel();
        byte[] pixels = new byte[stride * image.Height];
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y)[..stride].CopyTo(pixels.AsSpan(y * stride));
        }

        codes = [.. sink.Diagnostics.Select(static d => d.Code.Value)];
        format = image.PixelFormat;
        return pixels;
    }

    [TestMethod]
    [DataRow(JpegArithmeticFixtures.Arithmetic, DisplayName = "sequential")]
    [DataRow(JpegArithmeticFixtures.ArithmeticRestarts, DisplayName = "sequential with restarts")]
    [DataRow(JpegArithmeticFixtures.ArithmeticProgressive, DisplayName = "progressive")]
    [DataRow(JpegArithmeticFixtures.ArithmeticProgressiveRestarts, DisplayName = "progressive with restarts")]
    public void Decode_ArithmeticFrame_IsItsHuffmanTwinAndTheGolden(string file)
    {
        byte[] twin = Decode(Convert.FromBase64String(JpegArithmeticFixtures.Huffman), out _, out _);

        byte[] pixels = Decode(Convert.FromBase64String(file), out string[] codes, out PixelFormat format);

        Assert.IsEmpty(codes);
        Assert.AreEqual(PixelFormat.Rgb24, format);
        CollectionAssert.AreEqual(twin, pixels);
        byte[] golden = Inflate(JpegArithmeticFixtures.Golden);
        Assert.HasCount(golden.Length, pixels);
        for (int i = 0; i < golden.Length; i++)
        {
            Assert.IsLessThanOrEqualTo(Tolerance, Math.Abs(golden[i] - pixels[i]), $"Byte {i}");
        }
    }

    [TestMethod]
    [DataRow(JpegArithmeticFixtures.Gray12, JpegArithmeticFixtures.Gray12Golden, PixelFormat.Gray16, DisplayName = "gray")]
    [DataRow(JpegArithmeticFixtures.Color12, JpegArithmeticFixtures.Color12Golden, PixelFormat.Rgb48, DisplayName = "colour")]
    [DataRow(JpegArithmeticFixtures.Color12Progressive, JpegArithmeticFixtures.Color12Golden, PixelFormat.Rgb48, DisplayName = "progressive")]
    [DataRow(JpegArithmeticFixtures.Color12Arithmetic, JpegArithmeticFixtures.Color12Golden, PixelFormat.Rgb48, DisplayName = "arithmetic")]
    public void Decode_TwelveBitFrame_Gives16BitPixels(string file, string golden, PixelFormat expected)
    {
        byte[] pixels = Decode(Convert.FromBase64String(file), out string[] codes, out PixelFormat format);

        Assert.IsEmpty(codes);
        Assert.AreEqual(expected, format);
        byte[] samples = Inflate(golden);
        Assert.HasCount(samples.Length, pixels);
        ReadOnlySpan<ushort> values = MemoryMarshal.Cast<byte, ushort>(pixels);
        for (int i = 0; i < values.Length; i++)
        {
            int sample = BinaryPrimitives.ReadUInt16BigEndian(samples.AsSpan(i * 2));
            Assert.AreEqual(sample * 65535.0 / 4095.0, values[i], (Tolerance * 16) + 1, $"Sample {i}");
        }
    }

    [TestMethod]
    public void Decode_TwelveBitFrameWithAnEightBitFormat_GivesTheRoundedPixels()
    {
        byte[] file = Convert.FromBase64String(JpegArithmeticFixtures.Color12);
        byte[] samples = Inflate(JpegArithmeticFixtures.Color12Golden);

        byte[] pixels = Decode(file, out string[] codes, out PixelFormat format, new DecodeOptions { PreferredFormat = PixelFormat.Rgba32 });

        Assert.IsEmpty(codes);
        Assert.AreEqual(PixelFormat.Rgba32, format);
        for (int i = 0; i < samples.Length / 2; i++)
        {
            double expected = BinaryPrimitives.ReadUInt16BigEndian(samples.AsSpan(i * 2)) * 255.0 / 4095.0;
            Assert.AreEqual(expected, pixels[(i / 3 * 4) + (i % 3)], 0.75, $"Sample {i}");
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-259")]
    [DataRow(12, 9)]
    [DataRow(6, 5)]
    [DataRow(3, 3)]
    public void Decode_TwelveBitFrameForASmallerTarget_IsScaled(int width, int height)
    {
        byte[] file = Convert.FromBase64String(JpegArithmeticFixtures.Gray12);
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { TargetSize = new Size2I(width, height), Diagnostics = sink }, CancellationToken.None);

        using RasterImage image = new JpegDecoder().Decode(file, request);

        Assert.AreEqual(width, image.Width);
        Assert.AreEqual(PixelFormat.Gray16, image.PixelFormat);
        Assert.IsEmpty(sink.Diagnostics);

        // The picture gets lighter to the right, so the mean of the last column is above that of the first.
        ushort first = MemoryMarshal.Cast<byte, ushort>(image.GetRowSpan(image.Height - 1))[0];
        ushort last = MemoryMarshal.Cast<byte, ushort>(image.GetRowSpan(image.Height - 1))[image.Width - 1];
        Assert.IsGreaterThan(first, last);
    }

    [TestMethod]
    [Requirement("FR-IMG-193")]
    [DataRow(JpegArithmeticFixtures.Arithmetic)]
    [DataRow(JpegArithmeticFixtures.ArithmeticProgressiveRestarts)]
    [DataRow(JpegArithmeticFixtures.Color12)]
    [DataRow(JpegArithmeticFixtures.Color12Arithmetic)]
    public void Decode_DamagedFile_GivesAnImageOrATypedException(string file)
    {
        byte[] original = Convert.FromBase64String(file);
        var random = new Random(14);
        for (int round = 0; round < 400; round++)
        {
            byte[] damaged = (byte[])original.Clone();
            for (int i = 0; i < 1 + (round % 4); i++)
            {
                damaged[random.Next(2, damaged.Length)] = (byte)random.Next(256);
            }

            int length = round % 3 == 0 ? random.Next(2, damaged.Length) : damaged.Length;
            try
            {
                _ = Decode(damaged[..length], out _, out _, new DecodeOptions { Limits = new ImageLimits { MaxPixels = 1 << 20 } });
            }
            catch (Exception exception) when (exception is ImageDecodeException or Primitives.Diagnostics.ResourceLimitExceededException)
            {
                // Both are typed: the header is damaged or states too large an image.
            }
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-254")]
    public void Decode_ArithmeticFrameWithoutARestartMarker_ResumesAtTheNextOne()
    {
        byte[] file = Convert.FromBase64String(JpegArithmeticFixtures.ArithmeticRestarts);
        byte[] whole = Decode(file, out _, out _);
        int marker = file.AsSpan().IndexOf([(byte)0xFF, (byte)0xD0]);
        byte[] damaged = [.. file[..marker], .. file[(marker + 2)..]];

        byte[] pixels = Decode(damaged, out string[] codes, out _);

        CollectionAssert.AreEqual(s_corrupt, codes);

        // The first interval covers 32 of the 40 columns of the first 16 rows. The second, which is lost, ends 16 columns into the rows below; the rest comes after a marker that is
        // there, and the chroma next to the lost part is mixed with it.
        CollectionAssert.AreEqual(whole[..(3 * 24)], pixels[..(3 * 24)]);
        CollectionAssert.AreEqual(whole[^(3 * 20)..], pixels[^(3 * 20)..]);
    }

    [TestMethod]
    [Requirement("FR-IMG-635")]
    public void LosslessFile_ReportsPs1404AndIsThePlaceholder()
    {
        byte[] file = Convert.FromBase64String(JpegArithmeticFixtures.Lossless);
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Decode(file, out _, out _));
        Assert.AreEqual("PS1404", exception.Code.Value);
        using var store = new BlobStore();
        var sink = new CollectingDiagnosticsSink();
        var materializer = new ImageMaterializer(new ImageMaterializerOptions { Blobs = store, Diagnostics = sink });

        using MaterializedImage result = materializer.Materialize(ImageResource.CreateRaster(store.Add(file), Graphics.Images.ImageFormat.Jpeg, new Size2I(40, 28)), new Size2I(40, 28));

        Assert.AreEqual(new Size2I(40, 28), result.Size);
        Assert.Contains("PS1404", sink.Diagnostics.Select(static d => d.Code.Value));

        // The border and the fill of the placeholder.
        Assert.AreEqual(0xA6, result.Pixels[0]);
        Assert.AreEqual(0xF2, result.Pixels[result.Stride + 4]);
    }
}
