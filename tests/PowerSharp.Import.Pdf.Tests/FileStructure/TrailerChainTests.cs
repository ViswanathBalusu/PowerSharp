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
/// Tests of <see cref="TrailerChain"/> (T31.03.03, FR-IMP-042, FR-IMP-044): <c>/Prev</c> chains of incremental updates, newest-wins merging, loops and
/// limits, the hybrid-reference seam, and the validation of <c>/Root</c> and <c>/Size</c>. Files with revisions come from <see cref="PdfTestFileBuilder"/>,
/// whose expected object map is computed by the builder; files that need exact control of trailers are written as text with fixed-width numbers. The
/// cross-reference stream reader is another task (T31.03.04), so streams are served by a fake that answers from the builder's expectations.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-IMP-042")]
[Requirement("FR-IMP-044")]
public sealed class TrailerChainTests
{
    private static readonly DiagnosticCode s_ps3101 = DiagnosticCode.Parse("PS3101", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3104 = DiagnosticCode.Parse("PS3104", CultureInfo.InvariantCulture);
    private static readonly DiagnosticCode s_ps3119 = DiagnosticCode.Parse("PS3119", CultureInfo.InvariantCulture);

    private ImportDiagnosticAggregator _aggregator = null!;
    private LimitGuard _guard = null!;
    private PdfNameTable _names = null!;

    [TestInitialize]
    public void Initialize()
    {
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        _aggregator = new ImportDiagnosticAggregator(reporter, "test");
        _guard = new LimitGuard(reporter, CancellationToken.None) { Aggregator = _aggregator };
        _names = new PdfNameTable(null, _guard);
    }

    private int Recovered => _aggregator.GetCount(s_ps3104);

    private static byte[] Bytes(string text)
    {
        return Encoding.Latin1.GetBytes(text);
    }

    private TrailerChainStatus Read(byte[] file, out TrailerChain? chain, IXrefStreamReader? streams = null, PdfImportLimits? limits = null)
    {
        Assert.IsTrue(StartXrefLocator.TryFind(file, limits, _aggregator, out PdfStartXref start), "the file has a startxref");
        return TrailerChain.TryRead(file, start, _names, _guard, limits, streams, out chain);
    }

    private TrailerChain ReadChain(byte[] file, IXrefStreamReader? streams = null, PdfImportLimits? limits = null)
    {
        Assert.AreEqual(TrailerChainStatus.Read, Read(file, out TrailerChain? chain, streams, limits));
        return chain!;
    }

    private PdfDictionary ParseDictionary(string text)
    {
        byte[] bytes = Bytes(text);
        var parser = new PdfObjectParser(bytes, _names, _guard);
        return (PdfDictionary)parser.ReadObject();
    }

    // What the builder says an object is, against what the chain says.
    private static void AssertEntry(PdfExpectedObject expected, PdfXrefEntry actual)
    {
        string label = "object " + expected.Number.ToString(CultureInfo.InvariantCulture);
        switch (expected.Kind)
        {
            case PdfEntryKind.Free:
                Assert.AreEqual(PdfXrefEntryKind.Free, actual.Kind, label);
                break;
            case PdfEntryKind.InUse:
                Assert.AreEqual(PdfXrefEntryKind.InUse, actual.Kind, label);
                Assert.AreEqual(expected.Offset, actual.Offset, label);
                Assert.AreEqual(expected.Generation, actual.Generation, label);
                break;
            default:
                Assert.AreEqual(PdfXrefEntryKind.Compressed, actual.Kind, label);
                Assert.AreEqual(expected.ObjectStreamNumber, actual.StreamObjectNumber, label);
                Assert.AreEqual(expected.IndexInObjectStream, actual.Index, label);
                break;
        }
    }

    private static void AssertAllObjects(PdfTestFile file, TrailerChain chain)
    {
        foreach (PdfExpectedObject expected in file.Objects.Values.Where(entry => entry.Number > 0))
        {
            AssertEntry(expected, chain.GetEntry(expected.Number));
        }
    }

    private static PdfXrefEntry ToEntry(PdfExpectedObject expected)
    {
        return expected.Kind switch
        {
            PdfEntryKind.InUse => PdfXrefEntry.InUse(expected.Offset, expected.Generation),
            PdfEntryKind.Compressed => PdfXrefEntry.Compressed(expected.ObjectStreamNumber, expected.IndexInObjectStream),
            _ => PdfXrefEntry.Free,
        };
    }

    // The dictionary of the stream object at an offset, which is the trailer of a cross-reference stream section.
    private PdfDictionary StreamDictionary(PdfTestFile file, long offset)
    {
        var parser = new PdfObjectParser(file.Bytes.Span, _names, _guard);
        parser.Seek((int)offset);
        Assert.IsTrue(parser.TryReadIndirectObject(out PdfIndirectObject indirect));
        return ((PdfStream)indirect.Value).Dictionary;
    }

    // Serves the cross-reference streams of a builder file from what the builder expects them to say.
    private FakeStreamReader StreamsOf(PdfTestFile file)
    {
        var reader = new FakeStreamReader();
        foreach (PdfExpectedRevision revision in file.Revisions)
        {
            if (revision.Form == PdfXrefForm.Stream)
            {
                reader.Add(revision.XrefOffset, new XrefStreamSection(revision.XrefOffset, StreamDictionary(file, revision.XrefOffset), [.. revision.Entries.Select(ToStreamEntry)]));
            }
            else if (revision.Form == PdfXrefForm.Hybrid)
            {
                XrefStreamEntry[] compressed = [.. revision.Entries.Where(entry => entry.Kind == PdfEntryKind.Compressed).Select(ToStreamEntry)];
                reader.Add(revision.XrefStmOffset, new XrefStreamSection(revision.XrefStmOffset, StreamDictionary(file, revision.XrefStmOffset), compressed));
            }
        }

        return reader;
    }

    private static XrefStreamEntry ToStreamEntry(PdfExpectedObject expected)
    {
        return new XrefStreamEntry(expected.Number, ToEntry(expected));
    }

    // ------------------------------------------------------------------ incremental updates (FR-IMP-042)

    private static PdfTestFile ThreeRevisions()
    {
        return PdfTestFileBuilder.CreateMinimal()
            .AddObject(5, "<< /Producer (first) >>")
            .SetInfo(5)
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Contents 4 0 R >>")
            .AddObject(6, "<< /N 6 >>")
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(1, "<< /Type /Catalog /Pages 2 0 R /Lang (en) >>")
            .AddFree(4, 1)
            .AddObject(7, "<< /N 7 >>")
            .Build();
    }

    [TestMethod]
    public void ThreeRevisions_LaterSectionsOverrideEarlierOnes()
    {
        PdfTestFile file = ThreeRevisions();

        TrailerChain chain = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(3, file.Revisions.Count);
        AssertAllObjects(file, chain);
        Assert.AreEqual(file.Revisions[2].Size, chain.Size);
        Assert.AreEqual(8, chain.Size);

        // Objects 1 and 3 are the newest definitions, 4 is freed by the last revision, and 2 and 5 stay where the first revision wrote them.
        Assert.AreEqual(file.Revisions[2].Entries.Single(entry => entry.Number == 1).Offset, chain.GetEntry(1).Offset);
        Assert.AreEqual(file.Revisions[1].Entries.Single(entry => entry.Number == 3).Offset, chain.GetEntry(3).Offset);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(4).Kind);
        Assert.AreEqual(file.Revisions[0].Entries.Single(entry => entry.Number == 2).Offset, chain.GetEntry(2).Offset);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
        Assert.AreEqual(0, Recovered);
        Assert.AreEqual(0, chain.ToleratedCount);
    }

