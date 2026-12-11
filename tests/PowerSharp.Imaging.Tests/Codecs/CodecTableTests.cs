// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Imaging.Codecs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs;

/// <summary>
/// Tests of the static codec table, the dispatch of <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions?, CancellationToken)"/>
/// and <see cref="ImageDecodeException"/> (T14.02.02, FR-IMG-190, FR-IMG-191, FR-IMG-193, FR-IMG-197, IR-IMG-006).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-190")]
public sealed class CodecTableTests
{
    private static readonly byte[] s_jpegBytes = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0x01, 0x00, 0x00, 0x01];

    private static ImageCodecTable TableOf(HeaderDecoder? decoder = null, MarkerEncoder? encoder = null)
    {
        return new ImageCodecTable(
            decoder is null ? [] : [decoder],
            encoder is null ? [] : [encoder]);
    }

    // ---- The table ----

    [TestMethod]
    public void Table_ListsOneEntryPerFormatExceptUnknown()
    {
        ImageFormat[] expected = [.. Enum.GetValues<ImageFormat>().Where(static format => format != ImageFormat.Unknown)];

        CollectionAssert.AreEqual(expected, ImageCodecs.All.Select(static entry => entry.Format).ToArray());
        foreach (ImageFormat format in expected)
        {
            ImageCodecInfo entry = ImageCodecs.Get(format);
            Assert.AreEqual(format, entry.Format);
            Assert.AreEqual(entry.CanDecode, ImageCodecs.CanDecode(format), format.ToString());
            Assert.AreEqual(entry.CanEncode, ImageCodecs.CanEncode(format), format.ToString());
        }
    }

    [TestMethod]
    public void Table_UnknownAndUndefinedFormats_HaveNoEntry()
    {
        Assert.IsFalse(ImageCodecs.CanDecode(ImageFormat.Unknown));
        Assert.IsFalse(ImageCodecs.CanEncode(ImageFormat.Unknown));
        Assert.IsFalse(ImageCodecs.CanDecode((ImageFormat)999));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageCodecs.Get(ImageFormat.Unknown));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ImageCodecs.Get((ImageFormat)999));
    }

    [TestMethod]
    public void Table_FlagsFollowTheRegisteredCodecs()
    {
        ImageCodecTable table = TableOf(new HeaderDecoder(), new MarkerEncoder());

        Assert.IsTrue(table.Entries.Single(static entry => entry.Format == ImageFormat.Png).CanDecode);
        Assert.IsTrue(table.Entries.Single(static entry => entry.Format == ImageFormat.Png).CanEncode);
        Assert.IsFalse(table.Entries.Single(static entry => entry.Format == ImageFormat.Jpeg).CanDecode);
        Assert.IsFalse(table.Entries.Single(static entry => entry.Format == ImageFormat.Jpeg).CanEncode);
        Assert.IsNull(table.GetDecoder(ImageFormat.Jpeg));
        Assert.IsNull(table.GetDecoder(ImageFormat.Unknown));
        Assert.IsNotNull(table.GetEncoder(ImageFormat.Png));
    }

    [TestMethod]
    public void Table_TwoCodecsForOneFormat_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ImageCodecTable([new HeaderDecoder(), new HeaderDecoder()], []));
        Assert.ThrowsExactly<ArgumentException>(() => new ImageCodecTable([], [new MarkerEncoder(), new MarkerEncoder()]));
    }

    // ---- Dispatch ----

    [TestMethod]
    [Requirement("FR-IMG-197")]
    public void Decode_ChoosesTheDecoderByTheBytesNotByTheExtension()
    {
        var decoder = new HeaderDecoder();
        ImageCodecTable table = TableOf(decoder);
        string path = Path.Combine(Path.GetTempPath(), "powersharp-" + Guid.NewGuid().ToString("N") + ".jpg");
        File.WriteAllBytes(path, HeaderDecoder.Bytes(4, 3));
        try
        {
            using FileStream stream = File.OpenRead(path);

            using var image = RasterImage.Decode(stream, null, table, CancellationToken.None);

            Assert.AreEqual(1, decoder.StreamCalls, "PNG bytes in a file named .jpg must go to the PNG decoder.");
            Assert.AreEqual(4, image.Width);
            Assert.AreEqual(3, image.Height);
        }
        finally
        {
            File.Delete(path);
        }
    }

    [TestMethod]
    [Requirement("FR-IMG-197")]
    public void Decode_BytesOfAnotherFormat_AreNotGivenToTheDecoder()
    {
        var decoder = new HeaderDecoder();
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(s_jpegBytes, new DecodeOptions { Diagnostics = sink }, TableOf(decoder), CancellationToken.None));

        Assert.AreEqual(0, decoder.SpanCalls + decoder.StreamCalls);
        Assert.AreEqual(ImageFormat.Jpeg, exception.Format);
    }

    [TestMethod]
    public void Decode_Span_GoesToTheSpanOverloadWithTheRequest()
    {
        var decoder = new HeaderDecoder();

        using var image = RasterImage.Decode(HeaderDecoder.Bytes(5, 2), null, TableOf(decoder), CancellationToken.None);

        Assert.AreEqual(1, decoder.SpanCalls);
        Assert.AreEqual(0, decoder.StreamCalls);
        Assert.AreEqual(PixelFormat.Rgba32, image.PixelFormat);
        Assert.IsNotNull(decoder.Request);
    }

    [TestMethod]
    public void Decode_PublicOverloads_UseTheLibraryTable()
    {
        // Bytes without a signature are refused by the table whatever its codecs are, through both public overloads.
        byte[] bytes = [9, 9, 9, 9, 9, 9, 9, 9, 9, 9];
        ImageDecodeException fromSpan = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(bytes));
        using var stream = new MemoryStream(bytes);
        ImageDecodeException fromStream = Assert.ThrowsExactly<ImageDecodeException>(() => RasterImage.Decode(stream));

        Assert.AreEqual(ImageFormat.Unknown, fromSpan.Format);
        Assert.AreEqual(ImageFormat.Unknown, fromStream.Format);
    }

    [TestMethod]
    public void Decode_UnknownBytes_ReportsPs1404ThenThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Diagnostics = sink };

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, options, TableOf(new HeaderDecoder()), CancellationToken.None));

        Assert.AreEqual(ImageFormat.Unknown, exception.Format);
        Assert.AreEqual("PS1404", exception.Code.Value);
        Assert.IsNull(exception.Offset);
        Assert.IsFalse(string.IsNullOrWhiteSpace(exception.Reason));
        Assert.IsInstanceOfType<PowerSharpException>(exception);
        Assert.IsTrue(sink.Diagnostics.Any(static diagnostic => diagnostic.Code.Value == "PS1404"), "PS1404 must be reported before the throw (FR-DIA-112).");
    }

    [TestMethod]
    public void Decode_FormatWithoutADecoder_NamesTheFormat()
    {
        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(HeaderDecoder.Bytes(1, 1), null, TableOf(), CancellationToken.None));

        Assert.AreEqual(ImageFormat.Png, exception.Format);
        Assert.AreEqual("PS1404", exception.Code.Value);
    }

    [TestMethod]
    public void Decode_CancelledToken_ThrowsBeforeTheDecoderRuns()
    {
        var decoder = new HeaderDecoder();
        using var cancel = new CancellationTokenSource();
        cancel.Cancel();

        Assert.ThrowsExactly<OperationCanceledException>(
            () => RasterImage.Decode(HeaderDecoder.Bytes(1, 1), null, TableOf(decoder), cancel.Token));
        using var stream = new MemoryStream(HeaderDecoder.Bytes(1, 1));
        Assert.ThrowsExactly<OperationCanceledException>(
            () => RasterImage.Decode(stream, null, TableOf(decoder), cancel.Token));

        Assert.AreEqual(0, decoder.SpanCalls + decoder.StreamCalls);
    }

    [TestMethod]
    public void Decode_StreamArguments_AreChecked()
    {
        ImageCodecTable table = TableOf(new HeaderDecoder());
        using var closed = new MemoryStream();
        closed.Dispose();

        Assert.ThrowsExactly<ArgumentNullException>(() => RasterImage.Decode((Stream)null!, null, table, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentException>(() => RasterImage.Decode(closed, null, table, CancellationToken.None));
    }

    // ---- Streams ----

    [TestMethod]
    public void Decode_SeekableStream_IsRewoundToItsStartPosition()
    {
        var decoder = new HeaderDecoder();
        byte[] image = HeaderDecoder.Bytes(2, 2, extra: 20);
        byte[] file = [.. new byte[5], .. image];
        using var stream = new MemoryStream(file) { Position = 5 };

        using var decoded = RasterImage.Decode(stream, null, TableOf(decoder), CancellationToken.None);

        CollectionAssert.AreEqual(image, decoder.StreamBytes);
        Assert.AreEqual(2, decoded.Width);
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(7)]
    [DataRow(4096)]
    public void Decode_ForwardOnlyStream_ReplaysTheSniffedBytesAndContinues(int chunk)
    {
        // Longer than the 64 KiB that are read to sniff, so the decoder must see the replayed head and then the rest.
        var decoder = new HeaderDecoder();
        byte[] image = HeaderDecoder.Bytes(3, 3, extra: 70_000);
        using var stream = new ForwardOnlyStream(image, chunk);

        using var decoded = RasterImage.Decode(stream, null, TableOf(decoder), CancellationToken.None);

        CollectionAssert.AreEqual(image, decoder.StreamBytes);
        Assert.AreEqual(3, decoded.Width);
    }

    [TestMethod]
    public void Decode_ReplayStream_IsReadOnlyAndForwardOnly()
    {
        byte[] head = [1, 2, 3, 4];
        using var inner = new MemoryStream([5, 6]);
        using var replay = new ReplayStream(head, 3, inner);
        byte[] buffer = new byte[10];

        Assert.IsTrue(replay.CanRead);
        Assert.IsFalse(replay.CanSeek);
        Assert.IsFalse(replay.CanWrite);
        Assert.AreEqual(3, replay.Read(buffer, 0, 10));
        Assert.AreEqual(3L, replay.Position);
        Assert.AreEqual(2, replay.Read(buffer, 3, 7));
        Assert.AreEqual(0, replay.Read(buffer, 5, 5));
        CollectionAssert.AreEqual(new byte[] { 1, 2, 3, 5, 6 }, buffer[..5]);
        Assert.ThrowsExactly<NotSupportedException>(() => replay.Seek(0, SeekOrigin.Begin));
        Assert.ThrowsExactly<NotSupportedException>(() => replay.Write(buffer, 0, 1));
        Assert.ThrowsExactly<NotSupportedException>(() => _ = replay.Length);
        Assert.IsTrue(inner.CanRead, "Disposing the replay stream must leave the inner stream open.");
    }

    // ---- Failures of a decoder ----

    [TestMethod]
    [Requirement("FR-IMG-193")]
    public void RequestFail_ReportsPs1402WithTheOffsetThenThrows()
    {
        var sink = new CollectingDiagnosticsSink();
        var options = new DecodeOptions { Diagnostics = sink };
        byte[] cutOff = HeaderDecoder.Bytes(1, 1)[..12];

        ImageDecodeException exception = Assert.ThrowsExactly<ImageDecodeException>(
            () => RasterImage.Decode(cutOff, options, TableOf(new HeaderDecoder()), CancellationToken.None));

        Assert.AreEqual(ImageFormat.Png, exception.Format);
        Assert.AreEqual(12L, exception.Offset);
        Assert.AreEqual("The header is cut off.", exception.Reason);
        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(12L, exception.Location?.ByteOffset);
        Diagnostic reported = sink.Diagnostics.Single(static diagnostic => diagnostic.Code.Value == "PS1402");
        Assert.AreEqual(12L, reported.Location?.ByteOffset);
    }

    // ---- ImageDecodeException ----

    [TestMethod]
    [Requirement("IR-IMG-006")]
    public void ImageDecodeException_CarriesFormatOffsetAndReason()
    {
        var inner = new InvalidOperationException("inner");
        var exception = new ImageDecodeException(DiagnosticCode.Parse("PS1402"), ImageFormat.Tiff, "The strip table is empty.", 1234, inner);

        Assert.IsInstanceOfType<PowerSharpException>(exception);
        Assert.AreEqual(ImageFormat.Tiff, exception.Format);
        Assert.AreEqual(1234L, exception.Offset);
        Assert.AreEqual("The strip table is empty.", exception.Reason);
        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(1234L, exception.Location?.ByteOffset);
        Assert.AreSame(inner, exception.InnerException);
        Assert.AreEqual("The Tiff image cannot be decoded: The strip table is empty. (offset 1234)", exception.Message);
    }

    [TestMethod]
    public void ImageDecodeException_WithoutAnOffset_HasNoLocation()
    {
        var exception = new ImageDecodeException(DiagnosticCode.Parse("PS1404"), ImageFormat.Unknown, "No signature.");

        Assert.IsNull(exception.Offset);
        Assert.IsNull(exception.Location);
        Assert.AreEqual("The Unknown image cannot be decoded: No signature.", exception.Message);
    }

    [TestMethod]
    public void ImageDecodeException_InvalidArguments_Throw()
    {
        var code = DiagnosticCode.Parse("PS1402");

        Assert.ThrowsExactly<ArgumentNullException>(() => new ImageDecodeException(code, ImageFormat.Png, null!));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ImageDecodeException(code, ImageFormat.Png, "x", -1));
        Assert.ThrowsExactly<ArgumentException>(() => new ImageDecodeException(default, ImageFormat.Png, "x"));
    }

    // ---- Encoders ----

    [TestMethod]
    public void Encode_ChoosesTheEncoderByTheFormatOfTheOptions()
    {
        var encoder = new MarkerEncoder();
        using var image = RasterImage.Create(2, 2, PixelFormat.Rgba32);
        using var output = new MemoryStream();

        image.Encode(output, new MarkerOptions(ImageFormat.Png), TableOf(encoder: encoder), CancellationToken.None);

        Assert.AreEqual(1, encoder.Calls);
        CollectionAssert.AreEqual(new byte[] { 0x42 }, output.ToArray());
    }

    [TestMethod]
    public void Encode_FormatWithoutAnEncoder_ReportsPs1404ThenThrows()
    {
        using var image = RasterImage.Create(2, 2, PixelFormat.Rgba32);
        using var output = new MemoryStream();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => image.Encode(output, new MarkerOptions(ImageFormat.Gif), TableOf(encoder: new MarkerEncoder()), CancellationToken.None));

        Assert.AreEqual("PS1404", exception.Code.Value);
        Assert.AreEqual(0L, output.Length);
    }

    [TestMethod]
    public void Encode_InvalidArguments_Throw()
    {
        using var image = RasterImage.Create(1, 1, PixelFormat.Gray8);
        using var output = new MemoryStream();
        using var readOnly = new MemoryStream([], writable: false);
        ImageCodecTable table = TableOf(encoder: new MarkerEncoder());

        Assert.ThrowsExactly<ArgumentNullException>(() => image.Encode(null!, new MarkerOptions(ImageFormat.Png), table, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentNullException>(() => image.Encode(output, null!, table, CancellationToken.None));
        Assert.ThrowsExactly<ArgumentException>(() => image.Encode(readOnly, new MarkerOptions(ImageFormat.Png), table, CancellationToken.None));
        image.Dispose();
        Assert.ThrowsExactly<ObjectDisposedException>(() => image.Encode(output, new MarkerOptions(ImageFormat.Png), table, CancellationToken.None));
    }
}
