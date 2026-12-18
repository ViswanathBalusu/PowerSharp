// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.FileStructure;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Import.Pdf.Tests.Fixtures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.FileStructure;

/// <summary>
/// Tests of <see cref="XrefTableReader"/> (T31.03.02, FR-IMP-041): the entry widths of 19, 20 and 21 bytes, subsections, the free list, object 0, damaged
/// tables and the limits. Files come from <see cref="PdfTestFileBuilder"/> and <see cref="PdfDamage"/>, whose expectations (offsets, generations, free list
/// links) are computed by the builder, not by the reader; small tables that the builder cannot write (unpadded fields, duplicate numbers) are text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-041")]
public sealed class XrefTableReaderTests
{
    private static readonly DiagnosticCode s_ps3101 = DiagnosticCode.Parse("PS3101", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    private static readonly int[] s_secondSectionNumbers = [2, 9];
    private static readonly int[] s_numbersWithoutObject0 = [1, 2];

    private ImportDiagnosticAggregator _aggregator = null!;
    private LimitGuard _guard = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
        _guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = _aggregator };
    }

    private int Recovered => _aggregator.GetCount(s_ps3104);

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private XrefTableStatus Read(ReadOnlySpan<byte> file, long offset, out XrefTableSection? section, PdfImportLimits? limits = null)
    {
        return XrefTableReader.TryRead(file, offset, null, _guard, limits, out section);
    }

    private XrefTableSection ReadSection(PdfTestFile file, PdfExpectedRevision revision)
    {
        Assert.AreEqual(XrefTableStatus.Read, Read(file.Bytes.Span, revision.XrefOffset, out XrefTableSection? section));
        return section!;
    }

    // The section must say what the builder says it wrote: the same objects, offsets, generations and free list links.
    private static void AssertMatches(PdfExpectedRevision revision, XrefTableSection section)
    {
        Assert.AreEqual(revision.Entries.Count, section.Entries.Count);
        foreach (PdfExpectedObject expected in revision.Entries)
        {
            Assert.IsTrue(section.TryGetEntry(expected.Number, out XrefTableEntry actual), "object " + expected.Number.ToString(CultureInfo.InvariantCulture));
            Assert.AreEqual(expected.Generation, actual.Generation);
            if (expected.Kind == PdfEntryKind.InUse)
            {
                Assert.IsTrue(actual.InUse);
                Assert.AreEqual(expected.Offset, actual.Offset);
                Assert.AreEqual(0L, actual.NextFree);
            }
            else
            {
                Assert.AreEqual(PdfEntryKind.Free, expected.Kind);
                Assert.IsFalse(actual.InUse);
                Assert.AreEqual((long)expected.NextFree, actual.NextFree);
            }
        }
    }

    // ------------------------------------------------------------------ entry widths (FR-IMP-041)

    [TestMethod]
    [DataRow((int)PdfXrefEntryStyle.SpaceLf, 20, true)]
    [DataRow((int)PdfXrefEntryStyle.SpaceCr, 20, true)]
    [DataRow((int)PdfXrefEntryStyle.CrLf, 20, true)]
    [DataRow((int)PdfXrefEntryStyle.Lf, 19, false)]
    [DataRow((int)PdfXrefEntryStyle.SpaceCrLf, 21, false)]
    public void EntryEndings_AllReadTheSameEntries(int style, int width, bool conforming)
    {
        var builder = PdfTestFileBuilder.CreateMinimal();
        builder.TableEntryStyle = (PdfXrefEntryStyle)style;
        PdfTestFile file = builder.Build();
        PdfExpectedRevision revision = file.Revisions[0];

        // The entries of objects 0 to 4 are one run: the distance between their offsets is the width of the entry, which the test takes from the bytes.
        Assert.AreEqual(5, revision.TableEntryOffsets.Count);
        for (int number = 1; number <= 4; number++)
        {
            Assert.AreEqual(width, revision.TableEntryOffsets[number] - revision.TableEntryOffsets[number - 1]);
        }

        XrefTableSection section = ReadSection(file, revision);

        AssertMatches(revision, section);
        Assert.AreEqual(revision.TrailerOffset, section.TrailerOffset);
        Assert.AreEqual(revision.TrailerEnd, section.EndOffset);
        Assert.AreEqual(revision.XrefOffset, section.Offset);
        Assert.AreEqual(4, section.HighestObjectNumber);

        // Tolerated endings are reported once per entry, as one PS3104 with the count; the conforming ones are not reported at all.
        Assert.AreEqual(conforming ? 0 : 5, section.ToleratedCount);
        Assert.AreEqual(conforming ? 0 : 5, Recovered);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
    }

    [TestMethod]
    public void Trailer_IsReturnedAsWritten()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        PdfExpectedRevision revision = file.Revisions[0];

        XrefTableSection section = ReadSection(file, revision);

        Assert.AreEqual(5L, section.Trailer.Get("Size"u8)!.AsInteger());
        Assert.AreEqual(new PdfReference(1, 0), section.Trailer.Get("Root"u8));
        Assert.IsNull(section.Trailer.Get("Prev"u8));
        Assert.IsNotNull(section.Trailer.Get("ID"u8));
    }

    // ------------------------------------------------------------------ subsections and incremental sections

    [TestMethod]
    public void Subsections_OfIncrementalSections_ReadWithGaps()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(2, "<< /Type /Pages /Kids [3 0 R] /Count 1 /Updated true >>")
            .AddObject(9, "<< /Added true >>")
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(6, "(six)")
            .Build();

        Assert.AreEqual(3, file.Revisions.Count);
        foreach (PdfExpectedRevision revision in file.Revisions)
        {
            XrefTableSection section = ReadSection(file, revision);
            AssertMatches(revision, section);
            Assert.AreEqual(revision.TrailerEnd, section.EndOffset);
        }

        // The second section lists objects 2 and 9 only, as two subsections with a gap between; the third lists object 6 on its own.
        XrefTableSection second = ReadSection(file, file.Revisions[1]);
        CollectionAssert.AreEqual(s_secondSectionNumbers, second.Entries.Select(entry => entry.ObjectNumber).ToArray());
        Assert.AreEqual(10, second.Trailer.Get("Size"u8)!.AsInteger());
        Assert.AreEqual(file.Revisions[0].XrefOffset, second.Trailer.Get("Prev"u8)!.AsInteger());
        Assert.IsFalse(second.TryGetEntry(1, out _));

        XrefTableSection third = ReadSection(file, file.Revisions[2]);
        Assert.AreEqual(file.Revisions[1].XrefOffset, third.Trailer.Get("Prev"u8)!.AsInteger());
        Assert.IsTrue(third.TryGetEntry(6, out XrefTableEntry six));
        Assert.AreEqual(file.Objects[6].Offset, six.Offset);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void LargeTable_ReadsEveryEntry()
    {
        var builder = PdfTestFileBuilder.CreateMinimal();
        for (int number = 5; number <= 3000; number++)
        {
            _ = builder.AddObject(number, "<< /N " + number.ToString(CultureInfo.InvariantCulture) + " >>");
        }

        PdfTestFile file = builder.Build();
        PdfExpectedRevision revision = file.Revisions[0];

        XrefTableSection section = ReadSection(file, revision);

        AssertMatches(revision, section);
        Assert.AreEqual(3001, section.Entries.Count);
        Assert.AreEqual(3000, section.HighestObjectNumber);
        for (int index = 1; index < section.Entries.Count; index++)
        {
            Assert.IsTrue(section.Entries[index - 1].ObjectNumber < section.Entries[index].ObjectNumber);
        }
    }

    [TestMethod]
    public void HybridSection_ReadsTheTableWithTheCompressedObjectsAsFree()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Hybrid)
            .AddObjectStream(5, [(6, "<< /A 1 >>"), (7, "<< /B 2 >>")])
            .Build();
        PdfExpectedRevision revision = file.Revisions[0];

        XrefTableSection section = ReadSection(file, revision);

        // Section 7.5.8.4: the table shows the compressed objects as free, and /XRefStm names the stream that lists them.
        Assert.AreEqual(revision.XrefStmOffset, section.Trailer.Get("XRefStm"u8)!.AsInteger());
        foreach (PdfExpectedObject expected in revision.Entries.Where(entry => entry.Kind == PdfEntryKind.InUse))
        {
            Assert.IsTrue(section.TryGetEntry(expected.Number, out XrefTableEntry actual));
            Assert.IsTrue(actual.InUse);
            Assert.AreEqual(expected.Offset, actual.Offset);
        }

        foreach (int compressed in new[] { 6, 7 })
        {
            Assert.IsTrue(section.TryGetEntry(compressed, out XrefTableEntry actual));
            Assert.IsFalse(actual.InUse);
        }
    }

    // ------------------------------------------------------------------ free list and object 0

    [TestMethod]
    public void FreeList_LinksThroughTheFreeEntries()
    {
        PdfTestFile file = new PdfTestFileBuilder()
            .AddObject(1, "<< /Type /Catalog >>")
            .AddObject(3, "(three)")
            .AddFree(2, 1)
            .AddFree(4, 3)
            .SetRoot(1)
            .Build();
        XrefTableSection section = ReadSection(file, file.Revisions[0]);

        AssertMatches(file.Revisions[0], section);

        // Object 0 heads the list with generation 65535; the list runs 0 -> 2 -> 4 -> end (section 7.5.4).
        Assert.IsTrue(section.TryGetEntry(0, out XrefTableEntry head));
        Assert.IsFalse(head.InUse);
        Assert.AreEqual(2L, head.NextFree);
        Assert.AreEqual(65535, head.Generation);
        Assert.IsTrue(section.TryGetEntry(2, out XrefTableEntry two));
        Assert.AreEqual(4L, two.NextFree);
        Assert.AreEqual(1, two.Generation);
        Assert.IsTrue(section.TryGetEntry(4, out XrefTableEntry four));
        Assert.AreEqual(0L, four.NextFree);
        Assert.AreEqual(3, four.Generation);
        Assert.AreEqual(PdfXrefEntryKind.Free, two.ToEntry().Kind);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void Object0_ThatIsNotFree_IsIgnored()
    {
        byte[] file = Bytes(
            "xref\n0 3\n0000000015 00000 n \n0000000020 00000 n \n0000000030 00000 n \ntrailer\n<< /Size 3 >>\nstartxref\n0\n%%EOF\n");

        XrefTableStatus status = Read(file, 0, out XrefTableSection? section);

        Assert.AreEqual(XrefTableStatus.Read, status);
        CollectionAssert.AreEqual(s_numbersWithoutObject0, section!.Entries.Select(entry => entry.ObjectNumber).ToArray());
        Assert.IsFalse(section.TryGetEntry(0, out _));
        Assert.AreEqual(20L, section.Entries[0].Offset);
        Assert.AreEqual(30L, section.Entries[1].Offset);
        Assert.AreEqual(1, section.ToleratedCount);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void Object0_ThatIsFree_IsKept()
    {
        byte[] file = Bytes("xref\n0 2\n0000000000 65535 f \n0000000015 00000 n \ntrailer\n<< /Size 2 >>\n");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.IsTrue(section!.TryGetEntry(0, out XrefTableEntry head));
        Assert.IsFalse(head.InUse);
        Assert.AreEqual(65535, head.Generation);
        Assert.AreEqual(0, Recovered);
    }

    // ------------------------------------------------------------------ tolerated deviations

    [TestMethod]
    public void FieldsThatAreNotZeroPadded_AreTolerated()
    {
        byte[] file = Bytes("xref\n0 3\n0 65535 f\n16 0 n\n212 7 n\ntrailer\n<< /Size 3 >>\n");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.AreEqual(3, section!.Entries.Count);
        Assert.AreEqual(new XrefTableEntry(1, true, 16, 0), section.Entries[1]);
        Assert.AreEqual(new XrefTableEntry(2, true, 212, 7), section.Entries[2]);
        Assert.AreEqual(3, Recovered);
    }

    [TestMethod]
    public void EntryInUseAtOffset0_ReadsAsFree()
    {
        byte[] file = Bytes("xref\n0 2\n0000000000 65535 f \n0000000000 00000 n \ntrailer\n<< /Size 2 >>\n");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.IsTrue(section!.TryGetEntry(1, out XrefTableEntry entry));
        Assert.IsFalse(entry.InUse);
        Assert.AreEqual(PdfXrefEntryKind.Free, entry.ToEntry().Kind);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void ObjectNumberListedTwice_TakesTheLaterEntry()
    {
        byte[] file = Bytes("xref\n1 2\n0000000100 00000 n \n0000000200 00000 n \n2 1\n0000000300 00003 n \ntrailer\n<< /Size 3 >>\n");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.AreEqual(2, section!.Entries.Count);
        Assert.AreEqual(new XrefTableEntry(2, true, 300, 3), section.Entries[1]);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void WhiteSpaceBeforeTheKeyword_IsSkipped()
    {
        byte[] file = Bytes("%%junk\n \r\nxref\r\n0 1\r\n0000000000 65535 f\r\ntrailer\r\n<< /Size 1 >>\r\n");
        long offset = Array.IndexOf(file, (byte)'\n') + 1;

        Assert.AreEqual(XrefTableStatus.Read, Read(file, offset, out XrefTableSection? section));

        Assert.AreEqual(1, section!.Entries.Count);
        Assert.AreEqual(offset, section.Offset);
    }

    [TestMethod]
    public void TrailerKeywordRightBeforeTheDictionary_IsRead()
    {
        byte[] file = Bytes("xref\n0 1\n0000000000 65535 f \ntrailer<</Size 1>>");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.AreEqual(1L, section!.Trailer.Get("Size"u8)!.AsInteger());
        Assert.AreEqual((long)file.Length, section.EndOffset);
    }

    [TestMethod]
    public void EmptySubsection_IsRead()
    {
        byte[] file = Bytes("xref\n0 0\ntrailer\n<< /Size 0 >>\n");

        Assert.AreEqual(XrefTableStatus.Read, Read(file, 0, out XrefTableSection? section));

        Assert.AreEqual(0, section!.Entries.Count);
        Assert.AreEqual(0, section.HighestObjectNumber);
    }

    [TestMethod]
    public void ToEntry_GivesTheStoreEntries()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        XrefTableSection section = ReadSection(file, file.Revisions[0]);

        Assert.IsTrue(section.TryGetEntry(3, out XrefTableEntry page));
        PdfXrefEntry entry = page.ToEntry();

        Assert.AreEqual(PdfXrefEntryKind.InUse, entry.Kind);
        Assert.AreEqual(file.Objects[3].Offset, entry.Offset);
        Assert.AreEqual(0, entry.Generation);
        Assert.AreEqual(PdfXrefEntryKind.Free, section.Entries[0].ToEntry().Kind);
    }

    // ------------------------------------------------------------------ what is not a table, and damage

    [TestMethod]
    public void ObjectHeaderAtTheOffset_IsNotATable()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();

        XrefTableStatus status = Read(file.Bytes.Span, file.Objects[1].Offset, out XrefTableSection? section);

        Assert.AreEqual(XrefTableStatus.NotATable, status);
        Assert.IsNull(section);
    }

    [TestMethod]
    public void CrossReferenceStream_IsNotATable()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream).Build();

        Assert.AreEqual(XrefTableStatus.NotATable, Read(file.Bytes.Span, file.Revisions[0].XrefOffset, out _));
    }

    [TestMethod]
    public void OffsetOutsideTheFile_IsDamaged()
    {
        byte[] file = Bytes("xref\n0 0\ntrailer\n<< >>\n");

        Assert.AreEqual(XrefTableStatus.Damaged, Read(file, file.Length, out _));
        Assert.AreEqual(XrefTableStatus.Damaged, Read(file, -1, out _));
        Assert.AreEqual(XrefTableStatus.Damaged, Read(ReadOnlySpan<byte>.Empty, 0, out _));
    }

    [TestMethod]
    [DataRow("xref\n0 x\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "subsection count is not a number")]
    [DataRow("xref\n0\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "subsection header has one number")]
    [DataRow("xref\n0 1\n0000000000 65535 q \ntrailer\n<< >>\n", DisplayName = "entry type is not n or f")]
    [DataRow("xref\n0 1\n0000000000 65535\ntrailer\n<< >>\n", DisplayName = "entry without a type")]
    [DataRow("xref\n0 1\n0000000000 65535 fx\ntrailer\n<< >>\n", DisplayName = "type runs into other characters")]
    [DataRow("xref\n0 1\n00000000zz 65535 f \ntrailer\n<< >>\n", DisplayName = "offset with letters")]
    [DataRow("xref\n0 3\n0000000000 65535 f \n0000000015 00000 n \ntrailer\n<< >>\n", DisplayName = "fewer entries than the count")]
    [DataRow("xref\n0 1\n0000000000 65535 f \n0000000015 00000 n \ntrailer\n<< >>\n", DisplayName = "more entries than the count")]
    [DataRow("xref\n0 1\n0000000000 65535 f \n", DisplayName = "no trailer keyword")]
    [DataRow("xref\n99999999999 1\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "first object number too large")]
    [DataRow("xref\n2147483647 1\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "first object number is int.MaxValue")]
    [DataRow("xref\n2147483646 2\n0000000000 65535 f \n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "subsection runs past int.MaxValue")]
    [DataRow("xref\n0 4000000000\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "count beyond int.MaxValue")]
    [DataRow("xref\n0 100000\n0000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "count the remaining bytes cannot hold")]
    [DataRow("xref\n0 1\n00000000000000000000000 65535 f \ntrailer\n<< >>\n", DisplayName = "offset of 23 digits")]
    [DataRow("xref\n0 1\n0000000000 99999999999 f \ntrailer\n<< >>\n", DisplayName = "generation beyond int.MaxValue")]
    public void DamagedTableBodies_AreReportedAsDamaged_WithoutDiagnostics(string text)
    {
        byte[] file = Bytes(text);

        XrefTableStatus status = Read(file, 0, out XrefTableSection? section);

        Assert.AreEqual(XrefTableStatus.Damaged, status);
        Assert.IsNull(section);

        // The repair that follows reports PS3101 (FR-IMP-050); the reader leaves it to that, and reports nothing for a table that it did not read.
        Assert.AreEqual(0, Recovered);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
    }

    [TestMethod]
    [DataRow("xref\n0 1\n0000000000 65535 f \ntrailer\n", DisplayName = "no trailer dictionary")]
    [DataRow("xref\n0 1\n0000000000 65535 f \ntrailer\n[ 1 2 ]\n", DisplayName = "trailer is an array")]
    [DataRow("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 1 /Root 1 0 R", DisplayName = "trailer dictionary cut off")]
    [DataRow("xref\n0 1\n0000000000 65535 f \ntrailer\n<< /Size 1 \nstartxref\n0\n%%EOF", DisplayName = "trailer dictionary not closed")]
    public void DamagedTrailers_AreReportedAsDamaged_WithoutPS3101(string text)
    {
        byte[] file = Bytes(text);

        XrefTableStatus status = Read(file, 0, out XrefTableSection? section);

        // The object parser may report the PS3104 of the syntax it met in the trailer; the repair that follows reports PS3101 (FR-IMP-050).
        Assert.AreEqual(XrefTableStatus.Damaged, status);
        Assert.IsNull(section);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
    }

    [TestMethod]
    public void BuilderDamage_TrailerRemoved_IsDamaged()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        long offset = intact.Revisions[0].XrefOffset;
        PdfTestFile damaged = PdfDamage.RemoveTrailer(intact);

        Assert.IsTrue(damaged.RequiresRepair);
        Assert.AreEqual(XrefTableStatus.Damaged, Read(damaged.Bytes.Span, offset, out _));
    }

    [TestMethod]
    public void BuilderDamage_TruncatedInsideTheTable_IsDamaged()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfExpectedRevision revision = intact.Revisions[0];

        // Cut in the middle of the entry of object 3, and also right after the last entry (the trailer is gone).
        foreach (long cut in new[] { revision.TableEntryOffsets[3] + 7, revision.TrailerOffset })
        {
            PdfTestFile damaged = PdfDamage.Truncate(intact, (int)cut);
            Assert.AreEqual(XrefTableStatus.Damaged, Read(damaged.Bytes.Span, revision.XrefOffset, out _), "cut at " + cut.ToString(CultureInfo.InvariantCulture));
        }
    }

    [TestMethod]
    public void BuilderDamage_RedirectedEntry_ReadsTheOffsetItStates()
    {
        PdfTestFile damaged = PdfDamage.RedirectTableEntry(PdfTestFileBuilder.CreateMinimal().Build(), 3, 9_999_999);
        PdfExpectedRevision revision = damaged.Revisions[0];

        XrefTableSection section = ReadSection(damaged, revision);

        // The reader reads what the table says; finding that the object is elsewhere is the object store's job (FR-IMP-046).
        Assert.IsTrue(section.TryGetEntry(3, out XrefTableEntry entry));
        Assert.AreEqual(9_999_999L, entry.Offset);
        AssertMatches(revision, section);
    }

    [TestMethod]
    public void BuilderDamage_ShiftedFile_IsReadAtTheShiftedPlace_WithTheStaleOffsets()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile shifted = PdfDamage.ShiftOffsets(intact, 10);
        PdfExpectedRevision revision = shifted.Revisions[0];

        // The section is where the (shifted) revision says, but its startxref still says the old place, ten bytes too early.
        XrefTableSection section = ReadSection(shifted, revision);

        Assert.AreEqual(intact.Revisions[0].XrefOffset + 10, section.Offset);
        Assert.IsTrue(section.TryGetEntry(1, out XrefTableEntry entry));
        Assert.AreEqual(intact.Objects[1].Offset, entry.Offset);
        Assert.AreEqual(shifted.Objects[1].Offset - 10, entry.Offset);
    }

    // ------------------------------------------------------------------ limits

    [TestMethod]
    public void MoreEntriesThanMaxObjects_ThrowsBeforeAnythingIsRead()
    {
        var builder = PdfTestFileBuilder.CreateMinimal();
        for (int number = 5; number <= 9; number++)
        {
            _ = builder.AddObject(number, "(x)");
        }

        PdfTestFile file = builder.Build();
        var limits = new PdfImportLimits { MaxObjects = 5 };

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(file.Bytes.Span, file.Revisions[0].XrefOffset, out _, limits));
    }

    [TestMethod]
    public void EntriesAtMaxObjects_AreRead()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        var limits = new PdfImportLimits { MaxObjects = 5 };

        Assert.AreEqual(XrefTableStatus.Read, Read(file.Bytes.Span, file.Revisions[0].XrefOffset, out XrefTableSection? section, limits));
        Assert.AreEqual(5, section!.Entries.Count);
    }

    [TestMethod]
    public void Reader_RequiresAGuard()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => XrefTableReader.TryRead(new byte[4], 0, null, null!, null, out _));
    }

    [TestMethod]
    public void TryGetEntry_FindsEveryNumberAndNoOther()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(7, "(seven)")
            .Build();
        XrefTableSection section = ReadSection(file, file.Revisions[1]);
        HashSet<int> listed = [.. section.Entries.Select(entry => entry.ObjectNumber)];

        for (int number = -1; number < 12; number++)
        {
            Assert.AreEqual(listed.Contains(number), section.TryGetEntry(number, out XrefTableEntry entry), "object " + number.ToString(CultureInfo.InvariantCulture));
            if (listed.Contains(number))
            {
                Assert.AreEqual(number, entry.ObjectNumber);
            }
        }
    }
}
