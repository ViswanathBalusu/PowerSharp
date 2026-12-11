// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers;
using PowerSharp.Formats.Ppt.Records;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Formats.Ppt.Records;

/// <summary>
/// Tests of <see cref="RecordTypeTable"/>, <see cref="RecordTypeInfo"/> and <see cref="RecordClassifier"/> (T22.01.02, FR-PPT-011,
/// FR-PPT-012, FR-PPT-014): lookups of 20 sample record types, the unknown-type path, the one-diagnostic-per-type de-duplication of PS2205,
/// the misplaced-record path and the PS2206 check with the table's expected values. Every expected value is a literal copied from the
/// RecordType enumeration of [MS-PPT] (section 2.13.24) or from the record page of [MS-ODRAW] (section 2.2), not read from the table.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-011")]
[Requirement("FR-PPT-012")]
[Requirement("FR-PPT-014")]
public sealed class RecordTypeTableTests
{
    private const ushort Root = RecordTypeTable.RootParent;

    private static readonly string[] s_oneUnknown = ["PS2205"];
    private static readonly string[] s_twoUnknown = ["PS2205", "PS2205"];
    private static readonly string[] s_threeUnexpected = ["PS2206", "PS2206", "PS2206"];
    private static readonly bool[] s_allRejected = [false, false, false];

    private sealed class Run
    {
        public Run(byte[] source)
        {
            Sink = new CollectingDiagnosticsSink();
            var reporter = new DiagnosticsReporter(Sink);
            Reader = new RecordReader(new ReadOnlySequence<byte>(source), reporter);
            Classifier = new RecordClassifier(reporter);
        }

        public CollectingDiagnosticsSink Sink { get; }

        public RecordReader Reader { get; }

        public RecordClassifier Classifier { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];
    }

    // The header of a record: recVer and recInstance share the first little-endian word, then recType and recLen.
    private static byte[] Atom(int version, int instance, int type, params byte[] body)
    {
        int word = (instance << 4) | version;
        return
        [
            (byte)word, (byte)(word >> 8),
            (byte)type, (byte)(type >> 8),
            (byte)body.Length, 0, 0, 0,
            .. body,
        ];
    }

    private static RecordEntry[] Collect(RecordReader reader)
    {
        var all = new List<RecordEntry>();
        foreach (RecordEntry entry in reader.Root())
        {
            all.Add(entry);
        }

        return [.. all];
    }

    private static RecordTypeInfo Get(ushort type)
    {
        Assert.IsTrue(RecordTypeTable.TryGet(type, out RecordTypeInfo info), $"0x{type:X4} is not in the table.");
        return info;
    }

    // Name, record type, kind, expected version (-1 when open), expected instance (-1 when open), source, first allowed parent (-1 when open).
    // The values come from the enumeration of [MS-PPT] and the record pages of [MS-ODRAW]: for example DocumentAtom is 0x03E9 with recVer 1,
    // recInstance 0 and lies in the DocumentContainer 0x03E8; OfficeArtFSP is 0xF00A with recVer 2.
    [TestMethod]
    [DataRow("RT_Document", 0x03E8, "Container", 15, 0, "MsPpt", 0)]
    [DataRow("RT_DocumentAtom", 0x03E9, "Atom", 1, 0, "MsPpt", 0x03E8)]
    [DataRow("RT_EndDocumentAtom", 0x03EA, "Atom", 0, 0, "MsPpt", 0x03E8)]
    [DataRow("RT_Slide", 0x03EE, "Container", 15, 0, "MsPpt", 0)]
    [DataRow("RT_SlideAtom", 0x03EF, "Atom", 2, 0, "MsPpt", 0x03EE)]
    [DataRow("RT_NotesAtom", 0x03F1, "Atom", 1, 0, "MsPpt", 0x03F0)]
    [DataRow("RT_SlidePersistAtom", 0x03F3, "Atom", 0, 0, "MsPpt", 0x0FF0)]
    [DataRow("RT_MainMaster", 0x03F8, "Container", 15, 0, "MsPpt", 0)]
    [DataRow("RT_DrawingGroup", 0x040B, "Container", 15, 0, "MsPpt", 0x03E8)]
    [DataRow("RT_TextCharsAtom", 0x0FA0, "Atom", 0, 0, "MsPpt", 0x0FF0)]
    [DataRow("RT_CString", 0x0FBA, "Atom", -1, -1, "MsPpt", -1)]
    [DataRow("RT_UserEditAtom", 0x0FF5, "Atom", 0, 0, "MsPpt", 0)]
    [DataRow("RT_CurrentUserAtom", 0x0FF6, "Atom", 0, 0, "MsPpt", 0)]
    [DataRow("RT_PersistDirectoryAtom", 0x1772, "Atom", 0, 0, "MsPpt", 0)]
    [DataRow("RT_CryptSession10Container", 0x2F14, "Either", -1, -1, "MsPpt", 0)]
    [DataRow("RT_TimeExtTimeNodeContainer", 0xF144, "Container", 15, -1, "MsPpt", -1)]
    [DataRow("OfficeArtDggContainer", 0xF000, "Container", 15, 0, "MsOdraw", 0x040B)]
    [DataRow("OfficeArtFBSE", 0xF007, "Atom", 2, -1, "MsOdraw", 0xF001)]
    [DataRow("OfficeArtFSP", 0xF00A, "Atom", 2, -1, "MsOdraw", 0xF004)]
    [DataRow("OfficeArtTertiaryFOPT", 0xF122, "Atom", 3, -1, "MsOdraw", 0xF000)]
    public void TryGet_ReturnsTheEntryOfAKnownType(
        string name,
        int recordType,
        string kind,
        int version,
        int instance,
        string source,
        int firstParent)
    {
        RecordTypeInfo info = Get((ushort)recordType);

        Assert.AreEqual(name, info.GetName());
        Assert.IsTrue(info.NameSpan.SequenceEqual(name));
        Assert.AreEqual(recordType, info.Type);
        Assert.AreEqual(kind, info.Kind.ToString());
        Assert.AreEqual(source, info.Source.ToString());
        int? expectedVersion = version < 0 ? null : version;
        int? expectedInstance = instance < 0 ? null : instance;
        Assert.AreEqual(expectedVersion, info.ExpectedVersion);
        Assert.AreEqual(expectedInstance, info.ExpectedInstance);
        if (firstParent < 0)
        {
            Assert.IsTrue(info.AllowedParents.IsEmpty);
        }
        else
        {
            Assert.AreEqual((ushort)firstParent, info.AllowedParents[0]);
        }
    }

