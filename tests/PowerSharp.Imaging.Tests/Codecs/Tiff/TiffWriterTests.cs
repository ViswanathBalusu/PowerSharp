// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Imaging.Processing;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Tiff;

/// <summary>
/// Tests of the TIFF encoder and <see cref="TiffWriter"/> (T14.04.07, FR-IMG-340..342): every compression and pixel format decodes
/// back to the same pixels, the tags are sorted and as listed, and pages carry their numbers.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-340")]
[Requirement("FR-IMG-341")]
[Requirement("FR-IMG-342")]
public sealed class TiffWriterTests
{
    private static readonly int[] s_tags = [254, 256, 257, 258, 259, 262, 273, 277, 278, 279, 282, 283, 284, 296, 305, 317, 338];

    private static readonly PixelFormat[] s_formats =
    [
        PixelFormat.Gray8, PixelFormat.Gray16, PixelFormat.GrayAlpha16, PixelFormat.Rgb24, PixelFormat.Rgb48, PixelFormat.Rgba32, PixelFormat.Rgba64,
        PixelFormat.Cmyk32,
    ];

    [TestMethod]
    [DataRow(TiffCompression.None, false)]
    [DataRow(TiffCompression.PackBits, false)]
    [DataRow(TiffCompression.Lzw, false)]
    [DataRow(TiffCompression.Lzw, true)]
    [DataRow(TiffCompression.Deflate, false)]
    public void EveryFormat_RoundTripsInBothByteOrders(TiffCompression compression, bool predictor)
    {
        foreach (PixelFormat format in s_formats)
        {
            // Large and partly noisy, so that the LZW table fills and there are several strips.
            using RasterImage image = Picture(format, 251, 83);
            foreach (bool bigEndian in new[] { false, true })
            {
                using var output = new MemoryStream();
                using (var writer = new TiffWriter(output, bigEndian))
                {
                    writer.AddPage(image, new TiffEncoderOptions(compression, predictor, StripTargetBytes: 30_000));
                    writer.Complete();
                }

                using var decoded = RasterImage.Decode(output.ToArray(), new DecodeOptions { Color = ColorConversion.None });
                AssertSame(image, decoded, $"{format} {bigEndian}");
            }
        }
    }

    [TestMethod]
    [DataRow(TiffCompression.None)]
    [DataRow(TiffCompression.PackBits)]
    [DataRow(TiffCompression.Lzw)]
    [DataRow(TiffCompression.Deflate)]
    [DataRow(TiffCompression.CcittRle)]
    [DataRow(TiffCompression.CcittGroup3)]
    [DataRow(TiffCompression.CcittGroup4)]
    public void OneBitImage_RoundTripsInEveryCompression(TiffCompression compression)
    {
        using RasterImage gray = Picture(PixelFormat.Gray8, 301, 67);
        using RasterImage mono = ImageProcessor.Threshold(gray, new BilevelOptions());
        using var output = new MemoryStream();
        mono.Encode(output, new TiffEncoderOptions(compression, StripTargetBytes: 500));
        using var decoded = RasterImage.Decode(output.ToArray());

        Assert.AreEqual(PixelFormat.Gray8, decoded.PixelFormat);
        for (int y = 0; y < mono.Height; y++)
        {
            for (int x = 0; x < mono.Width; x++)
            {
                int white = (mono.GetRowSpan(y)[x / 8] >> (7 - (x % 8))) & 1;
                Assert.AreEqual(white * 255, decoded.GetRowSpan(y)[x], $"{x},{y}");
            }
        }
    }

    [TestMethod]
    public void CcittForAnotherFormat_NamesTheFormat()
    {
        using var image = RasterImage.Create(8, 8, PixelFormat.Gray8);
        using var output = new MemoryStream();

        ArgumentException error = Assert.ThrowsExactly<ArgumentException>(() => image.Encode(output, new TiffEncoderOptions(TiffCompression.CcittGroup4)));
        StringAssert.Contains(error.Message, "Gray8", StringComparison.Ordinal);
    }

    [TestMethod]
    public void SingleImage_HasTheListedTagsInOrder()
    {
        using RasterImage image = Picture(PixelFormat.Rgba32, 5, 4);
        using var output = new MemoryStream();
        image.Encode(output, new TiffEncoderOptions(Dpi: 300));
        byte[] data = output.ToArray();

        CollectionAssert.AreEqual(new byte[] { 0x49, 0x49, 42, 0, 8, 0, 0, 0 }, data[..8]);
        CollectionAssert.AreEqual(s_tags, Tags(data, 8));
    }

