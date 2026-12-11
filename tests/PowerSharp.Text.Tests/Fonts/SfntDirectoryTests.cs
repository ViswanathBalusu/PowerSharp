// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Runtime.InteropServices;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Tests.Fonts.OpenType;

namespace PowerSharp.Text.Tests.Fonts;

/// <summary>
/// The sfnt table directory, the table source and the checksums (T12.01.01, FR-LYT-001, FR-LYT-003, chapter 12 sections 4.1 and 6.1.1):
/// single fonts, truncated files, out-of-range, overlapping and duplicate records, lazy loading and the limits. Collections are
/// covered by <c>FontCollectionHeaderTests</c>. Fonts are built byte by byte in <see cref="SfntTestFonts"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class SfntDirectoryTests
{
    private const string FileName = "test.ttf";

    private static readonly string[] s_sortedTags = ["glyf", "head", "maxp", "name"];

    private static readonly string[] s_fileOrderTags = ["name", "head", "glyf", "maxp"];

    private static byte[] HeadTable()
    {
        byte[] head = SfntTestFonts.Pattern(54, 3);
        head[8] = 0xDE;
        head[9] = 0xAD;
        head[10] = 0xBE;
        head[11] = 0xEF;
        return head;
    }

    private static List<(string Tag, byte[] Data)> SampleTables()
    {
        return
        [
            ("name", SfntTestFonts.Pattern(25, 1)),
            ("head", HeadTable()),
            ("glyf", SfntTestFonts.Pattern(100, 9)),
            ("maxp", SfntTestFonts.Pattern(6, 5)),
        ];
    }

    private static byte[] SampleFont(uint version = SfntTestFonts.TrueType, bool sort = true)
    {
        return SfntTestFonts.Font(version, SampleTables(), sort);
    }

    private static SfntDirectory Open(byte[] bytes, DiagnosticsReporter reporter, int face = 0)
    {
        return SfntDirectory.Open(TableSource.FromMemory(bytes, reporter, FileName), face, reporter);
    }

    private static void AssertUnusable(byte[] bytes, string expectedText)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        PowerSharpException exception = Assert.Throws<PowerSharpException>(() => Open(bytes, reporter));

        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.Contains(expectedText, exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"), "The failure is reported before it is thrown (FR-DIA-112).");
        Assert.AreEqual(DiagnosticSeverity.Warning, SfntTestFonts.Of(sink, "PS1201")[0].Severity);
    }

    // ------------------------------------------------------------------ single fonts

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_TrueTypeFont_ListsRecordsAndReadsTables()
    {
        byte[] bytes = SampleFont();
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.AreEqual(SfntDirectory.TrueTypeVersion, directory.SfntVersion);
        Assert.IsFalse(directory.IsCffFlavor);
        Assert.AreEqual(0, directory.FaceIndex);
        Assert.AreEqual(0L, directory.DirectoryOffset);
        Assert.AreEqual(4, directory.Count);
        Assert.AreEqual(0, sink.Count, "A well-formed font reports nothing.");
        CollectionAssert.AreEqual(s_sortedTags, directory.Records.ToArray().Select(static record => record.TagText).ToArray());

        Assert.IsTrue(directory.Contains(SfntTag.Glyf));
        Assert.IsFalse(directory.Contains(SfntTag.Cmap));
        Assert.IsTrue(directory.TryGetRecord(SfntTag.Name, out SfntTableRecord name));
        Assert.AreEqual(25u, name.Length);
        Assert.AreEqual(0u, name.Offset % 4, "The test font aligns tables to 4 bytes.");
        Assert.IsTrue(directory.TryGetTable(SfntTag.Name, out ReadOnlyMemory<byte> nameData));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(25, 1), nameData.ToArray());
        Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> glyf));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(100, 9), glyf.ToArray());
        Assert.IsFalse(directory.TryGetTable(SfntTag.Cmap, out ReadOnlyMemory<byte> missing));
        Assert.IsTrue(missing.IsEmpty);
        Assert.IsFalse(directory.TryGetRecord(SfntTag.Cmap, out SfntTableRecord none));
        Assert.AreEqual(default(SfntTableRecord), none);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    [DataRow(SfntTestFonts.TrueType, false)]
    [DataRow(SfntTestFonts.AppleTrueType, false)]
    [DataRow(SfntTestFonts.OpenTypeCff, true)]
    public void Open_AcceptsTheThreeSfntVersions(uint version, bool cff)
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(SampleFont(version), reporter);

        Assert.AreEqual(version, directory.SfntVersion);
        Assert.AreEqual(cff, directory.IsCffFlavor);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_DoesNotRequireSortedRecords_AndKeepsTheFileOrder()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(SampleFont(sort: false), reporter);

        CollectionAssert.AreEqual(s_fileOrderTags, directory.Records.ToArray().Select(static record => record.TagText).ToArray());
        Assert.IsTrue(directory.TryGetTable(SfntTag.Maxp, out ReadOnlyMemory<byte> maxp));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(6, 5), maxp.ToArray());
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_IgnoresTheSearchFieldsOfTheOffsetTable()
    {
        byte[] bytes = SampleFont();
        bytes[6] = 0xFF;
        bytes[7] = 0xFF;
        bytes[8] = 0xFF;
        bytes[9] = 0xFF;
        bytes[10] = 0xFF;
        bytes[11] = 0xFF;
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.AreEqual(4, Open(bytes, reporter).Count);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_AcceptsAnEmptyTableAtTheEndOfTheFile()
    {
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            1,
            [new RawRecord(SfntTestFonts.Tag("DSIG"), 0, 40, 0)],
            [1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);
        Assert.AreEqual(40, bytes.Length);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.IsTrue(directory.TryGetTable(SfntTag.Dsig, out ReadOnlyMemory<byte> data));
        Assert.IsTrue(data.IsEmpty);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_AcceptsTheMaximumNumberOfTables_AndRejectsOneMore()
    {
        List<(string Tag, byte[] Data)> tables = [];
        for (int i = 0; i < SfntDirectory.MaxTables; i++)
        {
            tables.Add(("t" + i.ToString("D3", CultureInfo.InvariantCulture), [(byte)i]));
        }

        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
        Assert.AreEqual(512, Open(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), reporter).Count);
        Assert.AreEqual(0, sink.Count);

        tables.Add(("t512", [0]));
        AssertUnusable(SfntTestFonts.Font(SfntTestFonts.TrueType, tables), "Font.MaxTables");
    }

    // ------------------------------------------------------------------ unusable data

    [TestMethod]
    [Requirement("FR-LYT-001")]
    [DataRow(0x12345678u)]
    [DataRow(0x00020000u)]
    [DataRow(0x74797031u)]
    [DataRow(0u)]
    public void Open_UnknownSfntVersion_IsUnsupportedAndReported(uint version)
    {
        byte[] bytes = SfntTestFonts.Raw(version, 1, [new RawRecord(SfntTestFonts.Tag("head"), 0, 28, 0)], new byte[12]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => Open(bytes, reporter));

        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.Contains("0x" + version.ToString("X8", CultureInfo.InvariantCulture), exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_WoffAndWoff2_AreRecognizedAsOtherFormats()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        UnsupportedFormatException woff = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Open(SfntTestFonts.Raw(0x774F4646, 1, [], new byte[32]), reporter));
        UnsupportedFormatException woff2 = Assert.ThrowsExactly<UnsupportedFormatException>(
            () => Open(SfntTestFonts.Raw(0x774F4632, 1, [], new byte[32]), reporter));

        Assert.Contains("WOFF font", woff.Message);
        Assert.Contains("WOFF2", woff2.Message);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Parse_AFaceThatIsACollection_IsUnsupported()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var source = TableSource.FromMemory(SfntTestFonts.Raw(SfntTag.TrueTypeCollection, 1, [], new byte[32]), reporter, FileName);

        UnsupportedFormatException exception = Assert.ThrowsExactly<UnsupportedFormatException>(() => SfntDirectory.Parse(source, 0, 0, reporter));

        Assert.Contains("collection", exception.Message);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_TooShortOrWithoutTables_IsCorrupt()
    {
        AssertUnusable([], "shorter than 4 bytes");
        AssertUnusable([0, 1, 0], "shorter than 4 bytes");
        AssertUnusable([0, 1, 0, 0, 0, 1, 0, 0, 0, 0, 0], "ends before the sfnt offset table");
        AssertUnusable(SfntTestFonts.Raw(SfntTestFonts.TrueType, 0, [], []), "no tables");
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_TruncatedDirectory_IsCorrupt_WhateverNumTablesClaims()
    {
        byte[] full = SampleFont();
        AssertUnusable(full[..(12 + (16 * 4) - 1)], "directory is truncated");
        AssertUnusable(full[..12], "directory is truncated");

        // numTables claims 65535 records (about 1 MiB) in a file of a few bytes: nothing is allocated for it.
        AssertUnusable(SfntTestFonts.Raw(SfntTestFonts.TrueType, 0xFFFF, [], new byte[64]), "Font.MaxTables");
        AssertUnusable(SfntTestFonts.Raw(SfntTestFonts.TrueType, 500, [], new byte[64]), "directory is truncated");
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    [Requirement("FR-LYT-430")]
    public void Open_EveryTruncationOfAFont_EitherOpensWithFewerTablesOrIsUnusable()
    {
        byte[] bytes = SampleFont();
        int directoryEnd = 12 + (16 * 4);
        for (int length = 0; length < bytes.Length; length++)
        {
            (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();
            byte[] cut = bytes[..length];
            try
            {
                SfntDirectory directory = Open(cut, reporter);
                Assert.IsGreaterThanOrEqualTo(directoryEnd, length, "Only a complete directory opens.");
                Assert.AreEqual(4 - directory.Count, SfntTestFonts.Of(sink, "PS1202").Count, "A table that is cut off is dropped and reported; a cut in the padding changes nothing.");
                foreach (SfntTableRecord record in directory.Records)
                {
                    Assert.IsLessThanOrEqualTo(length, record.End, "Every kept record lies inside the data.");
                }
            }
            catch (PowerSharpException exception)
            {
                Assert.AreEqual("PS1201", exception.Code.Value);
                Assert.IsLessThan(directoryEnd, length, "A complete directory never makes the face unusable.");
            }
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    public void Open_RandomlyDamagedFonts_OnlyEverThrowPowerSharpExceptionsAndKeepTheirRecordsInRange()
    {
        byte[] original = SfntTestFonts.Font(SfntTestFonts.TrueType, SampleTables());
        var random = new Random(120101);
        for (int iteration = 0; iteration < 3000; iteration++)
        {
            byte[] bytes = (byte[])original.Clone();
            int changes = random.Next(1, 5);
            for (int change = 0; change < changes; change++)
            {
                // Concentrate on the offset table and the directory, where the fields that the reader trusts are.
                int index = random.Next(0, random.Next(2) == 0 ? 12 + (16 * 4) : bytes.Length);
                bytes[index] = (byte)random.Next(256);
            }

            (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
            try
            {
                SfntDirectory directory = Open(bytes, reporter);
                foreach (SfntTableRecord record in directory.Records)
                {
                    Assert.IsLessThanOrEqualTo(bytes.Length, record.End);
                    Assert.IsTrue(directory.TryGetTable(record.Tag, out ReadOnlyMemory<byte> table));
                    Assert.AreEqual((int)record.Length, table.Length);
                }
            }
            catch (PowerSharpException exception)
            {
                Assert.AreEqual("PS1201", exception.Code.Value);
            }
        }
    }

    // ------------------------------------------------------------------ faulty records

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_RecordBeyondTheData_IsDroppedWithPs1202AndTheFaceStaysUsable()
    {
        byte[] good = SfntTestFonts.Pattern(8, 1);
        int bodyStart = 12 + (16 * 3);
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            3,
            [
                new RawRecord(SfntTestFonts.Tag("aaaa"), 0, (uint)bodyStart, 8),
                new RawRecord(SfntTestFonts.Tag("bbbb"), 0, (uint)bodyStart, 10),
                new RawRecord(SfntTestFonts.Tag("cccc"), 0, (uint)bodyStart + 8, 1),
            ],
            [.. good, 0xAA]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        // The file has 9 bytes after the directory: "bbbb" is one byte too long, "cccc" ends exactly at the end.
        Assert.AreEqual(2, directory.Count);
        Assert.IsTrue(directory.Contains(SfntTestFonts.Tag("aaaa")));
        Assert.IsFalse(directory.Contains(SfntTestFonts.Tag("bbbb")));
        Assert.IsTrue(directory.Contains(SfntTestFonts.Tag("cccc")));

        // The record "bbbb" overlaps "aaaa" in the file but is dropped before the overlap check.
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(1, faults);
        Assert.AreEqual(DiagnosticSeverity.Warning, faults[0].Severity);
        Assert.AreEqual(FileName, faults[0].Location?.PartName);
        Assert.AreEqual(12L + 16, faults[0].Location?.ByteOffset, "The offset of the record that was dropped.");
        Assert.AreEqual("face 0/bbbb", faults[0].Location?.RecordPath);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    [Requirement("FR-LYT-430")]
    [DataRow(0xFFFFFFF0u, 0x20u, DisplayName = "offset plus length wraps in 32 bits")]
    [DataRow(0xFFFFFFFFu, 0xFFFFFFFFu, DisplayName = "both fields at the maximum")]
    [DataRow(0u, 0xFFFFFFFFu, DisplayName = "length far beyond the data")]
    [DataRow(0xFFFFFFFFu, 0u, DisplayName = "empty table at an offset beyond the data")]
    [DataRow(61u, 0u, DisplayName = "empty table one byte beyond the data")]
    [DataRow(60u, 1u, DisplayName = "one byte beyond the data")]
    public void Open_RecordsThatWrapOrLeaveTheData_AreDropped(uint offset, uint length)
    {
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            1,
            [new RawRecord(SfntTestFonts.Tag("zzzz"), 0, offset, length)],
            new byte[60 - 28]);
        Assert.AreEqual(60, bytes.Length);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.AreEqual(0, directory.Count);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_RecordThatEndsExactlyAtTheEndOrIsEmptyAtTheEnd_IsKept()
    {
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            2,
            [
                new RawRecord(SfntTestFonts.Tag("aaaa"), 0, 60, 0),
                new RawRecord(SfntTestFonts.Tag("bbbb"), 0, 28, 32),
            ],
            new byte[60 - 44]);
        Assert.AreEqual(60, bytes.Length);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.AreEqual(2, Open(bytes, reporter).Count);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_DuplicateTag_KeepsTheFirstRecordAndReportsPs1202()
    {
        byte[] first = SfntTestFonts.Pattern(8, 1);
        byte[] second = SfntTestFonts.Pattern(8, 2);
        int bodyStart = 12 + (16 * 3);
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            3,
            [
                new RawRecord(SfntTestFonts.Tag("name"), 0, (uint)bodyStart, 8),
                new RawRecord(SfntTestFonts.Tag("name"), 0, (uint)bodyStart + 8, 8),
                new RawRecord(SfntTestFonts.Tag("name"), 0, (uint)bodyStart + 8, 4),
            ],
            [.. first, .. second]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.AreEqual(1, directory.Count);
        Assert.IsTrue(directory.TryGetTable(SfntTag.Name, out ReadOnlyMemory<byte> data));
        CollectionAssert.AreEqual(first, data.ToArray());
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(2, faults, "Each repeated record is reported, although the messages are equal.");
        Assert.AreEqual("face 0/name", faults[0].Location?.RecordPath);
        Assert.AreEqual(12L + 16, faults[0].Location?.ByteOffset);
        Assert.AreEqual(12L + 32, faults[1].Location?.ByteOffset);
        Assert.Contains("first record is kept", faults[0].Arguments.Single(static pair => pair.Key == "fault").Value);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_DuplicateTagWhoseFirstRecordIsOutOfRange_KeepsTheFirstRecordThatIsValid()
    {
        int bodyStart = 12 + (16 * 2);
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            2,
            [
                new RawRecord(SfntTestFonts.Tag("name"), 0, 0xFFFFFF00, 8),
                new RawRecord(SfntTestFonts.Tag("name"), 0, (uint)bodyStart, 8),
            ],
            SfntTestFonts.Pattern(8, 4));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.AreEqual(1, directory.Count);
        Assert.IsTrue(directory.TryGetTable(SfntTag.Name, out ReadOnlyMemory<byte> data));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(8, 4), data.ToArray());
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1202"));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_PartlyOverlappingRecords_AreKeptReadAsListedAndReported()
    {
        int bodyStart = 12 + (16 * 3);
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            3,
            [
                new RawRecord(SfntTestFonts.Tag("cccc"), 0, (uint)bodyStart + 8, 8),
                new RawRecord(SfntTestFonts.Tag("aaaa"), 0, (uint)bodyStart, 12),
                new RawRecord(SfntTestFonts.Tag("bbbb"), 0, (uint)bodyStart + 20, 4),
            ],
            SfntTestFonts.Pattern(24, 0));
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        // aaaa = [0,12), cccc = [8,16) overlaps aaaa, bbbb = [20,24) overlaps nothing.
        Assert.AreEqual(3, directory.Count);
        IReadOnlyList<Diagnostic> faults = SfntTestFonts.Of(sink, "PS1202");
        Assert.HasCount(1, faults);
        Assert.AreEqual("face 0/cccc", faults[0].Location?.RecordPath);
        Assert.AreEqual(12L, faults[0].Location?.ByteOffset);
        Assert.IsTrue(directory.TryGetTable(SfntTestFonts.Tag("cccc"), out ReadOnlyMemory<byte> cccc));
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(24, 0)[8..16], cccc.ToArray());
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_TablesThatShareTheSameRangeOrTouchOrAreEmpty_AreNotOverlaps()
    {
        int bodyStart = 12 + (16 * 5);
        byte[] bytes = SfntTestFonts.Raw(
            SfntTestFonts.TrueType,
            5,
            [
                new RawRecord(SfntTestFonts.Tag("aaaa"), 0, (uint)bodyStart, 8),
                new RawRecord(SfntTestFonts.Tag("bbbb"), 0, (uint)bodyStart, 8),
                new RawRecord(SfntTestFonts.Tag("cccc"), 0, (uint)bodyStart + 8, 8),
                new RawRecord(SfntTestFonts.Tag("dddd"), 0, (uint)bodyStart + 4, 0),
                new RawRecord(SfntTestFonts.Tag("eeee"), 0, (uint)bodyStart + 12, 0),
            ],
            new byte[16]);
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        Assert.AreEqual(5, Open(bytes, reporter).Count);
        Assert.AreEqual(0, sink.Count);
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_RecordOverlappingTheDirectoryItself_IsStillReadWithinTheData()
    {
        byte[] bytes = SfntTestFonts.Raw(SfntTestFonts.TrueType, 1, [new RawRecord(SfntTestFonts.Tag("head"), 0, 0, 16)], new byte[8]);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        SfntDirectory directory = Open(bytes, reporter);

        Assert.IsTrue(directory.TryGetTable(SfntTag.Head, out ReadOnlyMemory<byte> head));
        Assert.AreEqual(16, head.Length);
        CollectionAssert.AreEqual(bytes[..16], head.ToArray());
    }

    // ------------------------------------------------------------------ the source: laziness, sharing and limits

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void Open_OnABlobThatIsNotResident_ReadsOnlyTheDirectory_AndEachTableOnItsFirstUse()
    {
        byte[] bytes = SampleFont();
        var blob = new CountingBlob(bytes);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();

        var source = TableSource.FromBlob(blob, reporter, FileName);
        Assert.IsFalse(source.IsResident);
        Assert.AreEqual(bytes.Length, source.Length);
        Assert.AreEqual(0L, blob.BytesRead, "Creating the source reads nothing.");

        var directory = SfntDirectory.Open(source, 0, reporter);
        const int DirectoryBytes = 12 + (16 * 4);
        Assert.IsLessThanOrEqualTo(4 + DirectoryBytes, blob.BytesRead, "Opening reads the start tag, the offset table and the records.");
        Assert.IsLessThan(bytes.Length, blob.BytesRead);

        long before = blob.BytesRead;
        Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> first));
        Assert.AreEqual(before + 100, blob.BytesRead, "Only the bytes of the table are read.");
        CollectionAssert.AreEqual(SfntTestFonts.Pattern(100, 9), first.ToArray());

        Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> second));
        Assert.AreEqual(before + 100, blob.BytesRead, "A table is read once.");
        Assert.IsTrue(MemoryMarshal.TryGetArray(first, out ArraySegment<byte> a));
        Assert.IsTrue(MemoryMarshal.TryGetArray(second, out ArraySegment<byte> b));
        Assert.AreSame(a.Array, b.Array);
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void GetTable_FromSeveralThreads_ReadsOnceAndSharesTheArray()
    {
        byte[] bytes = SampleFont();
        var blob = new CountingBlob(bytes);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var directory = SfntDirectory.Open(TableSource.FromBlob(blob, reporter, FileName), 0, reporter);
        long before = blob.BytesRead;
        byte[]?[] arrays = new byte[]?[32];

        Parallel.For(0, arrays.Length, index =>
        {
            Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> data));
            Assert.IsTrue(MemoryMarshal.TryGetArray(data, out ArraySegment<byte> segment));
            arrays[index] = segment.Array;
        });

        Assert.IsTrue(arrays.All(array => ReferenceEquals(array, arrays[0])));
        Assert.IsGreaterThanOrEqualTo(before + 100, blob.BytesRead);
        Assert.IsLessThanOrEqualTo(before + (100 * arrays.Length), blob.BytesRead, "A race may read twice, but never more than once per caller.");
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void Open_OnABlobStore_UsesTheResidentBytesInPlace_AndReadsRangesOfAPackageBlob()
    {
        byte[] bytes = SampleFont();
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        using var store = new BlobStore();
        BlobId resident = store.Add(bytes);
        // The store identifies blobs by content, so the font in the package differs by one table.
        List<(string Tag, byte[] Data)> tables = SampleTables();
        tables.Add(("zzzz", [1, 2, 3]));
        byte[] packaged = SfntTestFonts.Font(SfntTestFonts.TrueType, tables);
        BlobId ranged = store.AddRange(() => new MemoryStream(packaged), 0, packaged.Length);

        var inMemory = TableSource.FromBlob(store.Get(resident), reporter, FileName);
        var byRange = TableSource.FromBlob(store.Get(ranged), reporter, FileName);

        Assert.IsTrue(inMemory.IsResident);
        Assert.IsFalse(byRange.IsResident);
        foreach (TableSource source in new[] { inMemory, byRange })
        {
            var directory = SfntDirectory.Open(source, 0, reporter);
            Assert.AreEqual(ReferenceEquals(source, byRange) ? 5 : 4, directory.Count);
            Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> glyf));
            CollectionAssert.AreEqual(SfntTestFonts.Pattern(100, 9), glyf.ToArray());
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void FromMemory_UsesTheMemoryInPlace()
    {
        byte[] bytes = SampleFont();
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var source = TableSource.FromMemory(bytes, reporter);
        var directory = SfntDirectory.Open(source, 0, reporter);

        Assert.IsTrue(source.IsResident);
        Assert.IsNull(source.Name);
        Assert.IsTrue(directory.TryGetTable(SfntTag.Glyf, out ReadOnlyMemory<byte> glyf));
        Assert.IsTrue(MemoryMarshal.TryGetArray(glyf, out ArraySegment<byte> segment));
        Assert.AreSame(bytes, segment.Array, "A table of a font in memory is a slice, not a copy.");
    }

    [TestMethod]
    [Requirement("FR-LYT-430")]
    [Requirement("FR-LYT-043")]
    public void FromBlob_ChecksTheFileSizeAgainstTheLimit()
    {
        (DiagnosticsReporter reporter, CollectingDiagnosticsSink sink) = SfntTestFonts.NewReporter();

        var atLimit = TableSource.FromBlob(new FakeBlob(TableSource.MaxFileSize), reporter, FileName);
        Assert.AreEqual(512L * 1024 * 1024, atLimit.Length);
        Assert.AreEqual(0, sink.Count);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(
            () => TableSource.FromBlob(new FakeBlob(TableSource.MaxFileSize + 1), reporter, FileName));
        Assert.AreEqual("PS1201", exception.Code.Value);
        Assert.Contains("Font.MaxFileSize", exception.Message);
        Assert.HasCount(1, SfntTestFonts.Of(sink, "PS1201"));
        Assert.AreEqual(FileName, exception.PartName);
    }

    [TestMethod]
    [Requirement("FR-LYT-003")]
    public void TryRead_AndTryGetTable_RejectRangesOutsideTheFileWithoutReading()
    {
        byte[] bytes = SampleFont();
        var blob = new CountingBlob(bytes);
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var source = TableSource.FromBlob(blob, reporter);

        Assert.IsTrue(source.TryRead(bytes.Length, 0, out ReadOnlyMemory<byte> empty));
        Assert.IsTrue(empty.IsEmpty);
        Assert.IsTrue(source.TryRead(0, bytes.Length, out ReadOnlyMemory<byte> all));
        Assert.AreEqual(bytes.Length, all.Length);
        long before = blob.BytesRead;
        foreach ((long offset, long length) in new[] { (-1L, 1L), (0L, bytes.Length + 1L), (bytes.Length + 1L, 0L), (long.MaxValue, 1L), (1L, long.MaxValue), (0L, -1L) })
        {
            Assert.IsFalse(source.TryRead(offset, length, out ReadOnlyMemory<byte> data), $"{offset},{length}");
            Assert.IsTrue(data.IsEmpty);
        }

        Assert.IsFalse(source.TryGetTable(new SfntTableRecord(SfntTag.Head, 0, uint.MaxValue, 16), out _));
        Assert.IsFalse(source.TryGetTable(new SfntTableRecord(SfntTag.Head, 0, (uint)bytes.Length, 1), out _));
        Assert.IsTrue(source.TryGetTable(new SfntTableRecord(SfntTag.Head, 0, 7, 0), out ReadOnlyMemory<byte> zero));
        Assert.IsTrue(zero.IsEmpty);
        Assert.AreEqual(before, blob.BytesRead);
    }

    // ------------------------------------------------------------------ checksums

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void ComputeChecksum_SumsBigEndianWordsWithZeroPaddingAndWraps()
    {
        Assert.AreEqual(0u, SfntDirectory.ComputeChecksum([]));
        Assert.AreEqual(1u, SfntDirectory.ComputeChecksum([0, 0, 0, 1]));
        Assert.AreEqual(0x01000000u, SfntDirectory.ComputeChecksum([1]));
        Assert.AreEqual(0x01020000u, SfntDirectory.ComputeChecksum([1, 2]));
        Assert.AreEqual(0x01020300u, SfntDirectory.ComputeChecksum([1, 2, 3]));
        Assert.AreEqual(0x01020304u + 0x05000000u, SfntDirectory.ComputeChecksum([1, 2, 3, 4, 5]));
        Assert.AreEqual(1u, SfntDirectory.ComputeChecksum([0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 2]), "The sum is modulo 2^32.");

        for (int length = 0; length <= 40; length++)
        {
            byte[] data = SfntTestFonts.Pattern(length, 17);
            Assert.AreEqual(SfntTestFonts.Checksum(data), SfntDirectory.ComputeChecksum(data), $"length {length}");
        }
    }

    [TestMethod]
    [Requirement("FR-LYT-024")]
    public void VerifyChecksum_AcceptsBuiltFonts_TreatsTheHeadAdjustmentAsZero_AndDetectsDamage()
    {
        byte[] bytes = SampleFont();
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        SfntDirectory directory = Open(bytes, reporter);

        foreach (SfntTableRecord record in directory.Records)
        {
            Assert.IsTrue(directory.TryGetTable(record.Tag, out ReadOnlyMemory<byte> table));
            Assert.IsTrue(SfntDirectory.VerifyChecksum(record, table.Span), record.TagText);
        }

        // The head table of the sample has checkSumAdjustment 0xDEADBEEF; with another value the checksum still matches.
        directory.TryGetRecord(SfntTag.Head, out SfntTableRecord head);
        byte[] changedAdjustment = HeadTable();
        changedAdjustment[8] = 0x11;
        Assert.IsTrue(SfntDirectory.VerifyChecksum(head, changedAdjustment));

        byte[] damaged = HeadTable();
        damaged[20] ^= 0x01;
        Assert.IsFalse(SfntDirectory.VerifyChecksum(head, damaged));
        directory.TryGetRecord(SfntTag.Name, out SfntTableRecord name);
        Assert.IsFalse(SfntDirectory.VerifyChecksum(name, SfntTestFonts.Pattern(25, 2)));
        Assert.IsFalse(SfntDirectory.VerifyChecksum(name, SfntTestFonts.Pattern(24, 1)));
    }

    // ------------------------------------------------------------------ tags

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void SfntTag_MakesAndPrintsTags()
    {
        Assert.AreEqual(0x68656164u, SfntTag.Make('h', 'e', 'a', 'd'));
        Assert.AreEqual(0x68656164u, SfntTag.Make("head"));
        Assert.AreEqual(0x43464620u, SfntTag.Make("CFF"), "A short tag is padded with spaces.");
        Assert.AreEqual(0x20202020u, SfntTag.Make(string.Empty));
        Assert.Throws<ArgumentException>(() => SfntTag.Make("heads"));
        Assert.AreEqual("OS/2", SfntTag.ToText(0x4F532F32));
        Assert.AreEqual("CFF ", SfntTag.ToText(SfntTag.Cff));
        Assert.AreEqual("?a??", SfntTag.ToText(0x0061_7F80), "Bytes outside printable ASCII print as ?.");
        Assert.AreEqual("????", SfntTag.ToText(0xFFFF_FFFF));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void SfntTag_ConstantsSpellTheirTags()
    {
        Assert.AreEqual("ttcf", SfntTag.ToText(SfntTag.TrueTypeCollection));
        Assert.AreEqual("DSIG", SfntTag.ToText(SfntTag.Dsig));
        Assert.AreEqual("head", SfntTag.ToText(SfntTag.Head));
        Assert.AreEqual("hhea", SfntTag.ToText(SfntTag.Hhea));
        Assert.AreEqual("hmtx", SfntTag.ToText(SfntTag.Hmtx));
        Assert.AreEqual("maxp", SfntTag.ToText(SfntTag.Maxp));
        Assert.AreEqual("cmap", SfntTag.ToText(SfntTag.Cmap));
        Assert.AreEqual("name", SfntTag.ToText(SfntTag.Name));
        Assert.AreEqual("OS/2", SfntTag.ToText(SfntTag.Os2));
        Assert.AreEqual("post", SfntTag.ToText(SfntTag.Post));
        Assert.AreEqual("glyf", SfntTag.ToText(SfntTag.Glyf));
        Assert.AreEqual("loca", SfntTag.ToText(SfntTag.Loca));
        Assert.AreEqual("CFF ", SfntTag.ToText(SfntTag.Cff));
        Assert.AreEqual("CFF2", SfntTag.ToText(SfntTag.Cff2));
        Assert.AreEqual("GDEF", SfntTag.ToText(SfntTag.Gdef));
        Assert.AreEqual("GSUB", SfntTag.ToText(SfntTag.Gsub));
        Assert.AreEqual("GPOS", SfntTag.ToText(SfntTag.Gpos));
        Assert.AreEqual("true", SfntTag.ToText(SfntDirectory.AppleTrueTypeVersion));
        Assert.AreEqual("OTTO", SfntTag.ToText(SfntDirectory.OpenTypeCffVersion));
    }

    [TestMethod]
    [Requirement("FR-LYT-001")]
    public void Open_ArgumentErrors_AreFrameworkExceptions()
    {
        (DiagnosticsReporter reporter, _) = SfntTestFonts.NewReporter();
        var source = TableSource.FromMemory(SampleFont(), reporter);

        Assert.Throws<ArgumentNullException>(() => SfntDirectory.Open(null!, 0, reporter));
        Assert.Throws<ArgumentNullException>(() => SfntDirectory.Open(source, 0, null!));
        Assert.Throws<ArgumentOutOfRangeException>(() => SfntDirectory.Open(source, 1, reporter));
        Assert.Throws<ArgumentOutOfRangeException>(() => SfntDirectory.Open(source, -1, reporter));
        Assert.Throws<ArgumentNullException>(() => TableSource.FromMemory(SampleFont(), null!));
        Assert.AreEqual(1, SfntDirectory.CountFaces(source, reporter));
    }

    private sealed class FakeBlob : IBlobSource
    {
        public FakeBlob(long length)
        {
            Length = length;
        }

        public long Length { get; }

        public Stream OpenRead()
        {
            throw new NotSupportedException();
        }
    }
}
