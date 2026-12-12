// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of what <see cref="MceXmlReader"/> delivers to <see cref="IMcePreservationSink"/> for preservation (T06.03.05): every
/// <c>mc:AlternateContent</c> block as an <see cref="AlternateContentRecord"/> with its raw XML, the declarations it needs and the selected
/// choice, at its position among the children of the processed view, and the markup-compatibility scope of each delivery
/// (<see cref="MceXmlReader.GetPreservationScope"/>). The first tests follow the Circles example of ECMA-376-3:2015 section 10.2.1.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-236")]
[Requirement("FR-PKG-240")]
[Requirement("FR-PKG-241")]
public sealed class PreservationSinkTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V1 = "http://schemas.openxmlformats.org/Circles/v1";
    private const string V2 = "http://schemas.openxmlformats.org/Circles/v2";
    private const string V3 = "http://schemas.openxmlformats.org/Circles/v3";
    private const string Declarations =
        "xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v1=\"" + V1 + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\"";

    // The declarations above as a record lists them: by prefix in ordinal order, the default namespace first.
    private static readonly string[] s_declarationsInScope = ["=" + V1, "mc=" + Mc, "v1=" + V1, "v2=" + V2, "v3=" + V3];

    private const string EcmaBlock =
        "<mc:AlternateContent>"
        + "<mc:Choice Requires=\"v3\"><v3:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\" Luminance=\"20\"/></mc:Choice>"
        + "<mc:Choice Requires=\"v2\"><v2:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\"/></mc:Choice>"
        + "<mc:Fallback><Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\"/></mc:Fallback>"
        + "</mc:AlternateContent>";

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null)
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    private static MceXmlReader Create(string xml, OperationScope scope, IMcePreservationSink? sink, params string[] understood)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(understood) };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink, scope, PartName);
    }

    // Reads the part to its end; returns the names of the elements of the processed view.
    private static List<string> ReadAll(MceXmlReader reader)
    {
        var names = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                names.Add(reader.Name);
            }
        }

        return names;
    }

    private static List<AlternateContentRecord> Records(string xml, params string[] understood)
    {
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, understood);
        _ = ReadAll(reader);
        return sink.Records;
    }

    private static string[] Pairs(IEnumerable<KeyValuePair<string, string>> pairs)
    {
        return pairs.Select(static p => p.Key + "=" + p.Value).ToArray();
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- ECMA-376-3 example ----

    [TestMethod]
    [DataRow(new string[0], -1)]
    [DataRow(new[] { V2 }, 1)]
    [DataRow(new[] { V3 }, 0)]
    [DataRow(new[] { V2, V3 }, 0)]
    public void EcmaCircles_RecordTheSelectedChoice(string[] understood, int selectedChoice)
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2 v3\">" + EcmaBlock + "</Circles>";

        List<AlternateContentRecord> records = Records(xml, [V1, .. understood]);

        Assert.HasCount(1, records);
        Assert.AreEqual(selectedChoice, records[0].SelectedChoice);
    }

    [TestMethod]
    public void EcmaCircles_RawXmlIsTheWholeBlockWithTheDeclarationsInScope()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2 v3\">" + EcmaBlock + "</Circles>";

        AlternateContentRecord record = Records(xml, V1).Single();

        // The start tag gets the declarations in scope after its own attributes (it has none); empty elements are written "<x />".
        string expected =
            "<mc:AlternateContent xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v1=\"" + V1 + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\">"
            + "<mc:Choice Requires=\"v3\"><v3:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\" Luminance=\"20\" /></mc:Choice>"
            + "<mc:Choice Requires=\"v2\"><v2:Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" Opacity=\"0.5\" /></mc:Choice>"
            + "<mc:Fallback><Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" /></mc:Fallback>"
            + "</mc:AlternateContent>";
        Assert.AreEqual(expected, record.RawXml);
        AssertItems(Pairs(record.NamespaceContext), s_declarationsInScope);
    }

    [TestMethod]
    public void RawXml_ReadOnItsOwn_SelectsTheSameBranch()
    {
        string xml = "<Circles " + Declarations + ">" + EcmaBlock + "</Circles>";
        AlternateContentRecord record = Records(xml, V1, V2).Single();
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader again = Create(record.RawXml, scope, sink: null, V1, V2);

        AssertItems(ReadAll(again), "v2:Circle");
        Assert.IsEmpty(diagnostics.Diagnostics);
    }

    // ---- Selected choice ----

    [TestMethod]
    public void SelectedChoice_CountsEveryChoiceBeforeIt_MalformedOnesIncluded()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v3\"><a/></mc:Choice><mc:Choice><b/></mc:Choice><mc:Choice Requires=\"v1\"><c/></mc:Choice>"
            + "<mc:Fallback><d/></mc:Fallback></mc:AlternateContent></r>";

        Assert.AreEqual(2, Records(xml, V1).Single().SelectedChoice);
    }

    [TestMethod]
    [DataRow("<mc:Choice Requires=\"v3\"><a/></mc:Choice>")]
    [DataRow("<mc:Fallback><a/></mc:Fallback><mc:Choice Requires=\"v3\"><b/></mc:Choice>")]
    [DataRow("")]
    public void SelectedChoice_IsMinusTwoWhenNothingIsSelected(string branches)
    {
        string xml = "<r " + Declarations + "><mc:AlternateContent>" + branches + "</mc:AlternateContent></r>";

        Assert.AreEqual(-2, Records(xml, V1).Single().SelectedChoice);
    }

    // ---- Positions ----

    [TestMethod]
    public void Blocks_AreDeliveredAtTheirChildIndex_InDocumentOrder()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\"><a/><v2:x/>"
            + "<mc:AlternateContent><mc:Choice Requires=\"v1\"><b/><c/></mc:Choice></mc:AlternateContent>"
            + "<d/>"
            + "<mc:AlternateContent><mc:Choice Requires=\"v3\"><e/></mc:Choice></mc:AlternateContent>"
            + "<f/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(ReadAll(reader), "r", "a", "b", "c", "d", "f");
        AssertItems(sink.Calls, "element 1", "alternate 1 0", "alternate 4 -2");
    }

    [TestMethod]
    public void BlockInTheSelectedBranch_IsDeliveredAfterTheBlockThatHoldsIt()
    {
        string xml =
            "<r " + Declarations + "><z/><mc:AlternateContent><mc:Choice Requires=\"v1\">"
            + "<a/><mc:AlternateContent><mc:Choice Requires=\"v3\"><x/></mc:Choice><mc:Fallback><b/></mc:Fallback></mc:AlternateContent><c/>"
            + "</mc:Choice></mc:AlternateContent></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(ReadAll(reader), "r", "z", "a", "b", "c");
        AssertItems(sink.Calls, "alternate 1 0", "alternate 2 -1");
        Assert.StartsWith("<mc:AlternateContent xmlns=\"" + V1 + "\"", sink.Records[1].RawXml);
        AssertItems(Pairs(sink.Records[1].NamespaceContext), s_declarationsInScope);
    }

    [TestMethod]
    public void BlockInABranchThatIsNotSelected_IsNotDeliveredOnItsOwn()
    {
        string xml =
            "<r " + Declarations + "><mc:AlternateContent>"
            + "<mc:Choice Requires=\"v3\"><mc:AlternateContent><mc:Choice Requires=\"v1\"><x/></mc:Choice></mc:AlternateContent></mc:Choice>"
            + "<mc:Fallback><a/></mc:Fallback></mc:AlternateContent></r>";

        Assert.HasCount(1, Records(xml, V1));
    }

    [TestMethod]
    public void BlockInsideAnIgnoredElement_IsPartOfItsRawXmlOnly()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:x><mc:AlternateContent><mc:Choice Requires=\"v1\"><a/></mc:Choice></mc:AlternateContent></v2:x></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(ReadAll(reader), "r");
        AssertItems(sink.Calls, "element 0");
    }

    // ---- Namespace declarations ----

    [TestMethod]
    public void NamespaceContext_HasTheDeclarationsMadeOutsideTheBlock_NotThoseOfTheBlock()
    {
        string xml =
            "<r xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\"><s xmlns:z=\"urn:z\">"
            + "<mc:AlternateContent xmlns:w=\"urn:w\" xmlns:v2=\"urn:other\"><mc:Choice Requires=\"z\"><w:a/></mc:Choice></mc:AlternateContent>"
            + "</s></r>";

        AlternateContentRecord record = Records(xml, "urn:z", "urn:w").Single();

        AssertItems(Pairs(record.NamespaceContext), "mc=" + Mc, "z=urn:z");
        string expected =
            "<mc:AlternateContent xmlns:w=\"urn:w\" xmlns:v2=\"urn:other\" xmlns:mc=\"" + Mc + "\" xmlns:z=\"urn:z\">"
            + "<mc:Choice Requires=\"z\"><w:a /></mc:Choice></mc:AlternateContent>";
        Assert.AreEqual(expected, record.RawXml);
        Assert.AreEqual(0, record.SelectedChoice);
    }

    [TestMethod]
    public void XmlSpacePreserveInScope_IsCarriedOntoTheRawXml()
    {
        string xml = "<r " + Declarations + " xml:space=\"preserve\"><mc:AlternateContent><mc:Fallback> <a/></mc:Fallback></mc:AlternateContent></r>";

        AlternateContentRecord record = Records(xml, V1).Single();

        Assert.Contains(" xml:space=\"preserve\">", record.RawXml);
        Assert.EndsWith("<mc:Fallback> <a /></mc:Fallback></mc:AlternateContent>", record.RawXml);
    }

    // ---- Scope of deliveries ----

    [TestMethod]
    public void Scope_OfAnElementOrBlock_IsThatOfItsParent_OfAnAttribute_ThatOfItsElement()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\" mc:PreserveElements=\"v2:x\">"
            + "<v2:x mc:Ignorable=\"v3\" mc:MustUnderstand=\"v1\"/>"
            + "<b mc:Ignorable=\"v3\" mc:PreserveAttributes=\"v3:k\" mc:MustUnderstand=\"v1\" v3:k=\"1\"/>"
            + "<mc:AlternateContent mc:ProcessContent=\"v2:w\"><mc:Choice Requires=\"v1\"><c/></mc:Choice></mc:AlternateContent>"
            + "</r>";
        var sink = new ScopeRecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);
        sink.Reader = reader;

        _ = ReadAll(reader);

        AssertItems(
            sink.Calls,
            "element: ignorable [v2=" + V2 + "] process [] must [v1=" + V1 + "] elements [v2:x=" + V2 + "] attributes []",
            "attribute: ignorable [v2=" + V2 + ", v3=" + V3 + "] process [] must [v1=" + V1 + "] elements [v2:x=" + V2 + "] attributes [v3:k=" + V3 + "]",
            "alternate: ignorable [v2=" + V2 + "] process [] must [] elements [v2:x=" + V2 + "] attributes []");
    }

    [TestMethod]
    public void Scope_ListsAPairOnceAndKeepsRedefinedPrefixesApart()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\"><s mc:Ignorable=\"v2\"><t xmlns:v2=\"urn:v2b\" mc:Ignorable=\"v2\">"
            + "<v2:x/></t></s></r>";
        var sink = new ScopeRecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);
        sink.Reader = reader;

        _ = ReadAll(reader);

        AssertItems(sink.Calls, "element: ignorable [v2=" + V2 + ", v2=urn:v2b] process [] must [] elements [] attributes []");
    }

    [TestMethod]
    public void Scope_OutsideADelivery_IsThatOfTheCurrentNode()
    {
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><a mc:ProcessContent=\"v2:w\" mc:MustUnderstand=\"v1\"/><b/></r>";
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        Assert.IsTrue(reader.GetPreservationScope().IsEmpty);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        MceScope atA = reader.GetPreservationScope();
        Assert.IsTrue(reader.Read());
        MceScope atB = reader.GetPreservationScope();

        AssertItems(Pairs(atA.Ignorable), "v2=" + V2);
        AssertItems(Pairs(atA.ProcessContent), "v2:w=" + V2);
        AssertItems(Pairs(atA.MustUnderstand), "v1=" + V1);
        AssertItems(Pairs(atB.Ignorable), "v2=" + V2);
        Assert.IsEmpty(atB.ProcessContent);
        Assert.IsEmpty(atB.MustUnderstand);
        Assert.IsFalse(atB.IsEmpty);
    }

    // ---- Readers without a namespace list ----

    [TestMethod]
    public void WrappedReaderWithoutANamespaceList_GivesTheDefaultNamespaceOnly()
    {
        string xml = "<r " + Declarations + "><mc:AlternateContent><mc:Choice Requires=\"v1\"><a/></mc:Choice></mc:AlternateContent></r>";
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using var reader = new MceXmlReader(
            new OpaqueReader(XmlReader.Create(new StringReader(xml), settings)),
            new MceOptions { Understood = UnderstoodNamespaces.Default.With(V1) },
            sink,
            scope,
            PartName);

        AssertItems(ReadAll(reader), "r", "a");
        AssertItems(Pairs(sink.Records.Single().NamespaceContext), "=" + V1);
        Assert.AreEqual(0, sink.Records[0].SelectedChoice);
    }

    // Records the deliveries: "element <index>", "wrapper <index>", "attribute <name>" and "alternate <index> <selected>".
    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<string> Calls { get; } = [];

        public List<AlternateContentRecord> Records { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Calls.Add("element " + childIndex);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Calls.Add("attribute " + prefix + ":" + localName);
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Records.Add(record);
            Calls.Add("alternate " + childIndex + " " + record.SelectedChoice);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Calls.Add("wrapper " + childIndex);
        }
    }

    // Records the scope the reader gives during each delivery.
    private sealed class ScopeRecordingSink : IMcePreservationSink
    {
        public MceXmlReader? Reader { get; set; }

        public List<string> Calls { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Record("element");
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Record("attribute");
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Record("alternate");
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Record("wrapper");
        }

        private static string List(IReadOnlyList<KeyValuePair<string, string>> pairs)
        {
            return "[" + string.Join(", ", Pairs(pairs)) + "]";
        }

        private void Record(string kind)
        {
            MceScope scope = Reader!.GetPreservationScope();
            Calls.Add(
                kind + ": ignorable " + List(scope.Ignorable) + " process " + List(scope.ProcessContent) + " must " + List(scope.MustUnderstand)
                + " elements " + List(scope.PreserveElements) + " attributes " + List(scope.PreserveAttributes));
        }
    }

    // A reader that hides IXmlNamespaceResolver and IXmlLineInfo of the reader it wraps.
    private sealed class OpaqueReader(XmlReader inner) : XmlReader
    {
        public override int AttributeCount => inner.AttributeCount;

        public override string BaseURI => inner.BaseURI;

        public override int Depth => inner.Depth;

        public override bool EOF => inner.EOF;

        public override bool IsEmptyElement => inner.IsEmptyElement;

        public override string LocalName => inner.LocalName;

        public override string NamespaceURI => inner.NamespaceURI;

        public override XmlNameTable NameTable => inner.NameTable;

        public override XmlNodeType NodeType => inner.NodeType;

        public override string Prefix => inner.Prefix;

        public override ReadState ReadState => inner.ReadState;

        public override string Value => inner.Value;

        public override string GetAttribute(int i)
        {
            return inner.GetAttribute(i);
        }

        public override string? GetAttribute(string name)
        {
            return inner.GetAttribute(name);
        }

        public override string? GetAttribute(string name, string? namespaceURI)
        {
            return inner.GetAttribute(name, namespaceURI);
        }

        public override string? LookupNamespace(string prefix)
        {
            return inner.LookupNamespace(prefix);
        }

        public override bool MoveToAttribute(string name)
        {
            return inner.MoveToAttribute(name);
        }

        public override bool MoveToAttribute(string name, string? ns)
        {
            return inner.MoveToAttribute(name, ns);
        }

        public override void MoveToAttribute(int i)
        {
            inner.MoveToAttribute(i);
        }

        public override bool MoveToElement()
        {
            return inner.MoveToElement();
        }

        public override bool MoveToFirstAttribute()
        {
            return inner.MoveToFirstAttribute();
        }

        public override bool MoveToNextAttribute()
        {
            return inner.MoveToNextAttribute();
        }

        public override bool Read()
        {
            return inner.Read();
        }

        public override bool ReadAttributeValue()
        {
            return inner.ReadAttributeValue();
        }

        public override void ResolveEntity()
        {
            inner.ResolveEntity();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}
