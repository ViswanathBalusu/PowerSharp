// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Tiff;

/// <summary>Tests of signed and floating-point samples, old-style LZW and the change to BigTIFF (T14.22.06, FR-IMG-333, FR-IMG-338, FR-IMG-343).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class TiffExtendedTests
{
    [TestMethod]
    [Requirement("FR-IMG-338")]
    [DataRow(false)]
    [DataRow(true)]
    public void SignedSamples_MapTheRangeOfTheType(bool bigEndian)
    {
        byte[] eight = TiffDecoderTests.File(bigEndian, false, [[0x80, 0xFF, 0x00, 0x7F]], [(256, [4]), (257, [1]), (258, [8]), (262, [1]), (339, [2])]);
        using var narrow = RasterImage.Decode(eight);
        Assert.AreEqual(PixelFormat.Gray8, narrow.PixelFormat);
        TiffDecoderTests.AssertRows(narrow, [0, 127, 128, 255]);

        byte[] samples = new byte[6];
        Write16(samples, short.MinValue, bigEndian);
        Write16(samples.AsSpan(2), 0, bigEndian);
        Write16(samples.AsSpan(4), short.MaxValue, bigEndian);
        byte[] sixteen = TiffDecoderTests.File(bigEndian, false, [samples], [(256, [3]), (257, [1]), (258, [16]), (262, [1]), (339, [2])]);
        using var wide = RasterImage.Decode(sixteen);
        Assert.AreEqual(PixelFormat.Gray16, wide.PixelFormat);
        CollectionAssert.AreEqual(new ushort[] { 0, 32768, 65535 }, Samples(wide));
    }

    [TestMethod]
    [Requirement("FR-IMG-338")]
    [DataRow(16, false)]
    [DataRow(16, true)]
    [DataRow(32, false)]
    [DataRow(32, true)]
    public void FloatSamples_MapZeroToOne(int bits, bool bigEndian)
    {
        double[] values = [-1, 0, 0.25, 0.5, 1, 7, double.NaN, double.PositiveInfinity];
        byte[] data = TiffDecoderTests.File(bigEndian, false, [Floats(values, bits, bigEndian)], [(256, [8]), (257, [1]), (258, [bits]), (262, [1]), (339, [3])]);
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Gray16, image.PixelFormat);
        CollectionAssert.AreEqual(new ushort[] { 0, 0, 16384, 32768, 65535, 65535, 0, 65535 }, Samples(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-338")]
    public void FloatColors_UseTheStatedRangeOfEachSample()
    {
        int low = BitConverter.SingleToInt32Bits(-2);
        int high = BitConverter.SingleToInt32Bits(2);
        int one = BitConverter.SingleToInt32Bits(1);
        byte[] data = TiffDecoderTests.File(
            false,
            false,
            [Floats([0, 0, 0, 2, 1, 0.5], 32, false)],
            [(256, [2]), (257, [1]), (258, [32, 32, 32]), (262, [2]), (277, [3]), (339, [3]), (340, [low, 0, 0]), (341, [high, high, one])]);
        using var image = RasterImage.Decode(data);

        Assert.AreEqual(PixelFormat.Rgb48, image.PixelFormat);
        CollectionAssert.AreEqual(new ushort[] { 32768, 0, 0, 65535, 32768, 32768 }, Samples(image));
    }

    [TestMethod]
    [Requirement("FR-IMG-338")]
    public void FloatSamples_OfAnImpossibleSize_AreUnsupported()
    {
        byte[] data = TiffDecoderTests.File(false, false, [[1, 2, 3, 4]], [(256, [4]), (257, [1]), (258, [8]), (262, [1]), (339, [3])]);

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(data));
        Assert.AreEqual("PS1404", exception.Code.ToString());
    }

    [TestMethod]
    [Requirement("FR-IMG-333")]
    public void OldStyleLzw_Decodes()
    {
        // Enough different strings for codes of 9 to 12 bits.
        byte[] pixels = new byte[100 * 60];
        var random = new Random(3);
        for (int i = 0; i < pixels.Length; i++)
        {
            pixels[i] = (byte)(random.Next(6) * 40);
        }

        byte[] packed = OldLzw(pixels);
        Assert.AreEqual(0, packed[0]);
        Assert.AreEqual(1, packed[1] & 1);
        byte[] data = TiffDecoderTests.File(false, false, [packed], [(256, [100]), (257, [60]), (258, [8]), (259, [5]), (262, [1])]);
        using var image = RasterImage.Decode(data);

        for (int y = 0; y < 60; y++)
        {
            Assert.IsTrue(image.GetRowSpan(y)[..100].SequenceEqual(pixels.AsSpan(y * 100, 100)), "Row " + y);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-343")]
    [DataRow(false, 0)]
    [DataRow(true, 0)]
    [DataRow(false, 5000)]
    [DataRow(true, 5000)]
    [DataRow(false, 1_000_000)]
    public void Writer_PastItsLimit_WritesBigTiff(bool bigEndian, int limit)
    {
        PixelFormat[] formats = [PixelFormat.Gray8, PixelFormat.Rgb24, PixelFormat.Rgba64, PixelFormat.Gray8];
        RasterImage[] pages = [.. formats.Select(format => TiffWriterTests.Picture(format, 40, 50))];
        using var output = new MemoryStream();
        output.Write([1, 2, 3]);
        using (var writer = new TiffWriter(output, bigEndian, limit))
        {
            foreach (RasterImage page in pages)
            {
                page.SetDpi(150, 150);
                writer.AddPage(page, new TiffEncoderOptions(StripTargetBytes: 1000), new TiffPageInfo("A page with a name"));
            }

            writer.Complete();
        }

        byte[] file = output.ToArray()[3..];
        Assert.AreEqual(limit < 1_000_000 ? 43 : 42, bigEndian ? file[3] : file[2]);
        for (int i = 0; i < pages.Length; i++)
        {
            var sink = new CollectingDiagnosticsSink();
            using var decoded = RasterImage.Decode(file, new DecodeOptions { FrameIndex = i, Diagnostics = sink });
            Assert.IsEmpty(sink.Diagnostics);
            Assert.IsTrue(ImageSniffer.TryIdentify(file, out ImageInfo? info));
            Assert.AreEqual(pages.Length, info!.FrameCount);
            Assert.AreEqual(150.0, decoded.DpiX);
            for (int y = 0; y < 50; y++)
            {
                int bytes = 40 * formats[i].GetBytesPerPixel();
                Assert.IsTrue(pages[i].GetRowSpan(y)[..bytes].SequenceEqual(decoded.GetRowSpan(y)[..bytes]), "Page " + i + ", row " + y);
            }

            pages[i].Dispose();
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-343")]
    public void Writer_OnePagePastItsLimit_IsASinglePageFile()
    {
        using RasterImage page = TiffWriterTests.Picture(PixelFormat.Gray8, 9, 9);
        using var output = new MemoryStream();
        using (var writer = new TiffWriter(output, false, 10))
        {
            writer.AddPage(page, new TiffEncoderOptions());
            writer.Complete();
        }

        byte[] file = output.ToArray();
        int directory = (int)BinaryPrimitives.ReadInt64LittleEndian(file.AsSpan(8));
        Assert.AreEqual(0, directory % 8);

        // NewSubfileType has the lowest tag; 0 is a file of one page.
        Assert.AreEqual(254, BinaryPrimitives.ReadUInt16LittleEndian(file.AsSpan(directory + 8)));
        Assert.AreEqual(0, BinaryPrimitives.ReadInt32LittleEndian(file.AsSpan(directory + 20)));
    }

    [TestMethod]
    [Requirement("FR-IMG-343")]
    public void Writer_PastFourGibibytes_WritesOffsetsOfEightBytes()
    {
        // 33 pages of 128 MiB; the stream keeps only the blocks that are not zero.
        const int Pages = 33;
        const int Side = 1 << 14;
        using var page = RasterImage.Create(Side, Side / 2, PixelFormat.Gray8);
        for (int y = 0; y < page.Height; y++)
        {
            page.GetRowSpan(y).Clear();
        }

        page.GetRowSpan(page.Height - 1)[Side - 1] = 77;
        using var output = new SparseStream();
        using (var writer = new TiffWriter(output))
        {
            for (int i = 0; i < Pages; i++)
            {
                writer.AddPage(page, new TiffEncoderOptions(TiffCompression.None, StripTargetBytes: Side * (Side / 2)));
            }

            writer.Complete();
        }

        Assert.IsGreaterThan((long)uint.MaxValue, output.Length);
        CollectionAssert.AreEqual(new byte[] { (byte)'I', (byte)'I', 43, 0, 8, 0, 0, 0 }, output.Read(0, 8));
        long directory = BinaryPrimitives.ReadInt64LittleEndian(output.Read(8, 8));
        long last = 0;
        int pages = 0;
        while (directory != 0)
        {
            Assert.IsLessThan(Pages, pages);
            int count = (int)BinaryPrimitives.ReadInt64LittleEndian(output.Read(directory, 8));
            byte[] entries = output.Read(directory + 8, (count * 20) + 8);
            for (int i = 0; i < count; i++)
            {
                int tag = BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan(i * 20));
                if (tag == 273)
                {
                    int type = BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan((i * 20) + 2));
                    last = type == 16
                        ? BinaryPrimitives.ReadInt64LittleEndian(entries.AsSpan((i * 20) + 12))
                        : BinaryPrimitives.ReadUInt32LittleEndian(entries.AsSpan((i * 20) + 12));
                    Assert.AreEqual(77, output.Read(last + ((long)Side * (Side / 2)) - 1, 1)[0], "Page " + pages);
                }
                else if (tag == 297)
                {
                    Assert.AreEqual(pages, BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan((i * 20) + 12)));
                    Assert.AreEqual(Pages, BinaryPrimitives.ReadUInt16LittleEndian(entries.AsSpan((i * 20) + 14)));
                }
            }

            directory = BinaryPrimitives.ReadInt64LittleEndian(entries.AsSpan(count * 20));
            pages++;
        }

        Assert.AreEqual(Pages, pages);
        Assert.IsGreaterThan((long)uint.MaxValue - ((long)Side * Side), last);
    }

    private static void Write16(Span<byte> target, short value, bool bigEndian)
    {
        if (bigEndian)
        {
            BinaryPrimitives.WriteInt16BigEndian(target, value);
        }
        else
        {
            BinaryPrimitives.WriteInt16LittleEndian(target, value);
        }
    }

    private static byte[] Floats(double[] values, int bits, bool bigEndian)
    {
        byte[] result = new byte[values.Length * bits / 8];
        for (int i = 0; i < values.Length; i++)
        {
            Span<byte> target = result.AsSpan(i * bits / 8);
            if (bits == 16)
            {
                Write16(target, BitConverter.HalfToInt16Bits((Half)values[i]), bigEndian);
            }
            else if (bigEndian)
            {
                BinaryPrimitives.WriteSingleBigEndian(target, (float)values[i]);
            }
            else
            {
                BinaryPrimitives.WriteSingleLittleEndian(target, (float)values[i]);
            }
        }

        return result;
    }

    private static ushort[] Samples(RasterImage image)
    {
        ushort[] result = new ushort[image.Width * image.PixelFormat.GetBytesPerPixel() / 2];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = BinaryPrimitives.ReadUInt16LittleEndian(image.GetRowSpan(0)[(i * 2)..]);
        }

        return result;
    }

    // The LZW of the first TIFF writers: codes least significant bit first, and a width that grows only when a code does not fit.
    private static byte[] OldLzw(byte[] data)
    {
        var output = new List<byte>();
        var table = new Dictionary<(int Prefix, byte Value), int>();
        ulong bits = 0;
        int count = 0;
        int width = 9;
        int next = 258;
        Write(256);
        int prefix = -1;
        foreach (byte value in data)
        {
            if (prefix < 0)
            {
                prefix = value;
            }
            else if (table.TryGetValue((prefix, value), out int code))
            {
                prefix = code;
            }
            else
            {
                Write(prefix);
                if (next < 4096)
                {
                    table.Add((prefix, value), next++);

                    // The decoder is one entry behind.
                    if (next - 1 == 1 << width && width < 12)
                    {
                        width++;
                    }
                }

                prefix = value;
            }
        }

        Write(prefix);
        Write(257);
        Write(0);
        return [.. output];

        void Write(int code)
        {
            bits |= (ulong)code << count;
            count += width;
            while (count >= 8)
            {
                output.Add((byte)bits);
                bits >>= 8;
                count -= 8;
            }
        }
    }

    // A stream that can be longer than memory: blocks of zeros are not kept.
    private sealed class SparseStream : Stream
    {
        private const int BlockBytes = 1 << 16;
        private readonly Dictionary<long, byte[]> _blocks = [];
        private long _length;

        public override bool CanRead => false;

        public override bool CanSeek => true;

        public override bool CanWrite => true;

        public override long Length => _length;

        public override long Position { get; set; }

        public byte[] Read(long offset, int count)
        {
            byte[] result = new byte[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = _blocks.TryGetValue((offset + i) / BlockBytes, out byte[]? block) ? block[(offset + i) % BlockBytes] : (byte)0;
            }

            return result;
        }

        public override void Write(byte[] buffer, int offset, int count)
        {
            Write(buffer.AsSpan(offset, count));
        }

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            while (!buffer.IsEmpty)
            {
                int within = (int)(Position % BlockBytes);
                ReadOnlySpan<byte> part = buffer[..Math.Min(buffer.Length, BlockBytes - within)];
                bool exists = _blocks.TryGetValue(Position / BlockBytes, out byte[]? block);
                if (exists || part.ContainsAnyExcept((byte)0))
                {
                    block ??= _blocks[Position / BlockBytes] = new byte[BlockBytes];
                    part.CopyTo(block.AsSpan(within));
                }

                Position += part.Length;
                _length = Math.Max(_length, Position);
                buffer = buffer[part.Length..];
            }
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
    }
}
