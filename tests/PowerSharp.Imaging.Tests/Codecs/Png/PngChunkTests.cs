// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Png;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Testing;

namespace PowerSharp.Imaging.Tests.Codecs.Png;

/// <summary>
/// Tests of the PNG chunk reader, IHDR validation, PLTE and tRNS rules and CRC verification (T14.02.04, FR-IMG-210..212, FR-IMG-216,
/// FR-IMG-217, FR-IMG-224). The files are built in code. Where PngSuite has a file for a case (the <c>x*</c> files that must fail:
/// <c>xs1n0g01</c> to <c>xsdn0g01</c> signature damage, <c>xhdn0g08</c> IHDR CRC, <c>xcrn0g04</c> and <c>xcsn0g01</c> CRC, <c>xc1n0g08</c>
/// and <c>xc9n2c08</c> colour type, <c>xd0n2c08</c>, <c>xd3n2c08</c> and <c>xd9n2c08</c> bit depth, <c>xdtn0g01</c> missing IDAT), the
/// test named after it builds the same defect.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMG-210")]
public sealed class PngChunkTests
{
    private static readonly string[] s_ps1403 = ["PS1403"];

    private static readonly string[] s_ps1404 = ["PS1404"];

    private sealed record ReadResult(
        PngHeader Header,
        byte[] Palette,
        byte[] PaletteAlpha,
        PngTransparentColor? Transparent,
        List<PngChunk> Chunks,
        List<byte[]> Data,
        PngReadEnd End,
        string? Reason,
        long? EndOffset,
        bool HasImageData)
    {
        public string[] Types => [.. Chunks.Select(static chunk => PngChunkType.ToText(chunk.Type))];
    }

    private static ReadResult ReadAll(byte[] file, CollectingDiagnosticsSink sink)
    {
        using var request = DecodeRequest.Create(new DecodeOptions { Diagnostics = sink }, CancellationToken.None);
        var reader = new PngChunkReader(file, request);
        List<PngChunk> chunks = [];
        List<byte[]> data = [];
        while (reader.TryRead(out PngChunk chunk))
        {
            chunks.Add(chunk);
            data.Add(reader.GetData(chunk).ToArray());
        }

        return new ReadResult(
            reader.Header,
            reader.Palette.ToArray(),
            reader.PaletteAlpha.ToArray(),
            reader.TransparentColor,
            chunks,
            data,
            reader.End,
            reader.EndReason,
            reader.EndOffset,
            reader.HasImageData);
    }

    private static ReadResult ReadAll(byte[] file)
    {
        return ReadAll(file, new CollectingDiagnosticsSink());
    }

