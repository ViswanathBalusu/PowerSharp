// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>Font collections: the <c>ttcf</c> header versions 1 and 2 and the faces that share tables (T12.01.01, FR-LYT-002, FR-LYT-003).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class FontCollectionHeaderTests
{
    private const string FileName = "test.ttc";

    private static readonly byte[] s_shared = SfntTestFonts.Pattern(64, 40);

    private static IReadOnlyList<IReadOnlyList<(string Tag, byte[] Data)>> TwoFaces()
    {
        byte[] shared = s_shared;
        return
        [
            [("glyf", shared), ("head", SfntTestFonts.Pattern(54, 1)), ("name", SfntTestFonts.Pattern(10, 2))],
            [("glyf", shared), ("head", SfntTestFonts.Pattern(54, 3)), ("cmap", SfntTestFonts.Pattern(12, 4))],
        ];
    }

    private static TableSource Source(byte[] bytes, DiagnosticsReporter reporter)
    {
        return TableSource.FromMemory(bytes, reporter, FileName);
    }

    private static void AssertUnusable(byte[] bytes, string expectedText, bool unsupported = false)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        TableSource source = Source(bytes, reporter);

        PowerSharpException exception = unsupported
            ? Assert.ThrowsExactly<UnsupportedFormatException>(() => FontCollectionHeader.Parse(source, reporter))
            : Assert.ThrowsExactly<CorruptDocumentException>(() => FontCollectionHeader.Parse(source, reporter));

        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.Contains(expectedText, exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    private static byte[] Header(int major, uint faceCount, int minor = 0, int extra = 0)
    {
        byte[] bytes = new byte[12 + extra];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, SfntTag.TrueTypeCollection);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(4), (ushort)major);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(6), (ushort)minor);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(8), faceCount);
        return bytes;
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_Version1_ListsTheFaceDirectories()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces());
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var header = FontCollectionHeader.Parse(Source(bytes, reporter), reporter);

        Assert.AreEqual(1, header.MajorVersion);
        Assert.AreEqual(0, header.MinorVersion);
        Assert.AreEqual(2, header.FaceCount);
        Assert.AreEqual(12u + 8, header.FaceOffsets[0], "The first directory follows the header.");
        Assert.AreEqual(12u + 8 + 12 + (16 * 3), header.FaceOffsets[1]);
        Assert.AreEqual(0u, header.SignatureTag);
        Assert.IsFalse(header.HasSignatureBlock);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_Version2_ReadsTheSignatureFields()
    {
        byte[] signed = SfntTestFonts.Collection(2, TwoFaces(), signature: true);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var header = FontCollectionHeader.Parse(Source(signed, reporter), reporter);

        Assert.AreEqual(2, header.MajorVersion);
        Assert.AreEqual(2, header.FaceCount);
        Assert.AreEqual(SfntTag.Dsig, header.SignatureTag);
        Assert.AreEqual(4u, header.SignatureLength);
        Assert.AreEqual((uint)(signed.Length - 4), header.SignatureOffset);
        Assert.IsTrue(header.HasSignatureBlock);

        var unsigned = FontCollectionHeader.Parse(Source(SfntTestFonts.Collection(2, TwoFaces()), reporter), reporter);
        Assert.AreEqual(0u, unsigned.SignatureTag);
        Assert.IsFalse(unsigned.HasSignatureBlock);
        Assert.AreEqual(2, unsigned.FaceCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_SignatureBlockOutsideTheFile_IsNotAnnounced()
    {
        byte[] bytes = SfntTestFonts.Collection(2, TwoFaces(), signature: true);
        int signatureOffsetField = 12 + 8 + 8;
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(signatureOffsetField), (uint)bytes.Length - 2);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        var header = FontCollectionHeader.Parse(Source(bytes, reporter), reporter);

        Assert.AreEqual(SfntTag.Dsig, header.SignatureTag);
        Assert.IsFalse(header.HasSignatureBlock);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_Version2WithCutOffSignatureFields_IsReadWithoutASignatureAndReported()
    {
        byte[] bytes = Header(2, 1, extra: 4);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var header = FontCollectionHeader.Parse(Source(bytes, reporter), reporter);

        Assert.AreEqual(1, header.FaceCount);
        Assert.IsFalse(header.HasSignatureBlock);
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(1, faults);
        Assert.AreEqual("ttcf", faults[0].Location?.RecordPath);
        Assert.AreEqual(16L, faults[0].Location?.ByteOffset);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_AnyMinorVersionOfAKnownMajorVersion_IsRead()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        Assert.AreEqual(1, FontCollectionHeader.Parse(Source(Header(1, 1, minor: 7, extra: 4), reporter), reporter).FaceCount);
        Assert.AreEqual(1, FontCollectionHeader.Parse(Source(Header(2, 1, minor: 1, extra: 16), reporter), reporter).FaceCount);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    [DataRow(0)]
    [DataRow(3)]
    [DataRow(0xFFFF)]
    public void Parse_UnknownMajorVersion_IsUnsupported(int major)
    {
        AssertUnusable(Header(major, 1, extra: 16), "is not supported", unsupported: true);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_NotACollection_IsUnsupported()
    {
        AssertUnusable(SfntTestFonts.Raw(SfntTestFonts.TrueType, 0, [], new byte[16]), "not a font collection", unsupported: true);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    [Requirement("FR-LYT-430")]
    public void Parse_TruncatedHeaderNoFacesOrHostileCounts_AreCorrupt()
    {
        AssertUnusable(Header(1, 1)[..11], "shorter than the collection header");
        AssertUnusable(Header(1, 0, extra: 8), "lists no fonts");
        AssertUnusable(Header(1, 3, extra: 8), "list of font offsets is truncated");
        AssertUnusable(Header(1, FontCollectionHeader.MaxFaces + 1, extra: 4 * (FontCollectionHeader.MaxFaces + 1)), "more fonts than the limit");

        // A count that would need 16 GiB of offsets: no allocation, a limit error.
        AssertUnusable(Header(1, uint.MaxValue, extra: 64), "more fonts than the limit");
        AssertUnusable(Header(2, 0x4000_0000, extra: 64), "more fonts than the limit");
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Parse_TheMaximumNumberOfFaces_IsRead()
    {
        byte[] bytes = Header(1, FontCollectionHeader.MaxFaces, extra: 4 * FontCollectionHeader.MaxFaces);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var header = FontCollectionHeader.Parse(Source(bytes, reporter), reporter);

        Assert.AreEqual(4096, header.FaceCount);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void IsCollection_LooksAtTheFirstFourBytes()
    {
        Assert.IsTrue(FontCollectionHeader.IsCollection("ttcf"u8));
        Assert.IsTrue(FontCollectionHeader.IsCollection("ttcf\0\u0001"u8));
        Assert.IsFalse(FontCollectionHeader.IsCollection("ttc"u8));
        Assert.IsFalse(FontCollectionHeader.IsCollection("OTTO"u8));
        Assert.IsFalse(FontCollectionHeader.IsCollection(default));
    }

    // ------------------------------------------------------------------ faces

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Open_EveryFaceByIndex_ExposesItsOwnTablesAndSharesTheOthers()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces());
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        TableSource source = Source(bytes, reporter);

        Assert.AreEqual(2, SfntDirectory.CountFaces(source, reporter));
        var first = SfntDirectory.Open(source, 0, reporter);
        var second = SfntDirectory.Open(source, 1, reporter);

        Assert.AreEqual(0, first.FaceIndex);
        Assert.AreEqual(1, second.FaceIndex);
        Assert.AreEqual(3, first.Count);
        Assert.AreEqual(3, second.Count);
        Assert.IsTrue(first.Contains(SfntTag.Name));
        Assert.IsFalse(second.Contains(SfntTag.Name));
        Assert.IsTrue(second.Contains(SfntTag.Cmap));
        Assert.IsFalse(first.Contains(SfntTag.Cmap));

        Assert.IsTrue(first.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> head0));
        Assert.IsTrue(second.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> head1));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(54, 1), head0.ToArray());
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(54, 3), head1.ToArray());

        Assert.IsTrue(first.TryGetRecord(SfntTag.Glyf, out SfntTableRecord glyf0));
        Assert.IsTrue(second.TryGetRecord(SfntTag.Glyf, out SfntTableRecord glyf1));
        Assert.AreEqual(glyf0.Offset, glyf1.Offset, "The shared table is stored once.");
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    [Requirement("FR-LYT-003")]
    public void Open_FacesOfACollection_ShareTheLoadedTableData()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces());
        var blob = new CountingBlob(bytes);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var source = TableSource.FromBlob(blob, reporter, FileName);
        var first = SfntDirectory.Open(source, 0, reporter);
        var second = SfntDirectory.Open(source, 1, reporter);
        long opened = blob.BytesRead;

        Assert.IsTrue(first.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> a));
        long afterFirst = blob.BytesRead;
        Assert.IsTrue(second.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> b));

        Assert.AreEqual(opened + 64, afterFirst);
        Assert.AreEqual(afterFirst, blob.BytesRead, "The second face reuses the data that the first one loaded.");
        Assert.IsTrue(MemoryMarshal.TryGetArray(a, out ArraySegment<byte> segmentA));
        Assert.IsTrue(MemoryMarshal.TryGetArray(b, out ArraySegment<byte> segmentB));
        Assert.AreSame(segmentA.Array, segmentB.Array);
        CollectionAssert.AreEqual(s_shared, a.ToArray());
        Assert.IsLessThan(bytes.Length, blob.BytesRead);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Open_FaceIndexOutsideTheCollection_IsAnArgumentError()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces());
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        TableSource source = Source(bytes, reporter);

        Assert.Throws<ArgumentOutOfRangeException>(() => SfntDirectory.Open(source, 2, reporter));
        Assert.Throws<ArgumentOutOfRangeException>(() => SfntDirectory.Open(source, -1, reporter));
        Assert.Throws<ArgumentOutOfRangeException>(() => SfntDirectory.Open(source, int.MaxValue, reporter));
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Open_FaceOffsetOutsideTheFile_MakesOnlyThatFaceUnusable()
    {
        uint[] offsets = [20, 0xFFFFFFF0, 0xFFFFFFFF];
        List<IReadOnlyList<(string Tag, byte[] Data)>> faces = [TwoFaces()[0], TwoFaces()[0], TwoFaces()[0]];
        byte[] bytes = SfntTestFonts.Collection(1, faces, faceOffsetOverrides: offsets);
        BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(12), 12 + 12);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        TableSource source = Source(bytes, reporter);

        Assert.AreEqual(3, SfntDirectory.CountFaces(source, reporter));
        Assert.AreEqual(3, SfntDirectory.Open(source, 0, reporter).Count);
        foreach (int index in new[] { 1, 2 })
        {
            CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => SfntDirectory.Open(source, index, reporter));
            Assert.AreEqual("PS1201", exception.Code.Value);
        }

        // Equal failures are de-duplicated by the reporter (the template of PS1201 has no placeholders), so one diagnostic is delivered.
        Assert.IsGreaterThanOrEqualTo(1, SfntTestFonts.Of(sink, "PS1201").Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Open_FaceOffsetThatPointsAtTheCollectionHeader_IsRejectedNotFollowed()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces(), faceOffsetOverrides: [0, 0]);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => SfntDirectory.Open(Source(bytes, reporter), 0, reporter));

        Assert.Contains("collection", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    public void Open_ATableOfAFaceBeyondTheFile_IsDroppedWithPs1202()
    {
        byte[] bytes = SfntTestFonts.Collection(1, TwoFaces());
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var face = SfntDirectory.Open(Source(bytes[..^20], reporter), 1, reporter);

        Assert.IsLessThan(3, face.Count);
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.IsGreaterThanOrEqualTo(1, faults.Count);
        Assert.StartsWith("face 1/", faults[0].Location?.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-002")]
    [Requirement("FR-LYT-430")]
    public void Open_EveryTruncationOfACollection_OnlyEverThrowsPowerSharpExceptions()
    {
        byte[] bytes = SfntTestFonts.Collection(2, TwoFaces(), signature: true);
        for (int length = 0; length < bytes.Length; length++)
        {
            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            TableSource source = Source(bytes[..length], reporter);
            for (int face = 0; face < 2; face++)
            {
                try
                {
                    var directory = SfntDirectory.Open(source, face, reporter);
                    foreach (SfntTableRecord record in directory.Records)
                    {
                        Assert.IsLessThanOrEqualTo(length, record.End);
                    }
                }
                catch (PowerSharpException exception)
                {
                    Assert.AreEqual("PS1201", exception.Code.Value);
                }
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void Open_RandomlyDamagedCollections_OnlyEverThrowPowerSharpExceptions()
    {
        byte[] original = SfntTestFonts.Collection(2, TwoFaces(), signature: true);
        var random = new Random(120102);
        for (int iteration = 0; iteration < 3000; iteration++)
        {
            byte[] bytes = (byte[])original.Clone();
            int changes = random.Next(1, 5);
            for (int change = 0; change < changes; change++)
            {
                bytes[random.Next(0, random.Next(2) == 0 ? 90 : bytes.Length)] = (byte)random.Next(256);
            }

            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            try
            {
                TableSource source = Source(bytes, reporter);
                int count = SfntDirectory.CountFaces(source, reporter);
                Assert.IsInRange(1, FontCollectionHeader.MaxFaces, count);
                for (int face = 0; face < Math.Min(count, 4); face++)
                {
                    try
                    {
                        var directory = SfntDirectory.Open(source, face, reporter);
                        foreach (SfntTableRecord record in directory.Records)
                        {
                            Assert.IsLessThanOrEqualTo(bytes.Length, record.End);
                        }
                    }
                    catch (PowerSharpException exception)
                    {
                        Assert.AreEqual("PS1201", exception.Code.Value);
                    }
                }
            }
            catch (PowerSharpException exception)
            {
                Assert.AreEqual("PS1201", exception.Code.Value);
            }
        }
    }
}