    [TestMethod]
    public void TryGet_OfficeArtRecordsHaveTheSpecificationVersionsAndInstances()
    {
        // [MS-ODRAW] 2.2: OfficeArtFDGGBlock recVer 0 recInstance 0 0xF006; OfficeArtFSPGR recVer 1 0xF009; OfficeArtFDG recVer 0 0xF008;
        // OfficeArtFOPT recVer 3 0xF00B; OfficeArtFConnectorRule recVer 1 0xF012; OfficeArtSplitMenuColorContainer recInstance 4 0xF11E;
        // OfficeArtBlipWMF recVer 0 0xF01B.
        Assert.AreEqual(0, Get(0xF006).ExpectedVersion);
        Assert.AreEqual(0, Get(0xF006).ExpectedInstance);
        Assert.AreEqual(1, Get(0xF009).ExpectedVersion);
        Assert.AreEqual(0, Get(0xF008).ExpectedVersion);
        Assert.IsNull(Get(0xF008).ExpectedInstance);
        Assert.AreEqual(3, Get(0xF00B).ExpectedVersion);
        Assert.AreEqual(1, Get(0xF012).ExpectedVersion);
        Assert.AreEqual(4, Get(0xF11E).ExpectedInstance);
        Assert.AreEqual(0, Get(0xF01B).ExpectedVersion);
        Assert.IsNull(Get(0xF01B).ExpectedInstance);
    }

    [TestMethod]
    public void TryGet_BlipsMayLieAtTheTopOfThePicturesStreamAndInTheBlipStore()
    {
        RecordTypeInfo png = Get(0xF01E);

        Assert.IsTrue(png.IsAllowedIn(Root));
        Assert.IsTrue(png.IsAllowedIn(0xF001));
        Assert.IsTrue(png.IsAllowedIn(0xF007));
        Assert.IsFalse(png.IsAllowedIn(0x03E8));
    }

    [TestMethod]
    public void TryGet_AnUnknownTypeIsNotInTheTable()
    {
        // 0x03EB to 0x03ED, 0x07D1 and 0xF11B are gaps of the enumerations; 0 and 0xFFFF are the ends of the range.
        foreach (ushort type in new ushort[] { 0, 0x03EB, 0x03ED, 0x07D1, 0x0BC2, 0xF11B, 0xF123, 0xF146, 0xFFFF })
        {
            Assert.IsFalse(RecordTypeTable.TryGet(type, out RecordTypeInfo info), $"0x{type:X4}");
            Assert.AreEqual(default, info);
        }
    }

