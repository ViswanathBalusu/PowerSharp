// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of <see cref="PreservedXmlRecorder"/> (T21.03.01): the children that the element hand-off table has no handler for, the attributes that no
/// mapper reads and what markup compatibility leaves out become payloads of the model nodes, with their anchors, the namespace declarations they need,
/// their markup-compatibility context and their relationship references. The documents are written by hand; the expected anchors count the known
/// children in front of each payload, and the expected texts, declarations and reference positions are read off the documents.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-030")]
[Requirement("FR-PPTX-100")]
[Requirement("FR-PPTX-101")]
[Requirement("FR-PPTX-108")]
[Requirement("FR-ARC-020")]
public sealed class PreservedXmlRecorderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V = "urn:test:v";
    private const string U = "urn:test:u";

    // The root of the slides: p, a, r and mc declared, and v ignorable (and not understood).
    private const string Root =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:v=\"" + V + "\" mc:Ignorable=\"v\">";

    private static readonly string[] s_rootIgnorable = ["v"];

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    private static OperationScope NewScope(ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static PptxPartReader Open(PptxReadContext context, string xml)
    {
        return context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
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

    // A table of the slide's root with fake handlers for cSld and timing; a handler given here runs for cSld.
    private static PptxElementHandlerTable Table(PptxElementReadHandler? cSld = null, PptxElementReadHandler? timing = null)
    {
        return new PptxElementHandlerTable(
        [
            new PptxElementHandlerRow([PartKind.Slide], null, "cSld", 7, cSld ?? Ignore),
            new PptxElementHandlerRow([PartKind.Slide], null, "timing", 20, timing ?? Ignore),
        ]);
    }

    private static void Ignore(PptxReadContext context, PptxPartReader reader, object owner)
    {
    }

    // Dispatches the children of the root of the document through the table into a recorder on the node.
    private static PptxChildDispatch Dispatch(string xml, PptxElementHandlerTable table, TestNode node, OperationScope scope, Action<PreservedXmlRecorder>? created = null, LoadReportBuilder? report = null)
    {
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, xml);
        var recorder = new PreservedXmlRecorder(reader, node, scope, report);
        created?.Invoke(recorder);
        MoveTo(reader, "sld");
        PptxChildDispatch dispatch = table.ReadChildren(context, reader, PartKind.Slide, node, recorder.UnhandledChild);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return dispatch;
    }

    private static string Describe(PreservedPayload payload)
    {
        string name = payload.Prefix is null ? payload.LocalName : payload.Prefix + ":" + payload.LocalName;
        return payload.Kind + " " + name + " " + payload.Anchor;
    }

    private static string[] Describe(IEnumerable<PreservedPayload> payloads)
    {
        return payloads.Select(Describe).ToArray();
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] Declarations(PreservedPayload payload)
    {
        return payload.Namespaces.Select(static n => n.Prefix + "=" + n.NamespaceUri).ToArray();
    }

    // The nodes of a fragment as a list that does not depend on where the writer put namespace declarations: elements with their expanded name
    // and their other attributes in document order, text and end tags.
    private static string[] Nodes(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment });
        var nodes = new List<string>();
        while (reader.Read())
        {
            switch (reader.NodeType)
            {
                case XmlNodeType.Element:
                    var builder = new StringBuilder("<{" + reader.NamespaceURI + "}" + reader.LocalName);
                    bool empty = reader.IsEmptyElement;
                    if (reader.MoveToFirstAttribute())
                    {
                        do
                        {
                            if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                            {
                                builder.Append(" {").Append(reader.NamespaceURI).Append('}').Append(reader.LocalName).Append('=').Append(reader.Value);
                            }
                        }
                        while (reader.MoveToNextAttribute());
                    }

                    nodes.Add(builder.Append('>').ToString());
                    if (empty)
                    {
                        nodes.Add("</>");
                    }

                    break;
                case XmlNodeType.Text:
                    nodes.Add(reader.Value);
                    break;
                case XmlNodeType.EndElement:
                    nodes.Add("</>");
                    break;
                default:
                    break;
            }
        }

        return [.. nodes];
    }

    private static void AssertSameNodes(string expectedXml, string actualXml)
    {
        CollectionAssert.AreEqual(Nodes(expectedXml), Nodes(actualXml), "expected " + expectedXml + " but was " + actualXml);
    }

    // ---- unknown children: BeforeChild anchors ----------------------------------------------------------------------------------------------

    // Children of the root, with their positions in the processed view: before1 (0, unknown), cSld (1, handled), clrMapOvr (2, no handler
    // registered), v:ignored (left out by markup compatibility, delivered at 3), timing (3, handled), trailing (4, unknown).
    private const string Siblings =
        Root
        + "<p:before1 a=\"1\"/>"
        + "<p:cSld/>"
        + "<p:clrMapOvr><a:masterClrMapping/></p:clrMapOvr>"
        + "<v:ignored/>"
        + "<p:timing/>"
        + "<p:trailing><p:deep>text</p:deep></p:trailing>"
        + "</p:sld>";

    [TestMethod]
    public void UnknownChildren_SitBeforeTheNextKnownChild_AndBehindTheLastOneAtTheEnd()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        PptxChildDispatch dispatch = Dispatch(Siblings, Table(), node, scope);

        Assert.AreEqual(new PptxChildDispatch(2, 3), dispatch);

        // Known children: cSld (0) and timing (1). before1 is in front of cSld, clrMapOvr and the ignored element in front of timing, and
        // trailing behind timing, at the end.
        AssertItems(
            Describe(node.Preserved),
            "Element p:before1 BeforeChild(0)",
            "Element p:clrMapOvr BeforeChild(1)",
            "Element v:ignored BeforeChild(1)",
            "Element p:trailing BeforeChild(2)");
    }

    [TestMethod]
    public void UnknownChildren_KeepTheirRawXml_WithTheDeclarationsOfTheirNames()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(Siblings, Table(), node, scope);

        PreservedPayload before = node.Preserved[0];
        Assert.AreEqual(P, before.NamespaceUri);
        AssertSameNodes("<p:before1 xmlns:p=\"" + P + "\" a=\"1\"/>", before.Text!);
        Assert.Contains("xmlns:p=\"" + P + "\"", before.Text!);

        PreservedPayload clrMapOvr = node.Preserved[1];
        AssertSameNodes("<p:clrMapOvr xmlns:p=\"" + P + "\"><a:masterClrMapping xmlns:a=\"" + A + "\"/></p:clrMapOvr>", clrMapOvr.Text!);

        PreservedPayload trailing = node.Preserved[3];
        AssertSameNodes("<p:trailing xmlns:p=\"" + P + "\"><p:deep>text</p:deep></p:trailing>", trailing.Text!);
        Assert.IsTrue(node.Preserved.All(static p => p.Format == PreservedFormat.Ooxml && !p.IsBinary));
    }

    [TestMethod]
    public void UnknownChildren_CarryTheMarkupCompatibilityContextOfTheirContainer()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(Siblings, Table(), node, scope);

        foreach (PreservedPayload payload in node.Preserved)
        {
            // The root makes v ignorable: every payload goes back where v is ignorable, and declares v for it.
            Assert.IsNotNull(payload.Mce, Describe(payload));
            CollectionAssert.AreEqual(s_rootIgnorable, payload.Mce.Ignorable.ToArray(), Describe(payload));
            Assert.IsNull(payload.Mce.SelectedChoice);
            CollectionAssert.Contains(Declarations(payload), "v=" + V, Describe(payload));
        }

        // before1 uses no prefix in values; v is the only declaration it needs from outside.
        CollectionAssert.AreEqual(new[] { "v=" + V }, Declarations(node.Preserved[0]));
    }

    [TestMethod]
    public void UnknownChild_WithItsOwnMustUnderstand_CarriesIt()
    {
        string xml = Root + "<p:cSld/><p:extra xmlns:q=\"" + A + "\" mc:MustUnderstand=\"q\"/></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, Table(), node, scope);

        PreservedPayload extra = node.Preserved.Single();
        Assert.AreEqual("Element p:extra BeforeChild(1)", Describe(extra));
        AssertItems(extra.Mce!.MustUnderstand.ToArray(), "q");
        CollectionAssert.Contains(Declarations(extra), "q=" + A);
        Assert.Contains("mc:MustUnderstand=\"q\"", extra.Text!);
    }

    [TestMethod]
    public void ElementPath_AfterAnUnknownChild_NamesTheNextSibling()
    {
        string? path = null;
        PptxElementHandlerTable table = Table(timing: (context, reader, owner) => path = reader.Path.ToString());
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(Siblings, table, node, scope);

        Assert.AreEqual("p:sld/p:timing", path);
    }

    // ---- nested unknown content ---------------------------------------------------------------------------------------------------------

    // extra holds an attribute in the ignored namespace, a relationship reference, an ignored element, an element in an unknown namespace with
    // an unknown child, and a block whose fallback has another reference.
    private const string Nested =
        Root
        + "<p:cSld/>"
        + "<p:extra v:attr=\"2\" r:id=\"rId3\">"
        + "<v:inner/>"
        + "<u:x xmlns:u=\"" + U + "\"><u:y n=\"1\"/></u:x>"
        + "<mc:AlternateContent><mc:Choice Requires=\"v\"><v:c/></mc:Choice><mc:Fallback><p:f r:embed=\"rId9\"/></mc:Fallback></mc:AlternateContent>"
        + "</p:extra>"
        + "</p:sld>";

    [TestMethod]
    public void NestedUnknownContent_StaysInsideTheOnePayloadOfItsUnknownAncestor()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(Nested, Table(), node, scope);

        // One payload: the ignored attribute, the ignored element and the block inside extra are in its text and nowhere else.
        PreservedPayload extra = node.Preserved.Single();
        Assert.AreEqual("Element p:extra BeforeChild(1)", Describe(extra));
        string expected =
            "<p:extra xmlns:p=\"" + P + "\" xmlns:v=\"" + V + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" v:attr=\"2\" r:id=\"rId3\">"
            + "<v:inner/>"
            + "<u:x xmlns:u=\"" + U + "\"><u:y n=\"1\"/></u:x>"
            + "<mc:AlternateContent><mc:Choice Requires=\"v\"><v:c/></mc:Choice><mc:Fallback><p:f r:embed=\"rId9\"/></mc:Fallback></mc:AlternateContent>"
            + "</p:extra>";
        AssertSameNodes(expected, extra.Text!);
        Assert.Contains("<mc:Choice Requires=\"v\">", extra.Text!);
    }

    [TestMethod]
    public void NestedUnknownContent_DeclaresThePrefixThatAnAttributeValueUsesFromOutside()
    {
        // Requires="a" names a by an attribute value only; a is declared on the root, so the payload needs its declaration from outside. v
        // comes after it, from the context.
        string xml = Root + "<p:cSld/><p:extra><mc:AlternateContent><mc:Choice Requires=\"a\"><p:c/></mc:Choice></mc:AlternateContent></p:extra></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, Table(), node, scope);

        CollectionAssert.AreEqual(new[] { "a=" + A, "v=" + V }, Declarations(node.Preserved.Single()));
    }

    [TestMethod]
    public void RelationshipReferences_AreRecordedWhereTheirValuesStand()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(Nested, Table(), node, scope);

        PreservedPayload extra = node.Preserved.Single();
        string text = extra.Text!;
        int id = text.IndexOf("r:id=\"", StringComparison.Ordinal) + "r:id=\"".Length;
        int embed = text.IndexOf("r:embed=\"", StringComparison.Ordinal) + "r:embed=\"".Length;
        CollectionAssert.AreEqual(
            new[] { new PreservedRelationshipReference("r:id", id, 4), new PreservedRelationshipReference("r:embed", embed, 4) },
            extra.RelationshipReferences.ToArray());
        Assert.AreEqual("rId3", extra.GetRelationshipId(extra.RelationshipReferences[0]));
        Assert.AreEqual("rId9", extra.GetRelationshipId(extra.RelationshipReferences[1]));
    }

    [TestMethod]
    public void RelationshipReferences_OnSeveralLines_AreFoundOnTheirLine()
    {
        // Text inside the element keeps its line feeds, so a reference can stand on a later line of the payload.
        string xml = Root + "<p:cSld/><p:extra>\n<p:a>line\nnext</p:a>\n<p:b r:link=\"rId12\"/>\r\n<p:c r:pict='rId5'/></p:extra></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, Table(), node, scope);

        PreservedPayload extra = node.Preserved.Single();
        AssertItems(extra.RelationshipReferences.Select(extra.GetRelationshipId).ToArray(), "rId12", "rId5");
        AssertItems(extra.RelationshipReferences.Select(static r => r.AttributeName).ToArray(), "r:link", "r:pict");
    }

    // ---- attributes -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void UnknownAttributes_OfAKnownElement_SitAtTheAttributesAnchor_InDocumentOrder()
    {
        string xml =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\">"
            + "<p:cSld name=\"A\" xmlns:u=\"" + U + "\" u:foo=\"1\" r:id=\"rId2\" bar=\"x\" xml:space=\"preserve\"/>"
            + "</p:sld>";
        var cSld = new TestNode("cSld");
        PreservedXmlRecorder? recorder = null;
        int recorded = -1;
        PptxElementHandlerTable table = Table(cSld: (context, reader, owner) =>
        {
            using PreservedXmlRecorder.FrameScope frame = recorder!.Enter(cSld);
            recorded = recorder.RecordUnknownAttributes(static (ns, local) => ns.Length == 0 && local == "name");
        });
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, table, node, scope, created: r => recorder = r);

        Assert.AreEqual(4, recorded);
        Assert.IsEmpty(node.Preserved);
        AssertItems(
            Describe(cSld.Preserved),
            "Attribute u:foo Attributes", "Attribute r:id Attributes", "Attribute bar Attributes", "Attribute xml:space Attributes");

        PreservedPayload foo = cSld.Preserved[0];
        Assert.AreEqual("1", foo.Text);
        Assert.AreEqual(U, foo.NamespaceUri);
        CollectionAssert.AreEqual(new[] { "u=" + U }, Declarations(foo));
        Assert.IsNull(foo.Mce);
        Assert.IsEmpty(foo.RelationshipReferences);

        PreservedPayload id = cSld.Preserved[1];
        CollectionAssert.AreEqual(new[] { new PreservedRelationshipReference("r:id", 0, 4) }, id.RelationshipReferences.ToArray());

        PreservedPayload bar = cSld.Preserved[2];
        Assert.IsNull(bar.NamespaceUri);
        Assert.IsNull(bar.Prefix);
        Assert.IsEmpty(bar.Namespaces);

        // The xml prefix is never declared.
        Assert.IsEmpty(cSld.Preserved[3].Namespaces);
    }

    [TestMethod]
    public void RecordAttribute_KeepsTheAttributeTheReaderIsOn_AndRefusesNamespaceDeclarations()
    {
        string xml = Root + "<p:cSld xmlns:u=\"" + U + "\" u:foo=\"1\"/></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, xml);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        MoveTo(reader, "cSld");

        Assert.IsTrue(reader.MoveToAttribute("xmlns:u"));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => recorder.RecordAttribute());
        Assert.IsTrue(reader.MoveToAttribute("foo", U));
        PreservedPayload payload = recorder.RecordAttribute();

        Assert.AreEqual("Attribute u:foo Attributes", Describe(payload));
        CollectionAssert.AreEqual(s_rootIgnorable, payload.Mce!.Ignorable.ToArray());
        CollectionAssert.AreEqual(new[] { "u=" + U, "v=" + V }, Declarations(payload));
    }

    [TestMethod]
    public void IgnoredAttributes_GoToTheNodeOfTheirElement()
    {
        // v:a sits on cSld, whose handler enters a frame for its node; v:b on timing, whose handler does not; v:c on an unknown child.
        string xml = Root + "<p:cSld v:a=\"1\"/><p:timing v:b=\"2\"/><p:extra v:c=\"3\"/></p:sld>";
        var cSld = new TestNode("cSld");
        PreservedXmlRecorder? recorder = null;
        PptxElementHandlerTable table = Table(cSld: (context, reader, owner) =>
        {
            using PreservedXmlRecorder.FrameScope frame = recorder!.Enter(cSld);
        });
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, table, node, scope, created: r => recorder = r);

        AssertItems(Describe(cSld.Preserved), "Attribute v:a Attributes");
        AssertItems(Describe(node.Preserved), "Attribute v:b Attributes", "Element p:extra BeforeChild(2)");
        Assert.Contains("v:c=\"3\"", node.Preserved[1].Text!);
    }

    [TestMethod]
    public void IgnoredAttributesOfTheRoot_GoToTheTargetOfTheRecorder()
    {
        string xml = Root.Replace("mc:Ignorable=\"v\"", "mc:Ignorable=\"v\" v:root=\"1\"", StringComparison.Ordinal) + "<p:cSld/></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        _ = Dispatch(xml, Table(), node, scope);

        Assert.AreEqual("Attribute v:root Attributes", Describe(node.Preserved.Single()));
    }

    // ---- the other anchors --------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RecordElement_KeepsAnElementAtTheAnchorTheMapperChooses()
    {
        string xml = Root + "<p:a><p:x/><p:y/><p:z/></p:a></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, xml);
        var recorder = new PreservedXmlRecorder(reader, node, scope);

        MoveTo(reader, "x");
        PreservedPayload after = recorder.RecordElement(PreservedAnchor.AfterChild(2));
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("y", reader.LocalName);
        _ = Assert.ThrowsExactly<ArgumentException>(() => recorder.RecordElement(PreservedAnchor.Attributes));
        _ = Assert.ThrowsExactly<ArgumentException>(() => recorder.RecordElement(PreservedAnchor.ExtensionList));
        PreservedPayload partLevel = recorder.RecordElement(PreservedAnchor.PartLevel);
        Assert.IsTrue(reader.Read());
        PreservedPayload before = recorder.RecordElement(PreservedAnchor.BeforeChild(5));

        AssertItems(
            Describe(node.Preserved),
            "Element p:x AfterChild(2)", "Element p:y PartLevel", "Element p:z BeforeChild(5)");
        Assert.AreSame(after, node.Preserved[0]);
        Assert.AreSame(partLevel, node.Preserved[1]);
        Assert.AreSame(before, node.Preserved[2]);
    }

    [TestMethod]
    public void RecordExtension_KeepsTheExtensionWithItsUriAsWritten_InFileOrder()
    {
        string xml = Root + "<p:extLst><p:ext uri=\"{abc-1}\"><u:data xmlns:u=\"" + U + "\"/></p:ext><p:ext uri=\"urn:two\"/></p:extLst></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, xml);
        var recorder = new PreservedXmlRecorder(reader, node, scope);

        MoveTo(reader, "ext");
        _ = recorder.RecordExtension();
        MoveTo(reader, "ext");
        _ = recorder.RecordExtension();

        AssertItems(Describe(node.Preserved), "Extension p:ext ExtensionList", "Extension p:ext ExtensionList");
        Assert.AreEqual("{abc-1}", node.Preserved[0].ExtensionUri);
        Assert.AreEqual("urn:two", node.Preserved[1].ExtensionUri);
        AssertSameNodes("<p:ext xmlns:p=\"" + P + "\" uri=\"{abc-1}\"><u:data xmlns:u=\"" + U + "\"/></p:ext>", node.Preserved[0].Text!);
    }

    // ---- frames -------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Frame_WithAChildIndexMap_PlacesUnknownChildrenAndIgnoredContentThroughIt()
    {
        var node = new TestNode("slide");
        var mapped = new TestNode("mapped");
        using OperationScope scope = NewScope();

        _ = Dispatch(Siblings, Table(), node, scope, created: r => _ = r.Enter(mapped, static index => index * 10));

        Assert.IsEmpty(node.Preserved);
        AssertItems(
            Describe(mapped.Preserved),
            "Element p:before1 BeforeChild(0)",
            "Element p:clrMapOvr BeforeChild(20)",
            "Element v:ignored BeforeChild(30)",
            "Element p:trailing BeforeChild(40)");
    }

    [TestMethod]
    public void Frame_WhenItEnds_MakesThePreviousTargetCurrentAgain()
    {
        var node = new TestNode("slide");
        var inner = new TestNode("inner");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, Root + "<p:cSld/></p:sld>");
        var recorder = new PreservedXmlRecorder(reader, node, scope);

        PreservedXmlRecorder.FrameScope frame = recorder.Enter(inner);
        Assert.AreSame(inner, recorder.Target);
        using (recorder.Enter(new TestNode("deeper")))
        {
            frame.Dispose();
        }

        Assert.AreSame(node, recorder.Target);
        frame.Dispose();
        Assert.AreSame(node, recorder.Target);
    }

    // ---- limits, report and life cycle ---------------------------------------------------------------------------------------------------

    [TestMethod]
    public void MaxPreservedBytesPerPart_CountsUnknownChildrenAndIgnoredContentTogether()
    {
        // before1 alone fits (about 90 bytes, most of them the declaration of p); with clrMapOvr the part is over the limit.
        ResourceLimits limits = ResourceLimits.Server with { MaxPreservedBytesPerPart = 120 };
        var node = new TestNode("slide");
        using OperationScope scope = NewScope(limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => Dispatch(Siblings, Table(), node, scope));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
        Assert.AreEqual(120L, exception.ConfiguredValue);
        AssertItems(Describe(node.Preserved), "Element p:before1 BeforeChild(0)");
    }

    [TestMethod]
    public void LoadReport_CountsWhatIsPreserved_ByKind()
    {
        string xml = Root.Replace("mc:Ignorable=\"v\"", "mc:Ignorable=\"v\" v:root=\"1\"", StringComparison.Ordinal)
            + "<p:cSld/><p:extra/><v:gone/><mc:AlternateContent><mc:Choice Requires=\"v\"><p:x/></mc:Choice><mc:Fallback><p:timing/></mc:Fallback></mc:AlternateContent></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var report = new LoadReportBuilder(new RepairLog(scope.Diagnostics));

        _ = Dispatch(xml, Table(), node, scope, report: report);

        LoadReport built = report.Build();
        Assert.AreEqual(2, built.GetPreservedCount(PreservedContentKind.Element));
        Assert.AreEqual(1, built.GetPreservedCount(PreservedContentKind.Attribute));
        Assert.AreEqual(1, built.GetPreservedCount(PreservedContentKind.AlternateContent));
        Assert.AreEqual(0, built.GetPreservedCount(PreservedContentKind.Extension));
    }

    [TestMethod]
    public void Complete_DetachesTheRecorder_AndRefusesFurtherRecording()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, Root + "<p:cSld/><v:late/></p:sld>");
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        MoveTo(reader, "cSld");

        recorder.Complete();
        recorder.Complete();
        while (reader.Read())
        {
        }

        Assert.IsEmpty(node.Preserved);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => recorder.Enter(node));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => recorder.RecordExtension());
    }

    [TestMethod]
    public void OnUnhandledChild_WithAnotherReader_Throws()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = Open(context, Root + "<p:cSld/></p:sld>");
        using PptxPartReader other = Open(context, Root + "<p:cSld/></p:sld>");
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        MoveTo(other, "cSld");
        var child = new PptxUnhandledChild(PartKind.Slide, P, "sld", P, "cSld", 0, 0);

        _ = Assert.ThrowsExactly<ArgumentException>(() => recorder.OnUnhandledChild(in child, other));
    }
}
