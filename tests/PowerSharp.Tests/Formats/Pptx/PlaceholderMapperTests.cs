// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Mapping;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of the mapping of <c>p:nvPr/p:ph</c> (T07.02.06, SR-DOM-030 to SR-DOM-033): the 16 type tokens and the tokens that are not in the schema (the <c>cameo</c> extension of
/// [MS-PPTX] 2.22) read and write back unchanged, the defaults are left out on write, an absent <c>idx</c> is not 0, a faulty value reads as its default with the diagnostic of its
/// kind, and the attributes, children and extensions that nothing reads are preserved in their order. The documents and the expected texts are written by hand from the
/// definition of <c>CT_Placeholder</c> in ECMA-376 part 1 section 19.3.1.36; the short form of an empty element, <c>&lt;p:ph /&gt;</c>, is the one the framework writer
/// gives (spec 21 section 6.8).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-DOM-030")]
[Requirement("SR-DOM-031")]
[Requirement("SR-DOM-032")]
[Requirement("SR-DOM-033")]
[Requirement("FR-DOM-111")]
public sealed class PlaceholderMapperTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string X = "urn:test:x";

    private const string ExtUri = "{AAAAAAAA-0000-0000-0000-0000000000A1}";
    private const string OtherUri = "{AAAAAAAA-0000-0000-0000-0000000000B2}";

    // The 16 tokens of ST_PlaceholderType, with the member each one maps to (SR-DOM-031), written out here and not taken from the mapper.
    private static readonly (string Token, PlaceholderType Type)[] s_schemaTokens =
    [
        ("title", PlaceholderType.Title),
        ("body", PlaceholderType.Body),
        ("ctrTitle", PlaceholderType.CenteredTitle),
        ("subTitle", PlaceholderType.Subtitle),
        ("dt", PlaceholderType.DateTime),
        ("sldNum", PlaceholderType.SlideNumber),
        ("ftr", PlaceholderType.Footer),
        ("hdr", PlaceholderType.Header),
        ("obj", PlaceholderType.Object),
        ("chart", PlaceholderType.Chart),
        ("tbl", PlaceholderType.Table),
        ("clipArt", PlaceholderType.ClipArt),
        ("dgm", PlaceholderType.Diagram),
        ("media", PlaceholderType.Media),
        ("sldImg", PlaceholderType.SlideImage),
        ("pic", PlaceholderType.Picture),
    ];

    private static readonly string[] s_unknownAttributeNames = ["note", "extra"];
    private static readonly string[] s_extensionUris = [OtherUri, ExtUri];

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    // One part <p:sld><p:nvPr>PH<p:next/></p:nvPr></p:sld> read with a recorder over a node that stands for the shape; the root marks the prefix x as ignorable.
    private sealed class Harness : IDisposable
    {
        private readonly OperationScope _scope;

        public Harness(string phXml, ConformanceClass conformance = ConformanceClass.Transitional)
        {
            Sink = new RecordingDiagnosticsSink();
            _scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Context = new PptxReadContext(_scope, conformance: conformance);
            string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"" + X + "\" mc:Ignorable=\"x\"><p:nvPr>" + phXml + "<p:next/></p:nvPr></p:sld>";
            Reader = Context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
            Node = new TestNode("shape");
            Recorder = new PreservedXmlRecorder(Reader, Node, _scope);
            while (Reader.Read() && !(Reader.NodeType == XmlNodeType.Element && Reader.LocalName == "ph"))
            {
            }

            Assert.AreEqual("ph", Reader.LocalName);
        }

        public RecordingDiagnosticsSink Sink { get; }

        public PptxReadContext Context { get; }

        public PptxPartReader Reader { get; }

        public PreservedXmlRecorder Recorder { get; }

        public TestNode Node { get; }

        public Placeholder Read(out PlaceholderPreservation preservation)
        {
            return PlaceholderMapper.Read(Context, Reader, Recorder, out preservation);
        }

        // The element the reader is on after a read, as "NodeType name".
        public string Position => Reader.NodeType + " " + Reader.LocalName;

        // Reads on to the end of the part, so that the recorder is complete.
        public void Finish()
        {
            while (Reader.Read())
            {
            }

            Recorder.Complete();
        }

        public void Dispose()
        {
            Reader.Dispose();
            _scope.Dispose();
        }
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    // What a write of the marker puts between <p:nvPr> and </p:nvPr>.
    private static string WritePlain(Placeholder marker)
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            writer.StartRoot("sld", new NamespaceOrder("p", P));
            writer.StartElement("p", "nvPr");
            PlaceholderMapper.Write(writer, "p", marker);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return Between(Encoding.UTF8.GetString(stream.ToArray()));
    }

    // What a write with the preservation of a read puts between <p:nvPr> and </p:nvPr>; the emitter plans the payloads of the node that holds them.
    private static string WritePreserved(Placeholder marker, PlaceholderPreservation preservation, TestNode node)
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        var emitter = new PreservedXmlEmitter(scope);
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            _ = emitter.Plan(node);
            emitter.StartRoot(writer, "sld", new NamespaceOrder("p", P));
            writer.StartElement("p", "nvPr");
            PlaceholderMapper.Write(writer, "p", marker, preservation, emitter);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        return Between(Encoding.UTF8.GetString(stream.ToArray()));
    }

    // The text of a preserved element is the text the reader captured, which carries the declarations that were in scope; the tests compare the content.
    private static string WithoutDeclarations(string xml)
    {
        return System.Text.RegularExpressions.Regex.Replace(xml, " xmlns:[A-Za-z0-9]+=\"[^\"]*\"", string.Empty, System.Text.RegularExpressions.RegexOptions.CultureInvariant);
    }

    private static string Between(string part)
    {
        const string Open = "<p:nvPr>";
        int start = part.IndexOf(Open, StringComparison.Ordinal) + Open.Length;
        int end = part.IndexOf("</p:nvPr>", StringComparison.Ordinal);
        Assert.IsTrue(start >= Open.Length && end >= start, "The part has no p:nvPr: " + part);
        return part[start..end];
    }

    // Reads a marker that has nothing preserved and writes it back with the defaults left out.
    private static string RoundTrip(string phXml, out Placeholder marker)
    {
        using var h = new Harness(phXml);
        marker = h.Read(out PlaceholderPreservation preservation);
        h.Sink.AssertNone();
        Assert.IsTrue(preservation.IsEmpty, "Nothing is preserved of " + phXml);
        return WritePlain(marker);
    }

    // ---- type tokens (SR-DOM-031) ---------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_EachSchemaTypeToken_MapsToItsMember_AndWritesTheTokenBack()
    {
        foreach ((string token, PlaceholderType type) in s_schemaTokens)
        {
            string written = RoundTrip("<p:ph type=\"" + token + "\"/>", out Placeholder marker);

            Assert.AreEqual(type, marker.Type, token);
            Assert.IsNull(marker.Index, token);
            Assert.AreEqual(token, marker.TypeToken, token);

            // obj is the schema default and is left out, as PowerPoint writes it.
            string expected = token == "obj" ? "<p:ph />" : "<p:ph type=\"" + token + "\" />";
            Assert.AreEqual(expected, written, token);
        }
    }

    [TestMethod]
    public void Read_NoTypeAttribute_IsObject_AndWritesNoType()
    {
        string written = RoundTrip("<p:ph idx=\"1\"/>", out Placeholder marker);

        Assert.AreEqual(new Placeholder(PlaceholderType.Object, 1u), marker);
        Assert.AreEqual("<p:ph idx=\"1\" />", written);
    }

    [TestMethod]
    [DataRow("cameo")]
    [DataRow("Title")]
    [DataRow("SLDNUM")]
    [DataRow("futureType")]
    [DataRow("a b")]
    public void Read_TokenThatIsNotInTheSchema_IsUnknown_KeepsTheTokenAndWritesItBackUnchanged(string token)
    {
        string written = RoundTrip("<p:ph type=\"" + token + "\" sz=\"quarter\" idx=\"13\"/>", out Placeholder marker);

        Assert.AreEqual(PlaceholderType.Unknown, marker.Type);
        Assert.AreEqual(token, marker.TypeToken);
        Assert.AreEqual(13u, marker.Index);
        Assert.AreEqual(PlaceholderSize.Quarter, marker.Size);
        Assert.AreEqual("<p:ph type=\"" + token + "\" sz=\"quarter\" idx=\"13\" />", written);
    }

    [TestMethod]
    public void Read_CameoPlaceholder_RoundTripsByteForByte()
    {
        const string Cameo = "<p:ph type=\"cameo\" sz=\"quarter\" idx=\"13\" />";

        string written = RoundTrip(Cameo, out Placeholder marker);

        Assert.AreEqual(Cameo, written);
        Assert.AreEqual(Placeholder.FromTypeToken("cameo", 13u, size: PlaceholderSize.Quarter), marker);
    }

    // ---- orientation, size, index, custom prompt (SR-DOM-030, SR-DOM-032) -----------------------------------------------------------------

    [TestMethod]
    public void Read_AbsentAttributes_GiveTheSchemaDefaults_AndTheIndexStaysAbsent()
    {
        string written = RoundTrip("<p:ph/>", out Placeholder marker);

        Assert.AreEqual(new Placeholder(), marker);
        Assert.AreEqual(PlaceholderType.Object, marker.Type);
        Assert.AreEqual(PlaceholderOrientation.Horizontal, marker.Orientation);
        Assert.AreEqual(PlaceholderSize.Full, marker.Size);
        Assert.IsNull(marker.Index);
        Assert.AreEqual(0u, marker.EffectiveIndex);
        Assert.IsFalse(marker.HasCustomPrompt);
        Assert.AreEqual("<p:ph />", written);
    }

    [TestMethod]
    public void Read_ExplicitDefaults_ReadAsDefaults_AndAreLeftOutOnWrite_ExceptTheIndex()
    {
        string written = RoundTrip("<p:ph type=\"obj\" orient=\"horz\" sz=\"full\" idx=\"0\" hasCustomPrompt=\"0\"/>", out Placeholder marker);

        Assert.AreEqual(new Placeholder(PlaceholderType.Object, 0u), marker);
        Assert.IsNotNull(marker.Index);

        // An explicit 0 is not an absent index, so it is written back (SR-DOM-030).
        Assert.AreEqual("<p:ph idx=\"0\" />", written);
    }

    [TestMethod]
    public void Read_EveryAttribute_MapsAndWritesInSchemaOrder()
    {
        string written = RoundTrip("<p:ph hasCustomPrompt=\"1\" idx=\"7\" sz=\"half\" orient=\"vert\" type=\"body\"/>", out Placeholder marker);

        Assert.AreEqual(new Placeholder(PlaceholderType.Body, 7u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true), marker);
        Assert.AreEqual("<p:ph type=\"body\" orient=\"vert\" sz=\"half\" idx=\"7\" hasCustomPrompt=\"1\" />", written);
    }

    [TestMethod]
    [DataRow("full", PlaceholderSize.Full, "")]
    [DataRow("half", PlaceholderSize.Half, " sz=\"half\"")]
    [DataRow("quarter", PlaceholderSize.Quarter, " sz=\"quarter\"")]
    public void Read_EachSizeToken_Maps(string token, PlaceholderSize size, string expectedAttribute)
    {
        string written = RoundTrip("<p:ph sz=\"" + token + "\"/>", out Placeholder marker);

        Assert.AreEqual(size, marker.Size);
        Assert.AreEqual("<p:ph" + expectedAttribute + " />", written);
    }

    [TestMethod]
    [DataRow("horz", PlaceholderOrientation.Horizontal, "")]
    [DataRow("vert", PlaceholderOrientation.Vertical, " orient=\"vert\"")]
    public void Read_EachOrientationToken_Maps(string token, PlaceholderOrientation orientation, string expectedAttribute)
    {
        string written = RoundTrip("<p:ph orient=\"" + token + "\"/>", out Placeholder marker);

        Assert.AreEqual(orientation, marker.Orientation);
        Assert.AreEqual("<p:ph" + expectedAttribute + " />", written);
    }

    [TestMethod]
    [DataRow("0", 0u)]
    [DataRow("1", 1u)]
    [DataRow("4294967294", 4294967294u)]
    [DataRow("4294967295", Placeholder.NoLayoutCounterpart)]
    public void Read_Index_KeepsEveryValueOfUnsignedInt_AndWritesItBack(string text, uint expected)
    {
        string written = RoundTrip("<p:ph idx=\"" + text + "\"/>", out Placeholder marker);

        Assert.AreEqual(expected, marker.Index);
        Assert.AreEqual("<p:ph idx=\"" + text + "\" />", written);
    }

    [TestMethod]
    public void Read_IndexNoLayoutCounterpart_IsTheSentinel()
    {
        _ = RoundTrip("<p:ph type=\"body\" idx=\"4294967295\"/>", out Placeholder marker);

        Assert.AreEqual(4294967295u, Placeholder.NoLayoutCounterpart);
        Assert.AreEqual(Placeholder.NoLayoutCounterpart, marker.Index);
        Assert.AreEqual(Placeholder.NoLayoutCounterpart, marker.EffectiveIndex);
    }

    [TestMethod]
    [DataRow("true", true)]
    [DataRow("1", true)]
    [DataRow("false", false)]
    [DataRow("0", false)]
    public void Read_HasCustomPrompt_AcceptsTheBooleanForms_AndWritesOne(string text, bool expected)
    {
        string written = RoundTrip("<p:ph hasCustomPrompt=\"" + text + "\"/>", out Placeholder marker);

        Assert.AreEqual(expected, marker.HasCustomPrompt);
        Assert.AreEqual(expected ? "<p:ph hasCustomPrompt=\"1\" />" : "<p:ph />", written);
    }

    // ---- faulty values -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    [DataRow("orient=\"diagonal\"")]
    [DataRow("orient=\"\"")]
    [DataRow("orient=\"HORZ\"")]
    [DataRow("sz=\"huge\"")]
    [DataRow("sz=\"\"")]
    [DataRow("type=\"\"")]
    public void Read_FaultyEnumerationValue_ReadsAsTheDefault_WithPS0410(string attribute)
    {
        using var h = new Harness("<p:ph " + attribute + "/>");

        Placeholder marker = h.Read(out PlaceholderPreservation preservation);

        Assert.AreEqual(new Placeholder(), marker);
        Assert.IsTrue(preservation.IsEmpty);
        Diagnostic diagnostic = h.Sink.Only("PS0410");
        Assert.AreEqual(DiagnosticSeverity.Warning, diagnostic.Severity);
    }

    [TestMethod]
    public void Read_IndexThatIsNotANumber_IsAbsent_WithPS0410()
    {
        using var h = new Harness("<p:ph type=\"body\" idx=\"first\"/>");

        Placeholder marker = h.Read(out _);

        Assert.AreEqual(new Placeholder(PlaceholderType.Body), marker);
        Assert.IsNull(marker.Index);
        _ = h.Sink.Only("PS0410");
    }

    [TestMethod]
    [DataRow("-1", 0u)]
    [DataRow("4294967296", 4294967295u)]
    [DataRow("99999999999", 4294967295u)]
    public void Read_IndexOutOfRange_IsClamped_WithPS0411(string text, uint expected)
    {
        using var h = new Harness("<p:ph idx=\"" + text + "\"/>");

        Placeholder marker = h.Read(out _);

        Assert.AreEqual(expected, marker.Index);
        Diagnostic diagnostic = h.Sink.Only("PS0411");
        Assert.AreEqual(DiagnosticSeverity.Info, diagnostic.Severity);
    }

    [TestMethod]
    public void Read_HasCustomPromptThatIsNotABoolean_IsFalse_WithAnInvalidBooleanDiagnostic()
    {
        using var h = new Harness("<p:ph hasCustomPrompt=\"maybe\"/>");

        Placeholder marker = h.Read(out _);

        Assert.IsFalse(marker.HasCustomPrompt);
        _ = h.Sink.Only("PS0414");
    }

    // ---- reader position -----------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_EmptyElement_LeavesTheReaderOnIt_AndTheNextReadMovesToTheSibling()
    {
        using var h = new Harness("<p:ph type=\"title\"/>");

        _ = h.Read(out _);

        Assert.AreEqual("Element ph", h.Position);
        Assert.IsTrue(h.Reader.IsEmptyElement);
        Assert.IsTrue(h.Reader.Read());
        Assert.AreEqual("Element next", h.Position);
        h.Finish();
    }

    [TestMethod]
    public void Read_ElementWithContent_LeavesTheReaderOnItsEndTag()
    {
        using var h = new Harness("<p:ph type=\"title\"><p:extLst><p:ext uri=\"" + ExtUri + "\"><x:e/></p:ext></p:extLst></p:ph>");

        _ = h.Read(out _);

        Assert.AreEqual("EndElement ph", h.Position);
        Assert.IsTrue(h.Reader.Read());
        Assert.AreEqual("Element next", h.Position);
        h.Finish();
    }

    [TestMethod]
    public void Read_WithoutARecorder_ReadsTheMarker_AndSkipsWhatItHasNoModelFor()
    {
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        string xml = "<p:sld xmlns:p=\"" + P + "\" xmlns:x=\"" + X + "\"><p:nvPr><p:ph type=\"body\" idx=\"1\" x:note=\"n\" extra=\"e\"><p:extLst><p:ext uri=\"" + ExtUri + "\"><x:e/></p:ext></p:extLst></p:ph><p:next/></p:nvPr></p:sld>";
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        while (reader.Read() && reader.LocalName != "ph")
        {
        }

        Placeholder marker = PlaceholderMapper.Read(context, reader);

        Assert.AreEqual(new Placeholder(PlaceholderType.Body, 1u), marker);
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("next", reader.LocalName);
    }

    [TestMethod]
    public void Read_NotOnAnElement_Throws()
    {
        using OperationScope scope = NewScope();
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<p:sld xmlns:p=\"" + P + "\"/>")), PartName, ownsStream: true);

        _ = Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMapper.Read(context, reader));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMapper.Read(null!, reader));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMapper.Read(context, null!));
    }

    // ---- writing a marker made in memory -------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_DefaultsAreLeftOut()
    {
        Assert.AreEqual("<p:ph />", WritePlain(new Placeholder()));
        Assert.AreEqual("<p:ph />", WritePlain(new Placeholder(PlaceholderType.Object, null, PlaceholderOrientation.Horizontal, PlaceholderSize.Full, false)));
    }

    [TestMethod]
    public void Write_EveryMember_IsWrittenInSchemaOrder()
    {
        var marker = new Placeholder(PlaceholderType.CenteredTitle, 3u, PlaceholderOrientation.Vertical, PlaceholderSize.Quarter, true);

        Assert.AreEqual("<p:ph type=\"ctrTitle\" orient=\"vert\" sz=\"quarter\" idx=\"3\" hasCustomPrompt=\"1\" />", WritePlain(marker));
    }

    [TestMethod]
    public void Write_UnknownTypeWithoutAToken_WritesNoType()
    {
        Assert.AreEqual("<p:ph idx=\"2\" />", WritePlain(new Placeholder(PlaceholderType.Unknown, 2u)));
    }

    [TestMethod]
    public void Write_EveryPlaceholderTypeAndToken_ReadsBackAsTheSameMarker()
    {
        var markers = new List<Placeholder>();
        foreach ((string token, PlaceholderType type) in s_schemaTokens)
        {
            markers.Add(new Placeholder(type, 5u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true));
            markers.Add(new Placeholder(type));
        }

        markers.Add(Placeholder.FromTypeToken("cameo", 13u));
        markers.Add(Placeholder.FromTypeToken("Title"));

        foreach (Placeholder marker in markers)
        {
            string written = WritePlain(marker);
            using var h = new Harness(written);
            Placeholder back = h.Read(out PlaceholderPreservation preservation);

            Assert.AreEqual(marker, back, written);
            Assert.IsTrue(preservation.IsEmpty, written);
            h.Sink.AssertNone();
        }
    }

    [TestMethod]
    public void Write_Arguments_AreChecked()
    {
        using OperationScope scope = NewScope();
        using var stream = new MemoryStream();
        using var writer = new PptxXmlWriter(stream, scope, PartName);
        var emitter = new PreservedXmlEmitter(scope);

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMapper.Write(null!, "p", new Placeholder()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMapper.Write(writer, null!, new Placeholder()));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMapper.Write(writer, "p", new Placeholder(), PlaceholderPreservation.None, null!));
    }

    // ---- preservation (SR-DOM-033, FR-PPTX-100 to FR-PPTX-104) ----------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnknownAttributes_AreKeptOnTheNode_AndWrittenBackBehindTheKnownOnes()
    {
        using var h = new Harness("<p:ph type=\"body\" x:note=\"n1\" idx=\"1\" extra=\"e2\"/>");

        Placeholder marker = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.AreEqual(new Placeholder(PlaceholderType.Body, 1u), marker);
        Assert.AreEqual(2, preservation.Payloads.Length);
        Assert.IsNull(preservation.ExtensionLayout);
        Assert.IsTrue(preservation.Payloads.All(static payload => payload.Kind == PreservedKind.Attribute && payload.Anchor == PreservedAnchor.Attributes));
        CollectionAssert.AreEquivalent(s_unknownAttributeNames, preservation.Payloads.Select(static payload => payload.LocalName).ToArray());
        Assert.AreEqual("n1", preservation.Payloads.Single(static payload => payload.LocalName == "note").Text);
        Assert.AreEqual(X, preservation.Payloads.Single(static payload => payload.LocalName == "note").NamespaceUri);

        // The payloads are the node's own, so the inventory and the emitter see them.
        Assert.AreEqual(2, h.Node.Preserved.Count);
        foreach (PreservedPayload payload in preservation.Payloads)
        {
            Assert.IsTrue(h.Node.Preserved.Contains(payload));
        }

        string written = WritePreserved(marker, preservation, h.Node);

        // The attribute in the ignorable namespace was handed over first by markup compatibility (spec 21 open question 19), then the one without a namespace.
        Assert.AreEqual("<p:ph type=\"body\" idx=\"1\" x:note=\"n1\" extra=\"e2\" />", written);
        h.Sink.AssertNone();
    }

    [TestMethod]
    public void Read_ExtensionList_IsPreservedInFileOrder_AndWrittenBackWithItsLayout()
    {
        string input = "<p:ph type=\"cameo\" idx=\"13\"><p:extLst>"
            + "<p:ext uri=\"" + OtherUri + "\"><x:second a=\"2\"/></p:ext>"
            + "<p:ext uri=\"" + ExtUri + "\"><x:first/></p:ext>"
            + "</p:extLst></p:ph>";
        using var h = new Harness(input);

        Placeholder marker = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.AreEqual(Placeholder.FromTypeToken("cameo", 13u), marker);
        Assert.AreEqual(2, preservation.Payloads.Length);
        Assert.IsTrue(preservation.Payloads.All(static payload => payload.Kind == PreservedKind.Extension && payload.Anchor == PreservedAnchor.ExtensionList));
        CollectionAssert.AreEqual(s_extensionUris, preservation.Payloads.Select(static payload => payload.ExtensionUri).ToArray());
        Assert.IsNotNull(preservation.ExtensionLayout);
        Assert.AreEqual(2, preservation.ExtensionLayout.Entries.Length);
        Assert.AreEqual(2, h.Node.Preserved.Count);

        string written = WithoutDeclarations(WritePreserved(marker, preservation, h.Node));

        Assert.AreEqual(
            "<p:ph type=\"cameo\" idx=\"13\"><p:extLst>"
            + "<p:ext uri=\"" + OtherUri + "\"><x:second a=\"2\" /></p:ext>"
            + "<p:ext uri=\"" + ExtUri + "\"><x:first /></p:ext>"
            + "</p:extLst></p:ph>",
            written);
    }

    [TestMethod]
    public void Read_UnknownChild_IsPreservedAsAnElement_AndWrittenInFrontOfTheExtensionList()
    {
        string input = "<p:ph idx=\"2\"><p:extLst><p:ext uri=\"" + ExtUri + "\"><x:e/></p:ext></p:extLst><p:other a=\"1\"/></p:ph>";
        using var h = new Harness(input);

        Placeholder marker = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.AreEqual(new Placeholder(PlaceholderType.Object, 2u), marker);
        Assert.AreEqual(2, preservation.Payloads.Length);
        PreservedPayload element = preservation.Payloads.Single(static payload => payload.Kind == PreservedKind.Element);
        Assert.AreEqual("other", element.LocalName);
        Assert.AreEqual(P, element.NamespaceUri);
        Assert.AreEqual(1, preservation.Payloads.Count(static payload => payload.Kind == PreservedKind.Extension));

        string written = WithoutDeclarations(WritePreserved(marker, preservation, h.Node));

        Assert.AreEqual("<p:ph idx=\"2\"><p:other a=\"1\" /><p:extLst><p:ext uri=\"" + ExtUri + "\"><x:e /></p:ext></p:extLst></p:ph>", written);
    }

    [TestMethod]
    public void Read_ASecondExtensionList_IsPreservedAsAnElement()
    {
        string input = "<p:ph><p:extLst><p:ext uri=\"" + ExtUri + "\"><x:e/></p:ext></p:extLst><p:extLst><p:ext uri=\"" + OtherUri + "\"><x:f/></p:ext></p:extLst></p:ph>";
        using var h = new Harness(input);

        _ = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.AreEqual(1, preservation.Payloads.Count(static payload => payload.Kind == PreservedKind.Extension));
        Assert.AreEqual(1, preservation.Payloads.Count(static payload => payload.Kind == PreservedKind.Element));
        Assert.AreEqual(1, preservation.ExtensionLayout!.Entries.Length);
    }

    [TestMethod]
    public void Read_PayloadsOfOtherElementsOnTheNode_AreNotClaimedByTheMarker()
    {
        using var h = new Harness("<p:ph type=\"title\" x:note=\"n\"/>");

        // Content that was recorded for the shape before the marker is read: an unknown attribute of an earlier element.
        h.Node.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, X, "earlier", "v", "x", [new PreservedNamespace("x", X)], null));

        _ = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.AreEqual(2, h.Node.Preserved.Count);
        PreservedPayload mine = preservation.Payloads.Single();
        Assert.AreEqual("note", mine.LocalName);
    }

    [TestMethod]
    public void Read_AMarkerWithNothingToKeep_HasEmptyPreservation_AndWriteWithItMatchesThePlainWrite()
    {
        using var h = new Harness("<p:ph type=\"sldNum\" sz=\"quarter\" idx=\"12\"/>");

        Placeholder marker = h.Read(out PlaceholderPreservation preservation);
        h.Finish();

        Assert.IsTrue(preservation.IsEmpty);
        Assert.AreEqual(0, h.Node.Preserved.Count);
        Assert.AreEqual(WritePlain(marker), WritePreserved(marker, preservation, h.Node));
        Assert.AreEqual(WritePlain(marker), WritePreserved(marker, default, h.Node));
    }

    [TestMethod]
    public void Preservation_None_IsEmpty()
    {
        Assert.IsTrue(PlaceholderPreservation.None.IsEmpty);
        Assert.IsTrue(default(PlaceholderPreservation).IsEmpty);
    }

    [TestMethod]
    public void Read_InAStrictPackage_GivesTheSameMarker()
    {
        using var h = new Harness("<p:ph type=\"pic\" orient=\"vert\" sz=\"half\" idx=\"9\" hasCustomPrompt=\"true\"/>", ConformanceClass.Strict);

        Placeholder marker = h.Read(out _);

        Assert.AreEqual(new Placeholder(PlaceholderType.Picture, 9u, PlaceholderOrientation.Vertical, PlaceholderSize.Half, true), marker);
        h.Sink.AssertNone();
    }
}