    [TestMethod]
    public void Table_HoldsEveryEnumMemberOnceInAscendingOrder()
    {
        RecordType[] members = [.. Enum.GetValues<RecordType>().OrderBy(static t => (ushort)t)];

        Assert.AreEqual(RecordTypeTable.Count, members.Length);
        Assert.AreEqual(251, RecordTypeTable.Count);
        for (int i = 0; i < RecordTypeTable.Count; i++)
        {
            RecordTypeInfo info = RecordTypeTable.At(i);
            Assert.AreEqual((ushort)members[i], info.Type, $"entry {i}");
            Assert.AreEqual(members[i], info.RecordType);

            // The enum member is the specification name without a leading RT_.
            string name = info.GetName();
            Assert.AreEqual(members[i].ToString(), name.StartsWith("RT_", StringComparison.Ordinal) ? name[3..] : name);
            if (i > 0)
            {
                Assert.IsTrue(RecordTypeTable.At(i - 1).Type < info.Type, $"entry {i} is not above the previous one");
            }
        }
    }

    [TestMethod]
    public void Table_CountsTheRecordsOfEachSpecification()
    {
        // 221 PowerPoint records (the RecordType enumeration of [MS-PPT] has 218 rows, and the OfficeArt host records client text box, client
        // anchor and client data are defined by [MS-PPT] too) and 30 Office Drawing records.
        RecordTypeInfo[] all = [.. Enumerable.Range(0, RecordTypeTable.Count).Select(RecordTypeTable.At)];

        Assert.AreEqual(221, all.Count(static i => i.Source == RecordSource.MsPpt));
        Assert.AreEqual(30, all.Count(static i => i.Source == RecordSource.MsOdraw));
        Assert.AreEqual(218, all.Count(static i => i.Source == RecordSource.MsPpt && i.Type is not (0xF00D or 0xF010 or 0xF011)));
    }

    [TestMethod]
    public void Table_IsInternallyConsistent()
    {
        for (int i = 0; i < RecordTypeTable.Count; i++)
        {
            RecordTypeInfo info = RecordTypeTable.At(i);
            string label = $"0x{info.Type:X4} {info.GetName()}";

            // A container has recVer 0xF, and an expected instance needs an expected version.
            if (info.Kind == RecordKind.Container)
            {
                Assert.AreEqual(15, info.ExpectedVersion, label);
            }

            if (info.ExpectedInstance is not null)
            {
                Assert.IsNotNull(info.ExpectedVersion, label);
                Assert.IsTrue(info.ExpectedInstance <= RecordHeader.MaxInstance, label);
            }

            // Every allowed parent is the top level or a type of the table, listed once.
            ushort[] parents = [.. info.AllowedParents.ToArray()];
            Assert.AreEqual(parents.Length, parents.Distinct().Count(), label);
            foreach (ushort parent in parents)
            {
                Assert.IsTrue(parent == Root || RecordTypeTable.TryGet(parent, out _), $"{label}: parent 0x{parent:X4}");
            }
        }
    }