    private static ImageDecodeException AssertFails(byte[] file, CollectingDiagnosticsSink sink)
    {
        return Assert.ThrowsExactly<ImageDecodeException>(() => ReadAll(file, sink));
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static diagnostic => diagnostic.Code.Value)];
    }

    private static void AssertTypes(ReadResult result, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, result.Types);
    }

    private static void AssertCodes(CollectingDiagnosticsSink sink, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, Codes(sink));
    }

    private static void AssertBytes(byte[] actual, params byte[] expected)
    {
        CollectionAssert.AreEqual(expected, actual);
    }

    private static byte[] Ancillary(string type = "tEXt")
    {
        return PngBytes.Chunk(type, "Comment\0hello"u8);
    }

    // ---- Signature (xs1n0g01, xs2n0g01, xs4n0g01, xsdn0g01) ----

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(3)]
    [DataRow(4)]
    [DataRow(5)]
    [DataRow(6)]
    [DataRow(7)]
    public void Constructor_AnyDamagedSignatureByte_FailsWithPs1402AtOffsetZero(int index)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(1, 1, 8, 0), PngBytes.Idat(), PngBytes.Iend());
        file[index] ^= 0x01;
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = AssertFails(file, sink);

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(ImageFormat.Png, exception.Format);
        Assert.AreEqual(0L, exception.Offset);
        AssertCodes(sink, "PS1402");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(7)]
    [DataRow(8)]
    [DataRow(15)]
    [DataRow(32)]
    public void Constructor_DataEndsBeforeTheFirstChunkIsComplete_FailsWithPs1402(int length)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(1, 1, 8, 0), PngBytes.Idat(), PngBytes.Iend()).AsSpan(0, length).ToArray();

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
    }

    [TestMethod]
    public void Constructor_FirstChunkIsNotIhdr_FailsWithPs1402()
    {
        byte[] file = PngBytes.File(PngBytes.Plte(2), PngBytes.Ihdr(1, 1, 8, 3), PngBytes.Idat(), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(8L, exception.Offset);
    }

    // ---- IHDR (xc1n0g08, xc9n2c08, xd0n2c08, xd3n2c08, xd9n2c08) ----

    [TestMethod]
    [DataRow(0, 1)]
    [DataRow(0, 2)]
    [DataRow(0, 4)]
    [DataRow(0, 8)]
    [DataRow(0, 16)]
    [DataRow(2, 8)]
    [DataRow(2, 16)]
    [DataRow(3, 1)]
    [DataRow(3, 2)]
    [DataRow(3, 4)]
    [DataRow(3, 8)]
    [DataRow(4, 8)]
    [DataRow(4, 16)]
    [DataRow(6, 8)]
    [DataRow(6, 16)]
    public void Constructor_EveryPermittedColorTypeAndBitDepth_ReadsTheHeader(int colorType, int depth)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(7, 5, (byte)depth, (byte)colorType), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.AreEqual(7, result.Header.Width);
        Assert.AreEqual(5, result.Header.Height);
        Assert.AreEqual(depth, result.Header.BitDepth);
        Assert.AreEqual((PngColorType)colorType, result.Header.ColorType);
        Assert.IsFalse(result.Header.IsInterlaced);
        Assert.AreEqual(PngReadEnd.Complete, result.End);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [DataRow(0, 0)]
    [DataRow(0, 3)]
    [DataRow(0, 32)]
    [DataRow(2, 0)]
    [DataRow(2, 1)]
    [DataRow(2, 3)]
    [DataRow(2, 4)]
    [DataRow(2, 99)]
    [DataRow(3, 16)]
    [DataRow(3, 0)]
    [DataRow(4, 4)]
    [DataRow(4, 1)]
    [DataRow(6, 4)]
    [DataRow(6, 2)]
    public void Constructor_BitDepthTheColorTypeDoesNotPermit_FailsWithPs1402(int colorType, int depth)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(7, 5, (byte)depth, (byte)colorType), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = AssertFails(file, sink);

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(8L + 8 + 8, exception.Offset);
        AssertCodes(sink, "PS1402");
    }

    [TestMethod]
    [DataRow(1)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    [DataRow(255)]
    public void Constructor_UndefinedColorType_FailsWithPs1402(int colorType)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(7, 5, 8, (byte)colorType), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.Contains("colour type", exception.Reason);
    }

    [TestMethod]
    [DataRow(1, 0, 0)]
    [DataRow(0, 1, 0)]
    [DataRow(0, 0, 2)]
    [DataRow(255, 255, 255)]
    public void Constructor_CompressionFilterOrInterlaceMethodOutOfRange_FailsWithPs1402(int compression, int filter, int interlace)
    {
        byte[] ihdr = PngBytes.Chunk("IHDR", PngBytes.IhdrData(7, 5, 8, 0, (byte)compression, (byte)filter, (byte)interlace));
        byte[] file = PngBytes.File(ihdr, PngBytes.Idat(), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
    }

    [TestMethod]
    [DataRow(0u, 5u)]
    [DataRow(5u, 0u)]
    [DataRow(0x80000000u, 5u)]
    [DataRow(5u, 0x80000000u)]
    [DataRow(uint.MaxValue, uint.MaxValue)]
    public void Constructor_SizeOutsideOneToTwoToThe31Minus1_FailsWithPs1402(uint width, uint height)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(width, height, 8, 0), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
    }

    [TestMethod]
    public void Constructor_LargestSize_IsAcceptedBecauseTheLimitsAreTheDecodersConcern()
    {
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(int.MaxValue, int.MaxValue, 16, 6, 1), PngBytes.Iend()));

        Assert.AreEqual(int.MaxValue, result.Header.Width);
        Assert.AreEqual(int.MaxValue, result.Header.Height);
        Assert.IsTrue(result.Header.IsInterlaced);
    }

    [TestMethod]
    public void Constructor_IhdrWithTheWrongLength_FailsWithPs1402()
    {
        byte[] file = PngBytes.File(PngBytes.Chunk("IHDR", PngBytes.IhdrData(7, 5, 8, 0).AsSpan(0, 12)), PngBytes.Idat(), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
    }

    [TestMethod]
    public void Constructor_IhdrCrcWrong_ReportsPs1403AndContinues()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(7, 5, 8, 2, badCrc: true), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.AreEqual(7, result.Header.Width);
        AssertTypes(result, "IDAT");
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
        Assert.AreEqual(8L, sink.Diagnostics[0].Location?.ByteOffset);
    }

    // ---- What the header implies ----

    [TestMethod]
    [DataRow(0, 1, 1, 1)]
    [DataRow(0, 8, 1, 1)]
    [DataRow(0, 16, 1, 2)]
    [DataRow(2, 8, 3, 3)]
    [DataRow(2, 16, 3, 6)]
    [DataRow(3, 4, 1, 1)]
    [DataRow(4, 8, 2, 2)]
    [DataRow(6, 8, 4, 4)]
    [DataRow(6, 16, 4, 8)]
    public void PngHeader_FilterUnit_IsTheBytesOfAPixelAtLeastOne(int colorType, int depth, int samples, int expected)
    {
        var header = new PngHeader(8, 8, depth, (PngColorType)colorType, IsInterlaced: false);

        Assert.AreEqual(samples, header.SamplesPerPixel);
        Assert.AreEqual(samples * depth, header.BitsPerPixel);
        Assert.AreEqual(expected, header.FilterUnitBytes);
    }

    [TestMethod]
    public void PngHeader_ImpliedDataLength_CountsAFilterByteAndPackedSamplesPerRow()
    {
        Assert.AreEqual(3L * (1 + 12), new PngHeader(3, 3, 8, PngColorType.TruecolorAlpha, false).ImpliedDataLength);
        Assert.AreEqual(2L * (1 + 2), new PngHeader(9, 2, 1, PngColorType.Grayscale, false).ImpliedDataLength);
        Assert.AreEqual(5L * (1 + 21), new PngHeader(7, 5, 8, PngColorType.Truecolor, false).ImpliedDataLength);
    }

    [TestMethod]
    public void PngHeader_ImpliedDataLength_Adam7SumsTheNonEmptyPasses()
    {
        // 8 x 8 gray, 8 bits: passes of 1x1, 1x1, 2x1, 2x2, 4x2, 4x4 and 8x4 pixels.
        var header = new PngHeader(8, 8, 8, PngColorType.Grayscale, IsInterlaced: true);

        Assert.AreEqual(7, header.PassCount);
        Assert.AreEqual((1, 1), header.GetPassSize(0));
        Assert.AreEqual((1, 1), header.GetPassSize(1));
        Assert.AreEqual((2, 1), header.GetPassSize(2));
        Assert.AreEqual((2, 2), header.GetPassSize(3));
        Assert.AreEqual((4, 2), header.GetPassSize(4));
        Assert.AreEqual((4, 4), header.GetPassSize(5));
        Assert.AreEqual((8, 4), header.GetPassSize(6));
        Assert.AreEqual(2L + 2 + 3 + 6 + 10 + 20 + 36, header.ImpliedDataLength);
    }

    [TestMethod]
    public void PngHeader_ImpliedDataLength_Adam7SkipsEmptyPasses()
    {
        var header = new PngHeader(1, 1, 8, PngColorType.Grayscale, IsInterlaced: true);

        Assert.AreEqual(2L, header.ImpliedDataLength);
        Assert.AreEqual((1, 1), header.GetPassSize(0));
        for (int pass = 1; pass < 7; pass++)
        {
            (int width, int height) = header.GetPassSize(pass);
            Assert.IsTrue(width == 0 || height == 0, $"Pass {pass} must be empty.");
        }
    }

    [TestMethod]
    public void PngHeader_ImpliedDataLength_SaturatesInsteadOfOverflowing()
    {
        var header = new PngHeader(int.MaxValue, int.MaxValue, 16, PngColorType.TruecolorAlpha, IsInterlaced: false);

        Assert.AreEqual(long.MaxValue, header.ImpliedDataLength);
    }

    [TestMethod]
    public void PngHeader_GetPassSize_OutsideThePasses_Throws()
    {
        var plain = new PngHeader(8, 8, 8, PngColorType.Grayscale, IsInterlaced: false);

        Assert.AreEqual((8, 8), plain.GetPassSize(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plain.GetPassSize(1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => plain.GetPassSize(-1));
    }

    // ---- Chunks in order ----

    [TestMethod]
    public void TryRead_DeliversImageDataAndKnownChunksInOrderAndStopsAtIend()
    {
        byte[] file = PngBytes.File(
            PngBytes.Ihdr(2, 2, 8, 2),
            PngBytes.Chunk("gAMA", [0, 1, 0x8E, 0x8F]),
            Ancillary("tEXt"),
            PngBytes.Idat(3),
            PngBytes.Idat(5),
            PngBytes.Iend(),
            [1, 2, 3, 4, 5, 6, 7, 8, 9]);
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "gAMA", "tEXt", "IDAT", "IDAT");
        AssertBytes(result.Data[2], 1, 2, 3);
        AssertBytes(result.Data[3], 1, 2, 3, 4, 5);
        Assert.IsTrue(result.Chunks.All(static chunk => chunk.HasValidCrc && !chunk.IsTruncated));
        Assert.AreEqual(PngReadEnd.Complete, result.End);
        Assert.IsNull(result.Reason);
        Assert.IsNull(result.EndOffset);
        Assert.IsTrue(result.HasImageData);
        Assert.IsEmpty(Codes(sink));
        Assert.AreEqual(8L + 25, result.Chunks[0].Offset);
    }

    [TestMethod]
    public void TryRead_AfterTheEnd_KeepsReturningFalse()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        var reader = new PngChunkReader(PngBytes.File(PngBytes.Ihdr(1, 1, 8, 0), PngBytes.Idat(), PngBytes.Iend()), request);

        Assert.IsTrue(reader.TryRead(out _));
        Assert.IsFalse(reader.TryRead(out _));
        Assert.IsFalse(reader.TryRead(out PngChunk chunk));
        Assert.AreEqual(default(PngChunk), chunk);
        Assert.AreEqual(PngReadEnd.Complete, reader.End);
    }

    [TestMethod]
    public void TryRead_NoImageData_EndsWithoutAnIdatChunk()
    {
        // PngSuite xdtn0g01: the IDAT chunk is missing. The decoder sees HasImageData false and fails with no row decoded.
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(32, 32, 1, 0), PngBytes.Iend()));

        Assert.IsEmpty(result.Chunks);
        Assert.IsFalse(result.HasImageData);
        Assert.AreEqual(PngReadEnd.Complete, result.End);
    }

    // ---- Unknown chunks (FR-IMG-224) ----

    [TestMethod]
    public void TryRead_UnknownAncillaryChunk_IsSkippedSilently()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), Ancillary("teSt"), Ancillary("prVt"), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "IDAT");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void TryRead_KnownAncillaryChunksOfNoUseToRendering_AreDelivered()
    {
        // sBIT, bKGD, hIST, sPLT, tIME and oFFs are known: the decoder skips them for rendering, and no diagnostic is reported.
        string[] types = ["sBIT", "bKGD", "hIST", "sPLT", "tIME", "oFFs", "pHYs", "cICP", "iCCP", "sRGB", "cHRM", "mDCV", "cLLI", "eXIf", "zTXt", "iTXt", "acTL", "fcTL"];
        byte[][] chunks = [.. types.Select(static type => Ancillary(type))];
        byte[] file = PngBytes.File([PngBytes.Ihdr(2, 2, 8, 0), .. chunks, PngBytes.Idat(), PngBytes.Iend()]);
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        CollectionAssert.AreEqual(types.Append("IDAT").ToArray(), result.Types);
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void TryRead_UnknownCriticalChunk_FailsWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), Ancillary("ABCD"), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = AssertFails(file, sink);

        Assert.AreEqual("PS1404", exception.Code.Value);
        Assert.AreEqual(ImageFormat.Png, exception.Format);
        Assert.AreEqual(8L + 25 + 4, exception.Offset);
        Assert.Contains("ABCD", exception.Reason);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void TryRead_UnknownCriticalChunkWithAWrongCrc_StillFailsWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Chunk("XYZW", [1, 2], badCrc: true), PngBytes.Idat(), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1404", exception.Code.Value);
    }

    [TestMethod]
    public void TryRead_ChunkTypeThatIsNotFourLetters_EndsCorrupt()
    {
        byte[] bad = PngBytes.Chunk("tEXt", [1]);
        bad[6] = (byte)'1';
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(), bad, PngBytes.Idat(), PngBytes.Iend());

        ReadResult result = ReadAll(file);

        AssertTypes(result, "IDAT");
        Assert.AreEqual(PngReadEnd.Corrupt, result.End);
        Assert.AreEqual(8L + 25 + 16 + 4, result.EndOffset);
        Assert.IsNotNull(result.Reason);
    }

    // ---- CRC (FR-IMG-212; xcrn0g04, xcsn0g01) ----

    [TestMethod]
    public void TryRead_CriticalImageDataWithAWrongCrc_IsDeliveredWithPs1403()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(4, badCrc: true), PngBytes.Idat(4, badCrc: true), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "IDAT", "IDAT");
        Assert.IsTrue(result.Chunks.All(static chunk => !chunk.HasValidCrc));
        AssertBytes(result.Data[0], 1, 2, 3, 4);
        CollectionAssert.AreEqual(s_ps1403, Codes(sink), "PS1403 is reported once per chunk type.");
        Assert.AreEqual(8L + 25, sink.Diagnostics[0].Location?.ByteOffset);
    }

    [TestMethod]
    public void TryRead_AncillaryChunkWithAWrongCrc_IsSkippedWithPs1403()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Chunk("tEXt", "a\0b"u8, badCrc: true), Ancillary("pHYs"), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "pHYs", "IDAT");
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    [TestMethod]
    public void TryRead_UnknownAncillaryChunkWithAWrongCrc_IsSkippedWithPs1403()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Chunk("teSt", [1], badCrc: true), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "IDAT");
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    [TestMethod]
    public void TryRead_PaletteWithAWrongCrc_IsUsedWithPs1403()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2, badCrc: true), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.HasCount(6, result.Palette);
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    [TestMethod]
    public void TryRead_TransparencyWithAWrongCrc_IsSkippedWithPs1403()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2), PngBytes.Chunk("tRNS", [0x80], badCrc: true), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.PaletteAlpha);
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    [TestMethod]
    public void TryRead_IendWithAWrongCrc_StillEndsTheImageWithPs1403()
    {
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(), PngBytes.Iend(badCrc: true)), out CollectingDiagnosticsSink sink);

        Assert.AreEqual(PngReadEnd.Complete, result.End);
        CollectionAssert.AreEqual(s_ps1403, Codes(sink));
    }

    private static ReadResult ReadAll(byte[] file, out CollectingDiagnosticsSink sink)
    {
        sink = new CollectingDiagnosticsSink();
        return ReadAll(file, sink);
    }

    // ---- Truncation and oversized chunks ----

    [TestMethod]
    public void TryRead_EveryPrefixOfAFile_NeverThrowsPastTheHeaderAndEndsTruncated()
    {
        byte[] file = PngBytes.File(
            PngBytes.Ihdr(4, 4, 8, 3),
            PngBytes.Plte(3),
            PngBytes.Trns(0x10, 0x20),
            Ancillary("tEXt"),
            PngBytes.Idat(10),
            PngBytes.Idat(10),
            PngBytes.Iend());
        const int HeaderEnd = 8 + 25;

        for (int length = 0; length < file.Length; length++)
        {
            var sink = new CollectingDiagnosticsSink();
            byte[] prefix = file.AsSpan(0, length).ToArray();
            if (length < HeaderEnd)
            {
                ImageDecodeException exception = AssertFails(prefix, sink);
                Assert.AreEqual("PS1402", exception.Code.Value, $"Prefix of {length} bytes.");
                continue;
            }

            ReadResult result = ReadAll(prefix, sink);
            Assert.AreEqual(PngReadEnd.Truncated, result.End, $"Prefix of {length} bytes.");
            Assert.IsNotNull(result.Reason);
            Assert.IsLessThanOrEqualTo(length, (int)result.EndOffset!.Value, $"Prefix of {length} bytes.");
            Assert.IsEmpty(Codes(sink), $"Prefix of {length} bytes.");
        }

        ReadResult whole = ReadAll(file);
        Assert.AreEqual(PngReadEnd.Complete, whole.End);
    }

    [TestMethod]
    public void TryRead_ImageDataCutInsideAChunk_DeliversTheBytesThatArePresent()
    {
        byte[] full = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Idat(10), PngBytes.Iend());
        byte[] file = full.AsSpan(0, 8 + 25 + 8 + 6).ToArray();

        ReadResult result = ReadAll(file);

        PngChunk chunk = result.Chunks.Single();
        Assert.IsTrue(chunk.IsTruncated);
        Assert.IsFalse(chunk.HasValidCrc);
        Assert.AreEqual(6, chunk.Length);
        AssertBytes(result.Data[0], 1, 2, 3, 4, 5, 6);
        Assert.AreEqual(PngReadEnd.Truncated, result.End);
        Assert.AreEqual((long)file.Length, result.EndOffset);
    }

    [TestMethod]
    public void TryRead_ImageDataWhoseCrcIsCutOff_IsDeliveredTruncatedWithAllItsData()
    {
        byte[] full = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Idat(10), PngBytes.Iend());
        byte[] file = full.AsSpan(0, 8 + 25 + 8 + 10 + 2).ToArray();

        ReadResult result = ReadAll(file);

        Assert.AreEqual(10, result.Chunks.Single().Length);
        Assert.IsTrue(result.Chunks[0].IsTruncated);
        Assert.AreEqual(PngReadEnd.Truncated, result.End);
    }

    [TestMethod]
    public void TryRead_ImageDataThatDeclaresMoreThanTheFileHolds_IsDeliveredTruncated()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.ChunkDeclaring(int.MaxValue, "IDAT", [9, 8, 7]));

        ReadResult result = ReadAll(file);

        Assert.AreEqual(3, result.Chunks.Single().Length);
        AssertBytes(result.Data[0], 9, 8, 7);
        Assert.IsTrue(result.Chunks[0].IsTruncated);
        Assert.AreEqual(PngReadEnd.Truncated, result.End);
    }

    [TestMethod]
    public void TryRead_AncillaryChunkThatDeclaresMoreThanTheFileHolds_EndsTruncated()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Idat(), PngBytes.ChunkDeclaring(int.MaxValue, "tEXt", [1, 2, 3]));

        ReadResult result = ReadAll(file);

        AssertTypes(result, "IDAT");
        Assert.AreEqual(PngReadEnd.Truncated, result.End);
    }

    [TestMethod]
    public void TryRead_ChunkLengthAbove2ToThe31Minus1_EndsCorrupt()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Idat(), PngBytes.ChunkDeclaring(0x80000000u, "IDAT", [1, 2, 3]));

        ReadResult result = ReadAll(file);

        AssertTypes(result, "IDAT");
        Assert.AreEqual(PngReadEnd.Corrupt, result.End);
        Assert.AreEqual(8L + 25 + 16, result.EndOffset);
    }

    [TestMethod]
    public void TryRead_CriticalChunkOfOversizedLength_DoesNotAllocateOrFailPastTheData()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(4, 4, 8, 3), PngBytes.ChunkDeclaring(0xFFFFFFFFu, "PLTE", [1, 2, 3]));

        ReadResult result = ReadAll(file);

        Assert.IsEmpty(result.Palette);
        Assert.AreEqual(PngReadEnd.Corrupt, result.End);
    }

    [TestMethod]
    public void TryRead_NoIendAfterCompleteData_EndsTruncated()
    {
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(4, 4, 8, 0), PngBytes.Idat()));

        AssertTypes(result, "IDAT");
        Assert.AreEqual(PngReadEnd.Truncated, result.End);
        Assert.Contains("IEND", result.Reason!);
    }

    // ---- IDAT runs ----

    [TestMethod]
    public void TryRead_IdatAfterAnotherChunk_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(2), Ancillary("tEXt"), PngBytes.Idat(3), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertTypes(result, "IDAT", "tEXt");
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void TryRead_UnknownAncillaryChunkBetweenImageData_EndsTheRun()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(2), Ancillary("teSt"), PngBytes.Idat(3), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.HasCount(1, result.Chunks);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void TryRead_SecondIhdr_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Ihdr(9, 9, 8, 0), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.AreEqual(2, result.Header.Width);
        AssertTypes(result, "IDAT");
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- PLTE (FR-IMG-216) ----

    [TestMethod]
    [DataRow(1)]
    [DataRow(3)]
    [DataRow(16)]
    [DataRow(256)]
    public void Plte_ColorType3_IsKeptAndNotDelivered(int entries)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(entries), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.HasCount(entries * 3, result.Palette);
        Assert.AreEqual((byte)0, result.Palette[0]);
        Assert.AreEqual((byte)7, result.Palette[1]);
        AssertTypes(result, "IDAT");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Plte_ColorType3_MoreEntriesThanTheBitDepthCanIndex_AreKept()
    {
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(2, 2, 2, 3), PngBytes.Plte(8), PngBytes.Idat(), PngBytes.Iend()));

        Assert.HasCount(24, result.Palette);
    }

    [TestMethod]
    public void Plte_ColorType3_PaletteEntryCount_IsThePaletteLengthOverThree()
    {
        using var request = DecodeRequest.Create(null, CancellationToken.None);
        var reader = new PngChunkReader(PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(5), PngBytes.Idat(), PngBytes.Iend()), request);

        Assert.AreEqual(0, reader.PaletteEntryCount);
        Assert.IsTrue(reader.TryRead(out _));
        Assert.AreEqual(5, reader.PaletteEntryCount);
    }

    [TestMethod]
    public void Plte_ColorType3_Missing_FailsAtTheFirstImageData()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ImageDecodeException exception = AssertFails(file, sink);

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(8L + 25, exception.Offset);
        Assert.Contains("PLTE", exception.Reason);
    }

    [TestMethod]
    public void Plte_ColorType3_MissingAndNoImageData_EndsWithoutFailing()
    {
        // With no IDAT there is nothing that needed the palette; the decoder fails for the missing image data.
        ReadResult result = ReadAll(PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Iend()));

        Assert.IsFalse(result.HasImageData);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    [DataRow(769)]
    [DataRow(771)]
    public void Plte_ColorType3_WithInvalidLength_FailsWithPs1402(int length)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Chunk("PLTE", new byte[length]), PngBytes.Idat(), PngBytes.Iend());

        ImageDecodeException exception = AssertFails(file, new CollectingDiagnosticsSink());

        Assert.AreEqual("PS1402", exception.Code.Value);
        Assert.AreEqual(8L + 25, exception.Offset);
    }

    [TestMethod]
    [DataRow(2)]
    [DataRow(6)]
    public void Plte_ColorTypes2And6_IsAcceptedAndIgnoredWithoutADiagnostic(int colorType)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, (byte)colorType), PngBytes.Plte(4), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.Palette);
        AssertTypes(result, "IDAT");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [DataRow(0, 8)]
    [DataRow(4, 8)]
    [DataRow(0, 1)]
    public void Plte_ColorTypes0And4_IsIgnoredWithPs1404(int colorType, int depth)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, (byte)depth, (byte)colorType), PngBytes.Plte(2), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.Palette);
        AssertTypes(result, "IDAT");
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Plte_Repeated_KeepsTheFirstAndReportsPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2), PngBytes.Plte(5), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.HasCount(6, result.Palette);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Plte_AfterImageData_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 2), PngBytes.Idat(), PngBytes.Plte(2), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.Palette);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- tRNS (FR-IMG-217) ----

    [TestMethod]
    public void Trns_ColorType0_GivesTheTransparentGray()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 16, 0), PngBytes.Trns(0x12, 0x34), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.AreEqual(new PngTransparentColor(0x1234, 0x1234, 0x1234), result.Transparent);
        AssertTypes(result, "IDAT");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    [DataRow(1, 0x0001, 1)]
    [DataRow(1, 0x00FF, 1)]
    [DataRow(2, 0x00FE, 2)]
    [DataRow(4, 0x00AB, 0xB)]
    [DataRow(8, 0x01CD, 0xCD)]
    [DataRow(16, 0xBEEF, 0xBEEF)]
    public void Trns_ColorType0_KeepsTheLeastSignificantBitsOfTheBitDepth(int depth, int field, int expected)
    {
        byte[] data = [(byte)(field >> 8), (byte)field];
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, (byte)depth, 0), PngBytes.Trns(data), PngBytes.Idat(), PngBytes.Iend());

        ReadResult result = ReadAll(file);

        Assert.AreEqual((ushort)expected, result.Transparent!.Value.Red);
    }

    [TestMethod]
    public void Trns_ColorType2_GivesTheTransparentColor()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 2), PngBytes.Trns(0, 1, 0, 2, 0, 0xFF), PngBytes.Idat(), PngBytes.Iend());

        ReadResult result = ReadAll(file);

        Assert.AreEqual(new PngTransparentColor(1, 2, 0xFF), result.Transparent);
    }

    [TestMethod]
    [DataRow(0, 8, 0)]
    [DataRow(0, 8, 1)]
    [DataRow(0, 8, 3)]
    [DataRow(2, 8, 2)]
    [DataRow(2, 8, 4)]
    [DataRow(2, 8, 7)]
    public void Trns_ColorTypes0And2_OfTheWrongLength_IsIgnoredWithPs1404(int colorType, int depth, int length)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, (byte)depth, (byte)colorType), PngBytes.Trns(new byte[length]), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsNull(result.Transparent);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Trns_ColorType3_GivesTheAlphaOfTheFirstEntries()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(4), PngBytes.Trns(0, 0x80), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        AssertBytes(result.PaletteAlpha, 0, 0x80);
        Assert.HasCount(12, result.Palette);
        AssertTypes(result, "IDAT");
        Assert.IsEmpty(Codes(sink));
    }

    [TestMethod]
    public void Trns_ColorType3_AsLongAsThePalette_IsAccepted()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2), PngBytes.Trns(5, 6), PngBytes.Idat(), PngBytes.Iend());

        ReadResult result = ReadAll(file);

        AssertBytes(result.PaletteAlpha, 5, 6);
    }

    [TestMethod]
    public void Trns_ColorType3_LongerThanThePalette_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2), PngBytes.Trns(1, 2, 3), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.PaletteAlpha);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Trns_ColorType3_Empty_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Plte(2), PngBytes.Trns(), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.PaletteAlpha);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Trns_ColorType3_BeforePlte_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 3), PngBytes.Trns(1, 2), PngBytes.Plte(4), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsEmpty(result.PaletteAlpha);
        Assert.HasCount(12, result.Palette);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    [DataRow(4, 8)]
    [DataRow(4, 16)]
    [DataRow(6, 8)]
    [DataRow(6, 16)]
    public void Trns_ColorTypes4And6_IsIgnoredWithPs1404(int colorType, int depth)
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, (byte)depth, (byte)colorType), PngBytes.Trns(0, 1, 0, 2, 0, 3), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsNull(result.Transparent);
        Assert.IsEmpty(result.PaletteAlpha);
        AssertTypes(result, "IDAT");
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Trns_AfterImageData_IsIgnoredWithPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Idat(), PngBytes.Trns(0, 1), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.IsNull(result.Transparent);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    [TestMethod]
    public void Trns_Repeated_KeepsTheFirstAndReportsPs1404()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(2, 2, 8, 0), PngBytes.Trns(0, 1), PngBytes.Trns(0, 2), PngBytes.Idat(), PngBytes.Iend());
        var sink = new CollectingDiagnosticsSink();

        ReadResult result = ReadAll(file, sink);

        Assert.AreEqual((ushort)1, result.Transparent!.Value.Red);
        CollectionAssert.AreEqual(s_ps1404, Codes(sink));
    }

    // ---- Chunk types ----

    [TestMethod]
    public void ChunkTypes_ConstantsAreTheirFourLettersAndKnown()
    {
        (uint Value, string Text)[] constants =
        [
            (PngChunkType.Ihdr, "IHDR"), (PngChunkType.Plte, "PLTE"), (PngChunkType.Idat, "IDAT"), (PngChunkType.Iend, "IEND"),
            (PngChunkType.Trns, "tRNS"), (PngChunkType.Cicp, "cICP"), (PngChunkType.Iccp, "iCCP"), (PngChunkType.Srgb, "sRGB"),
            (PngChunkType.Gama, "gAMA"), (PngChunkType.Chrm, "cHRM"), (PngChunkType.Mdcv, "mDCV"), (PngChunkType.Clli, "cLLI"),
            (PngChunkType.Exif, "eXIf"), (PngChunkType.Phys, "pHYs"), (PngChunkType.Text, "tEXt"), (PngChunkType.Ztxt, "zTXt"),
            (PngChunkType.Itxt, "iTXt"), (PngChunkType.Actl, "acTL"), (PngChunkType.Fctl, "fcTL"), (PngChunkType.Fdat, "fdAT"),
        ];

        foreach ((uint value, string text) in constants)
        {
            Assert.AreEqual(text, PngChunkType.ToText(value));
            Assert.IsTrue(PngChunkType.IsWellFormed(value), text);
            Assert.IsTrue(PngChunkType.IsKnown(value), text);
        }

        Assert.IsTrue(PngChunkType.IsCritical(PngChunkType.Ihdr));
        Assert.IsTrue(PngChunkType.IsCritical(PngChunkType.Plte));
        Assert.IsTrue(PngChunkType.IsCritical(PngChunkType.Idat));
        Assert.IsTrue(PngChunkType.IsCritical(PngChunkType.Iend));
        Assert.IsFalse(PngChunkType.IsCritical(PngChunkType.Trns));
        Assert.IsFalse(PngChunkType.IsCritical(PngChunkType.Fdat));
    }

    [TestMethod]
    public void ChunkTypes_WellFormed_NeedsFourLetters()
    {
        Assert.IsTrue(PngChunkType.IsWellFormed(BinaryPrimitives.ReadUInt32BigEndian("aZzA"u8)));
        Assert.IsFalse(PngChunkType.IsWellFormed(BinaryPrimitives.ReadUInt32BigEndian("ab1d"u8)));
        Assert.IsFalse(PngChunkType.IsWellFormed(BinaryPrimitives.ReadUInt32BigEndian("[bcd"u8)));
        Assert.IsFalse(PngChunkType.IsWellFormed(BinaryPrimitives.ReadUInt32BigEndian("ab{d"u8)));
        Assert.IsFalse(PngChunkType.IsWellFormed(0));
        Assert.IsFalse(PngChunkType.IsWellFormed(uint.MaxValue));
        Assert.IsFalse(PngChunkType.IsKnown(BinaryPrimitives.ReadUInt32BigEndian("ABCD"u8)));
    }

    [TestMethod]
    public void Constructor_NullRequest_Throws()
    {
        byte[] file = PngBytes.File(PngBytes.Ihdr(1, 1, 8, 0));

        Assert.ThrowsExactly<ArgumentNullException>(() =>
        {
            _ = new PngChunkReader(file, null!);
        });
    }
}
