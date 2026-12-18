// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf.Xml;

/// <summary>
/// Tests of <see cref="OdfPreservationCapture"/> (T23.02.02, FR-ODP-033, FR-ODP-034): foreign and unmapped elements and attributes become
/// <c>Odf</c> payloads of the model node with the anchor the reader gives and the declarations they need from outside, PS2305 is reported once per
/// name, and extension attributes are honoured or preserved as <c>ReadExtensions</c> says. The namespace URIs, the expected texts and the codes are
/// written by hand from the standard and the registry. The ODF writer (T23.16.01) does not exist yet, so the byte-identical re-emission is shown on
/// the payload itself: the text of a payload is what a writer emits as it is, and it is the same bytes as the canonical source and as the text of
/// a capture of that text again.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-033")]
[Requirement("FR-ODP-034")]
public sealed class OdfPreservationCaptureTests
{
    private const string PartName = "content.xml";
    private const string Office = "urn:oasis:names:tc:opendocument:xmlns:office:1.0";
    private const string Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string Vendor = "urn:vendor:x";
    private const string Xsd = "http://www.w3.org/2001/XMLSchema";
    private const string Loext = "urn:org:documentfoundation:names:experimental:office:xmlns:loext:1.0";
    private const string OfficeOoo = "http://openoffice.org/2009/office";
    private const string DrawOoo = "http://openoffice.org/2010/draw";
    private const string TableOoo = "http://openoffice.org/2009/table";

    private const string RootStart =
        "<office:document-content xmlns:office=\"" + Office + "\" xmlns:draw=\"" + Draw + "\" xmlns:x=\"" + Vendor + "\" xmlns:xsd=\"" + Xsd + "\"";

    private sealed class Run : IDisposable
    {
        public Run(bool readExtensions = true, ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Capture = new OdfPreservationCapture(Scope, readExtensions, PartName);
            Node = new TestNode("page");
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public OdfPreservationCapture Capture { get; }

        public TestNode Node { get; }

        public string[] Codes => [.. Sink.Diagnostics.Select(static d => d.Code.Value)];

        // A reader on the first element called localName; the root is declared with the standard prefixes plus x and xsd.
        public XmlReader Open(string body, string localName, string rootAttributes = "")
        {
            string xml = RootStart + rootAttributes + ">" + body + "</office:document-content>";
            XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), Scope, PartName);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
                {
                    return reader;
                }
            }

