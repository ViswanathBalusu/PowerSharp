// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Diagnostics;
using System.IO.Compression;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs;

/// <summary>
/// Tests of the shared decode context and the partial-decode policy (T14.02.03, FR-IMG-193, FR-IMG-701, FR-IMG-704): truncated data
/// yields the rows decoded so far with the rest transparent or mid-gray and one PS1402, no row throws <see cref="ImageDecodeException"/>,
/// decompression stops at the header-implied size, and cancellation is looked at every 64 rows.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-193")]
public sealed class PartialDecodeTests
{
    private const int HeaderBytes = 16;

    private static readonly string[] s_ps1402 = ["PS1402"];

    private static readonly byte[] s_pngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    private static readonly byte[] s_jpegSignature = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46];

    /// <summary>Builds the bytes of the toy image: the signature of the format, width and height, and the rows, where every byte of row <c>y</c> is <c>y + 1</c>.</summary>
    private static byte[] ImageBytes(ImageFormat format, PixelFormat pixelFormat, int width, int height)
    {
        int rowBytes = width * pixelFormat.GetBytesPerPixel();
        byte[] bytes = new byte[HeaderBytes + (rowBytes * height)];
        (format == ImageFormat.Jpeg ? s_jpegSignature : s_pngSignature).CopyTo(bytes, 0);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), (uint)width);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), (uint)height);
        for (int y = 0; y < height; y++)
        {
            bytes.AsSpan(HeaderBytes + (y * rowBytes), rowBytes).Fill((byte)(y + 1));
        }

        return bytes;
    }

    private static ImageCodecTable TableOf(RowDecoder decoder)
    {
        return new ImageCodecTable([decoder], []);
    }

    private static void AssertOnlyPs1402(CollectingDiagnosticsSink sink)
    {
        CollectionAssert.AreEqual(s_ps1402, Codes(sink));
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static RasterImage Decode(RowDecoder decoder, byte[] bytes, CollectingDiagnosticsSink sink, CancellationToken ct = default)
    {
        return RasterImage.Decode(bytes, new DecodeOptions { Diagnostics = sink }, TableOf(decoder), ct);
    }

    // ---- Truncation yields the rows so far ----

    [TestMethod]
    [DataRow(1, 6)]
    [DataRow(3, 6)]
    [DataRow(5, 6)]
    [DataRow(1, 130)]
    [DataRow(64, 130)]
    [DataRow(100, 130)]
    [DataRow(129, 130)]
    public void Decode_TruncatedAfterWholeRows_YieldsThoseRowsAndOnePs1402(int rows, int height)
    {
        const int Width = 5;
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Rgba32);
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Rgba32, Width, height);
        var sink = new CollectingDiagnosticsSink();
        int length = HeaderBytes + (rows * Width * 4);

        using RasterImage image = Decode(decoder, bytes[..length], sink);

        Assert.AreEqual(rows, decoder.RowsDecoded);
        Assert.AreEqual(height, image.Height);
        for (int y = 0; y < height; y++)
        {
            byte expected = y < rows ? (byte)(y + 1) : (byte)0;
            Assert.IsTrue(image.GetRowSpan(y).ToArray().All(value => value == expected), $"Row {y} must be {expected}.");
        }

        AssertOnlyPs1402(sink);
        Assert.AreEqual((long?)length, sink.Diagnostics.Single().Location?.ByteOffset);
    }

    [TestMethod]
    public void Decode_TruncatedInTheMiddleOfARow_KeepsOnlyTheCompleteRowsAndClearsThePartialOne()
    {
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Rgba32);
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Rgba32, 4, 8);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(decoder, bytes[..(HeaderBytes + (3 * 16) + 7)], sink);

        Assert.AreEqual(3, decoder.RowsDecoded);
        Assert.IsTrue(image.GetRowSpan(2).ToArray().All(static value => value == 3));
        Assert.IsTrue(image.GetRowSpan(3).ToArray().All(static value => value == 0), "The partly decoded row is not kept.");
        AssertOnlyPs1402(sink);
    }

    [TestMethod]
    public void Decode_CompleteData_ReportsNothing()
    {
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Rgba32);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(decoder, ImageBytes(ImageFormat.Png, PixelFormat.Rgba32, 3, 4), sink);

        Assert.AreEqual(4, decoder.RowsDecoded);
        Assert.IsEmpty(sink.Diagnostics);
        Assert.IsTrue(image.GetRowSpan(3).ToArray().All(static value => value == 4));
    }

    [TestMethod]
    public void Decode_TruncatedFromAStream_BehavesLikeTruncatedMemory()
    {
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Rgba32);
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Rgba32, 5, 10);
        var sink = new CollectingDiagnosticsSink();
        using var stream = new ForwardOnlyStream(bytes[..(HeaderBytes + (4 * 20) + 3)], 7);

        using var image = RasterImage.Decode(stream, new DecodeOptions { Diagnostics = sink }, TableOf(decoder), CancellationToken.None);

        Assert.AreEqual(4, decoder.RowsDecoded);
        Assert.IsTrue(image.GetRowSpan(9).ToArray().All(static value => value == 0));
        AssertOnlyPs1402(sink);
    }

    // ---- No row: an exception ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(19)]
    public void Decode_NoCompleteRow_ThrowsImageDecodeExceptionAfterOnePs1402(int rowBytesPresent)
    {
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Rgba32);
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Rgba32, 5, 6);
        var sink = new CollectingDiagnosticsSink();
        int length = HeaderBytes + rowBytesPresent;

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => Decode(decoder, bytes[..length], sink));

        Assert.AreEqual(ImageFormat.Png, exception.Format);
        Assert.AreEqual((long?)length, exception.Offset);
        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.StartsWith("The data ends in row 0", exception.Reason);
        AssertOnlyPs1402(sink);
    }

    [TestMethod]
    public void Finish_NoRowAndNoDamageReported_ThrowsWithTheRowCountAsReason()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 4, 4, PixelFormat.Rgba32);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Rgba32);

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(() => context.Finish());

        Assert.AreEqual("The data ends after row 0 of 4.", exception.Reason);
        Assert.IsNull(exception.Offset);
    }

    // ---- Fill values ----

    [TestMethod]
    public void Decode_TruncatedJpeg_FillsTheMissingRowsMidGray()
    {
        var decoder = new RowDecoder(ImageFormat.Jpeg, PixelFormat.Rgb24);
        byte[] bytes = ImageBytes(ImageFormat.Jpeg, PixelFormat.Rgb24, 6, 5);
        var sink = new CollectingDiagnosticsSink();

        using RasterImage image = Decode(decoder, bytes[..(HeaderBytes + (2 * 18))], sink);

        Assert.AreEqual(2, decoder.RowsDecoded);
        Assert.IsTrue(image.GetRowSpan(1).ToArray().All(static value => value == 2));
        for (int y = 2; y < 5; y++)
        {
            Assert.IsTrue(image.GetRowSpan(y).ToArray().All(static value => value == 0x80), $"Row {y} must be mid-gray.");
        }

        AssertOnlyPs1402(sink);
    }

    [TestMethod]
    public void FillFor_OnlyJpegIsMidGray()
    {
        foreach (ImageFormat format in Enum.GetValues<ImageFormat>())
        {
            PartialFill expected = format == ImageFormat.Jpeg ? PartialFill.MidGray : PartialFill.Transparent;
            Assert.AreEqual(expected, PartialDecodePolicy.FillFor(format), format.ToString());
        }
    }

    [TestMethod]
    public void FillRow_EveryPixelFormat_WritesTheNamedPixelAndNoPadding()
    {
        var midGray = new Dictionary<PixelFormat, byte[]>
        {
            [PixelFormat.Gray8] = [0x80],
            [PixelFormat.Gray16] = [0x00, 0x80],
            [PixelFormat.GrayAlpha16] = [0x80, 0xFF],
            [PixelFormat.Rgb24] = [0x80, 0x80, 0x80],
            [PixelFormat.Rgb48] = [0x00, 0x80, 0x00, 0x80, 0x00, 0x80],
            [PixelFormat.Rgba32] = [0x80, 0x80, 0x80, 0xFF],
            [PixelFormat.Rgba64] = [0x00, 0x80, 0x00, 0x80, 0x00, 0x80, 0xFF, 0xFF],
            [PixelFormat.Rgba32Premultiplied] = [0x80, 0x80, 0x80, 0xFF],
            [PixelFormat.Bgra32Premultiplied] = [0x80, 0x80, 0x80, 0xFF],
            [PixelFormat.Cmyk32] = [0x00, 0x00, 0x00, 0x80],
        };
        PixelFormat[] formats = Enum.GetValues<PixelFormat>();

        foreach (PixelFormat format in formats)
        {
            using var image = RasterImage.Create(7, 2, format);
            image.GetRowSpan(0).Fill(0xEE);
            image.GetRowSpan(1).Fill(0xEE);

            PartialDecodePolicy.FillRow(image.GetRowSpan(0), format, PartialFill.MidGray);
            PartialDecodePolicy.FillRow(image.GetRowSpan(1), format, PartialFill.Transparent);

            Span<byte> gray = image.GetRowSpan(0);
            if (midGray.TryGetValue(format, out byte[]? pixel))
            {
                for (int i = 0; i < gray.Length; i++)
                {
                    Assert.AreEqual(pixel[i % pixel.Length], gray[i], $"{format} byte {i}");
                }
            }
            else
            {
                Assert.IsTrue(gray.ToArray().All(static value => value == 0), $"{format} has no mid-gray and stays at index 0.");
            }

            Assert.IsTrue(image.GetRowSpan(1).ToArray().All(static value => value == 0), $"{format} transparent.");
        }

        Assert.AreEqual(formats.Length, midGray.Count + 4, "Every non-indexed format has a mid-gray pixel in this test.");
    }

    [TestMethod]
    public void FillRow_UndefinedFormatOrFill_Throws()
    {
        byte[] row = new byte[4];

        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PartialDecodePolicy.FillRow(row, (PixelFormat)99, PartialFill.MidGray));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PartialDecodePolicy.FillRow(row, (PixelFormat)99, PartialFill.Transparent));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => PartialDecodePolicy.FillRow(row, PixelFormat.Rgba32, (PartialFill)9));
    }

    [TestMethod]
    public void Decode_TruncatedPaletteImage_FillsIndexZero()
    {
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Indexed8);
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Indexed8, 8, 4);

        using RasterImage image = Decode(decoder, bytes[..(HeaderBytes + 8)], new CollectingDiagnosticsSink());

        Assert.IsTrue(image.GetRowSpan(0).ToArray().All(static value => value == 1));
        Assert.IsTrue(image.GetRowSpan(3).ToArray().All(static value => value == 0));
    }

    // ---- The report is made once ----

    [TestMethod]
    public void Damaged_CalledRepeatedly_KeepsTheFirstReasonAndReportsOnce()
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 3, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.CompleteRow();

        context.Damaged("first", 10);
        context.Damaged("second", 20);
        using RasterImage image = context.Finish();

        Assert.IsTrue(context.IsDamaged);
        Assert.AreEqual("first", context.DamageReason);
        Assert.AreEqual((long?)10, context.DamageOffset);
        Assert.AreEqual(1, context.DecodedRows);
        Assert.AreEqual(3, image.Height);
        AssertOnlyPs1402(sink);
        Assert.AreEqual((long?)10, sink.Diagnostics.Single().Location?.ByteOffset);
    }

    [TestMethod]
    public void Finish_DamageAfterTheLastRow_ReportsPs1402AndKeepsEveryRow()
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.GetRow(0).Fill(9);
        context.GetRow(1).Fill(9);
        context.CompleteRows(2);

        context.Damaged("The trailer is cut off.");
        using RasterImage image = context.Finish();

        Assert.IsTrue(image.GetRowSpan(1).ToArray().All(static value => value == 9));
        AssertOnlyPs1402(sink);
    }

    [TestMethod]
    public void Finish_DecoderLeftRowsUndecodedWithoutSayingWhy_FillsThemAndReportsPs1402()
    {
        var sink = new CollectingDiagnosticsSink();
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 5, PixelFormat.Rgba32);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Rgba32);
        context.GetRow(0).Fill(7);
        context.CompleteRow();
        context.GetRow(1).Fill(7);

        using RasterImage image = context.Finish();

        Assert.IsTrue(image.GetRowSpan(1).ToArray().All(static value => value == 0));
        AssertOnlyPs1402(sink);
    }

    [TestMethod]
    public void Dispose_BeforeFinish_DisposesTheImage()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        RasterImage image = context.Image;

        context.Dispose();

        Assert.IsTrue(image.IsDisposed);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = context.Image);
    }

    [TestMethod]
    public void Finish_HandsTheImageOver_ContextDisposeKeepsItAlive()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.CompleteRows(2);

        using RasterImage image = context.Finish();
        context.Dispose();

        Assert.IsFalse(image.IsDisposed);
        Assert.ThrowsExactly<InvalidOperationException>(() => context.Finish());
    }

    [TestMethod]
    public void CompleteRow_BeyondTheLastRow_AndRowsGoingBackwards_Throw()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.CompleteRows(2);

        Assert.ThrowsExactly<InvalidOperationException>(() => context.CompleteRow());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.CompleteRows(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.CompleteRows(3));
    }

    // ---- Decompression stops at the header-implied size ----

    [TestMethod]
    public void ReadOutput_CompressedBomb_NeverDeliversMoreThanTheHeaderImplies()
    {
        byte[] bomb = Deflate(new byte[16 * 1024 * 1024]);
        Assert.IsLessThan(64 * 1024, bomb.Length, "The fixture must be a bomb.");
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 10, 10, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.ExpectOutput(100);
        using var inflater = new ZLibStream(new MemoryStream(bomb), CompressionMode.Decompress);
        byte[] buffer = new byte[64];

        int first = context.ReadOutput(inflater, buffer);
        int second = context.ReadOutput(inflater, buffer);
        int third = context.ReadOutput(inflater, buffer);

        Assert.AreEqual(64, first);
        Assert.AreEqual(36, second, "The last read is cut to the bytes that the header still implies.");
        Assert.AreEqual(0, third);
        Assert.IsTrue(context.OutputComplete);
        Assert.AreEqual(0L, context.RemainingOutput);
    }

    [TestMethod]
    public void ReadOutput_ShortStream_ReturnsWhatThereIsAndLeavesTheOutputIncomplete()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 10, 10, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.ExpectOutput(100);
        using var source = new ForwardOnlyStream(new byte[40], 9);
        byte[] buffer = new byte[64];

        int first = context.ReadOutput(source, buffer);
        int second = context.ReadOutput(source, buffer);

        Assert.AreEqual(40, first, "A source that returns short reads is read until the buffer is full or it ends.");
        Assert.AreEqual(0, second);
        Assert.IsFalse(context.OutputComplete);
        Assert.AreEqual(60L, context.RemainingOutput);
    }

    [TestMethod]
    public void ReadOutput_WithoutExpectedOutput_DeliversNothing()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        using var source = new MemoryStream(new byte[10]);

        Assert.AreEqual(0, context.ReadOutput(source, new byte[10]));
        Assert.IsFalse(context.OutputComplete);
        Assert.AreEqual(0L, source.Position);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => context.ExpectOutput(-1));
    }

    // ---- Cancellation ----

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Decode_CancelledAtRow10_StopsWithinTheCheckInterval()
    {
        using var cts = new CancellationTokenSource();
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Gray8) { OnRow = row => { if (row == 10) { cts.Cancel(); } } };
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Gray8, 4, 1000);

        Assert.ThrowsExactly<OperationCanceledException>(() => Decode(decoder, bytes, new CollectingDiagnosticsSink(), cts.Token));

        Assert.IsGreaterThanOrEqualTo(11, decoder.RowsDecoded);
        Assert.IsLessThanOrEqualTo(11 + PartialDecodePolicy.CancellationRowInterval, decoder.RowsDecoded, "At most 64 rows may be decoded after the cancellation.");
    }

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Decode_CancelledBeforeTheStart_DecodesNoRow()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Gray8);

        Assert.ThrowsExactly<OperationCanceledException>(
            () => Decode(decoder, ImageBytes(ImageFormat.Png, PixelFormat.Gray8, 4, 100), new CollectingDiagnosticsSink(), cts.Token));

        Assert.AreEqual(0, decoder.RowsDecoded);
    }

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void CheckCancellation_ScanBasedDecoder_ThrowsAtOnce()
    {
        using var cts = new CancellationTokenSource();
        using var request = DecodeRequest.Create(null, cts.Token);
        DecodeSize size = request.CheckSize(ImageFormat.Png, 2, 2, PixelFormat.Gray8);
        using var context = new DecodeContext(request, ImageFormat.Png, size, PixelFormat.Gray8);
        context.CheckCancellation();

        cts.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(() => context.CheckCancellation());
        Assert.ThrowsExactly<OperationCanceledException>(() => context.CompleteRows(1));
    }

    [TestMethod]
    [Requirement("FR-IMG-704")]
    public void Decode_CancelledWhileRunning_ReturnsWithin100Milliseconds()
    {
        using var cts = new CancellationTokenSource();
        using var reached = new ManualResetEventSlim(false);
        var decoder = new RowDecoder(ImageFormat.Png, PixelFormat.Gray8)
        {
            OnRow = row =>
            {
                if (row == 200)
                {
                    reached.Set();
                }

                // About 20 microseconds of work per row; the whole image would take about 0.6 seconds.
                long until = Stopwatch.GetTimestamp() + (Stopwatch.Frequency / 50_000);
                while (Stopwatch.GetTimestamp() < until)
                {
                }
            },
        };
        byte[] bytes = ImageBytes(ImageFormat.Png, PixelFormat.Gray8, 16, 30_000);
        Task<RasterImage> run = Task.Run(() => Decode(decoder, bytes, new CollectingDiagnosticsSink(), cts.Token));
        Assert.IsTrue(reached.Wait(TimeSpan.FromSeconds(30)), "The decoder never reached row 200.");

        long start = Stopwatch.GetTimestamp();
        cts.Cancel();
        AggregateException failure = Assert.ThrowsExactly<AggregateException>(() => run.Wait(TimeSpan.FromSeconds(30)));
        TimeSpan latency = Stopwatch.GetElapsedTime(start);

        Assert.IsInstanceOfType<OperationCanceledException>(failure.InnerException);
        Assert.IsLessThan(TimeSpan.FromMilliseconds(100), latency);
        Assert.IsLessThan(30_000, decoder.RowsDecoded);
    }

    // ---- Helpers ----

    private static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflater = new ZLibStream(output, CompressionLevel.SmallestSize, leaveOpen: true))
        {
            deflater.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>
    /// A decoder for a toy format: the signature of <see cref="Format"/>, big-endian width and height at offsets 8 and 12, then the rows
    /// raw. It decodes through <see cref="DecodeContext"/> as a real decoder does and stops at the first row that is not complete.
    /// </summary>
    private sealed class RowDecoder : IImageDecoder
    {
        private readonly PixelFormat _output;

        public RowDecoder(ImageFormat format, PixelFormat output)
        {
            Format = format;
            _output = output;
        }

        public ImageFormat Format { get; }

        public Action<int>? OnRow { get; init; }

        public int RowsDecoded { get; private set; }

        public RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request)
        {
            if (data.Length < HeaderBytes)
            {
                request.Fail(Format, "The header is cut off.", data.Length);
            }

            long width = BinaryPrimitives.ReadUInt32BigEndian(data[8..]);
            long height = BinaryPrimitives.ReadUInt32BigEndian(data[12..]);
            DecodeSize size = request.CheckSize(Format, width, height, _output);
            using var context = new DecodeContext(request, Format, size, _output);
            int rowBytes = (int)_output.GetRowBytes(context.Width);
            int offset = HeaderBytes;
            for (int y = 0; y < context.Height; y++)
            {
                if (data.Length - offset < rowBytes)
                {
                    context.Damaged("The data ends in row " + y + ".", data.Length);
                    break;
                }

                data.Slice(offset, rowBytes).CopyTo(context.GetRow(y));
                offset += rowBytes;
                RowsDecoded = y + 1;
                OnRow?.Invoke(y);
                context.CompleteRow();
            }

            return context.Finish();
        }

        public RasterImage Decode(Stream stream, DecodeRequest request)
        {
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            return Decode(copy.ToArray(), request);
        }
    }
}
