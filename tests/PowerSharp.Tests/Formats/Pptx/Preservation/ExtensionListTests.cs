// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of the extension table and the extension lists (T21.03.03): the static table holds the rows of spec 21 section 5.6, a URI finds its row ignoring case and
/// braces, known extensions go to their owner, unknown ones are preserved in file order, and a save keeps the order of the read and appends new extensions in table
/// order. The expected rows are copied from the table of section 5.6; the documents and the expected sequences are written by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-102")]
[Requirement("FR-PPTX-103")]
[Requirement("FR-PPTX-104")]
[Requirement("SR-PPTX-043")]
public sealed class ExtensionListTests
{
    private const string PartName = "/ppt/presentation.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
    private const string X = "urn:test:x";

    // The URIs of the fake rows: one and two have handlers, three is a placeholder that no owner has registered.
    private const string One = "{AAAAAAAA-0000-0000-0000-000000000001}";
    private const string Two = "{AAAAAAAA-0000-0000-0000-000000000002}";
    private const string Three = "{AAAAAAAA-0000-0000-0000-000000000003}";

    private const string PresentationRoot = "<p:presentation xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\">";

    // Every row of the table of section 5.6, in order: the parents (prefix and local name), the URI and the owner chapters.
    private static readonly (string Parents, string Uri, string Owners)[] s_section56 =
    [
        ("p:presentation", "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}", "7"),
        ("p:presentation", "{EFAFB233-063F-42B5-8137-9DF3F51BA10A}", "7"),
        ("p:presentation", "{2D200454-40CA-4A62-9FC3-DE9A4176ACB9}", "7"),
        ("p:sldMaster", "{27BBF7A9-308A-43DC-89C8-2F10F3537804}", "7"),
        ("p:sldLayout", "{DCECCB84-F9BA-43D5-87BE-67443E8EF086}", "7"),
        ("p:notesMaster", "{620B2872-D7B9-4A21-9093-7833F8D536E1}", "7"),
        ("p:handoutMaster", "{56416CCD-93CA-4268-BC5B-53C4BB910035}", "7"),
        ("p:cSld", "{BB962C8B-B14F-4D97-AF65-F5344CB8AC3E}", "7"),
        ("p:nvPr", "{D42A27DB-BD31-4B8C-83A1-F6EECF244321}", "9"),
        ("p:sld", "{6950BFC3-D8DA-4A85-94F7-54DA5524770B}", "7"),
        ("p:cm", "{C676402C-5697-4E1C-873F-D02D1690AC5C}", "7"),
        ("p:cmAuthor", "{19B8F6BF-5375-455C-9EA6-DF929625EA0E}", "7"),
        ("p:presentationPr", "{E76CE94A-603C-4142-B9EB-6D1370010A27}", "14"),
        ("p:presentationPr", "{D31A062A-798A-4329-ABDD-BBA856620510}", "14"),
        ("p:presentationPr", "{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}", "16"),
        ("p:presentationPr", "{4599F94E-CEE6-441E-89CC-EB005ECD8F06}", "19"),
        ("p:presentationPr", "{1BD7E111-0CB8-44D6-8891-C1BB2F81B7CC}", "32"),
        ("p:showPr", "{F99C55AA-B7CB-42B0-86F8-08522FDF87E8}", "7"),
        ("p:showPr", "{EC167BDD-8182-4AB7-AECC-EB403E3ABB37}", "7"),
        ("p:showPr", "{2FDB2607-1784-4EEB-B798-7EB5836EED8A}", "7"),
        ("p:sld", "{3A86A75C-4F4B-4683-9AE1-C65F6400EC91}", "7"),
        ("p:sld", "{E180D4A7-C9FB-4DFB-919C-405C955672EB}", "7"),
        ("p:nvPr", "{DAA4B4D4-6D71-4841-9C94-3DE7FCFB9230}", "15"),
        ("p14:media", "{3AFAAA56-56D3-431D-BCD4-E75A35582382}", "15"),
        ("p:nvPr", "{42D2F446-02D8-4167-A562-619A0277C38B}", "7,15"),
        ("p:nvPr", "{386F3935-93C4-4BCD-93E2-E3B085C9AB24}", "7"),
        ("p:nvPr", "{1162E1C5-73C7-4A58-AE30-91384D911F3F}", "7"),
        ("p:nvPr", "{E7BDC344-281C-4309-B0C6-D0EE65EED2A8}", "7"),
        ("p:sldId", "{E3EDB536-0D56-4F60-86BA-61A60CA02DAB}", "7"),
        ("a:blip", "{28A0092B-C50C-407E-A947-70E740481C1C}", "14"),
        ("a:blip", "{BEBA8EAE-BF5A-486C-A8C5-ECC9F3942E4B}", "14"),
        ("a:blip", "{96DAC541-7B7A-43D3-8B79-37D633B846F1}", "14"),
        ("p:grpSpPr,a:grpSpPr", "{42C33886-CC25-47F2-ACA8-312CCD89CECE}", "9"),
        ("p:spPr,a:spPr", "{53640926-AAD7-44D8-BBD7-CCE9431645EC}", "10"),
        ("p:spPr,a:spPr", "{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}", "10"),
        ("p:spPr,a:spPr", "{91240B29-F687-4F45-9708-019B960494DF}", "10"),
        ("p:spPr,a:spPr", "{AF507438-7753-43E0-B8FC-AC1667EBCBE1}", "10"),
        ("p:cNvPr,a:cNvPr", "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}", "9"),
        ("p:cNvPr,a:cNvPr", "{C183D7F6-B498-43B3-948B-1728B52AA6E4}", "9"),
        ("a:hlinkClick,a:hlinkHover,a:hlinkMouseOver", "{A12FA001-AC4F-418D-AE19-62706E023703}", "7"),
        ("a:gridCol", "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}", "13"),
        ("a:tr", "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}", "13"),
        ("a:theme", "{05A4C25C-085E-4340-85A3-A5531E510DB2}", "8"),
    ];