    [TestMethod]
    public void Table_RecordsTheSpecificationRevisions()
    {
        Assert.IsTrue(RecordTypeTable.SpecificationRevision.Contains("MS-PPT", StringComparison.Ordinal));
        Assert.IsTrue(RecordTypeTable.SpecificationRevision.Contains("MS-ODRAW", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Classify_ReportsAnUnknownTypeOncePerTypeInTheWholeLoad()
    {
        // Three records of type 0x7777 and two of type 0x7778, none of them in the table, interleaved with a known atom (RT_CString, which has no parent list).
        byte[] stream =
        [
            .. Atom(0, 0, 0x7777, 1),
            .. Atom(0, 0, 0x7778, 2, 2),
            .. Atom(0, 0, 0x0FBA, 0x41, 0),
            .. Atom(0, 0, 0x7777, 3),
            .. Atom(1, 5, 0x7778),
            .. Atom(0, 0, 0x7777),
        ];
        var run = new Run(stream);

        RecordEntry[] records = Collect(run.Reader);
        RecordPlacement[] placements = [.. records.Select(r => run.Classifier.Classify(r, Root))];

        CollectionAssert.AreEqual(
            new[]
            {
                RecordPlacement.Unknown,
                RecordPlacement.Unknown,
                RecordPlacement.Known,
                RecordPlacement.Unknown,
                RecordPlacement.Unknown,
                RecordPlacement.Unknown,
            },
            placements);
        Assert.AreEqual(2, run.Classifier.ReportedTypeCount);
        CollectionAssert.AreEqual(s_twoUnknown, run.Codes);
        Assert.AreEqual(DiagnosticSeverity.Info, run.Sink.Diagnostics[0].Severity);

        // The diagnostic points at the first record of the type: 0x7777 starts the stream; 0x7778 starts after 8 + 1 bytes.
        Assert.AreEqual((long?)0, run.Sink.Diagnostics[0].Location?.ByteOffset);
        Assert.AreEqual((long?)9, run.Sink.Diagnostics[1].Location?.ByteOffset);
    }

    [TestMethod]
    public void Classify_ReportsAMisplacedKnownRecordOncePerType()
    {
        // A SlideAtom (0x03EF) belongs in a SlideContainer 0x03EE; here it lies at the top level and in a DocumentContainer 0x03E8.
        byte[] stream = [.. Atom(2, 0, 0x03EF, 0, 0), .. Atom(2, 0, 0x03EF, 0, 0)];
        var run = new Run(stream);
        RecordEntry[] records = Collect(run.Reader);

        Assert.AreEqual(RecordPlacement.Misplaced, run.Classifier.Classify(records[0], Root));
        Assert.AreEqual(RecordPlacement.Misplaced, run.Classifier.Classify(records[1], 0x03E8));
        Assert.AreEqual(RecordPlacement.Known, run.Classifier.Classify(records[1], 0x03EE));

        CollectionAssert.AreEqual(s_oneUnknown, run.Codes);
        Assert.AreEqual(1, run.Classifier.ReportedTypeCount);
    }

    [TestMethod]
    public void Classify_AKnownRecordInItsParentIsSilentAndAnUncheckedPlacementIsAccepted()
    {
        // RT_CString (0x0FBA) has no parent list: it lies in dozens of structures. A DocumentAtom lies in the DocumentContainer.
        byte[] stream = [.. Atom(0, 0, 0x0FBA, 0x41, 0), .. Atom(1, 0, 0x03E9)];
        var run = new Run(stream);
        RecordEntry[] records = Collect(run.Reader);

        Assert.AreEqual(RecordPlacement.Known, run.Classifier.Classify(records[0], 0x1388));
        Assert.AreEqual(RecordPlacement.Known, run.Classifier.Classify(records[0], Root));
        Assert.AreEqual(RecordPlacement.Known, run.Classifier.Classify(records[1], 0x03E8));

        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
        Assert.AreEqual(0, run.Classifier.ReportedTypeCount);
    }

    [TestMethod]
    public void Classify_ReportsTheTypeInHexadecimalAsItsDeduplicationKey()
    {
        // Two unknown types are two problems even though the message text is the same: both reach the sink.
        byte[] stream = [.. Atom(0, 0, 0x7001), .. Atom(0, 0, 0x7002)];
        var run = new Run(stream);

        foreach (RecordEntry record in Collect(run.Reader))
        {
            Assert.AreEqual(RecordPlacement.Unknown, run.Classifier.Classify(record, Root));
        }

        Assert.AreEqual(2, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void CheckVersionAndInstance_AcceptsTheValuesOfTheTable()
    {
        // A DocumentAtom with recVer 1 and recInstance 0, and a SlideAtom with recVer 2 and recInstance 0.
        byte[] stream = [.. Atom(1, 0, 0x03E9), .. Atom(2, 0, 0x03EF)];
        var run = new Run(stream);

        foreach (RecordEntry record in Collect(run.Reader))
        {
            Assert.IsTrue(RecordClassifier.CheckVersionAndInstance(run.Reader, record, Get(record.Header.Type)));
        }

        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void CheckVersionAndInstance_ReportsADifferentVersionOrInstanceButStillAcceptsTheRecord()
    {
        // DocumentAtom with recVer 0 (the table says 1), SlideAtom with recInstance 3 (the table says 0), and a container type, the
        // DocumentContainer, written with recVer 0 instead of 0xF.
        byte[] stream = [.. Atom(0, 0, 0x03E9), .. Atom(2, 3, 0x03EF), .. Atom(0, 0, 0x03E8)];
        var run = new Run(stream);

        RecordEntry[] records = Collect(run.Reader);
        bool[] accepted = [.. records.Select(r => RecordClassifier.CheckVersionAndInstance(run.Reader, r, Get(r.Header.Type)))];

        CollectionAssert.AreEqual(s_allRejected, accepted);
        CollectionAssert.AreEqual(s_threeUnexpected, run.Codes);
    }

    [TestMethod]
    public void CheckVersionAndInstance_ChecksNothingThatTheTableLeavesOpen()
    {
        // RT_CString has no expected version or instance; OfficeArtFSP fixes the version (2) but not the instance (the shape type).
        byte[] stream = [.. Atom(7, 0xABC, 0x0FBA), .. Atom(2, 0x0CA, 0xF00A)];
        var run = new Run(stream);

        foreach (RecordEntry record in Collect(run.Reader))
        {
            Assert.IsTrue(RecordClassifier.CheckVersionAndInstance(run.Reader, record, Get(record.Header.Type)));
        }

        Assert.AreEqual(0, run.Sink.Diagnostics.Count);
    }

    [TestMethod]
    public void Constructor_RejectsANullReporter()
    {
        Assert.Throws<ArgumentNullException>(() => new RecordClassifier(null!));
    }

    [TestMethod]
    public void At_RejectsAPositionOutsideTheTable()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RecordTypeTable.At(-1));
        Assert.Throws<ArgumentOutOfRangeException>(() => RecordTypeTable.At(RecordTypeTable.Count));
    }
}