    [TestMethod]
    public void ThreeRevisions_SectionsAreListedNewestFirst()
    {
        PdfTestFile file = ThreeRevisions();

        TrailerChain chain = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(3, chain.Sections.Count);
        Assert.AreEqual(file.Revisions[2].XrefOffset, chain.Sections[0].Offset);
        Assert.AreEqual(file.Revisions[1].XrefOffset, chain.Sections[1].Offset);
        Assert.AreEqual(file.Revisions[0].XrefOffset, chain.Sections[2].Offset);
        Assert.IsTrue(chain.Sections.All(section => !section.IsStream && section.HybridStreamOffset == -1));
        Assert.AreSame(chain.Sections[0].Trailer, chain.Trailer);

        // Each trailer names the previous section, as the builder wrote it.
        Assert.AreEqual(file.Revisions[1].XrefOffset, chain.Sections[0].Trailer.Get("Prev"u8)!.AsInteger().GetValueOrDefault());
        Assert.AreEqual(file.Revisions[0].XrefOffset, chain.Sections[1].Trailer.Get("Prev"u8)!.AsInteger().GetValueOrDefault());
        Assert.IsNull(chain.Sections[2].Trailer.Get("Prev"u8));
        Assert.AreEqual(file.Revisions[2].Entries.Count, chain.Sections[0].EntryCount);
    }

    [TestMethod]
    public void ThreeRevisions_TrailerKeysComeFromTheNewestTrailer()
    {
        PdfTestFile file = ThreeRevisions();

        TrailerChain chain = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(file.RootNumber, chain.Root.ObjectNumber);
        Assert.AreEqual(0, chain.Root.Generation);
        Assert.AreEqual(file.InfoNumber, chain.Info!.AsReference()!.ObjectNumber);
        Assert.IsNull(chain.Encrypt);

        // The builder ends the second identifier of the trailer of revision n with A0 + n; the newest trailer is revision 2.
        Assert.IsNotNull(chain.Id);
        Assert.AreEqual(2, chain.Id.Count);
        Assert.IsTrue(chain.Id[0]!.AsString()!.BytesEqual(Convert.FromHexString("000102030405060708090A0B0C0D0E0F")));
        Assert.IsTrue(chain.Id[1]!.AsString()!.BytesEqual(Convert.FromHexString("000102030405060708090A0B0C0D0EA2")));
    }

    [TestMethod]
    public void ThreeRevisions_TheObjectStoreResolvesTheNewestObjects()
    {
        PdfTestFile file = ThreeRevisions();
        TrailerChain chain = ReadChain(file.Bytes.ToArray());
        var store = new PdfObjectStore(file.Bytes, chain, _guard, null, chain.Names);

        PdfDictionary page = store.Resolve(new PdfReference(3, 0)).AsDictionary()!;
        PdfDictionary catalog = store.Resolve(chain.Root).AsDictionary()!;

        // The page of the second revision has a 300 by 300 media box; the first revision's has 200 by 200.
        Assert.AreEqual(300L, page.GetArray(chain.Names.InternDecoded("MediaBox"u8))![2]!.AsInteger().GetValueOrDefault());
        Assert.IsNotNull(catalog.GetString(chain.Names.InternDecoded("Lang"u8)));
        Assert.IsTrue(store.Resolve(new PdfReference(4, 0)).IsNull);
        Assert.IsTrue(store.Resolve(new PdfReference(4, 1)).IsNull);
        Assert.IsNotNull(store.Resolve(new PdfReference(7, 0)).AsDictionary());
    }