    // The rows that the table marks "Observed" (seen in PowerPoint files, not published).
    private static readonly string[] s_observed =
    [
        "{96DAC541-7B7A-43D3-8B79-37D633B846F1}",
        "{909E8E84-426E-40DD-AFC4-6F175D3DCCD1}",
        "{91240B29-F687-4F45-9708-019B960494DF}",
        "{AF507438-7753-43E0-B8FC-AC1667EBCBE1}",
        "{FF2B5EF4-FFF2-40B4-BE49-F238E27FC236}",
        "{C183D7F6-B498-43B3-948B-1728B52AA6E4}",
        "{A12FA001-AC4F-418D-AE19-62706E023703}",
        "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}",
        "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}",
        "{05A4C25C-085E-4340-85A3-A5531E510DB2}",
    ];

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    // The state that the fake rows work on: what the owner has, and what its read handlers were given.
    private sealed class Owner
    {
        public bool HasOne { get; set; }

        public bool HasTwo { get; set; }

        public List<string> Seen { get; } = [];
    }

    private static PptxExtensionParent Parent(string prefixed)
    {
        string[] parts = prefixed.Split(':');
        string ns = parts[0] switch
        {
            "p" => P,
            "a" => A,
            "p14" => P14,
            _ => throw new InvalidOperationException("Unknown prefix " + parts[0]),
        };
        return new PptxExtensionParent(ns, parts[1]);
    }

    private static PptxExtensionRow FakeRow(
        string uri,
        string name,
        PptxExtensionReadHandler? read = null,
        PptxExtensionWriteHandler? write = null,
        PptxExtensionPresence? present = null)
    {
        return new PptxExtensionRow([Parent("p:presentation")], uri, "x:" + name, X, PptxExtensionStatus.Confirmed, "test", [7], read, write, present);
    }

    // A table of three rows under p:presentation: the handlers of one and two read the extension, and write an x:one and an x:two element when the owner has them.
    private static PptxExtensionTable FakeTable()
    {
        return new PptxExtensionTable(
        [
            FakeRow(
                One,
                "one",
                (context, reader, owner) =>
                {
                    ((Owner)owner).Seen.Add(reader.GetAttribute("uri") + ":" + reader.ReadOuterXml());
                },
                (writer, owner) =>
                {
                    writer.StartElement("x", "one");
                    writer.EndElement();
                },
                owner => ((Owner)owner).HasOne),
            FakeRow(
                Two,
                "two",
                (context, reader, owner) =>
                {
                    ((Owner)owner).Seen.Add(reader.GetAttribute("uri") + ":skipped");
                    reader.Skip();
                },
                (writer, owner) =>
                {
                    writer.StartElement("x", "two");
                    writer.EndElement();
                },
                owner => ((Owner)owner).HasTwo),
            FakeRow(Three, "placeholder"),
        ]);
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static void MoveTo(PptxPartReader reader, string localName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
            {
                return;
            }
        }

        Assert.Fail("No element " + localName + " in the document.");
    }