    [TestMethod]
    public void Pages_AreNumberedAndTheOutputIsDeterministic()
    {
        using RasterImage first = Picture(PixelFormat.Rgb24, 9, 7);
        using RasterImage second = Picture(PixelFormat.Gray8, 4, 5);
        byte[] seekable = Write(new MemoryStream(), first, second);
        var forward = new ForwardOnlyStream();
        _ = Write(forward, first, second);
        CollectionAssert.AreEqual(seekable, forward.Written);

        int page = 8;
        for (int i = 0; i < 3; i++)
        {
            int[] tags = Tags(seekable, page);
            CollectionAssert.Contains(tags, 254);
            int entry = page + 2 + (12 * Array.IndexOf(tags, 297));
            Assert.AreEqual(i, BinaryPrimitives.ReadUInt16LittleEndian(seekable.AsSpan(entry + 8)));
            Assert.AreEqual(3, BinaryPrimitives.ReadUInt16LittleEndian(seekable.AsSpan(entry + 10)));
            page = BinaryPrimitives.ReadInt32LittleEndian(seekable.AsSpan(page + 2 + (12 * tags.Length)));
        }

        Assert.AreEqual(0, page);
        using var decoded = RasterImage.Decode(seekable, new DecodeOptions { FrameIndex = 1 });
        AssertSame(second, decoded, "page 1");
        Assert.AreEqual(200.0, decoded.DpiX);
    }