            throw new InvalidOperationException("No element " + localName);
        }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static string[] Declarations(PreservedPayload payload)
    {
        return [.. payload.Namespaces.Select(static n => n.Prefix + "=" + n.NamespaceUri)];
    }

    // ---- Foreign elements at child positions ----

    [TestMethod]
    public void ForeignElement_BecomesAnOdfPayloadAtTheAnchor_WithItsOwnDeclarations()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame/><x:note x:level=\"2\">a &amp; b<x:b /></x:note><draw:page/>", "note");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(1));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual(PreservedFormat.Odf, payload.Format);
        Assert.AreEqual(PreservedKind.Element, payload.Kind);
        Assert.AreEqual(PreservedAnchor.BeforeChild(1), payload.Anchor);
        Assert.AreEqual(Vendor, payload.NamespaceUri);
        Assert.AreEqual("note", payload.LocalName);
        Assert.AreEqual("x", payload.Prefix);
        Assert.AreEqual("<x:note x:level=\"2\" xmlns:x=\"urn:vendor:x\">a &amp; b<x:b /></x:note>", payload.Text);
        Assert.IsEmpty(payload.Namespaces);
        Assert.AreEqual(Encoding.UTF8.GetByteCount(payload.Text!), payload.ByteSize);
        Assert.AreEqual(payload.ByteSize, run.Capture.PreservedBytes);
        AssertItems(run.Codes, "PS2305");
    }

    [TestMethod]
    public void CaptureElement_LeavesTheReaderOnTheNodeAfterTheElement()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:note><x:b>t</x:b></x:note><draw:page/>", "note");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.AfterChild(0));

        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("page", reader.LocalName);
        Assert.AreEqual(Draw, reader.NamespaceURI);
    }

    [TestMethod]
    public void CaptureElement_AtTheLastChildOfTheParent_LeavesTheReaderOnTheParentsEndTag()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame><x:note/></draw:frame>", "note");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("frame", reader.LocalName);
    }

    [TestMethod]
    public void TheAnchorsOfTheChildPositions_AreKept()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:a/><x:b/><x:c/>", "a");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.AfterChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.PartLevel);

        AssertItems(run.Node.Preserved.Select(static p => p.Anchor.ToString()).ToArray(), "BeforeChild(0)", "AfterChild(0)", "PartLevel");
        AssertItems(run.Node.Preserved.Select(static p => p.LocalName).ToArray(), "a", "b", "c");
        AssertItems(run.Codes, "PS2305", "PS2305", "PS2305");
    }

    [TestMethod]
    public void AnElementInAKnownNamespaceThatTheMappingDoesNotConsume_IsPreservedToo()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:glue-point draw:id=\"1\" />", "glue-point");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual(Draw, payload.NamespaceUri);
        Assert.AreEqual("glue-point", payload.LocalName);
        Assert.AreEqual("<draw:glue-point draw:id=\"1\" xmlns:draw=\"" + Draw + "\" />", payload.Text);
    }

    [TestMethod]
    public void AnElementWithoutANamespace_IsForeignAndPreserved()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<plain a=\"1\"/>", "plain");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.IsNull(payload.NamespaceUri);
        Assert.IsNull(payload.Prefix);
        Assert.AreEqual("<plain a=\"1\" />", payload.Text);
    }

    [TestMethod]
    public void ForeignChildrenInsideAForeignElement_StayInItsText_AndMakeNoPayloadOfTheirOwn()
    {
        using var run = new Run();
        using XmlReader reader = run.Open(
            "<x:outer xmlns:y=\"urn:vendor:y\"><y:inner y:k=\"v\"><draw:frame/></y:inner><x:outer>deep</x:outer></x:outer>",
            "outer");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual(
            "<x:outer xmlns:y=\"urn:vendor:y\" xmlns:x=\"urn:vendor:x\"><y:inner y:k=\"v\"><draw:frame xmlns:draw=\"" + Draw + "\" /></y:inner><x:outer>deep</x:outer></x:outer>",
            payload.Text);
        AssertItems(run.Codes, "PS2305");
    }

    // ---- PS2305, once per name ----

    [TestMethod]
    public void TheSameNameTwice_IsReportedOnce_AndOtherNamesAreReportedAgain()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:a/><x:a/><x:b/><x:a/>", "a");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        Assert.HasCount(4, run.Node.Preserved);
        AssertItems(run.Codes, "PS2305", "PS2305");
    }

    [TestMethod]
    public void TheNameIsTheNamespaceAndTheLocalName_NotThePrefix()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:a/><z:a xmlns:z=\"urn:vendor:x\"/><w:a xmlns:w=\"urn:vendor:w\"/>", "a");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        // x:a and z:a are the same name; w:a is another.
        AssertItems(run.Codes, "PS2305", "PS2305");
    }

    [TestMethod]
    public void AnAttributeAndAnElementOfTheSameName_AreReportedSeparately()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame x:name=\"n\"><x:name/></draw:frame>", "frame");
        run.Capture.CaptureAttributes(reader, run.Node);
        _ = reader.Read();

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        AssertItems(run.Codes, "PS2305", "PS2305");
    }

    [TestMethod]
    public void TheDiagnostic_IsAnInfoWithThePartAndPosition()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:a/>", "a");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        Diagnostic diagnostic = run.Sink.Diagnostics.Single();
        Assert.AreEqual("PS2305", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
        Assert.AreEqual(1, diagnostic.Location?.Line);
        Assert.IsGreaterThan(0, diagnostic.Location?.Column ?? 0);
    }

    // ---- Attributes ----

    [TestMethod]
    public void ForeignAttributes_AreCapturedAtTheAttributesAnchor_InDocumentOrder_WithTheirPrefix()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame draw:name=\"a\" x:flag=\"on\" plain=\"p\" draw:style-name=\"s\"/>", "frame");

        int added = run.Capture.CaptureAttributes(reader, run.Node, static r => r.LocalName is "name" or "style-name");

        Assert.AreEqual(2, added);
        Assert.HasCount(2, run.Node.Preserved);
        PreservedPayload flag = run.Node.Preserved[0];
        Assert.AreEqual(PreservedKind.Attribute, flag.Kind);
        Assert.AreEqual(PreservedFormat.Odf, flag.Format);
        Assert.AreEqual(PreservedAnchor.Attributes, flag.Anchor);
        Assert.AreEqual(Vendor, flag.NamespaceUri);
        Assert.AreEqual("flag", flag.LocalName);
        Assert.AreEqual("x", flag.Prefix);
        Assert.AreEqual("on", flag.Text);
        AssertItems(Declarations(flag), "x=urn:vendor:x");
        PreservedPayload plain = run.Node.Preserved[1];
        Assert.IsNull(plain.NamespaceUri);
        Assert.IsNull(plain.Prefix);
        Assert.AreEqual("plain", plain.LocalName);
        Assert.AreEqual("p", plain.Text);
        Assert.IsEmpty(plain.Namespaces);
        AssertItems(run.Codes, "PS2305", "PS2305");
    }

    [TestMethod]
    public void CaptureAttributes_LeavesTheReaderOnTheElement()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame x:a=\"1\" x:b=\"2\"/>", "frame");

        _ = run.Capture.CaptureAttributes(reader, run.Node);

        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("frame", reader.LocalName);
    }

    [TestMethod]
    public void AnUnmappedAttributeOfTheStandard_IsPreserved_AndWithoutAMapperEveryAttributeIs()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame draw:name=\"a\" draw:z-index=\"3\" xml:lang=\"de\"/>", "frame");

        int unmapped = run.Capture.CaptureAttributes(reader, run.Node, static r => r.LocalName == "name");

        Assert.AreEqual(2, unmapped);
        AssertItems(run.Node.Preserved.Select(static p => p.LocalName).ToArray(), "z-index", "lang");
        Assert.AreEqual(Draw, run.Node.Preserved[0].NamespaceUri);
        Assert.AreEqual("http://www.w3.org/XML/1998/namespace", run.Node.Preserved[1].NamespaceUri);
        Assert.IsEmpty(run.Node.Preserved[1].Namespaces, "The xml prefix is bound by XML itself.");

        using var all = new Run();
        using XmlReader again = all.Open("<draw:frame draw:name=\"a\" draw:z-index=\"3\"/>", "frame");
        Assert.AreEqual(2, all.Capture.CaptureAttributes(again, all.Node));
    }

    [TestMethod]
    public void NamespaceDeclarations_AreNeverPayloads()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame xmlns:q=\"urn:vendor:q\" xmlns=\"urn:vendor:d\" draw:name=\"a\"/>", "frame");

        int added = run.Capture.CaptureAttributes(reader, run.Node);

        Assert.AreEqual(1, added);
        Assert.AreEqual("name", run.Node.Preserved.Single().LocalName);
    }

    [TestMethod]
    public void AnElementWithoutAttributes_AddsNothing()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame/>", "frame");

        Assert.AreEqual(0, run.Capture.CaptureAttributes(reader, run.Node));
        Assert.AreEqual(0, run.Node.Preserved.Count);
        Assert.IsEmpty(run.Codes);
    }

    [TestMethod]
    public void CaptureAttribute_PreservesTheAttributeTheReaderIsOn_AndLeavesTheReaderThere()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame x:flag=\"on\"/>", "frame");
        Assert.IsTrue(reader.MoveToAttribute("flag", Vendor));

        run.Capture.CaptureAttribute(reader, run.Node);

        Assert.AreEqual(XmlNodeType.Attribute, reader.NodeType);
        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual("on", payload.Text);
        Assert.AreEqual(PreservedAnchor.Attributes, payload.Anchor);
    }

    [TestMethod]
    public void AnEmptyAttributeValue_IsPreserved()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame x:flag=\"\"/>", "frame");

        _ = run.Capture.CaptureAttributes(reader, run.Node);

        Assert.AreEqual(string.Empty, run.Node.Preserved.Single().Text);
    }

    // ---- ReadExtensions (FR-ODP-034) ----

    [TestMethod]
    [DataRow(Loext, "loext")]
    [DataRow(OfficeOoo, "officeooo")]
    [DataRow(DrawOoo, "drawooo")]
    [DataRow(TableOoo, "tableooo")]
    public void AnExtensionAttributeTheMappingKnows_IsHonouredWithReadExtensions_AndPreservedWithout(string uri, string prefix)
    {
        string frame = "<draw:frame " + prefix + ":opacity=\"0.5\" draw:name=\"a\" xmlns:" + prefix + "=\"" + uri + "\"/>";

        using (var honoured = new Run(readExtensions: true))
        {
            using XmlReader reader = honoured.Open(frame, "frame");
            Assert.IsTrue(honoured.Capture.IsHonoured(uri));
            Assert.AreEqual(0, honoured.Capture.CaptureAttributes(reader, honoured.Node, static r => r.LocalName is "opacity" or "name"));
            Assert.AreEqual(0, honoured.Node.Preserved.Count);
            Assert.IsEmpty(honoured.Codes);
        }

        using (var preserved = new Run(readExtensions: false))
        {
            using XmlReader reader = preserved.Open(frame, "frame");
            Assert.IsFalse(preserved.Capture.IsHonoured(uri));
            Assert.AreEqual(1, preserved.Capture.CaptureAttributes(reader, preserved.Node, static r => r.LocalName is "opacity" or "name"));
            PreservedPayload payload = preserved.Node.Preserved.Single();
            Assert.AreEqual(uri, payload.NamespaceUri);
            Assert.AreEqual("opacity", payload.LocalName);
            Assert.AreEqual(prefix, payload.Prefix);
            Assert.AreEqual("0.5", payload.Text);
            AssertItems(Declarations(payload), prefix + "=" + uri);
            AssertItems(preserved.Codes, "PS2305");
        }
    }

    [TestMethod]
    public void AnExtensionAttributeTheMappingDoesNotKnow_IsPreservedWhateverReadExtensionsSays()
    {
        foreach (bool readExtensions in (ReadOnlySpan<bool>)[true, false])
        {
            using var run = new Run(readExtensions);
            using XmlReader reader = run.Open("<draw:frame loext:unknown=\"1\" xmlns:loext=\"" + Loext + "\"/>", "frame");

            Assert.AreEqual(1, run.Capture.CaptureAttributes(reader, run.Node, static _ => false));
            Assert.AreEqual("unknown", run.Node.Preserved.Single().LocalName);
        }
    }

    [TestMethod]
    public void ReadExtensions_DoesNotChangeTheOtherNamespaces()
    {
        using var off = new Run(readExtensions: false);

        Assert.IsTrue(off.Capture.IsHonoured(Draw));
        Assert.IsTrue(off.Capture.IsHonoured("http://www.w3.org/XML/1998/namespace"));
        Assert.IsTrue(off.Capture.IsHonoured("urn:org:documentfoundation:names:experimental:calc:xmlns:calcext:1.0"), "calcext is not one of the four namespaces of FR-ODP-034.");
        Assert.IsFalse(off.Capture.IsHonoured(Vendor));
        Assert.IsFalse(off.Capture.IsHonoured(null));
        Assert.IsFalse(off.Capture.IsHonoured(string.Empty));
    }

    [TestMethod]
    public void TheCaptureTakesReadExtensionsFromTheLoadOptions()
    {
        using var run = new Run();
        var on = new OdfPreservationCapture(run.Scope, new OdpLoadOptions(), PartName);
        var off = new OdfPreservationCapture(run.Scope, new OdpLoadOptions { ReadExtensions = false }, PartName);

        Assert.IsTrue(on.ReadExtensions);
        Assert.IsFalse(off.ReadExtensions);
        Assert.IsTrue(on.IsHonoured(Loext));
        Assert.IsFalse(off.IsHonoured(Loext));
    }

    [TestMethod]
    public void TheClassifiers_AgreeWithTheNamespaceTable()
    {
        Assert.IsTrue(OdfPreservationCapture.IsForeign(Vendor));
        Assert.IsTrue(OdfPreservationCapture.IsForeign(null));
        Assert.IsTrue(OdfPreservationCapture.IsForeign(string.Empty));
        Assert.IsFalse(OdfPreservationCapture.IsForeign(Draw));
        Assert.IsFalse(OdfPreservationCapture.IsForeign(Loext));

        Assert.IsTrue(OdfPreservationCapture.IsExtension(OdfNamespace.Loext));
        Assert.IsTrue(OdfPreservationCapture.IsExtension(OdfNamespace.Officeooo));
        Assert.IsTrue(OdfPreservationCapture.IsExtension(OdfNamespace.Drawooo));
        Assert.IsTrue(OdfPreservationCapture.IsExtension(OdfNamespace.Tableooo));
        Assert.IsFalse(OdfPreservationCapture.IsExtension(OdfNamespace.Draw));
        Assert.IsFalse(OdfPreservationCapture.IsExtension(OdfNamespace.Calcext));
        Assert.IsFalse(OdfPreservationCapture.IsExtension(OdfNamespace.Unknown));
    }

    // ---- Namespace declarations ----

    [TestMethod]
    public void APrefixThatAnAttributeValueUsesAndTheTextDoesNotDeclare_IsListedWithItsOuterBinding()
    {
        using var run = new Run();
        using XmlReader reader = run.Open(
            "<x:bind type=\"xsd:integer\" ref=\"x:total\" formula=\"of:=1+2\" other=\"plain: text\" url=\"http://example.org/a\"/>",
            "bind",
            " xmlns:of=\"urn:oasis:names:tc:opendocument:xmlns:of:1.2\"");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual(
            "<x:bind type=\"xsd:integer\" ref=\"x:total\" formula=\"of:=1+2\" other=\"plain: text\" url=\"http://example.org/a\" xmlns:x=\"urn:vendor:x\" />",
            payload.Text);

        // x is declared by the text itself; xsd and of come from outside; plain and http are not prefixes of the document.
        AssertItems(Declarations(payload), "xsd=http://www.w3.org/2001/XMLSchema", "of=urn:oasis:names:tc:opendocument:xmlns:of:1.2");
    }

    [TestMethod]
    public void APrefixTheCopyDeclaresInsideItself_IsNotListed_AndOneItDeclaresOnlyInASiblingIs()
    {
        using var run = new Run();
        using XmlReader reader = run.Open(
            "<x:a xmlns:xsd=\"urn:inner:xsd\" t=\"xsd:int\"><x:b xmlns:q=\"urn:q\"/><x:c t=\"q:v\"/></x:a>",
            "a");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        // The root of the document declares no q; the sibling's declaration is out of scope, so nothing outside binds it either.
        Assert.IsEmpty(run.Node.Preserved.Single().Namespaces);
    }

    [TestMethod]
    public void AnAttributePayload_ListsItsOwnPrefixAndThePrefixesOfItsValue()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame x:type=\"xsd:string\"/>", "frame");

        _ = run.Capture.CaptureAttributes(reader, run.Node);

        AssertItems(Declarations(run.Node.Preserved.Single()), "x=urn:vendor:x", "xsd=http://www.w3.org/2001/XMLSchema");
    }

    // ---- Byte-identical re-emission through the payload ----

    [TestMethod]
    [DataRow("<x:note xmlns:x=\"urn:vendor:x\" x:level=\"2\">a &amp; b<x:b /></x:note>")]
    [DataRow("<x:note xmlns:x=\"urn:vendor:x\"></x:note>")]
    [DataRow("<x:note xmlns:x=\"urn:vendor:x\" xmlns:y=\"urn:vendor:y\"><y:k y:a=\"1\" /> <y:k>t &lt; u &gt; v</y:k></x:note>")]
    [DataRow("<x:note xmlns:x=\"urn:vendor:x\" a=\"1&#xA;2\"><![CDATA[<raw>]]><!--c--><?pi d?>caf\u00e9 \U0001F600</x:note>")]
    [DataRow("<note xmlns=\"urn:vendor:d\"><child /></note>")]
    public void TheTextOfAPayload_IsTheCanonicalSource_AndACaptureOfThatTextGivesTheSameBytes(string canonical)
    {
        using var run = new Run();
        const string Name = "note";
        using XmlReader reader = run.Open("<draw:frame/>" + canonical + "<draw:page/>", Name);

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.AfterChild(0));

        PreservedPayload payload = run.Node.Preserved.Single();
        Assert.AreEqual(canonical, payload.Text);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(canonical), Encoding.UTF8.GetBytes(payload.Text!));

        // What a writer emits is the text, with the declarations of Namespaces where the place does not have them; capturing it again is the same.
        using var again = new Run();
        using XmlReader second = again.Open(payload.Text!, Name);
        again.Capture.CaptureElement(second, again.Node, PreservedAnchor.AfterChild(0));
        Assert.AreEqual(payload.Text, again.Node.Preserved.Single().Text);
        CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(payload.Text!), Encoding.UTF8.GetBytes(again.Node.Preserved.Single().Text!));
    }

    [TestMethod]
    public void ASourceThatIsNotCanonical_IsWrittenInTheCanonicalFormOnce_AndStaysThere()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:note  b='2'   a=\"1\" ><x:e/></x:note>", "note");

        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));

        string text = run.Node.Preserved.Single().Text!;
        Assert.AreEqual("<x:note b=\"2\" a=\"1\" xmlns:x=\"urn:vendor:x\"><x:e /></x:note>", text);
        using var again = new Run();
        using XmlReader second = again.Open(text, "note");
        again.Capture.CaptureElement(second, again.Node, PreservedAnchor.BeforeChild(0));
        Assert.AreEqual(text, again.Node.Preserved.Single().Text);
    }

    // ---- Limits and failures ----

    [TestMethod]
    public void MaxPreservedBytesPerPart_FailsThePayloadThatExceedsIt_AndAddsNothingOfIt()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxPreservedBytesPerPart = 16 };
        using var run = new Run(limits: limits);
        using XmlReader reader = run.Open("<x:a x:v=\"1\"/><x:big>" + new string('z', 4000) + "</x:big>", "a");
        _ = run.Capture.CaptureAttributes(reader, run.Node);
        Assert.AreEqual(1L, run.Capture.PreservedBytes);
        _ = reader.Read();

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0)));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
        Assert.AreEqual(16L, exception.ConfiguredValue);
        Assert.IsGreaterThan(16L, exception.ObservedValue);
        Assert.AreEqual(1L, run.Capture.PreservedBytes);
        Assert.AreEqual(1, run.Node.Preserved.Count);
        Assert.Contains("PS0511", run.Codes);
    }

    [TestMethod]
    public void MaxPreservedBytesPerPart_CountsEveryPayloadOfThePart()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxPreservedBytesPerPart = 40 };
        using var run = new Run(limits: limits);
        using XmlReader reader = run.Open("<x:a/><x:b/><x:c/>", "a");

        // Each element is 30 bytes ('<x:a xmlns:x="urn:vendor:x" />'): the second does not fit behind the first.
        run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0));
        long first = run.Capture.PreservedBytes;
        Assert.AreEqual(Encoding.UTF8.GetByteCount("<x:a xmlns:x=\"urn:vendor:x\" />"), first);

        _ = Assert.ThrowsExactly<ResourceLimitExceededException>(
            () => run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0)));
        Assert.AreEqual(1, run.Node.Preserved.Count);
    }

    [TestMethod]
    public void TheArguments_AreChecked()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<x:a x:k=\"1\"/>", "a");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfPreservationCapture(null!, true));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new OdfPreservationCapture(run.Scope, null!, PartName));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Capture.CaptureElement(null!, run.Node, PreservedAnchor.BeforeChild(0)));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Capture.CaptureElement(reader, null!, PreservedAnchor.BeforeChild(0)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.Attributes));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.ExtensionList));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Capture.CaptureAttributes(null!, run.Node));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Capture.CaptureAttributes(reader, null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Capture.CaptureAttribute(null!, run.Node));

        // On an attribute: not an element.
        Assert.IsTrue(reader.MoveToFirstAttribute());
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Capture.CaptureElement(reader, run.Node, PreservedAnchor.BeforeChild(0)));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Capture.CaptureAttributes(reader, run.Node));

        Assert.AreEqual(0, run.Node.Preserved.Count);

        // On a namespace declaration: not an attribute to preserve.
        using var declaring = new Run();
        using XmlReader declaration = declaring.Open("<draw:frame xmlns:q=\"urn:q\"/>", "frame");
        Assert.IsTrue(declaration.MoveToAttribute("xmlns:q"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => declaring.Capture.CaptureAttribute(declaration, declaring.Node));
    }

    [TestMethod]
    public void WhenTheMappingTakesEveryAttribute_NothingIsAdded()
    {
        using var run = new Run();
        using XmlReader reader = run.Open("<draw:frame draw:name=\"a\"/>", "frame");

        Assert.AreEqual(0, run.Capture.CaptureAttributes(reader, run.Node, static _ => true));
        Assert.IsFalse(run.Node.HasPreserved);
        Assert.AreEqual(0L, run.Capture.PreservedBytes);
    }
}
