// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// Tests of <see cref="PdfTestFileBuilder"/> and <see cref="PdfDamage"/> (T31.03.01, TR-IMP-002): the generated files are checked by byte offsets, by
/// parsing the objects at the offsets with <see cref="PdfObjectParser"/>, and by decoding the cross-reference data with the small readers in this class,
/// which are written from ISO 32000-2 sections 7.5.4, 7.5.7 and 7.5.8 and share nothing with the builder.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-IMP-002")]
public sealed class PdfTestFileBuilderTests
{
    private static readonly DiagnosticCode s_ps3102 = DiagnosticCode.Parse("PS3102", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);

    private ImportDiagnosticAggregator _aggregator = null!;
    private LimitGuard _guard = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
        _guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = _aggregator };
    }

    // ------------------------------------------------------------------ classic tables

    [TestMethod]
    public void Table_SmallestFile_HasTheExpectedBytes()
    {
        PdfTestFile file = new PdfTestFileBuilder().AddObject(1, "<< /Type /Catalog >>").SetRoot(1).Build();

        // The header is 9 + 6 bytes, the object 8 + 20 + 1 + 7 = 36 bytes, so the table starts at 15 + 36 = 51.
        const string Expected =
            "%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n"
            + "1 0 obj\n<< /Type /Catalog >>\nendobj\n"
            + "xref\n0 2\n0000000000 65535 f \n0000000015 00000 n \n"
            + "trailer\n<< /Size 2 /Root 1 0 R /ID [<000102030405060708090A0B0C0D0E0F> <000102030405060708090A0B0C0D0EA0>] >>\n"
            + "startxref\n51\n%%EOF\n";
        Assert.AreEqual(Expected, file.AsText());
        Assert.AreEqual(15, file.HeaderLength);
        Assert.AreEqual(15L, file.Objects[1].Offset);
        // The object ends after "endobj": 15 + 8 + 20 + 1 + 6 = 50, and the line feed after it is the 51st byte.
        Assert.AreEqual(50L, file.Objects[1].EndOffset);
        Assert.AreEqual(51L, file.Revisions[0].XrefOffset);
        Assert.AreEqual(51L, file.Revisions[0].StartXrefValue);
        Assert.IsFalse(file.RequiresRepair);
        Assert.AreEqual(PdfEntryKind.Free, file.Objects[0].Kind);
        Assert.AreEqual(65535, file.Objects[0].Generation);
    }

    [TestMethod]
    public void Table_WithGapsAndFreeObjects_WritesSubsectionsAndTheFreeList()
    {
        PdfTestFile file = new PdfTestFileBuilder()
            .AddObject(1, "<< /Type /Catalog >>")
            .AddObject(2, "(two)")
            .AddFree(4, 1)
            .AddObject(6, "6")
            .SetRoot(1)
            .Build();

        string text = file.AsText();
        string[] lines = text[(int)file.Revisions[0].XrefOffset..].Split('\n');

        // Numbers 0 to 2 and then 4 and 6 are listed; 3 and 5 are not defined at all.
        Assert.AreEqual("xref|0 3", string.Join('|', lines[..2]));
        Assert.AreEqual("0000000004 65535 f ", lines[2]);
        Assert.AreEqual(Offset(file, 1).ToString("D10", CultureInfo.InvariantCulture) + " 00000 n ", lines[3]);
        Assert.AreEqual(Offset(file, 2).ToString("D10", CultureInfo.InvariantCulture) + " 00000 n ", lines[4]);
        Assert.AreEqual("4 1|0000000000 00001 f |6 1", string.Join('|', lines[5..8]));
        Assert.AreEqual(Offset(file, 6).ToString("D10", CultureInfo.InvariantCulture) + " 00000 n ", lines[8]);
        Assert.AreEqual("trailer", lines[9]);
        Assert.IsTrue(lines[10].StartsWith("<< /Size 7 ", StringComparison.Ordinal));

        Assert.AreEqual(4, file.Objects[0].NextFree);
        Assert.AreEqual(PdfEntryKind.Free, file.Objects[4].Kind);
        Assert.AreEqual(1, file.Objects[4].Generation);
        Assert.AreEqual(0, file.Objects[4].NextFree);
        Assert.IsFalse(file.Objects.ContainsKey(3));
        Assert.IsFalse(file.Objects.ContainsKey(5));
        AssertObjectsAtTheirOffsets(file);
    }

    [TestMethod]
    [DataRow((int)PdfXrefEntryStyle.SpaceLf, 20, " \n")]
    [DataRow((int)PdfXrefEntryStyle.SpaceCr, 20, " \r")]
    [DataRow((int)PdfXrefEntryStyle.CrLf, 20, "\r\n")]
    [DataRow((int)PdfXrefEntryStyle.Lf, 19, "\n")]
    [DataRow((int)PdfXrefEntryStyle.SpaceCrLf, 21, " \r\n")]
    public void Table_EntryStyles_HaveTheirWidthAndEnding(int style, int width, string ending)
    {
        var builder = PdfTestFileBuilder.CreateMinimal();
        builder.TableEntryStyle = (PdfXrefEntryStyle)style;
        PdfTestFile file = builder.Build();

        IReadOnlyDictionary<int, long> entries = file.Revisions[0].TableEntryOffsets;
        Assert.AreEqual(5, entries.Count);
        for (int number = 0; number < 4; number++)
        {
            Assert.AreEqual((long)width, entries[number + 1] - entries[number]);
        }

        string text = file.AsText();
        int first = (int)entries[1];
        Assert.AreEqual(Offset(file, 1).ToString("D10", CultureInfo.InvariantCulture) + " 00000 n" + ending, text.Substring(first, width));
        Assert.AreEqual("0000000000 65535 f" + ending, text.Substring((int)entries[0], width));
        AssertObjectsAtTheirOffsets(file);
    }

    // ------------------------------------------------------------------ cross-reference streams

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public void Stream_EntriesDecodeToTheExpectedMap(bool compress, bool predictor)
    {
        var builder = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream);
        builder.CompressXrefStreams = compress;
        builder.UsePngPredictor = predictor;
        PdfTestFile file = builder.Build();

        PdfExpectedRevision revision = file.Revisions[0];
        Assert.AreEqual(5, revision.XrefStreamNumber);
        Assert.AreEqual(6, revision.Size);
        Assert.AreEqual(PdfObjectRole.XrefStream, file.Objects[5].Role);
        Assert.AreEqual(revision.XrefOffset, file.Objects[5].Offset);

        PdfStream stream = ReadObject(file, revision.XrefOffset).Value.AsStream()!;
        Assert.AreEqual(compress, stream.Dictionary.Get("Filter"u8) is not null);
        Assert.AreEqual(predictor, stream.Dictionary.Get("DecodeParms"u8) is not null);
        (int Number, long Type, long Field2, long Field3)[] rows = DecodeXrefStream(file, stream);
        Assert.AreEqual(6, rows.Length);
        Assert.AreEqual((0, 0L, 0L, 65535L), rows[0]);
        for (int number = 1; number <= 5; number++)
        {
            Assert.AreEqual((number, 1L, file.Objects[number].Offset, 0L), rows[number]);
        }

        // The dictionary is the trailer.
        Assert.AreEqual(6L, stream.Dictionary.GetInteger(Name("Size")));
        Assert.AreEqual(new PdfReference(1, 0), stream.Dictionary.Get("Root"u8));
        Assert.IsNull(stream.Dictionary.Get("Prev"u8));
        Assert.AreEqual(2, stream.Dictionary.GetArray(Name("ID"))!.Count);
        AssertObjectsAtTheirOffsets(file);
    }

    [TestMethod]
    public void Stream_IndexListsTheRunsAndMaySkipTheDefault()
    {
        PdfTestFileBuilder builder = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream).AddObject(9, "(nine)");
        PdfTestFile gaps = builder.Build();
        PdfStream stream = ReadObject(gaps, gaps.Revisions[0].XrefOffset).Value.AsStream()!;

        // The entries are 0 to 4, and 9 and 10: the cross-reference stream takes the lowest number above the ones in use, which is 10.
        Assert.AreEqual(10, gaps.Revisions[0].XrefStreamNumber);
        CollectionAssert.AreEqual(new long[] { 0, 5, 9, 2 }, IntegerArray(stream.Dictionary.GetArray(Name("Index"))!));

        var plain = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream);
        plain.OmitIndexWhenDefault = true;
        PdfTestFile contiguous = plain.Build();
        PdfStream defaulted = ReadObject(contiguous, contiguous.Revisions[0].XrefOffset).Value.AsStream()!;
        Assert.IsNull(defaulted.Dictionary.Get("Index"u8));
        Assert.AreEqual(6, DecodeXrefStream(contiguous, defaulted).Length);
    }

    [TestMethod]
    public void Stream_WidthsAreChosenOrGiven_AndAFirstWidthOfZeroMeansType1()
    {
        PdfTestFile narrow = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream).Build();
        PdfStream narrowStream = ReadObject(narrow, narrow.Revisions[0].XrefOffset).Value.AsStream()!;

        // The cross-reference stream itself starts above offset 255 and below 65536, and the free entry of object 0 has generation 65535: W is [1 2 2].
        Assert.IsTrue(narrow.Revisions[0].XrefOffset is > 255 and < 65536);
        CollectionAssert.AreEqual(new long[] { 1, 2, 2 }, IntegerArray(narrowStream.Dictionary.GetArray(Name("W"))!));

        // An update that frees nothing lists only objects in use, so the type field can be left out.
        PdfTestFileBuilder builder = PdfTestFileBuilder.CreateMinimal().BeginRevision(PdfXrefForm.Stream).AddObject(3, "<< /Type /Page /Parent 2 0 R >>");
        builder.XrefStreamWidths = [0, 2, 1];
        builder.CompressXrefStreams = false;
        PdfTestFile file = builder.Build();
        PdfStream stream = ReadObject(file, file.Revisions[1].XrefOffset).Value.AsStream()!;
        CollectionAssert.AreEqual(new long[] { 0, 2, 1 }, IntegerArray(stream.Dictionary.GetArray(Name("W"))!));
        (int Number, long Type, long Field2, long Field3)[] rows = DecodeXrefStream(file, stream);
        Assert.AreEqual(2, rows.Length);
        Assert.AreEqual((3, 1L, file.Objects[3].Offset, 0L), rows[0]);
        Assert.AreEqual((5, 1L, file.Revisions[1].XrefOffset, 0L), rows[1]);

        // The first revision frees object 0, which a first width of 0 cannot say.
        var invalid = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream);
        invalid.XrefStreamWidths = [0, 2, 1];
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = invalid.Build());
    }

    // ------------------------------------------------------------------ object streams and hybrid sections

    [TestMethod]
    public void ObjectStreams_HoldTheirMembers_AndExtendEachOther()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream)
            .AddObjectStream(5, [(6, "<< /A 1 >>"), (7, "(text)"), (8, "[1 2 3]")], flate: true)
            .AddObjectStream(9, [(10, "true")], extends: 5)
            .Build();

        PdfFileObject first = file.Definitions.Single(definition => definition.Number == 5);
        PdfStream stream = ReadObject(file, first.Offset).Value.AsStream()!;
        Assert.AreEqual("ObjStm", NameText(stream.Dictionary.Get("Type"u8)));
        Assert.AreEqual(3L, stream.Dictionary.GetInteger(Name("N")));
        byte[] decoded = Inflate(file.Bytes.Span.Slice((int)stream.DataOffset, (int)stream.DataLength));
        long start = stream.Dictionary.GetInteger(Name("First"))!.Value;

        // The header is "6 0 7 11 8 18\n": the objects are separated by one line feed, "<< /A 1 >>" is 10 bytes and "(text)" 6.
        Assert.AreEqual("6 0 7 11 8 18\n", Encoding.Latin1.GetString(decoded, 0, (int)start));
        Assert.AreEqual(14L, start);
        Assert.AreEqual("<< /A 1 >>\n(text)\n[1 2 3]", Encoding.Latin1.GetString(decoded, (int)start, decoded.Length - (int)start));
        PdfObjectParser parser = Parser(decoded);
        parser.Seek((int)start + 11);
        Assert.AreEqual("text", Encoding.Latin1.GetString(parser.ReadObject().AsString()!.Bytes));

        PdfExpectedObject member = file.Objects[7];
        Assert.AreEqual(PdfEntryKind.Compressed, member.Kind);
        Assert.AreEqual(5, member.ObjectStreamNumber);
        Assert.AreEqual(1, member.IndexInObjectStream);
        Assert.AreEqual(0, member.Generation);
        Assert.AreEqual(PdfObjectRole.ObjectStream, file.Objects[5].Role);
        Assert.AreEqual(PdfEntryKind.InUse, file.Objects[5].Kind);

        PdfStream second = ReadObject(file, file.Objects[9].Offset).Value.AsStream()!;
        Assert.AreEqual(new PdfReference(5, 0), second.Dictionary.Get("Extends"u8));
        Assert.AreEqual(9, file.Objects[10].ObjectStreamNumber);

        // The cross-reference stream lists the compressed objects with type 2.
        PdfStream xref = ReadObject(file, file.Revisions[0].XrefOffset).Value.AsStream()!;
        (int Number, long Type, long Field2, long Field3)[] rows = DecodeXrefStream(file, xref);
        Assert.IsTrue(rows.Contains((7, 2L, 5L, 1L)));
        Assert.IsTrue(rows.Contains((10, 2L, 9L, 0L)));
        AssertObjectsAtTheirOffsets(file);
    }

    [TestMethod]
    public void Hybrid_TableHidesTheCompressedObjects_AndTheStreamListsThem()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Hybrid)
            .AddObjectStream(5, [(6, "<< /A 1 >>"), (7, "(text)")])
            .Build();

        PdfExpectedRevision revision = file.Revisions[0];
        Assert.AreEqual(8, revision.XrefStreamNumber);
        Assert.IsTrue(revision.XrefStmOffset > 0 && revision.XrefStmOffset < revision.XrefOffset);
        Assert.AreEqual(revision.XrefStmOffset, file.Objects[8].Offset);

        // The trailer names the stream; the table lists 6 and 7 as free.
        string text = file.AsText();
        PdfObjectParser parser = Parser(file.Bytes.ToArray());
        parser.Seek((int)revision.TrailerOffset);
        parser.SkipToken();
        PdfDictionary trailer = parser.ReadObject().AsDictionary()!;
        Assert.AreEqual(revision.XrefStmOffset, trailer.GetInteger(Name("XRefStm")));
        Assert.AreEqual(9L, trailer.GetInteger(Name("Size")));
        Assert.AreEqual(new PdfReference(1, 0), trailer.Get("Root"u8));
        Assert.IsTrue(text.Contains("\n0 9\n", StringComparison.Ordinal));
        string[] lines = text[(int)revision.XrefOffset..].Split('\n');
        Assert.AreEqual("0000000000 00000 f ", lines[2 + 6]);
        Assert.AreEqual("0000000000 00000 f ", lines[2 + 7]);

        PdfStream stm = ReadObject(file, revision.XrefStmOffset).Value.AsStream()!;
        (int Number, long Type, long Field2, long Field3)[] rows = DecodeXrefStream(file, stm);
        CollectionAssert.AreEqual(new[] { (6, 2L, 5L, 0L), (7, 2L, 5L, 1L) }, rows);
        Assert.AreEqual(PdfEntryKind.Compressed, file.Objects[6].Kind);
        Assert.AreEqual(PdfEntryKind.Compressed, file.Objects[7].Kind);
        AssertObjectsAtTheirOffsets(file);
    }

    // ------------------------------------------------------------------ incremental updates

    [TestMethod]
    public void Incremental_ThreeUpdatesChainThroughPrev_AndTheNewestEntryWins()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(3, "<< /Type /Page /Parent 2 0 R /Rotate 90 >>")
            .AddObject(5, "(five)")
            .BeginRevision(PdfXrefForm.Table)
            .AddFree(5, 1)
            .AddObject(1, "<< /Type /Catalog /Pages 2 0 R /Lang (en) >>")
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(5, "(five again)", generation: 1)
            .Build();

        Assert.AreEqual(4, file.Revisions.Count);
        Assert.AreEqual(-1L, file.Revisions[0].PreviousOffset);
        for (int i = 1; i < 4; i++)
        {
            Assert.AreEqual(file.Revisions[i - 1].XrefOffset, file.Revisions[i].PreviousOffset);
            PdfObjectParser parser = Parser(file.Bytes.ToArray());
            parser.Seek((int)file.Revisions[i].TrailerOffset);
            parser.SkipToken();
            PdfDictionary trailer = parser.ReadObject().AsDictionary()!;
            Assert.AreEqual(file.Revisions[i - 1].XrefOffset, trailer.GetInteger(Name("Prev")));
            Assert.AreEqual(file.Revisions[i].Size, (int)trailer.GetInteger(Name("Size"))!.Value);
        }

        Assert.IsTrue(file.AsText().EndsWith("startxref\n" + file.Revisions[3].XrefOffset.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n", StringComparison.Ordinal));

        // A section lists what its revision changed: the first update has objects 3 and 5 only, with no free list.
        Assert.AreEqual("3,5", Numbers(file.Revisions[1].Entries));
        Assert.AreEqual("0,1,5", Numbers(file.Revisions[2].Entries));
        Assert.AreEqual("0,5", Numbers(file.Revisions[3].Entries));

        // The newest definitions win; the object that was freed and reused has the generation of its free entry.
        Assert.AreEqual(file.Definitions.Last(definition => definition.Number == 3).Offset, file.Objects[3].Offset);
        Assert.AreNotEqual(file.Definitions.First(definition => definition.Number == 3).Offset, file.Objects[3].Offset);
        Assert.AreEqual(2, file.Objects[1].Revision);
        Assert.AreEqual(PdfEntryKind.InUse, file.Objects[5].Kind);
        Assert.AreEqual(1, file.Objects[5].Generation);
        Assert.AreEqual(3, file.Objects[5].Revision);
        Assert.AreEqual(0, file.Objects[0].NextFree);
        Assert.IsNull(file.Find(5, 0));
        Assert.IsNotNull(file.Find(5, 1));
        AssertObjectsAtTheirOffsets(file);
    }

    [TestMethod]
    public void Incremental_MixesFormsInOneFile()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Stream)
            .AddObjectStream(5, [(6, "(a)")])
            .BeginRevision(PdfXrefForm.Hybrid)
            .AddObjectStream(7, [(8, "(b)")])
            .Build();

        Assert.AreEqual(3, file.Revisions.Count);
        CollectionAssert.AreEqual(
            new[] { PdfXrefForm.Table, PdfXrefForm.Stream, PdfXrefForm.Hybrid },
            file.Revisions.Select(revision => revision.Form).ToArray());

        // Objects 5 to 8 are used by the revisions, so the cross-reference streams take 9 and then 10 (the numbers above everything used before them).
        Assert.AreEqual(9, file.Revisions[1].XrefStreamNumber);
        Assert.AreEqual(10, file.Revisions[2].XrefStreamNumber);
        Assert.AreEqual(11, file.Revisions[2].Size);
        Assert.AreEqual(file.Revisions[0].XrefOffset, file.Revisions[1].PreviousOffset);
        Assert.AreEqual(file.Revisions[1].XrefOffset, file.Revisions[2].PreviousOffset);
        Assert.AreEqual(5, file.Objects[6].ObjectStreamNumber);
        Assert.AreEqual(7, file.Objects[8].ObjectStreamNumber);
        AssertObjectsAtTheirOffsets(file);
    }

    // ------------------------------------------------------------------ the builder itself

    [TestMethod]
    public void Build_IsDeterministic_AndRepeatable()
    {
        PdfTestFileBuilder builder = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Hybrid)
            .AddObjectStream(5, [(6, "<< /A 1 >>")], flate: true)
            .AddStream(9, "/Type /Test", Encoding.Latin1.GetBytes("deflated deflated deflated"), flate: true)
            .BeginRevision(PdfXrefForm.Stream)
            .AddObject(6, "(again)");

        byte[] first = builder.Build().Bytes.ToArray();
        byte[] second = builder.Build().Bytes.ToArray();
        CollectionAssert.AreEqual(first, second);
        Assert.AreEqual("deflated deflated deflated", Encoding.Latin1.GetString(Inflate(builder.Build().Objects[9].StreamData!)));
    }

    [TestMethod]
    public void Builder_RejectsFilesThatAreNotPossible()
    {
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder().AddObject(1, "null").Build());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder().AddObject(1, "null").AddObject(1, "null"));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder().AddObjectStream(2, [(3, "null")]));
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder(PdfXrefForm.Hybrid).AddObject(1, "null").SetRoot(1).Build());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder(PdfXrefForm.Stream).AddObject(1, "null").SetRoot(1).UseXrefStreamNumber(1).Build());
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = new PdfTestFileBuilder().UseXrefStreamNumber(5));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = new PdfTestFileBuilder().AddObject(0, "null"));
    }

    // ------------------------------------------------------------------ damage

    [TestMethod]
    public void Truncate_InTheLastTable_LosesTheSectionButKeepsTheObjects()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.Truncate(intact, (int)intact.Revisions[0].TrailerOffset + 3);

        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual((int)intact.Revisions[0].TrailerOffset + 3, file.Length);
        Assert.AreEqual(0, file.Revisions.Count);
        Assert.AreEqual(1, file.Notes.Count);

        // Scanning finds the four objects where they are; it cannot see the free entry of object 0.
        Assert.AreEqual("1,2,3,4", string.Join(',', file.Objects.Keys.Order()));
        foreach (int number in file.Objects.Keys)
        {
            Assert.AreEqual(intact.Objects[number].Offset, file.Objects[number].Offset);
        }
    }

    [TestMethod]
    public void Truncate_InsideAnObject_LosesThatObjectAndTheOnesAfterIt()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.Truncate(intact, (int)intact.Objects[3].Offset + 10);

        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual("1,2", string.Join(',', file.Objects.Keys.Order()));
        Assert.AreEqual(2, file.Definitions.Count);
    }

    [TestMethod]
    public void Truncate_OnlyTheEndMarker_NeedsNoRepair()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.Truncate(intact, intact.Length - "%%EOF\n".Length);

        Assert.IsFalse(file.RequiresRepair);
        Assert.AreEqual(1, file.Revisions.Count);
        Assert.AreEqual(intact.Objects.Count, file.Objects.Count);
        Assert.AreEqual(PdfEntryKind.Free, file.Objects[0].Kind);

        // Cutting inside the offset after startxref does need repair.
        PdfTestFile inside = PdfDamage.Truncate(intact, (int)intact.Revisions[0].StartXrefValueOffset + 1);
        Assert.IsTrue(inside.RequiresRepair);
        Assert.AreEqual(1, inside.Revisions.Count);
        Assert.AreEqual(-1L, inside.Revisions[0].StartXrefValue);
    }

    [TestMethod]
    public void Truncate_AnIncrementalUpdate_FallsBackToTheOlderDefinitions()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal()
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(3, "<< /Type /Page /Parent 2 0 R /Rotate 90 >>")
            .AddObject(5, "(new)")
            .Build();
        PdfFileObject update = intact.Definitions.Last(definition => definition.Number == 3);
        PdfTestFile file = PdfDamage.Truncate(intact, (int)update.Offset);

        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual(1, file.Revisions.Count);
        Assert.AreEqual(intact.Definitions.First(definition => definition.Number == 3).Offset, file.Objects[3].Offset);
        Assert.IsFalse(file.Objects.ContainsKey(5));
    }

    [TestMethod]
    public void ShiftOffsets_MovesTheObjectsAndLeavesTheClaims()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream)
            .AddObjectStream(5, [(6, "(a)")])
            .Build();
        PdfTestFile file = PdfDamage.ShiftOffsets(intact, 7);

        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual(intact.Length + 7, file.Length);
        Assert.AreEqual(intact.Objects[3].Offset + 7, file.Objects[3].Offset);
        Assert.AreEqual(intact.Objects[3].Offset, file.Revisions[0].Entries.Single(entry => entry.Number == 3).Offset);
        Assert.AreEqual(intact.Revisions[0].XrefOffset, file.Revisions[0].StartXrefValue);
        Assert.AreEqual(intact.Revisions[0].XrefOffset + 7, file.Revisions[0].XrefOffset);
        Assert.AreEqual("%xxxxx\n", file.AsText().Substring(intact.HeaderLength, 7));
        Assert.AreEqual(PdfEntryKind.Compressed, file.Objects[6].Kind);
        foreach (PdfExpectedObject entry in file.Objects.Values.Where(entry => entry.Kind == PdfEntryKind.InUse))
        {
            Assert.AreEqual(entry.Offset, ReadObject(file, entry.Offset).Offset);
            Assert.AreEqual(entry.Number, ReadObject(file, entry.Offset).Reference.ObjectNumber);
        }

        // The startxref that the bytes state is the old, now wrong, offset.
        Assert.IsTrue(file.AsText().EndsWith("startxref\n" + intact.Revisions[0].XrefOffset.ToString(CultureInfo.InvariantCulture) + "\n%%EOF\n", StringComparison.Ordinal));
    }

    [TestMethod]
    public void RemoveTrailer_BlanksTheTrailerOfATable_OrTheWholeXrefStream()
    {
        PdfTestFile table = PdfDamage.RemoveTrailer(PdfTestFileBuilder.CreateMinimal().Build());
        Assert.IsFalse(table.AsText().Contains("trailer", StringComparison.Ordinal));
        Assert.IsTrue(table.AsText().Contains("startxref", StringComparison.Ordinal));
        Assert.IsTrue(table.RequiresRepair);
        Assert.AreEqual(0, table.Revisions.Count);
        Assert.AreEqual(4, table.Objects.Count);

        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream).Build();
        PdfTestFile stream = PdfDamage.RemoveTrailer(intact);
        Assert.IsFalse(stream.AsText().Contains("/XRef", StringComparison.Ordinal));
        Assert.AreEqual(intact.Length, stream.Length);
        Assert.IsTrue(stream.RequiresRepair);
        Assert.IsFalse(stream.Objects.ContainsKey(5));
        Assert.AreEqual(4, stream.Objects.Count);
    }

    [TestMethod]
    public void RemoveStartXref_BlanksTheKeywordAndTheOffset()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.RemoveStartXref(intact);

        Assert.IsFalse(file.AsText().Contains("startxref", StringComparison.Ordinal));
        Assert.IsTrue(file.AsText().EndsWith("%%EOF\n", StringComparison.Ordinal));
        Assert.AreEqual(intact.Length, file.Length);
        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual(-1L, file.Revisions[0].StartXrefValue);
        Assert.IsTrue(file.AsText().Contains("trailer", StringComparison.Ordinal));
    }

    [TestMethod]
    public void WrongLength_ChangesOnlyTheDeclaredLength()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        foreach (long declared in new long[] { 3, 17, 4000 })
        {
            PdfTestFile file = PdfDamage.WrongLength(intact, 4, declared);

            Assert.IsFalse(file.RequiresRepair);
            Assert.AreEqual(intact.Length, file.Length);
            Assert.AreEqual(declared, file.Objects[4].DeclaredLength);
            Assert.AreEqual(17, file.Objects[4].StreamData!.Length);
            Initialize();
            PdfIndirectObject read = ReadObject(file, file.Objects[4].Offset);
            PdfStream stream = read.Value.AsStream()!;

            // The data is where it was and 17 bytes long; a length of 17 is the one that is right.
            Assert.AreEqual(declared == 17 ? 0 : 1, _aggregator.GetCount(s_ps3102));
            Assert.AreEqual(17L, stream.DataLength);
            Assert.AreEqual("0 0 m 100 100 l S", Encoding.Latin1.GetString(file.Bytes.Span.Slice((int)stream.DataOffset, 17)));
            Assert.AreEqual(file.Objects[4].EndOffset, read.EndOffset);
        }
    }

    [TestMethod]
    public void RemoveEndObj_BlanksTheKeyword_AndTheParserRecovers()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.RemoveEndObj(intact, 2);

        Assert.IsFalse(file.RequiresRepair);
        Assert.AreEqual(intact.Length, file.Length);
        Assert.AreEqual(intact.Objects.Count, file.Objects.Count);
        string text = file.AsText();
        Assert.AreEqual(3, Occurrences(text, "endobj"));
        PdfIndirectObject read = ReadObject(file, file.Objects[2].Offset);
        Assert.AreEqual(1, _aggregator.GetCount(s_ps3104));
        Assert.AreEqual(new PdfReference(2, 0), read.Reference);
        Assert.AreEqual("Pages", NameText(read.Value.AsDictionary()!.Get("Type"u8)));

        // The object ends after its dictionary; the blanks that replaced the keyword are skipped by whoever reads on.
        Assert.AreEqual(file.Objects[2].Offset + "2 0 obj\n".Length + "<< /Type /Pages /Kids [3 0 R] /Count 1 >>".Length, read.EndOffset);
    }

    [TestMethod]
    public void RedirectTableEntry_PointsTheEntryElsewhere()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.RedirectTableEntry(intact, 3, intact.Objects[2].Offset);

        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual(intact.Length, file.Length);
        Assert.AreEqual(intact.Objects[3].Offset, file.Objects[3].Offset);
        Assert.AreEqual(intact.Objects[2].Offset, file.Revisions[0].Entries.Single(entry => entry.Number == 3).Offset);
        int entry = (int)file.Revisions[0].TableEntryOffsets[3];
        Assert.AreEqual(intact.Objects[2].Offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n ", file.AsText().Substring(entry, 19));
        Assert.AreEqual(3, ReadObject(file, file.Objects[3].Offset).Reference.ObjectNumber);
        Assert.ThrowsExactly<InvalidOperationException>(() => _ = PdfDamage.RedirectTableEntry(PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream).Build(), 3, 1));
    }

    [TestMethod]
    public void Damage_Combines_AndKeepsAllNotes()
    {
        PdfTestFile intact = PdfTestFileBuilder.CreateMinimal().Build();
        PdfTestFile file = PdfDamage.WrongLength(PdfDamage.RemoveStartXref(PdfDamage.ShiftOffsets(intact, 5)), 4, 9);

        Assert.AreEqual(3, file.Notes.Count);
        Assert.IsTrue(file.RequiresRepair);
        Assert.AreEqual(9L, file.Objects[4].DeclaredLength);
        Assert.AreEqual(intact.Objects[4].Offset + 5, file.Objects[4].Offset);
        Assert.AreEqual(4, ReadObject(file, file.Objects[4].Offset).Reference.ObjectNumber);
        Assert.AreEqual(0, intact.Notes.Count);
    }

    // ------------------------------------------------------------------ helpers

    private static long Offset(PdfTestFile file, int number)
    {
        return file.Objects[number].Offset;
    }

    private static string Numbers(IEnumerable<PdfExpectedObject> entries)
    {
        return string.Join(',', entries.Select(entry => entry.Number));
    }

    private static int Occurrences(string text, string word)
    {
        int count = 0;
        int index = 0;
        while ((index = text.IndexOf(word, index, StringComparison.Ordinal)) >= 0)
        {
            count++;
            index += word.Length;
        }

        return count;
    }

    private PdfName Name(string text)
    {
        return new PdfNameTable(null, _guard).Intern(Encoding.Latin1.GetBytes(text));
    }

    private static string NameText(PdfObject? value)
    {
        var name = value as PdfName;
        Assert.IsNotNull(name);
        return Encoding.Latin1.GetString(name.Bytes);
    }

    private static long[] IntegerArray(PdfArray array)
    {
        long[] result = new long[array.Count];
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = array[i]!.AsInteger()!.Value;
        }

        return result;
    }

    private PdfObjectParser Parser(byte[] bytes)
    {
        return new PdfObjectParser(bytes, new PdfNameTable(null, _guard), _guard);
    }

    private PdfIndirectObject ReadObject(PdfTestFile file, long offset)
    {
        PdfObjectParser parser = Parser(file.Bytes.ToArray());
        parser.Seek((int)offset);
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject result), "No object at offset " + offset.ToString(CultureInfo.InvariantCulture));
        return result;
    }

    // Every object that the map says is in use starts at its offset, with its number and generation, and ends where the map says; and no entry of
    // the map is damaged enough for the parser to report.
    private void AssertObjectsAtTheirOffsets(PdfTestFile file)
    {
        foreach (PdfExpectedObject entry in file.Objects.Values.Where(entry => entry.Kind == PdfEntryKind.InUse))
        {
            PdfIndirectObject read = ReadObject(file, entry.Offset);
            Assert.AreEqual(new PdfReference(entry.Number, entry.Generation), read.Reference);
            Assert.AreEqual(entry.Offset, read.Offset);
            Assert.AreEqual(entry.EndOffset, read.EndOffset);
            Assert.AreEqual(entry.StreamData is null ? 0L : entry.StreamData.Length, read.Value.AsStream()?.DataLength ?? 0L);
        }

        Assert.AreEqual(0, _aggregator.GetCount(s_ps3102));
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3104));
    }

    private static byte[] Inflate(ReadOnlySpan<byte> data)
    {
        using var input = new MemoryStream(data.ToArray());
        using var zlib = new ZLibStream(input, CompressionMode.Decompress);
        using var output = new MemoryStream();
        zlib.CopyTo(output);
        return output.ToArray();
    }

    // Section 7.5.8: /W, /Index (default [0 Size]), and the filter with an optional PNG predictor, read without the help of the builder.
    private (int Number, long Type, long Field2, long Field3)[] DecodeXrefStream(PdfTestFile file, PdfStream stream)
    {
        PdfDictionary dictionary = stream.Dictionary;
        byte[] data = file.Bytes.Span.Slice((int)stream.DataOffset, (int)stream.DataLength).ToArray();
        if (dictionary.Get("Filter"u8) is not null)
        {
            Assert.AreEqual("FlateDecode", NameText(dictionary.Get("Filter"u8)));
            data = Inflate(data);
        }

        long[] w = IntegerArray(dictionary.GetArray(Name("W"))!);
        int rowWidth = (int)(w[0] + w[1] + w[2]);
        if (dictionary.GetDictionary(Name("DecodeParms")) is { } parameters)
        {
            // Predictor 12 is PNG with the filter chosen per row: each row starts with its filter type, and only type 2 (Up) is used here.
            Assert.AreEqual(12L, parameters.GetInteger(Name("Predictor")));
            Assert.AreEqual((long)rowWidth, parameters.GetInteger(Name("Columns")));
            byte[] plain = new byte[data.Length / (rowWidth + 1) * rowWidth];
            for (int row = 0; row < plain.Length / rowWidth; row++)
            {
                Assert.AreEqual((byte)2, data[row * (rowWidth + 1)]);
                for (int column = 0; column < rowWidth; column++)
                {
                    int above = row == 0 ? 0 : plain[((row - 1) * rowWidth) + column];
                    plain[(row * rowWidth) + column] = (byte)(data[(row * (rowWidth + 1)) + 1 + column] + above);
                }
            }

            data = plain;
        }

        long[] index = dictionary.GetArray(Name("Index")) is { } given ? IntegerArray(given) : [0, dictionary.GetInteger(Name("Size"))!.Value];
        var result = new List<(int Number, long Type, long Field2, long Field3)>();
        int position = 0;
        for (int run = 0; run < index.Length; run += 2)
        {
            for (long k = 0; k < index[run + 1]; k++)
            {
                long Field(long width, long fallback)
                {
                    if (width == 0)
                    {
                        return fallback;
                    }

                    long value = 0;
                    for (long b = 0; b < width; b++)
                    {
                        value = (value << 8) | data[position++];
                    }

                    return value;
                }

                long type = Field(w[0], 1);
                long field2 = Field(w[1], 0);
                long field3 = Field(w[2], 0);
                result.Add(((int)(index[run] + k), type, field2, field3));
            }
        }

        Assert.AreEqual(data.Length, position);
        return [.. result];
    }
}