    [TestMethod]
    public void OneRevision_IsAChainOfOne()
    {
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();

        TrailerChain chain = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(1, chain.Sections.Count);
        AssertAllObjects(file, chain);
        Assert.AreEqual(5, chain.Size);
        Assert.AreEqual(4, chain.ListedCount);
        Assert.IsNull(chain.Info);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(0).Kind);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(40).Kind);
    }

    [TestMethod]
    public void OlderTrailersAreNotConsultedForTheKeysOfTheNewest()
    {
        // The older trailer has /Info and /Encrypt, the newest has neither: the file as of the newest revision has none, and an older /Encrypt must not apply.
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long info = text.Object(2, "<< /Title (t) >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Used(info));
        text.Trailer("/Size 3 /Root 1 0 R /Info 2 0 R /Encrypt << /Filter /Standard >> /ID [<AA> <BB>]");
        text.StartXref(older);
        long catalog2 = text.Object(1, "<< /Type /Catalog /Version /1.7 >>");
        long newest = text.Table(1, TextFile.Used(catalog2));
        text.Trailer("/Size 3 /Root 1 0 R /Prev " + TextFile.Fixed(older));
        text.StartXref(newest);

        TrailerChain chain = ReadChain(text.ToBytes());

        Assert.AreEqual(2, chain.Sections.Count);
        Assert.IsNull(chain.Info);
        Assert.IsNull(chain.Encrypt);
        Assert.IsNull(chain.Id);
        Assert.AreEqual(catalog2, chain.GetEntry(1).Offset);
        Assert.AreEqual(info, chain.GetEntry(2).Offset);
    }

    [TestMethod]
    public void NewestTrailerSuppliesEncryptAsAReferenceOrADictionary()
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long encrypt = text.Object(2, "<< /Filter /Standard /V 1 >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Used(encrypt));
        text.Trailer("/Size 3 /Root 1 0 R /Encrypt 2 0 R /ID [<AA> <BB>]");
        text.StartXref(table);

        TrailerChain chain = ReadChain(text.ToBytes());

        Assert.AreEqual(2, chain.Encrypt!.AsReference()!.ObjectNumber);
        Assert.IsTrue(chain.Id![1]!.AsString()!.BytesEqual([0xBB]));
        Assert.AreEqual(0, Recovered);

        var direct = new TextFile();
        long catalog2 = direct.Object(1, "<< /Type /Catalog >>");
        long table2 = direct.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog2));
        direct.Trailer("/Size 2 /Root 1 0 R /Encrypt << /Filter /Standard /V 1 >>");
        direct.StartXref(table2);

        Assert.IsNotNull(ReadChain(direct.ToBytes()).Encrypt!.AsDictionary());
    }

    // ------------------------------------------------------------------ /Prev loops and bounds (FR-IMP-503)

    private sealed record Built(byte[] Bytes, long OlderOffset, long NewerOffset);

    // Two sections, the older one first. The /Prev values are written in ten digits, so that the offsets do not depend on them and two passes find them.
    private static Built BuildTwoSections(long? previousOfOlder, long? previousOfNewer)
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog /Pages 2 0 R >>");
        long pages = text.Object(2, "<< /Type /Pages /Kids [] /Count 0 >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Used(pages));
        text.Trailer("/Size 3 /Root 1 0 R" + " " + PrevEntry(previousOfOlder));
        text.StartXref(older);
        long pages2 = text.Object(2, "<< /Type /Pages /Kids [] /Count 0 /Rev 2 >>");
        long newer = text.Table(2, TextFile.Used(pages2));
        text.Trailer("/Size 3 /Root 1 0 R" + " " + PrevEntry(previousOfNewer));
        text.StartXref(newer);
        return new Built(text.ToBytes(), older, newer);
    }

    // An absent /Prev is written as another key of the same length, so that the first pass and the second put every byte at the same offset.
    private static string PrevEntry(long? previous)
    {
        return (previous is null ? "/Prex " : "/Prev ") + TextFile.Fixed(previous.GetValueOrDefault());
    }

    private static Built BuildLooping(Func<Built, (long? Older, long? Newer)> previous)
    {
        Built first = BuildTwoSections(null, null);
        (long? older, long? newer) = previous(first);
        return BuildTwoSections(older, newer);
    }

    [TestMethod]
    public void TwoSectionsPointingAtEachOther_StopAtTheLoop()
    {
        // The newer section's /Prev is the older one; the older one's /Prev is the newer one again.
        Built file = BuildLooping(first => (first.NewerOffset, first.OlderOffset));

        TrailerChain chain = ReadChain(file.Bytes);

        Assert.AreEqual(2, chain.Sections.Count);
        Assert.AreEqual(file.NewerOffset, chain.Sections[0].Offset);
        Assert.AreEqual(file.OlderOffset, chain.Sections[1].Offset);
        Assert.AreEqual(1, Recovered);
        Assert.AreEqual(1, chain.ToleratedCount);

        // Both sections were merged, the newer one first.
        Assert.IsTrue(file.NewerOffset > file.OlderOffset);
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(1).Kind);
        long newestPages = Encoding.Latin1.GetString(file.Bytes).LastIndexOf("2 0 obj", StringComparison.Ordinal);
        Assert.AreEqual(newestPages, chain.GetEntry(2).Offset);
    }

    [TestMethod]
    public void ASectionThatPointsAtItself_ReadsOnce()
    {
        // The offset of the table is only known after it is written; the offsets are fixed width, so a second pass finds it.
        static byte[] Write(long previous)
        {
            var text = new TextFile();
            long catalog = text.Object(1, "<< /Type /Catalog >>");
            long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
            text.Trailer("/Size 2 /Root 1 0 R /Prev " + TextFile.Fixed(previous));
            text.StartXref(table);
            return text.ToBytes();
        }

        byte[] probe = Write(0);
        long offset = Encoding.Latin1.GetString(probe).IndexOf("xref\n0 2", StringComparison.Ordinal);

        TrailerChain chain = ReadChain(Write(offset));

        Assert.AreEqual(1, chain.Sections.Count);
        Assert.AreEqual(offset, chain.Sections[0].Offset);
        Assert.AreEqual(1, Recovered);
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(1).Kind);
    }

    [TestMethod]
    public void ALoop_StopsWithoutAnAggregator()
    {
        Built file = BuildLooping(first => (first.NewerOffset, first.OlderOffset));
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var plain = new LimitGuard(reporter, CancellationToken.None);
        Assert.IsTrue(StartXrefLocator.TryFind(file.Bytes, null, null, out PdfStartXref start));

        TrailerChainStatus status = TrailerChain.TryRead(file.Bytes, start, null, plain, null, null, out TrailerChain? chain);

        Assert.AreEqual(TrailerChainStatus.Read, status);
        Assert.AreEqual(2, chain!.Sections.Count);
    }

    [TestMethod]
    public void MoreSectionsThanTheLimit_AreIgnoredWithPs3119()
    {
        PdfTestFile file = ThreeRevisions();
        var limits = new PdfImportLimits { MaxXrefSections = 2 };

        TrailerChain chain = ReadChain(file.Bytes.ToArray(), null, limits);

        // Only the two newest sections are read: object 5, which only the first revision lists, is not known.
        Assert.AreEqual(2, chain.Sections.Count);
        Assert.AreEqual(1, _aggregator.GetCount(s_ps3119));
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(3).Kind);
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(6).Kind);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(5).Kind);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(2).Kind);
    }

    [TestMethod]
    public void AChainExactlyAsLongAsTheLimit_IsNotTruncated()
    {
        PdfTestFile file = ThreeRevisions();
        var limits = new PdfImportLimits { MaxXrefSections = 3 };

        TrailerChain chain = ReadChain(file.Bytes.ToArray(), null, limits);

        Assert.AreEqual(3, chain.Sections.Count);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3119));
        AssertAllObjects(file, chain);
    }

    [TestMethod]
    public void ObjectsOfAllSectionsTogether_AreCheckedAgainstMaxObjects()
    {
        // Each section lists at most 5 entries, which MaxObjects = 5 allows; the two together list 6 distinct objects (object 0 is no object).
        var text = new TextFile();
        long[] offsets = [text.Object(1, "<< >>"), text.Object(2, "<< >>"), text.Object(3, "<< >>"), text.Object(4, "<< >>")];
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(offsets[0]), TextFile.Used(offsets[1]), TextFile.Used(offsets[2]), TextFile.Used(offsets[3]));
        text.Trailer("/Size 5 /Root 1 0 R");
        text.StartXref(older);
        long more = text.Object(5, "<< >>");
        long extra = text.Object(6, "<< >>");
        long newer = text.Table(5, TextFile.Used(more), TextFile.Used(extra));
        text.Trailer("/Size 7 /Root 1 0 R /Prev " + TextFile.Fixed(older));
        text.StartXref(newer);
        var limits = new PdfImportLimits { MaxObjects = 5 };
        byte[] bytes = text.ToBytes();

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Read(bytes, out _, null, limits));

        var enough = new PdfImportLimits { MaxObjects = 6 };
        Assert.AreEqual(6, ReadChain(bytes, null, enough).ListedCount);
    }

    // ------------------------------------------------------------------ /Prev values and unreadable sections

    private TrailerChainStatus ReadWithPrev(string prev, out TrailerChain? chain)
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R /Prev " + prev);
        text.StartXref(table);
        return Read(text.ToBytes(), out chain);
    }

    [TestMethod]
    [DataRow("9999999")]
    [DataRow("-5")]
    [DataRow("/Name")]
    [DataRow("12.5")]
    [DataRow("(text)")]
    [DataRow("1 0 R")]
    public void APrevThatCannotLeadToASection_IsUnreadable(string prev)
    {
        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, ReadWithPrev(prev, out TrailerChain? chain));
        Assert.IsNull(chain);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
    }

    [TestMethod]
    public void APrevThatPointsAtAnObject_IsUnreadableWithoutAStreamReader()
    {
        // Offset 12 is inside the binary comment of the header: not a table, and without a stream reader no stream.
        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, ReadWithPrev("12", out _));
    }

    [TestMethod]
    public void APrevOfZero_EndsTheChainWithPs3104()
    {
        Assert.AreEqual(TrailerChainStatus.Read, ReadWithPrev("0", out TrailerChain? chain));

        Assert.AreEqual(1, chain!.Sections.Count);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void APrevThatIsAnIntegralReal_IsTakenAsTheInteger()
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R");
        text.StartXref(older);
        long newer = text.Table(1, TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R /Prev " + older.ToString(CultureInfo.InvariantCulture) + ".0");
        text.StartXref(newer);

        TrailerChain chain = ReadChain(text.ToBytes());

        Assert.AreEqual(2, chain.Sections.Count);
        Assert.AreEqual(1, Recovered);
    }

    [TestMethod]
    public void AnOlderSectionThatIsDamaged_MakesTheChainUnreadable()
    {
        // The older table is cut short: the newest section is fine, but the objects of the older revision would be lost, so the file is repaired.
        PdfTestFile file = ThreeRevisions();
        byte[] bytes = file.Bytes.ToArray();
        long olderTrailer = file.Revisions[1].TrailerOffset;
        bytes.AsSpan((int)olderTrailer, 7).Fill((byte)' ');

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(bytes, out TrailerChain? chain));
        Assert.IsNull(chain);
    }

    [TestMethod]
    public void TheNewestSectionThatIsDamaged_MakesTheChainUnreadable()
    {
        PdfTestFile file = PdfDamage.RemoveTrailer(PdfTestFileBuilder.CreateMinimal().Build());

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(file.Bytes.ToArray(), out _));
    }

    [TestMethod]
    public void StaleOffsets_MakeTheChainUnreadable()
    {
        PdfTestFile file = PdfDamage.ShiftOffsets(PdfTestFileBuilder.CreateMinimal().Build(), 12);

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(file.Bytes.ToArray(), out _));
    }

    // ------------------------------------------------------------------ a newer revision that lost its startxref (open question 27)

    [TestMethod]
    public void ABlankedNewestStartXref_IsRecognisedAsALaterRevision()
    {
        PdfTestFile file = PdfDamage.RemoveStartXref(ThreeRevisions());

        // The locator now finds the startxref of the second revision, and a section that would silently drop the third.
        Assert.AreEqual(TrailerChainStatus.LaterRevisionFound, Read(file.Bytes.ToArray(), out TrailerChain? chain));
        Assert.IsNull(chain);
        Assert.AreEqual(0, _aggregator.GetCount(s_ps3101));
    }

    [TestMethod]
    public void ABlankedStartXrefOfAStreamRevision_IsRecognisedToo()
    {
        PdfTestFile built = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream)
            .BeginRevision(PdfXrefForm.Stream)
            .AddObject(5, "<< /N 5 >>")
            .Build();
        PdfTestFile file = PdfDamage.RemoveStartXref(built);

        Assert.AreEqual(TrailerChainStatus.LaterRevisionFound, Read(file.Bytes.ToArray(), out _, StreamsOf(built)));
    }

    [TestMethod]
    public void TextAfterTheLastEndOfFile_IsNotALaterRevision()
    {
        // A comment that mentions the word, a longer keyword, and the name /XRefStm are not the start of a section.
        PdfTestFile file = PdfTestFileBuilder.CreateMinimal().Build();
        byte[] bytes = [.. file.Bytes.Span, .. Bytes("% the trailer is above\ntrailers are not\n<< /XRefStm 5 /Type /XRefStm >>\n")];

        TrailerChain chain = ReadChain(bytes);

        Assert.AreEqual(1, chain.Sections.Count);
        AssertAllObjects(file, chain);
    }

    // ------------------------------------------------------------------ /Root (FR-IMP-042)

    private TrailerChainStatus ReadWithTrailer(string trailerEntries, out TrailerChain? chain)
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long other = text.Object(3, "<< >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Free(0, 1), TextFile.Used(other));
        text.Trailer(trailerEntries);
        text.StartXref(table);
        return Read(text.ToBytes(), out chain);
    }

    [TestMethod]
    [DataRow("/Size 4")]
    [DataRow("/Size 4 /Root 2 0 R")]
    [DataRow("/Size 4 /Root 1 1 R")]
    [DataRow("/Size 4 /Root 0 0 R")]
    [DataRow("/Size 4 /Root 9 0 R")]
    [DataRow("/Size 4 /Root << /Type /Catalog >>")]
    [DataRow("/Size 4 /Root 1")]
    public void ARootThatIsNotAnObjectInUse_NeedsRepair(string trailer)
    {
        Assert.AreEqual(TrailerChainStatus.RootMissing, ReadWithTrailer(trailer, out TrailerChain? chain));
        Assert.IsNull(chain);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void ARootInTheNewestTrailerOnly_IsRequired()
    {
        // The older trailer has a /Root, the newest does not: the newest decides.
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R");
        text.StartXref(older);
        long newer = text.Table(1, TextFile.Used(catalog));
        text.Trailer("/Size 2 /Prev " + TextFile.Fixed(older));
        text.StartXref(newer);

        Assert.AreEqual(TrailerChainStatus.RootMissing, Read(text.ToBytes(), out _));
    }

    [TestMethod]
    public void ARootInAnObjectStream_IsAccepted()
    {
        // A stream section that lists the catalog as compressed; the generation of a compressed object is 0.
        var text = new TextFile();
        long table = text.Object(5, "<< /Type /ObjStm >>");
        text.StartXref(table);
        var reader = new FakeStreamReader();
        reader.Add(table, new XrefStreamSection(table, ParseDictionary("<< /Type /XRef /Size 6 /Root 1 0 R >>"), [new XrefStreamEntry(1, PdfXrefEntry.Compressed(5, 0)), new XrefStreamEntry(5, PdfXrefEntry.InUse(table, 0))]));

        TrailerChain chain = ReadChain(text.ToBytes(), reader);

        Assert.AreEqual(PdfXrefEntryKind.Compressed, chain.GetEntry(1).Kind);
        Assert.AreEqual(1, chain.Root.ObjectNumber);
    }

    // ------------------------------------------------------------------ /Size (FR-IMP-042)

    [TestMethod]
    public void ASizeAboveTheListedObjects_IsKept()
    {
        Assert.AreEqual(TrailerChainStatus.Read, ReadWithTrailer("/Size 100 /Root 1 0 R", out TrailerChain? chain));

        Assert.AreEqual(100, chain!.Size);
        Assert.AreEqual(0, Recovered);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(99).Kind);
    }

    [TestMethod]
    [DataRow("/Root 1 0 R")]
    [DataRow("/Size 3 /Root 1 0 R")]
    [DataRow("/Size 0 /Root 1 0 R")]
    [DataRow("/Size -4 /Root 1 0 R")]
    [DataRow("/Size 4.5 /Root 1 0 R")]
    [DataRow("/Size /Four /Root 1 0 R")]
    [DataRow("/Size 99999999999 /Root 1 0 R")]
    public void ASizeThatIsMissingOrTooSmall_IsRaisedToTheListedObjectsWithPs3104(string trailer)
    {
        // Objects 0, 1, 2 (free) and 3 are listed, so the size is at least 4.
        Assert.AreEqual(TrailerChainStatus.Read, ReadWithTrailer(trailer, out TrailerChain? chain));

        Assert.AreEqual(4, chain!.Size);
        Assert.AreEqual(1, Recovered);
        Assert.AreEqual(1, chain.ToleratedCount);
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(3).Kind);
    }

    [TestMethod]
    public void TheSizeOfTheNewestTrailer_NotTheOlderOne_Counts()
    {
        // The newest trailer grows the file from 6 objects to 8; the first revision says 6.
        PdfTestFile file = ThreeRevisions();

        TrailerChain chain = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(6L, chain.Sections[2].Trailer.Get("Size"u8)!.AsInteger().GetValueOrDefault());
        Assert.AreEqual(8L, chain.Sections[0].Trailer.Get("Size"u8)!.AsInteger().GetValueOrDefault());
        Assert.AreEqual(8, chain.Size);
    }

    // ------------------------------------------------------------------ /Info, /Encrypt, /ID of the wrong kind

    [TestMethod]
    public void KeysOfTheWrongKind_AreDroppedAndCountedOnce()
    {
        Assert.AreEqual(TrailerChainStatus.Read, ReadWithTrailer("/Size 4 /Root 1 0 R /Info (text) /Encrypt 5 /ID /Name", out TrailerChain? chain));

        Assert.IsNull(chain!.Info);
        Assert.IsNull(chain.Encrypt);
        Assert.IsNull(chain.Id);
        Assert.AreEqual(3, chain.ToleratedCount);
        Assert.AreEqual(3, Recovered);
    }

    // ------------------------------------------------------------------ cross-reference streams and hybrid files (FR-IMP-044, seam)

    private static PdfTestFile MixedFile()
    {
        PdfTestFileBuilder builder = PdfTestFileBuilder.CreateMinimal(PdfXrefForm.Stream)
            .AddObjectStream(5, [(6, "<< /A 1 >>"), (7, "(seven)")])
            .BeginRevision(PdfXrefForm.Hybrid)
            .AddObject(3, "<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 300] /Contents 4 0 R >>")
            .AddObjectStream(8, [(9, "<< /B 2 >>")])
            .BeginRevision(PdfXrefForm.Table)
            .AddObject(10, "<< /C 3 >>")
            .AddFree(6, 1);
        return builder.Build();
    }

    [TestMethod]
    public void StreamHybridAndTableSections_MergeThroughTheSeam()
    {
        PdfTestFile file = MixedFile();
        FakeStreamReader streams = StreamsOf(file);

        TrailerChain chain = ReadChain(file.Bytes.ToArray(), streams);

        Assert.AreEqual(3, chain.Sections.Count);
        AssertAllObjects(file, chain);

        // The newest is a table, the middle one hybrid (its /XRefStm named), the oldest a cross-reference stream.
        Assert.IsFalse(chain.Sections[0].IsStream);
        Assert.AreEqual(-1L, chain.Sections[0].HybridStreamOffset);
        Assert.IsFalse(chain.Sections[1].IsStream);
        Assert.AreEqual(file.Revisions[1].XrefStmOffset, chain.Sections[1].HybridStreamOffset);
        Assert.IsTrue(chain.Sections[2].IsStream);
        Assert.AreEqual(file.Revisions[0].XrefOffset, chain.Sections[2].Offset);

        // Compressed objects keep their object stream and index; object 6 of the first stream is freed by the newest table.
        Assert.AreEqual(PdfXrefEntryKind.Compressed, chain.GetEntry(7).Kind);
        Assert.AreEqual(5, chain.GetEntry(7).StreamObjectNumber);
        Assert.AreEqual(1, chain.GetEntry(7).Index);
        Assert.AreEqual(PdfXrefEntryKind.Compressed, chain.GetEntry(9).Kind);
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(6).Kind);
        Assert.AreEqual(file.Revisions[2].Size, chain.Size);
        Assert.AreEqual(0, Recovered);
    }

    [TestMethod]
    public void TheEntriesOfAnXrefStm_TakePrecedenceOverTheTableOfTheirSection()
    {
        // Object 3 is in use in the table and compressed in the /XRefStm stream; object 4 is free in the table and in use in the stream.
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long three = text.Object(3, "<< >>");
        long stream = text.Object(9, "<< /Type /XRef >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Free(0, 0), TextFile.Used(three), TextFile.Free(0, 0));
        text.Trailer("/Size 5 /Root 1 0 R /XRefStm " + stream.ToString(CultureInfo.InvariantCulture));
        text.StartXref(table);
        var reader = new FakeStreamReader();
        reader.Add(stream, new XrefStreamSection(stream, ParseDictionary("<< /Type /XRef /Size 5 >>"), [new XrefStreamEntry(3, PdfXrefEntry.Compressed(9, 4)), new XrefStreamEntry(4, PdfXrefEntry.InUse(catalog, 0))]));

        TrailerChain chain = ReadChain(text.ToBytes(), reader);

        Assert.AreEqual(PdfXrefEntryKind.Compressed, chain.GetEntry(3).Kind);
        Assert.AreEqual(9, chain.GetEntry(3).StreamObjectNumber);
        Assert.AreEqual(4, chain.GetEntry(3).Index);
        Assert.AreEqual(PdfXrefEntryKind.InUse, chain.GetEntry(4).Kind);
        Assert.AreEqual(catalog, chain.GetEntry(4).Offset);
        Assert.AreEqual(catalog, chain.GetEntry(1).Offset);
        Assert.AreEqual(1, chain.Sections.Count);
        Assert.AreEqual(5 + 2, chain.Sections[0].EntryCount);
    }

    [TestMethod]
    public void TheEntriesOfAnXrefStm_BeatOlderSectionsToo()
    {
        // A hybrid newest section whose stream makes object 2 compressed; the older table has it in use.
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long two = text.Object(2, "<< >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog), TextFile.Used(two));
        text.Trailer("/Size 3 /Root 1 0 R");
        text.StartXref(older);
        long stream = text.Object(9, "<< /Type /XRef >>");
        long newer = text.Table(2, TextFile.Free(0, 0));
        text.Trailer("/Size 3 /Root 1 0 R /Prev " + TextFile.Fixed(older) + " /XRefStm " + stream.ToString(CultureInfo.InvariantCulture));
        text.StartXref(newer);
        var reader = new FakeStreamReader();

        // The stream's own /Prev is not followed: it points into the middle of nowhere.
        reader.Add(stream, new XrefStreamSection(stream, ParseDictionary("<< /Type /XRef /Size 3 /Prev 7 >>"), [new XrefStreamEntry(2, PdfXrefEntry.Compressed(1, 0))]));

        TrailerChain chain = ReadChain(text.ToBytes(), reader);

        Assert.AreEqual(2, chain.Sections.Count);
        Assert.AreEqual(PdfXrefEntryKind.Compressed, chain.GetEntry(2).Kind);
        Assert.AreEqual(catalog, chain.GetEntry(1).Offset);
        Assert.AreEqual(1, reader.Calls);
    }

    [TestMethod]
    public void AStreamSectionAtTheNewestOffset_SuppliesTheTrailerKeys()
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long older = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R");
        text.StartXref(older);
        long stream = text.Object(2, "<< /Type /XRef >>");
        text.StartXref(stream);
        var reader = new FakeStreamReader();
        PdfDictionary dictionary = ParseDictionary("<< /Type /XRef /Size 3 /Root 1 0 R /Info 1 0 R /ID [<01> <02>] /Prev " + older.ToString(CultureInfo.InvariantCulture) + " >>");
        reader.Add(stream, new XrefStreamSection(stream, dictionary, [new XrefStreamEntry(0, PdfXrefEntry.InUse(5, 0)), new XrefStreamEntry(2, PdfXrefEntry.InUse(stream, 0))]));

        TrailerChain chain = ReadChain(text.ToBytes(), reader);

        Assert.AreEqual(2, chain.Sections.Count);
        Assert.IsTrue(chain.Sections[0].IsStream);
        Assert.AreSame(dictionary, chain.Trailer);
        Assert.AreEqual(3, chain.Size);
        Assert.AreEqual(1, chain.Info!.AsReference()!.ObjectNumber);
        Assert.IsTrue(chain.Id![0]!.AsString()!.BytesEqual([0x01]));
        Assert.AreEqual(catalog, chain.GetEntry(1).Offset);
        Assert.AreEqual(stream, chain.GetEntry(2).Offset);

        // Object 0 heads the free list, whatever a stream says about it.
        Assert.AreEqual(PdfXrefEntryKind.Free, chain.GetEntry(0).Kind);
    }

    [TestMethod]
    public void StreamSectionsWithoutAReader_AreUnreadable()
    {
        PdfTestFile file = MixedFile();

        // The newest table is read, and its /Prev leads to the hybrid section, whose /XRefStm needs the reader.
        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(file.Bytes.ToArray(), out TrailerChain? chain));
        Assert.IsNull(chain);
    }

    [TestMethod]
    public void AReaderThatCannotReadAStream_MakesTheChainUnreadable()
    {
        PdfTestFile file = MixedFile();

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(file.Bytes.ToArray(), out _, new FakeStreamReader()));
    }

    [TestMethod]
    [DataRow("/XRefStm /Name")]
    [DataRow("/XRefStm 0")]
    [DataRow("/XRefStm -1")]
    [DataRow("/XRefStm 99999999")]
    [DataRow("/XRefStm 4.5")]
    public void AnXRefStmThatIsNotAnOffsetInTheFile_IsUnreadable(string entry)
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R " + entry);
        text.StartXref(table);
        var reader = new FakeStreamReader();
        reader.Add(catalog, new XrefStreamSection(catalog, PdfDictionary.Empty, []));

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(text.ToBytes(), out _, reader));
        Assert.AreEqual(0, reader.Calls);
    }

    [TestMethod]
    public void AnXRefStmAtTheOffsetOfASectionThatWasRead_IsUnreadable()
    {
        var text = new TextFile();
        long catalog = text.Object(1, "<< /Type /Catalog >>");
        long table = text.Table(0, TextFile.Free(0, 65535), TextFile.Used(catalog));
        text.Trailer("/Size 2 /Root 1 0 R /XRefStm " + table.ToString(CultureInfo.InvariantCulture));
        text.StartXref(table);
        var reader = new FakeStreamReader();
        reader.Add(table, new XrefStreamSection(table, PdfDictionary.Empty, []));

        Assert.AreEqual(TrailerChainStatus.SectionUnreadable, Read(text.ToBytes(), out _, reader));
    }

    // ------------------------------------------------------------------ arguments and cancellation

    [TestMethod]
    public void Chain_RequiresAGuard()
    {
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => TrailerChain.TryRead(new byte[4], new PdfStartXref(0, 0, false), null, null!, null, null, out _));
    }

    [TestMethod]
    public void Chain_StopsWhenCancelled()
    {
        PdfTestFile file = ThreeRevisions();
        using var source = new CancellationTokenSource();
        var reporter = new DiagnosticsReporter(new CollectingDiagnosticsSink());
        var guard = new LimitGuard(reporter, 1, source.Token);
        byte[] bytes = file.Bytes.ToArray();
        Assert.IsTrue(StartXrefLocator.TryFind(bytes, null, null, out PdfStartXref start));
        source.Cancel();

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => TrailerChain.TryRead(bytes, start, null, guard, null, null, out _));
    }

    [TestMethod]
    public void Chain_IsDeterministic()
    {
        PdfTestFile file = ThreeRevisions();

        TrailerChain first = ReadChain(file.Bytes.ToArray());
        TrailerChain second = ReadChain(file.Bytes.ToArray());

        Assert.AreEqual(first.Size, second.Size);
        Assert.AreEqual(first.ListedCount, second.ListedCount);
        for (int number = 0; number < first.Size; number++)
        {
            Assert.AreEqual(first.GetEntry(number), second.GetEntry(number));
        }
    }

    private sealed class FakeStreamReader : IXrefStreamReader
    {
        private readonly Dictionary<long, XrefStreamSection> _sections = [];

        public int Calls { get; private set; }

        public void Add(long offset, XrefStreamSection section)
        {
            _sections.Add(offset, section);
        }

        public bool TryRead(ReadOnlySpan<byte> file, long offset, PdfNameTable names, LimitGuard guard, PdfImportLimits limits, out XrefStreamSection? section)
        {
            Calls++;
            return _sections.TryGetValue(offset, out section);
        }
    }

    // A file written as text, with the offsets of its parts, for tests that need to control every byte of the trailers.
    private sealed class TextFile
    {
        private readonly StringBuilder _text = new("%PDF-1.7\n%\u00E2\u00E3\u00CF\u00D3\n");

        public static string Used(long offset)
        {
            return offset.ToString("D10", CultureInfo.InvariantCulture) + " 00000 n \n";
        }

        public static string Free(long next, int generation)
        {
            return next.ToString("D10", CultureInfo.InvariantCulture) + " " + generation.ToString("D5", CultureInfo.InvariantCulture) + " f \n";
        }

        public static string Fixed(long offset)
        {
            return offset.ToString("D10", CultureInfo.InvariantCulture);
        }

        public long Object(int number, string body)
        {
            long offset = _text.Length;
            _text.Append(number.ToString(CultureInfo.InvariantCulture)).Append(" 0 obj\n").Append(body).Append("\nendobj\n");
            return offset;
        }

        public long Table(int first, params string[] entries)
        {
            long offset = _text.Length;
            _text.Append("xref\n").Append(first.ToString(CultureInfo.InvariantCulture)).Append(' ').Append(entries.Length.ToString(CultureInfo.InvariantCulture)).Append('\n');
            foreach (string entry in entries)
            {
                _text.Append(entry);
            }

            return offset;
        }

        public void Trailer(string entries)
        {
            _text.Append("trailer\n<< ").Append(entries).Append(" >>\n");
        }

        public void StartXref(long offset)
        {
            _text.Append("startxref\n").Append(offset.ToString(CultureInfo.InvariantCulture)).Append("\n%%EOF\n");
        }

        public byte[] ToBytes()
        {
            return Encoding.Latin1.GetBytes(_text.ToString());
        }
    }
}