    [TestMethod]
    [Requirement("SR-RAS-005")]
    public void OnePage_HasSubfileTypeZero_AndTheSoftwareName()
    {
        using RasterImage image = Picture(PixelFormat.Gray8, 3, 3);
        using var single = new MemoryStream();
        image.Encode(single, new TiffEncoderOptions());
        using var written = new MemoryStream();
        using (var writer = new TiffWriter(written))
        {
            writer.AddPage(image, new TiffEncoderOptions());
            writer.Complete();
        }

        foreach (byte[] data in new[] { single.ToArray(), written.ToArray() })
        {
            int[] tags = Tags(data, 8);
            Assert.AreEqual(254, tags[0]);
            Assert.AreEqual(0, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(8 + 2 + 8)));
            int software = 8 + 2 + (12 * Array.IndexOf(tags, 305));
            int length = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(software + 4));
            string text = Encoding.ASCII.GetString(data, BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(software + 8)), length - 1);
            StringAssert.StartsWith(text, "PowerSharp", StringComparison.Ordinal);
            Assert.IsFalse(text.Contains('+', StringComparison.Ordinal), text);
        }
    }

    [TestMethod]
    [Requirement("SR-RAS-005")]
    [DataRow(PixelFormat.Indexed8, TiffCompression.Lzw)]
    [DataRow(PixelFormat.Indexed8, TiffCompression.Deflate)]
    [DataRow(PixelFormat.Indexed4, TiffCompression.PackBits)]
    [DataRow(PixelFormat.Indexed4, TiffCompression.None)]
    public void PalettePage_DecodesToItsColours(PixelFormat format, TiffCompression compression)
    {
        int colours = format == PixelFormat.Indexed4 ? 16 : 256;
        byte[] palette = new byte[colours * 4];
        new Random(2).NextBytes(palette);
        using var image = RasterImage.Create(37, 11, format);
        int[] indices = new int[37 * 11];
        for (int i = 0; i < indices.Length; i++)
        {
            indices[i] = (i * 7) % colours;
            int x = i % 37;
            Span<byte> row = image.GetRowSpan(i / 37);
            if (format == PixelFormat.Indexed8)
            {
                row[x] = (byte)indices[i];
            }
            else
            {
                row[x / 2] |= (byte)(indices[i] << (x % 2 == 0 ? 4 : 0));
            }
        }

        using var output = new MemoryStream();
        image.Encode(output, new TiffEncoderOptions(compression) { Palette = palette });
        using var decoded = RasterImage.Decode(output.ToArray());

        Assert.AreEqual(PixelFormat.Rgb24, decoded.PixelFormat);
        for (int i = 0; i < indices.Length; i++)
        {
            CollectionAssert.AreEqual(palette.AsSpan(indices[i] * 4, 3).ToArray(), decoded.GetRowSpan(i / 37).Slice((i % 37) * 3, 3).ToArray(), $"pixel {i}");
        }
    }

    [TestMethod]
    public void PaletteImageWithoutPalette_IsRefused()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Indexed8);
        using var output = new MemoryStream();

        Assert.ThrowsExactly<ArgumentException>(() => image.Encode(output, new TiffEncoderOptions()));
        Assert.ThrowsExactly<ArgumentException>(() => new TiffEncoderOptions { Palette = new byte[3] });
    }

    [TestMethod]
    [Requirement("SR-RAS-005")]
    [DataRow(TiffCompression.Deflate, PixelFormat.Rgb24, true)]
    [DataRow(TiffCompression.Deflate, PixelFormat.Rgb48, false)]
    [DataRow(TiffCompression.Lzw, PixelFormat.Rgb48, true)]
    [DataRow(TiffCompression.PackBits, PixelFormat.Rgb24, false)]
    public void Predictor_IsUsedWhereTheSpecSays(TiffCompression compression, PixelFormat format, bool expected)
    {
        using RasterImage image = Picture(format, 9, 4);
        using var output = new MemoryStream();
        image.Encode(output, new TiffEncoderOptions(compression));

        CollectionAssert.AreEqual(expected ? [317] : Array.Empty<int>(), Tags(output.ToArray(), 8).Where(tag => tag == 317).ToArray());
    }

    [TestMethod]
    public void Writer_WithoutPagesOrAfterComplete_IsRefused()
    {
        using var output = new MemoryStream();
        using var writer = new TiffWriter(output);
        Assert.ThrowsExactly<InvalidOperationException>(writer.Complete);
        using RasterImage image = Picture(PixelFormat.Gray8, 2, 2);
        writer.AddPage(image, new TiffEncoderOptions());
        writer.Complete();
        Assert.ThrowsExactly<InvalidOperationException>(() => writer.AddPage(image, new TiffEncoderOptions()));
    }

    internal static RasterImage Picture(PixelFormat format, int width, int height)
    {
        var image = RasterImage.Create(width, height, format);
        var random = new Random(11);
        int bytes = format.GetBytesPerPixel();
        for (int y = 0; y < height; y++)
        {
            Span<byte> row = image.GetRowSpan(y)[..(width * bytes)];
            for (int i = 0; i < row.Length; i++)
            {
                row[i] = i < row.Length / 2 ? (byte)random.Next(256) : (byte)((i / bytes / 9) + (y / 5));
            }
        }

        return image;
    }

    private static byte[] Write(Stream output, RasterImage first, RasterImage second)
    {
        using (var writer = new TiffWriter(output))
        {
            writer.AddPage(first, new TiffEncoderOptions(), new TiffPageInfo("first"));
            writer.AddPage(second, new TiffEncoderOptions(TiffCompression.PackBits, Dpi: 200));
            writer.AddPage(first, new TiffEncoderOptions(TiffCompression.Deflate));
            writer.Complete();
        }

        return output is MemoryStream memory ? memory.ToArray() : [];
    }

    private static void AssertSame(RasterImage expected, RasterImage actual, string context)
    {
        Assert.AreEqual(expected.PixelFormat, actual.PixelFormat, context);
        Assert.AreEqual(expected.Width, actual.Width, context);
        int bytes = expected.PixelFormat.GetBytesPerPixel() * expected.Width;
        for (int y = 0; y < expected.Height; y++)
        {
            CollectionAssert.AreEqual(expected.GetRowSpan(y)[..bytes].ToArray(), actual.GetRowSpan(y)[..bytes].ToArray(), $"{context} row {y}");
        }
    }

    private static int[] Tags(byte[] data, int directory)
    {
        int count = BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(directory));
        return [.. Enumerable.Range(0, count).Select(i => (int)BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(directory + 2 + (12 * i))))];
    }

    private sealed class ForwardOnlyStream : Stream
    {
        private readonly MemoryStream _inner = new();

        public byte[] Written => _inner.ToArray();

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count)
        {
            throw new NotSupportedException();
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
            _inner.Write(buffer, offset, count);
        }
    }
}