    // Reads the extension list of the document into a node; the owner is the object that handlers get. Returns the layout, and the reader's position when the read ended.
    private static ExtensionListLayout ReadList(
        string xml,
        ExtensionListHandler handler,
        TestNode node,
        object owner,
        string parentNamespace,
        string parentLocalName,
        out string endPosition)
    {
        OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        MoveTo(reader, "extLst");
        ExtensionListLayout layout = handler.Read(context, reader, recorder, parentNamespace, parentLocalName, owner);
        endPosition = reader.NodeType + " " + reader.LocalName;
        while (reader.Read())
        {
        }

        recorder.Complete();
        return layout;
    }

    private static ExtensionListLayout ReadPresentationList(string extLst, TestNode node, Owner owner, PptxExtensionTable? table = null)
    {
        string xml = PresentationRoot + extLst + "</p:presentation>";
        return ReadList(xml, new ExtensionListHandler(table ?? FakeTable()), node, owner, P, "presentation", out _);
    }

    private static string DescribeEntry(ExtensionListEntry entry)
    {
        return (entry.Uri ?? "(no uri)") + "|" + (entry.IsHandedToOwner ? "owner" : "preserved") + "|" + (entry.Row?.Element ?? "(no row)");
    }

    private static void WritePayloadVerbatim(PptxXmlWriter writer, PreservedPayload payload)
    {
        writer.Writer.WriteRaw(payload.Text!);
    }

