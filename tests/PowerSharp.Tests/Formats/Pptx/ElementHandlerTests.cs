// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the element hand-off table of spec 21 section 6.2 (<see cref="PptxElementHandlers"/>, <see cref="PptxElementHandlerTable"/>, T21.01.07): the rows
/// of the shipped table against the chapter's table, and the dispatch of the children of a container to fake handlers, with the unhandled children and their
/// positions going to the callback. The documents are written by hand and the expected calls and positions are worked out from them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-030")]
[Requirement("IR-PPTX-003")]
public sealed class ElementHandlerTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string PStrict = "http://purl.oclc.org/ooxml/presentationml/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";

    private static readonly PartKind[] s_pageKinds =
    [
        PartKind.Slide,
        PartKind.SlideLayout,
        PartKind.SlideMaster,
        PartKind.NotesSlide,
        PartKind.NotesMaster,
        PartKind.HandoutMaster,
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static PptxReadContext NewContext()
    {
        return new PptxReadContext(new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink())));
    }

    private static PptxPartReader Open(PptxReadContext context, string xml)
    {
        return context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), SlidePart, ownsStream: true);
    }

    // Reads up to the start tag of the first element with the local name.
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

    private static PptxElementHandlerRow Row(PartKind kind, string? parent, string child, int owner, PptxElementReadHandler? read = null)
    {
        return new PptxElementHandlerRow([kind], parent, child, owner, read);
    }

    private static void AssertSequence(IReadOnlyList<string?> actual, params string[] expected)
    {
        Assert.IsTrue(expected.SequenceEqual(actual), "expected [" + string.Join(", ", expected) + "] but was [" + string.Join(", ", actual) + "]");
    }

    private static string Describe(in PptxUnhandledChild child)
    {
        return child.ParentLocalName + ">" + child.LocalName + "@" + child.ChildIndex + "#" + child.Owner;
    }

    // ---- the shipped table against section 6.2 ----------------------------------------------------------------------------------------

    [TestMethod]
    public void DefaultTable_ListsEveryRowOfSection62ForEveryPartKindItCovers()
    {
        // (kinds, container or null for the root, child, owner chapter), written out from the table of section 6.2.
        (PartKind[] Kinds, string? Parent, string Child, int Owner)[] expected =
        [
            ([PartKind.Presentation], null, "embeddedFontLst", 12),
            ([PartKind.Presentation], null, "defaultTextStyle", 11),
            ([PartKind.Presentation], null, "modifyVerifier", 32),
            (s_pageKinds, "cSld", "bg", 10),
            (s_pageKinds, "cSld", "spTree", 9),
            (s_pageKinds, "cSld", "controls", 15),
            (s_pageKinds, "cSld", "custDataLst", 7),
            ([PartKind.Slide, PartKind.SlideLayout, PartKind.NotesSlide], null, "clrMapOvr", 8),
            ([PartKind.SlideMaster, PartKind.NotesMaster, PartKind.HandoutMaster], null, "clrMap", 8),
            ([PartKind.Slide, PartKind.SlideLayout, PartKind.SlideMaster], null, "transition", 20),
            ([PartKind.Slide, PartKind.SlideLayout, PartKind.SlideMaster], null, "timing", 20),
            ([PartKind.SlideLayout, PartKind.SlideMaster, PartKind.NotesMaster, PartKind.HandoutMaster], null, "hf", 7),
            ([PartKind.SlideMaster], null, "txStyles", 11),
            ([PartKind.NotesMaster], null, "notesStyle", 11),
        ];

        PptxElementHandlerTable table = PptxElementHandlers.Default;
        int pairs = 0;
        foreach ((PartKind[] kinds, string? parent, string child, int owner) in expected)
        {
            foreach (PartKind kind in kinds)
            {
                pairs++;
                Assert.IsTrue(table.TryGet(kind, parent, P, child, out PptxElementHandlerRow? row), kind + " " + parent + "/" + child);
                Assert.AreEqual(owner, row.Owner, kind + " " + parent + "/" + child);
                Assert.AreEqual(child, row.ChildLocalName);
                Assert.AreEqual(parent, row.ParentLocalName);
            }
        }

        // 3 + (4 x 6 page kinds) + 3 + 3 + 3 + 3 + 4 + 1 + 1 = 45 (kind, container, child) combinations, and the table has no other.
        Assert.AreEqual(45, pairs);
        int tablePairs = 0;
        foreach (PptxElementHandlerRow row in table.Rows)
        {
            tablePairs += row.Kinds.Length;
        }

        Assert.AreEqual(45, tablePairs);
        Assert.HasCount(expected.Length, table.Rows);
    }

    [TestMethod]
    public void DefaultTable_FindsNothingForChildrenThatSection62DoesNotList()
    {
        PptxElementHandlerTable table = PptxElementHandlers.Default;

        // A listed child of another part kind or another container, a child of another namespace, an unlisted child and a part that holds no page.
        Assert.IsFalse(table.TryGet(PartKind.Slide, null, P, "txStyles", out _), "txStyles belongs to the master.");
        Assert.IsFalse(table.TryGet(PartKind.NotesSlide, null, P, "transition", out _), "A notes slide has no transition.");
        Assert.IsFalse(table.TryGet(PartKind.SlideMaster, null, P, "clrMapOvr", out _), "A master has clrMap, not clrMapOvr.");
        Assert.IsFalse(table.TryGet(PartKind.Slide, null, P, "spTree", out _), "spTree is a child of cSld, not of the root.");
        Assert.IsFalse(table.TryGet(PartKind.Slide, "cSld", P, "clrMapOvr", out _), "clrMapOvr is a child of the root, not of cSld.");
        Assert.IsFalse(table.TryGet(PartKind.Slide, "cSld", A, "bg", out _), "The namespace is part of the name.");
        Assert.IsFalse(table.TryGet(PartKind.Slide, "cSld", P, "extLst", out _), "extLst is not in the table.");
        Assert.IsFalse(table.TryGet(PartKind.Presentation, null, P, "sldIdLst", out _), "The other children of p:presentation are mapped by the reader of chapter 21.");
        Assert.IsFalse(table.TryGet(PartKind.Chart, null, P, "bg", out _));
        Assert.IsFalse(table.TryGet(PartKind.Unknown, "cSld", P, "bg", out _));
    }

    [TestMethod]
    public void DefaultTable_PreservesEveryChildWhileNoOwnerHasRegisteredAHandler()
    {
        // The state of the repository when this task landed: the rows are placeholders and nothing is read. The assertion names the rows that a
        // later epic registers, so that the epic that does it sees why the count changes.
        var registered = new List<string>();
        foreach (PptxElementHandlerRow row in PptxElementHandlers.Default.Rows)
        {
            if (row.IsRegistered)
            {
                registered.Add(row.ParentLocalName + "/" + row.ChildLocalName);
            }
        }

        foreach (PptxElementHandlerRow row in PptxElementHandlers.Default.Rows)
        {
            Assert.AreEqual(row.IsRegistered, row.Read is not null);
        }

        // Dispatching a slide through the default table: whatever is registered is handled, the rest goes to the callback, and the two add up.
        PptxReadContext context = NewContext();
        string xml = "<p:sld xmlns:p=\"" + P + "\"><p:cSld><p:spTree/></p:cSld><p:clrMapOvr/><p:other/></p:sld>";
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "sld");

        var unhandled = new List<string>();
        PptxChildDispatch result = PptxElementHandlers.Default.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild child, PptxPartReader _) => unhandled.Add(child.LocalName));

        // The root of a slide has cSld (not a row of the root), clrMapOvr (a row) and an unlisted element: three children.
        Assert.AreEqual(3, result.Handled + result.Unhandled);
        Assert.HasCount(result.Unhandled, unhandled);
        Assert.IsTrue(unhandled.Contains("cSld"), "p:cSld is dispatched by the page mapper, not through the root rows; registered: " + string.Join(",", registered));
        Assert.IsTrue(unhandled.Contains("other"));
    }

    // ---- dispatch to fake handlers ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ReadChildren_DispatchesRegisteredChildrenInDocumentOrderAndRecordsTheOthersWithTheirPositions()
    {
        // Children of p:cSld in order: 0 bg, 1 foo (unknown), 2 spTree, 3 custDataLst (listed, placeholder), 4 bar (unknown).
        string xml =
            "<p:sld xmlns:p=\"" + P + "\">\n"
            + "  <p:cSld name=\"s\">\n"
            + "    <p:bg id=\"1\"/>\n"
            + "    <p:foo id=\"2\"><p:bg id=\"nested\"/></p:foo>\n"
            + "    <p:spTree id=\"3\"><p:sp/><p:sp/></p:spTree>\n"
            + "    <p:custDataLst id=\"4\"/>\n"
            + "    <p:bar id=\"5\"/>\n"
            + "  </p:cSld>\n"
            + "</p:sld>";
        var calls = new List<string>();
        object owner = new();
        var table = new PptxElementHandlerTable(
        [
            Row(PartKind.Slide, "cSld", "bg", 10, (_, reader, o) => calls.Add("bg:" + reader.GetAttribute("id") + ":" + ReferenceEquals(o, owner))),
            Row(PartKind.Slide, "cSld", "spTree", 9, (_, reader, o) => calls.Add("spTree:" + reader.GetAttribute("id") + ":" + ReferenceEquals(o, owner))),
            Row(PartKind.Slide, "cSld", "custDataLst", 7),
        ]);

        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");
        var unhandled = new List<string>();
        var attributes = new List<string?>();

        PptxChildDispatch result = table.ReadChildren(
            context,
            reader,
            PartKind.Slide,
            owner,
            (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                unhandled.Add(Describe(in child));
                attributes.Add(r.GetAttribute("id"));
                Assert.AreEqual(PartKind.Slide, child.Kind);
                Assert.AreEqual(P, child.ParentNamespace);
                Assert.AreEqual(P, child.Namespace);
            });

        AssertSequence(calls, "bg:1:True", "spTree:3:True");
        Assert.AreEqual(2, result.Handled);
        Assert.AreEqual(3, result.Unhandled);

        // The nested p:bg inside p:foo is not a child of cSld and is not dispatched. custDataLst is listed (owner 7) but has no handler.
        AssertSequence(unhandled, "cSld>foo@1#0", "cSld>custDataLst@3#7", "cSld>bar@4#0");
        AssertSequence(attributes, "2", "4", "5");

        // The reader ends on the end tag of cSld, so that the caller goes on with the siblings of cSld.
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("cSld", reader.LocalName);
        Assert.IsFalse(reader.Read() && reader.NodeType == XmlNodeType.Element, "Nothing but the end of p:sld follows.");
    }

    [TestMethod]
    public void ReadChildren_AtThePartRootUsesTheRootRowsAndCountsHandledSiblingsInThePositions()
    {
        // Children of the root: 0 cSld, 1 clrMapOvr, 2 transition, 3 timing, 4 extLst. A bg directly under the root does not match the cSld row.
        string xml =
            "<p:sld xmlns:p=\"" + P + "\">"
            + "<p:cSld><p:bg/></p:cSld>"
            + "<p:clrMapOvr id=\"a\"/>"
            + "<p:transition id=\"b\"/>"
            + "<p:timing id=\"c\"/>"
            + "<p:extLst/>"
            + "</p:sld>";
        var calls = new List<string>();
        var table = new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Slide], null, "clrMapOvr", 8, (_, reader, _) => calls.Add("clrMapOvr:" + reader.GetAttribute("id"))),
            new PptxElementHandlerRow([PartKind.Slide], null, "transition", 20, (_, reader, _) => calls.Add("transition:" + reader.GetAttribute("id"))),
            new PptxElementHandlerRow([PartKind.Slide], "cSld", "bg", 10, (_, _, _) => calls.Add("bg")),
        ]);

        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "sld");
        var unhandled = new List<string>();

        PptxChildDispatch result = table.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild child, PptxPartReader _) => unhandled.Add(Describe(in child)));

        AssertSequence(calls, "clrMapOvr:a", "transition:b");
        AssertSequence(unhandled, "sld>cSld@0#0", "sld>timing@3#0", "sld>extLst@4#0");
        Assert.AreEqual(new PptxChildDispatch(2, 3), result);
    }

    [TestMethod]
    public void ReadChildren_SkipsWhatAHandlerOrTheCallbackLeavesUnread()
    {
        // The handlers and callback read nothing, or only part of the element: the next sibling must still be dispatched.
        string xml =
            "<p:cSld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\">"
            + "<p:bg id=\"1\"><a:x><a:y/></a:x><a:z/></p:bg>"
            + "<p:other id=\"2\"><a:x><a:y/></a:x></p:other>"
            + "<p:spTree id=\"3\">text</p:spTree>"
            + "<p:controls id=\"4\"/>"
            + "<p:last id=\"5\"/>"
            + "</p:cSld>";
        var calls = new List<string>();
        var table = new PptxElementHandlerTable(
        [
            // Reads into the first child of its element and stops.
            Row(PartKind.Slide, null, "bg", 10, (_, reader, _) =>
            {
                reader.Read();
                calls.Add("bg:" + reader.LocalName);
            }),
            Row(PartKind.Slide, null, "spTree", 9, (_, reader, _) => calls.Add("spTree:" + reader.GetAttribute("id"))),

            // Moves to an attribute and stays there; the empty element must not be left behind.
            Row(PartKind.Slide, null, "controls", 15, (_, reader, _) =>
            {
                reader.MoveToFirstAttribute();
                calls.Add("controls:" + reader.Value);
            }),
        ]);

        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");
        var unhandled = new List<string>();

        PptxChildDispatch result = table.ReadChildren(
            context,
            reader,
            PartKind.Slide,
            new object(),
            (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                // Reads a little of the unhandled element, when it has content.
                if (!r.IsEmptyElement)
                {
                    r.Read();
                }

                unhandled.Add(child.LocalName + ":" + child.ChildIndex + ":" + r.LocalName);
            });

        // cSld is a root here (depth 0), so rows with a null container apply.
        AssertSequence(calls, "bg:x", "spTree:3", "controls:4");
        AssertSequence(unhandled, "other:1:x", "last:4:last");
        Assert.AreEqual(new PptxChildDispatch(3, 2), result);
    }

    [TestMethod]
    public void ReadChildren_WithoutACallbackDropsTheUnhandledChildrenAndStillCountsThem()
    {
        string xml = "<p:cSld xmlns:p=\"" + P + "\"><p:a/><p:b><p:c/></p:b><p:d/></p:cSld>";
        var table = new PptxElementHandlerTable([Row(PartKind.Slide, null, "d", 1, (_, _, _) => { })]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");

        PptxChildDispatch result = table.ReadChildren(context, reader, PartKind.Slide, new object());

        Assert.AreEqual(new PptxChildDispatch(1, 2), result);
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
    }

    [TestMethod]
    public void ReadChildren_RowWithoutAHandlerGoesToTheCallbackWithItsOwner()
    {
        string xml = "<p:presentation xmlns:p=\"" + P + "\"><p:modifyVerifier algorithmName=\"SHA-512\"/><p:defaultTextStyle/></p:presentation>";
        var table = new PptxElementHandlerTable(
        [
            Row(PartKind.Presentation, null, "modifyVerifier", 32),
            Row(PartKind.Presentation, null, "defaultTextStyle", 11, (_, _, _) => { }),
        ]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "presentation");
        var unhandled = new List<string>();

        PptxChildDispatch result = table.ReadChildren(context, reader, PartKind.Presentation, new object(), (in PptxUnhandledChild child, PptxPartReader r) => unhandled.Add(Describe(in child) + ":" + r.GetAttribute("algorithmName")));

        AssertSequence(unhandled, "presentation>modifyVerifier@0#32:SHA-512");
        Assert.AreEqual(new PptxChildDispatch(1, 1), result);
    }

    [TestMethod]
    public void ReadChildren_SeesStrictNamespacesAsTransitionalAndOtherNamespacesAsUnhandled()
    {
        string xml =
            "<p:sld xmlns:p=\"" + PStrict + "\" xmlns:a=\"" + A + "\">"
            + "<p:clrMapOvr id=\"strict\"/>"
            + "<a:clrMapOvr id=\"drawing\"/>"
            + "</p:sld>";
        var calls = new List<string>();
        var table = new PptxElementHandlerTable([Row(PartKind.Slide, null, "clrMapOvr", 8, (_, reader, _) => calls.Add(reader.NamespaceURI + "|" + reader.GetAttribute("id")))]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "sld");
        var unhandled = new List<string>();

        table.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild child, PptxPartReader _) => unhandled.Add(child.Namespace + "|" + child.LocalName));

        AssertSequence(calls, P + "|strict");
        AssertSequence(unhandled, A + "|clrMapOvr");
    }

    [TestMethod]
    public void ReadChildren_NumbersChildrenInTheProcessedViewOfMarkupCompatibility()
    {
        // The element of the ignorable namespace "x" is not in the processed view, so the children of cSld there are bg (0) and the unknown p:tail (1).
        const string X = "urn:example:ignorable";
        string xml =
            "<p:cSld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\">"
            + "<p:bg/>"
            + "<x:note>ignorable</x:note>"
            + "<p:tail/>"
            + "</p:cSld>";
        var table = new PptxElementHandlerTable([Row(PartKind.Slide, null, "bg", 10, (_, _, _) => { })]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");
        var unhandled = new List<string>();

        PptxChildDispatch result = table.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild child, PptxPartReader _) => unhandled.Add(Describe(in child)));

        AssertSequence(unhandled, "cSld>tail@1#0");
        Assert.AreEqual(new PptxChildDispatch(1, 1), result);
    }

    [TestMethod]
    public void ReadChildren_OfAnEmptyContainerDispatchesNothingAndStaysOnIt()
    {
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, "<p:cSld xmlns:p=\"" + P + "\"/>");
        MoveTo(reader, "cSld");

        PptxChildDispatch result = PptxElementHandlers.Default.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild _, PptxPartReader _) => Assert.Fail("No child."));

        Assert.AreEqual(default(PptxChildDispatch), result);
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.IsTrue(reader.IsEmptyElement);
    }

    [TestMethod]
    public void ReadChildren_DispatchesTheNextSiblingAfterAHandlerSkipsOrReadsItsWholeElement()
    {
        // Skip and ReadOuterXml leave the reader on the start tag of the next sibling (or on the text before it): that sibling must not be lost.
        // Children: 0 a (Skip, with content), 1 b (Skip, empty), 2 c (ReadOuterXml), 3 d (unhandled, read with Skip by the callback), 4 e (empty, handled without reading).
        string xml =
            "<p:cSld xmlns:p=\"" + P + "\">"
            + "<p:a><p:x/></p:a><p:b/> <p:c id=\"c\"><p:y/></p:c><p:d><p:z/></p:d><p:e/>"
            + "</p:cSld>";
        var calls = new List<string>();
        var table = new PptxElementHandlerTable(
        [
            Row(PartKind.Slide, null, "a", 1, (_, reader, _) =>
            {
                calls.Add("a");
                reader.Skip();
            }),
            Row(PartKind.Slide, null, "b", 1, (_, reader, _) =>
            {
                calls.Add("b");
                reader.Skip();
            }),
            Row(PartKind.Slide, null, "c", 1, (_, reader, _) => calls.Add("c:" + reader.ReadOuterXml().Length)),
            Row(PartKind.Slide, null, "e", 1, (_, _, _) => calls.Add("e")),
        ]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");
        var unhandled = new List<string>();

        PptxChildDispatch result = table.ReadChildren(
            context,
            reader,
            PartKind.Slide,
            new object(),
            (in PptxUnhandledChild child, PptxPartReader r) =>
            {
                unhandled.Add(child.LocalName + "@" + child.ChildIndex);
                r.Skip();
            });

        // Every handled child was reached, in order, and the unhandled one kept its position among all five children.
        Assert.HasCount(4, calls);
        AssertSequence(calls.GetRange(0, 2), "a", "b");
        Assert.StartsWith("c:", calls[2]);
        Assert.AreEqual("e", calls[3]);
        AssertSequence(unhandled, "d@3");
        Assert.AreEqual(new PptxChildDispatch(4, 1), result);
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("cSld", reader.LocalName);
    }

    [TestMethod]
    public void ReadChildren_EndsAtTheContainerWhenAHandlerSkipsTheLastChild()
    {
        string xml = "<p:r xmlns:p=\"" + P + "\"><p:cSld><p:next/><p:bg><p:x/></p:bg></p:cSld><p:after/></p:r>";
        var table = new PptxElementHandlerTable([Row(PartKind.Slide, "cSld", "bg", 10, (_, reader, _) => reader.Skip())]);
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, xml);
        MoveTo(reader, "cSld");
        var unhandled = new List<string>();

        // cSld is not the root here (depth 1), so the rows with the container name apply.
        PptxChildDispatch result = table.ReadChildren(context, reader, PartKind.Slide, new object(), (in PptxUnhandledChild child, PptxPartReader _) => unhandled.Add(Describe(in child)));

        AssertSequence(unhandled, "cSld>next@0#0");
        Assert.AreEqual(new PptxChildDispatch(1, 1), result);
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("cSld", reader.LocalName);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("after", reader.LocalName);
    }

    // ---- construction and arguments ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Table_RejectsDuplicateRowsAndEmptyKinds()
    {
        Assert.Throws<ArgumentException>(() => new PptxElementHandlerTable([Row(PartKind.Slide, "cSld", "bg", 10), Row(PartKind.Slide, "cSld", "bg", 11)]));
        Assert.Throws<ArgumentException>(() => new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Slide, PartKind.SlideLayout], null, "hf", 7),
            new PptxElementHandlerRow([PartKind.SlideLayout], null, "hf", 7),
        ]));
        Assert.Throws<ArgumentException>(() => new PptxElementHandlerRow(ImmutableArray<PartKind>.Empty, null, "bg", 10));
        Assert.Throws<ArgumentException>(() => new PptxElementHandlerRow(default, null, "bg", 10));
        Assert.Throws<ArgumentNullException>(() => new PptxElementHandlerTable(null!));

        // The same child in different containers or for different kinds is not a duplicate.
        var table = new PptxElementHandlerTable([Row(PartKind.Slide, "cSld", "bg", 10), Row(PartKind.Slide, null, "bg", 10), Row(PartKind.SlideLayout, "cSld", "bg", 10)]);
        Assert.HasCount(3, table.Rows);
    }

    [TestMethod]
    public void ReadChildren_RequiresTheReaderOnAnElementStartTag()
    {
        PptxReadContext context = NewContext();
        using PptxPartReader reader = Open(context, "<p:cSld xmlns:p=\"" + P + "\"><p:bg/></p:cSld>");

        // Before the first node.
        Assert.Throws<ArgumentException>(() => PptxElementHandlers.Default.ReadChildren(context, reader, PartKind.Slide, new object()));
        Assert.Throws<ArgumentNullException>(() => PptxElementHandlers.Default.ReadChildren(null!, reader, PartKind.Slide, new object()));
        Assert.Throws<ArgumentNullException>(() => PptxElementHandlers.Default.ReadChildren(context, null!, PartKind.Slide, new object()));
        Assert.Throws<ArgumentNullException>(() => PptxElementHandlers.Default.ReadChildren(context, reader, PartKind.Slide, null!));
    }
}