    // Writes a presentation part whose root holds the extension list, and returns the text; written tells whether the list was written.
    private static string WriteList(
        ExtensionListHandler handler,
        string prefix,
        Owner owner,
        IEnumerable<PreservedPayload> preserved,
        ExtensionListLayout? layout,
        out bool written)
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        bool wasWritten;
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            var order = new NamespaceOrder("p", P);
            Assert.IsTrue(order.UseKnown("a"));
            Assert.IsTrue(order.Use("x", X));
            writer.StartRoot("presentation", order);
            wasWritten = handler.Write(writer, prefix, P, "presentation", owner, preserved, layout, WritePayloadVerbatim);
            writer.EndElement();
            writer.Complete();
        }

        written = wasWritten;
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    // The extensions of the list in a written part as "uri>first child" in document order; "(no uri)" for an ext without uri.
    private static string[] Sequence(string partXml)
    {
        var document = XDocument.Parse(partXml);
        XElement? list = document.Root!.Elements().SingleOrDefault(static e => e.Name.LocalName == "extLst");
        if (list is null)
        {
            return [];
        }

        return list.Elements()
            .Select(static ext => (ext.Attribute("uri")?.Value ?? "(no uri)") + ">" + (ext.Elements().FirstOrDefault()?.Name.LocalName ?? "(empty)"))
            .ToArray();
    }

    // A list with known extensions one and two, and the unknown ones in between: the file the order tests start from.
    private const string MixedList =
        "<p:extLst>"
        + "<p:ext uri=\"{aaaaaaaa-0000-0000-0000-000000000001}\"><x:one/></p:ext>"
        + "<p:ext uri=\"urn:test:unknown\"><x:u1/></p:ext>"
        + "<p:ext uri=\"AAAAAAAA-0000-0000-0000-000000000002\"><x:two/></p:ext>"
        + "<p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000003}\"><x:ph/></p:ext>"
        + "<p:ext><x:nouri/></p:ext>"
        + "<p:ext uri=\"{AAAAAAAA-0000-0000-0000-000000000001}\"><x:again/></p:ext>"
        + "<p:other/>"
        + "</p:extLst>";

    // ---- the table of section 5.6 ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Default_HoldsEveryRowOfSection56InTableOrder()
    {
        ImmutableArray<PptxExtensionRow> rows = PptxExtensions.Default.Rows;

        Assert.AreEqual(s_section56.Length, rows.Length);
        for (int i = 0; i < rows.Length; i++)
        {
            (string parents, string uri, string owners) = s_section56[i];
            Assert.AreEqual(uri, rows[i].Uri, "uri of row " + i);
            CollectionAssert.AreEqual(parents.Split(',').Select(Parent).ToArray(), rows[i].Parents.ToArray(), "parents of " + uri);
            CollectionAssert.AreEqual(owners.Split(',').Select(static o => int.Parse(o, CultureInfo.InvariantCulture)).ToArray(), rows[i].Owners.ToArray(), "owners of " + uri);
        }
    }

    [TestMethod]
    public void Default_UrisAreUpperCaseGuidsInBraces_AndEveryParentFindsItsRows()
    {
        var shape = new Regex("^\\{[0-9A-F]{8}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{4}-[0-9A-F]{12}\\}$", RegexOptions.CultureInvariant);

        foreach (PptxExtensionRow row in PptxExtensions.Default.Rows)
        {
            Assert.IsTrue(shape.IsMatch(row.Uri), row.Uri);
            foreach (PptxExtensionParent parent in row.Parents)
            {
                Assert.IsTrue(PptxExtensions.Default.TryGet(parent.Namespace, parent.LocalName, row.Uri, out PptxExtensionRow? found), row.Uri);
                Assert.AreSame(row, found);
            }
        }
    }

    [TestMethod]
    public void Default_MarksTheObservedRows_AndHoldsNoRegisteredHandlerYet()
    {
        string[] observed = PptxExtensions.Default.Rows.Where(static r => r.Status == PptxExtensionStatus.Observed).Select(static r => r.Uri).ToArray();

        CollectionAssert.AreEqual(s_observed, observed);
        foreach (PptxExtensionRow row in PptxExtensions.Default.Rows)
        {
            Assert.IsFalse(string.IsNullOrWhiteSpace(row.Citation), row.Uri);
        }
    }

    [TestMethod]
    public void Default_GivesTheNamespaceOfTheElementsThatTheTableNamesWithAPrefix()
    {
        PptxExtensionRow sectionList = Find("{521415D9-36F7-43E2-AB2F-B90AF26B5E84}");
        PptxExtensionRow comment = Find("{6950BFC3-D8DA-4A85-94F7-54DA5524770B}");
        PptxExtensionRow captions = Find("{3AFAAA56-56D3-431D-BCD4-E75A35582382}");
        PptxExtensionRow family = Find("{05A4C25C-085E-4340-85A3-A5531E510DB2}");

        Assert.AreEqual(P14, sectionList.ElementNamespace);
        Assert.AreEqual("http://schemas.microsoft.com/office/powerpoint/2018/8/main", comment.ElementNamespace);
        Assert.IsNull(captions.ElementNamespace);
        Assert.AreEqual("http://schemas.microsoft.com/office/thememl/2012/main", family.ElementNamespace);

        static PptxExtensionRow Find(string uri)
        {
            return PptxExtensions.Default.Rows.Single(r => r.Uri == uri);
        }
    }

    [TestMethod]
    public void GetRows_ListsTheRowsOfAParentInTableOrder()
    {
        ImmutableArray<PptxExtensionRow> rows = PptxExtensions.Default.GetRows(P, "presentationPr");

        string[] expected = [
                "{E76CE94A-603C-4142-B9EB-6D1370010A27}",
                "{D31A062A-798A-4329-ABDD-BBA856620510}",
                "{FD5EFAAD-0ECE-453E-9831-46B23BE46B34}",
                "{4599F94E-CEE6-441E-89CC-EB005ECD8F06}",
                "{1BD7E111-0CB8-44D6-8891-C1BB2F81B7CC}",
        ];

        CollectionAssert.AreEqual(expected, rows.Select(static r => r.Uri).ToArray());
        Assert.IsTrue(PptxExtensions.Default.GetRows(P, "noSuchParent").IsEmpty);
    }

    // ---- FR-PPTX-103: URIs compare ignoring case and braces -------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("{521415D9-36F7-43E2-AB2F-B90AF26B5E84}")]
    [DataRow("{521415d9-36f7-43e2-ab2f-b90af26b5e84}")]
    [DataRow("521415D9-36F7-43E2-AB2F-B90AF26B5E84")]
    [DataRow("521415d9-36F7-43e2-AB2F-b90af26b5e84")]
    [DataRow("{521415D9-36F7-43E2-AB2F-B90AF26B5E84")]
    [DataRow("521415D9-36F7-43E2-AB2F-B90AF26B5E84}")]
    public void TryGet_FindsTheRowIgnoringCaseAndBraces(string uri)
    {
        Assert.IsTrue(PptxExtensions.Default.TryGet(P, "presentation", uri, out PptxExtensionRow? row));
        Assert.AreEqual("p14:sectionLst", row.Element);
    }

    [TestMethod]
    [DataRow("p", "sld", "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}")]
    [DataRow("a", "presentation", "{521415D9-36F7-43E2-AB2F-B90AF26B5E84}")]
    [DataRow("p", "presentation", "{521415D9-36F7-43E2-AB2F-B90AF26B5E85}")]
    [DataRow("p", "presentation", "")]
    [DataRow("p", "presentation", "{}")]
    [DataRow("p", "presentation", "{{521415D9-36F7-43E2-AB2F-B90AF26B5E84}}")]
    [DataRow("p", "presentation", " {521415D9-36F7-43E2-AB2F-B90AF26B5E84}")]
    public void TryGet_FindsNothingForAnotherParentOrAnotherUri(string parentPrefix, string parentLocalName, string uri)
    {
        string ns = parentPrefix == "p" ? P : A;

        Assert.IsFalse(PptxExtensions.Default.TryGet(ns, parentLocalName, uri, out PptxExtensionRow? row));
        Assert.IsNull(row);
    }

    [TestMethod]
    public void TryGet_FindsAnExtensionUnderEachOfTheParentsOfItsRow()
    {
        const string Uri = "{a12fa001-ac4f-418d-ae19-62706e023703}";

        foreach (string local in new[] { "hlinkClick", "hlinkHover", "hlinkMouseOver" })
        {
            Assert.IsTrue(PptxExtensions.Default.TryGet(A, local, Uri, out PptxExtensionRow? row), local);
            Assert.AreEqual("ahyp:hlinkClr", row.Element);
        }

        Assert.IsFalse(PptxExtensions.Default.TryGet(P, "hlinkClick", Uri, out _));
    }

    [TestMethod]
    public void AreSameUri_IgnoresCaseAndBraces_AndToCanonicalUriUsesUpperCaseWithBraces()
    {
        Assert.IsTrue(PptxExtensionTable.AreSameUri("{abc-def}", "ABC-DEF"));
        Assert.IsTrue(PptxExtensionTable.AreSameUri("abc-def}", "{ABC-DEF"));
        Assert.IsFalse(PptxExtensionTable.AreSameUri("{abc-def}", "{abc-deg}"));
        Assert.IsFalse(PptxExtensionTable.AreSameUri("urn:a", "urn:ab"));
        Assert.AreEqual("{ABC-DEF}", PptxExtensionTable.ToCanonicalUri("abc-def"));
        Assert.AreEqual("{ABC-DEF}", PptxExtensionTable.ToCanonicalUri("{aBc-DeF}"));
    }

    [TestMethod]
    public void Constructors_RejectWhatTheTableCannotHold()
    {
        PptxExtensionRow first = FakeRow(One, "one");
        PptxExtensionRow sameAgain = FakeRow(One.ToLowerInvariant(), "other");

        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxExtensionTable([first, sameAgain]));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxExtensionRow([], One, "x:one", X, PptxExtensionStatus.Confirmed, "test", [7]));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxExtensionRow([Parent("p:sld")], One, "x:one", X, PptxExtensionStatus.Confirmed, "test", []));
        Assert.ThrowsExactly<ArgumentException>(() => _ = new PptxExtensionRow([Parent("p:sld")], "{}", "x:one", X, PptxExtensionStatus.Confirmed, "test", [7]));
        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new PptxExtensionTable(null!));

        // The same URI under another parent is another row.
        var other = new PptxExtensionRow([Parent("p:sld")], One, "x:one", X, PptxExtensionStatus.Confirmed, "test", [7]);
        var table = new PptxExtensionTable([first, other]);
        Assert.IsTrue(table.TryGet(P, "sld", One, out PptxExtensionRow? onSld));
        Assert.AreSame(other, onSld);
    }

    // ---- FR-PPTX-102: known extensions go to their owner, the others are preserved in file order ------------------------------------------

    [TestMethod]
    public void Read_HandsKnownExtensionsToTheirOwner_AndPreservesTheRestInFileOrder()
    {
        var node = new TestNode("presentation");
        var owner = new Owner();

        ExtensionListLayout layout = ReadPresentationList(MixedList, node, owner);

        Assert.AreEqual(2, owner.Seen.Count);
        StringAssert.StartsWith(owner.Seen[0], "{aaaaaaaa-0000-0000-0000-000000000001}:<p:ext ");
        StringAssert.Contains(owner.Seen[0], "<x:one");
        Assert.AreEqual("AAAAAAAA-0000-0000-0000-000000000002:skipped", owner.Seen[1]);

        PreservedPayload[] kept = node.Preserved.ToArray();
        CollectionAssert.AreEqual(
            new[] { "urn:test:unknown", Three, null, One },
            kept.Select(static p => p.ExtensionUri).ToArray());
        foreach (PreservedPayload payload in kept)
        {
            Assert.AreEqual(PreservedKind.Extension, payload.Kind);
            Assert.AreEqual(PreservedAnchor.ExtensionList, payload.Anchor);
            Assert.AreEqual("ext", payload.LocalName);
            Assert.AreEqual(P, payload.NamespaceUri);
        }

        StringAssert.Contains(kept[0].Text, "<x:u1");
        StringAssert.Contains(kept[1].Text, "<x:ph");
        StringAssert.Contains(kept[2].Text, "<x:nouri");
        StringAssert.Contains(kept[3].Text, "<x:again");

        string[] expected = [
                "{aaaaaaaa-0000-0000-0000-000000000001}|owner|x:one",
                "urn:test:unknown|preserved|(no row)",
                "AAAAAAAA-0000-0000-0000-000000000002|owner|x:two",
                "{AAAAAAAA-0000-0000-0000-000000000003}|preserved|x:placeholder",
                "(no uri)|preserved|(no row)",
                "{AAAAAAAA-0000-0000-0000-000000000001}|preserved|x:one",
        ];

        CollectionAssert.AreEqual(expected, layout.Entries.Select(DescribeEntry).ToArray());
        Assert.AreSame(kept[0], layout.Entries[1].Payload);
        Assert.AreSame(kept[3], layout.Entries[5].Payload);
    }

    [TestMethod]
    public void Read_LeavesTheReaderOnTheEndOfTheList_AndKeepsReadingAfterAHandlerThatSkipped()
    {
        var node = new TestNode("presentation");
        var owner = new Owner();
        string xml = PresentationRoot
            + "<p:extLst><p:ext uri=\"" + Two + "\"><x:two><x:deep/></x:two></p:ext><p:ext uri=\"urn:test:after\"><x:after/></p:ext></p:extLst>"
            + "<p:next/></p:presentation>";

        ExtensionListLayout layout = ReadList(xml, new ExtensionListHandler(FakeTable()), node, owner, P, "presentation", out string end);

        Assert.AreEqual("EndElement extLst", end);
        Assert.AreEqual(2, layout.Entries.Length);
        Assert.AreEqual(1, node.Preserved.Count);
        Assert.AreEqual("urn:test:after", node.Preserved[0].ExtensionUri);
    }

    [TestMethod]
    public void Read_OfAnEmptyList_HasNoEntries()
    {
        var node = new TestNode("presentation");
        var owner = new Owner();

        foreach (string list in new[] { "<p:extLst/>", "<p:extLst></p:extLst>" })
        {
            ExtensionListLayout layout = ReadPresentationList(list, node, owner);

            Assert.AreEqual(0, layout.Entries.Length, list);
        }

        Assert.AreEqual(0, node.Preserved.Count);
        Assert.AreEqual(0, owner.Seen.Count);
    }

    [TestMethod]
    public void Read_PreservesAKnownUriUnderAParentThatTheTableDoesNotListForIt()
    {
        var node = new TestNode("sld");
        var owner = new Owner();
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"><p:extLst><p:ext uri=\"" + One + "\"><x:one/></p:ext></p:extLst></p:sld>";

        ExtensionListLayout layout = ReadList(xml, new ExtensionListHandler(FakeTable()), node, owner, P, "sld", out _);

        Assert.AreEqual(0, owner.Seen.Count);
        Assert.AreEqual(1, node.Preserved.Count);
        Assert.AreEqual(One, node.Preserved[0].ExtensionUri);
        Assert.AreEqual("(no row)", DescribeEntry(layout.Entries[0]).Split('|')[2]);
    }

    [TestMethod]
    public void Read_OfADrawingMlList_PreservesTheExtensionOfARowWithoutOwnerHandler()
    {
        var node = new TestNode("blip");
        var owner = new Owner();
        string xml = "<a:blip xmlns:a=\"" + A + "\" xmlns:a14=\"http://schemas.microsoft.com/office/drawing/2010/main\">"
            + "<a:extLst><a:ext uri=\"{28a0092b-c50c-407e-a947-70e740481c1c}\"><a14:useLocalDpi val=\"0\"/></a:ext></a:extLst></a:blip>";

        ExtensionListLayout layout = ReadList(xml, ExtensionListHandler.Default, node, owner, A, "blip", out _);

        Assert.AreEqual(1, node.Preserved.Count);
        PreservedPayload payload = node.Preserved[0];
        Assert.AreEqual("{28a0092b-c50c-407e-a947-70e740481c1c}", payload.ExtensionUri);
        Assert.AreEqual(A, payload.NamespaceUri);
        StringAssert.Contains(payload.Text, "a14:useLocalDpi");
        Assert.AreEqual(1, layout.Entries.Length);
        Assert.IsFalse(layout.Entries[0].IsHandedToOwner);
        Assert.AreEqual("a14:useLocalDpi", layout.Entries[0].Row!.Element);
        Assert.AreEqual(14, layout.Entries[0].Row!.Owner);
    }

    [TestMethod]
    public void Read_RejectsAReaderThatIsNotOnAnElement()
    {
        OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        var node = new TestNode("presentation");
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(PresentationRoot + "</p:presentation>")), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);

        Assert.ThrowsExactly<ArgumentException>(() => ExtensionListHandler.Default.Read(context, reader, recorder, P, "presentation", node));
        Assert.ThrowsExactly<ArgumentNullException>(() => ExtensionListHandler.Default.Read(context, reader, recorder, P, "presentation", null!));
    }

    // ---- FR-PPTX-104, SR-PPTX-043: the order of the write ---------------------------------------------------------------------------------

    [TestMethod]
    public void Write_KeepsTheOrderOfTheRead_AndTheUriAsRead()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };
        ExtensionListLayout layout = ReadPresentationList(MixedList, node, owner);

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, layout, out bool written);

        Assert.IsTrue(written);
        string[] expected = [
                "{aaaaaaaa-0000-0000-0000-000000000001}>one",
                "urn:test:unknown>u1",
                "AAAAAAAA-0000-0000-0000-000000000002>two",
                "{AAAAAAAA-0000-0000-0000-000000000003}>ph",
                "(no uri)>nouri",
                "{AAAAAAAA-0000-0000-0000-000000000001}>again",
        ];

        CollectionAssert.AreEqual(expected, Sequence(part));
    }

    [TestMethod]
    public void Write_LeavesOutAKnownExtensionThatTheOwnerNoLongerHas()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };
        ExtensionListLayout layout = ReadPresentationList(MixedList, node, owner);
        owner.HasOne = false;

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, layout, out _);

        string[] expected = [
                "urn:test:unknown>u1",
                "AAAAAAAA-0000-0000-0000-000000000002>two",
                "{AAAAAAAA-0000-0000-0000-000000000003}>ph",
                "(no uri)>nouri",
                "{AAAAAAAA-0000-0000-0000-000000000001}>again",
        ];

        CollectionAssert.AreEqual(expected, Sequence(part));
    }

    [TestMethod]
    public void Write_LeavesOutAPreservedExtensionThatWasRemovedFromTheNode()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };
        ExtensionListLayout layout = ReadPresentationList(MixedList, node, owner);
        Assert.IsTrue(node.Preserved.Remove(node.Preserved[0]));

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, layout, out _);

        string[] expected = [
                "{aaaaaaaa-0000-0000-0000-000000000001}>one",
                "AAAAAAAA-0000-0000-0000-000000000002>two",
                "{AAAAAAAA-0000-0000-0000-000000000003}>ph",
                "(no uri)>nouri",
                "{AAAAAAAA-0000-0000-0000-000000000001}>again",
        ];

        CollectionAssert.AreEqual(expected, Sequence(part));
    }

    [TestMethod]
    public void Write_AppendsNewExtensionsInTableOrder_WithUpperCaseUriInBraces()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, null, out bool written);

        Assert.IsTrue(written);
        CollectionAssert.AreEqual(new[] { One + ">one", Two + ">two" }, Sequence(part));
        StringAssert.Contains(part, "<p:extLst><p:ext uri=\"" + One + "\"><x:one /></p:ext><p:ext uri=\"" + Two + "\"><x:two /></p:ext></p:extLst>");
    }

    [TestMethod]
    public void Write_AppendsAnExtensionThatTheFileDidNotHoldAfterTheOnesItDid()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasTwo = true };
        ExtensionListLayout layout = ReadPresentationList(
            "<p:extLst><p:ext uri=\"" + Two.ToLowerInvariant() + "\"><x:two/></p:ext><p:ext uri=\"urn:test:unknown\"><x:u1/></p:ext></p:extLst>",
            node,
            owner);
        owner.HasOne = true;

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, layout, out _);

        CollectionAssert.AreEqual(
            new[] { Two.ToLowerInvariant() + ">two", "urn:test:unknown>u1", One + ">one" },
            Sequence(part));
    }

    [TestMethod]
    public void Write_PutsPreservedExtensionsThatTheLayoutDoesNotKnowInFrontOfTheNewOnes()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };
        _ = ReadPresentationList(MixedList, node, owner);

        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, null, out _);

        string[] expected = [
                "urn:test:unknown>u1",
                "{AAAAAAAA-0000-0000-0000-000000000003}>ph",
                "(no uri)>nouri",
                "{AAAAAAAA-0000-0000-0000-000000000001}>again",
                One + ">one",
                Two + ">two",
        ];

        CollectionAssert.AreEqual(expected, Sequence(part));
    }

    [TestMethod]
    public void Write_WritesNothingWhenThereIsNoExtension()
    {
        var node = new TestNode("presentation");
        var owner = new Owner();

        // The owner has neither extension, and the placeholder row has no write delegate.
        string part = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, ExtensionListLayout.Empty, out bool written);

        Assert.IsFalse(written);
        Assert.AreEqual(0, Sequence(part).Length);
        StringAssert.DoesNotMatch(part, new Regex("extLst"));
    }

    [TestMethod]
    public void Write_AlwaysWritesARowWithoutPresenceDelegate()
    {
        var table = new PptxExtensionTable(
        [
            FakeRow(One, "one", write: (writer, owner) =>
            {
                writer.StartElement("x", "one");
                writer.EndElement();
            }),
        ]);

        string part = WriteList(new ExtensionListHandler(table), "p", new Owner(), [], null, out bool written);

        Assert.IsTrue(written);
        CollectionAssert.AreEqual(new[] { One + ">one" }, Sequence(part));
    }

    [TestMethod]
    public void Write_UsesThePrefixOfTheListForTheListAndItsExtensions()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true };

        string part = WriteList(new ExtensionListHandler(FakeTable()), "a", owner, node.Preserved, null, out _);

        StringAssert.Contains(part, "<a:extLst><a:ext uri=\"" + One + "\"><x:one /></a:ext></a:extLst>");
    }

    [TestMethod]
    public void Write_AfterAnEditThatMovesNothing_RoundTripsTheListUnchanged()
    {
        var node = new TestNode("presentation");
        var owner = new Owner { HasOne = true, HasTwo = true };
        ExtensionListLayout layout = ReadPresentationList(MixedList, node, owner);
        string first = WriteList(new ExtensionListHandler(FakeTable()), "p", owner, node.Preserved, layout, out _);

        // Read what was written and write it again: the order is stable.
        var node2 = new TestNode("presentation");
        var owner2 = new Owner { HasOne = true, HasTwo = true };
        string xml = first.Substring(first.IndexOf("<p:extLst>", StringComparison.Ordinal));
        xml = xml.Substring(0, xml.IndexOf("</p:extLst>", StringComparison.Ordinal) + "</p:extLst>".Length);
        ExtensionListLayout layout2 = ReadPresentationList(xml, node2, owner2);
        string second = WriteList(new ExtensionListHandler(FakeTable()), "p", owner2, node2.Preserved, layout2, out _);

        CollectionAssert.AreEqual(Sequence(first), Sequence(second));
    }

    [TestMethod]
    public void Write_RejectsMissingArguments()
    {
        var handler = new ExtensionListHandler(FakeTable());
        using OperationScope scope = NewScope();
        using var writer = new PptxXmlWriter(new MemoryStream(), scope, PartName);

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new ExtensionListHandler(null!));
        Assert.ThrowsExactly<ArgumentException>(() => handler.Write(writer, string.Empty, P, "presentation", new Owner(), [], null, WritePayloadVerbatim));
        Assert.ThrowsExactly<ArgumentNullException>(() => handler.Write(writer, "p", P, "presentation", null!, [], null, WritePayloadVerbatim));
        Assert.ThrowsExactly<ArgumentNullException>(() => handler.Write(writer, "p", P, "presentation", new Owner(), [], null, null!));
    }
}
