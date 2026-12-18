// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of <c>mc:Ignorable</c> and <c>mc:ProcessContent</c> in <see cref="MceXmlReader"/> (T06.03.02): ignored elements and attributes
/// leave the processed view and reach the sink with their child index, and <c>mc:ProcessContent</c> wrappers, nested ones included, are
/// unwrapped with their children lifted. The first tests follow the Circles examples of ECMA-376-3:2015 sections 10.1.1 and 10.1.2, read
/// by a consumer that understands version 1 only.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-232")]
[Requirement("FR-PKG-233")]
[Requirement("FR-PKG-243")]
public sealed class IgnorableTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V1 = "http://schemas.openxmlformats.org/Circles/v1";
    private const string V2 = "http://schemas.openxmlformats.org/Circles/v2";
    private const string V3 = "http://schemas.openxmlformats.org/Circles/v3";
    private const string Declarations = "xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\"";

    private static readonly string[] s_limitExceeded = ["PS0511"];

    private static OperationScope NewScope(CollectingDiagnosticsSink? sink = null, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(sink ?? new CollectingDiagnosticsSink()));
    }

    // A reader that understands the namespaces given, as a version 1 consumer does with V1 alone.
    private static MceXmlReader Create(string xml, OperationScope scope, IMcePreservationSink? sink, params string[] understood)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), scope, new HashSet<string>(understood, StringComparer.Ordinal).Contains, sink, PartName);
    }

    // The processed view, one line per element and end tag: depth, name and the shown attributes in order.
    private static List<string> View(MceXmlReader reader)
    {
        var lines = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                var line = new StringBuilder();
                line.Append(reader.Depth).Append(' ').Append(reader.Name);
                for (int i = 0; i < reader.AttributeCount; i++)
                {
                    reader.MoveToAttribute(i);
                    if (!reader.Name.StartsWith("xmlns", StringComparison.Ordinal))
                    {
                        line.Append(' ').Append(reader.Name).Append('=').Append(reader.Value);
                    }
                }

                _ = reader.MoveToElement();
                lines.Add(line.ToString());
            }
            else if (reader.NodeType == XmlNodeType.EndElement)
            {
                lines.Add(reader.Depth + " /" + reader.Name);
            }
            else if (reader.NodeType == XmlNodeType.Text)
            {
                lines.Add(reader.Depth + " '" + reader.Value + "'");
            }
        }

        return lines;
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    // ---- ECMA-376-3 examples ----

    [TestMethod]
    public void EcmaIgnorableAttributes_AreRemovedAndDelivered()
    {
        string xml =
            "<Circles " + Declarations + " mc:Ignorable=\"v2\">"
            + "<Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" v2:Opacity=\"0.5\"/>"
            + "<Circle Center=\"25,0\" Radius=\"20\" Color=\"Black\" v2:Opacity=\"1.0\"/>"
            + "</Circles>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(
            View(reader),
            "0 Circles",
            "1 Circle Center=0,0 Radius=20 Color=Blue",
            "1 Circle Center=25,0 Radius=20 Color=Black",
            "0 /Circles");
        AssertItems(
            sink.Calls,
            "attribute " + V2 + " Opacity v2 0.5",
            "attribute " + V2 + " Opacity v2 1.0");
    }

    [TestMethod]
    public void EcmaIgnorableAttributes_AreKeptByAConsumerThatUnderstandsThem()
    {
        string xml = "<Circles " + Declarations + " mc:Ignorable=\"v2\"><Circle Center=\"0,0\" v2:Opacity=\"0.5\"/></Circles>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1, V2);

        AssertItems(View(reader), "0 Circles", "1 Circle Center=0,0 v2:Opacity=0.5", "0 /Circles");
        Assert.IsEmpty(sink.Calls);
    }

    [TestMethod]
    public void EcmaIgnorableAndProcessContent_RemoveTheWatermarkAndLiftTheBlinkingCircle()
    {
        string xml =
            "<Circles " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:Blink\">"
            + "<v2:Watermark Opacity=\"0.1\"><Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\"/></v2:Watermark>"
            + "<v2:Blink><Circle Center=\"13,0\" Radius=\"20\" Color=\"Yellow\"/></v2:Blink>"
            + "</Circles>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 Circles", "1 Circle Center=13,0 Radius=20 Color=Yellow", "0 /Circles");
        AssertItems(
            sink.Calls,
            "element 0 <v2:Watermark Opacity=\"0.1\" xmlns:v2=\"" + V2 + "\"><Circle Center=\"0,0\" Radius=\"20\" Color=\"Blue\" xmlns=\""
            + V1 + "\" /></v2:Watermark>",
            "wrapper 0 <v2:Blink xmlns:v2=\"" + V2 + "\">");
    }

    [TestMethod]
    public void EcmaVersion3Consumer_KeepsEverything()
    {
        string xml =
            "<Circles " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:Blink\">"
            + "<v2:Blink><Circle Center=\"13,0\"/></v2:Blink></Circles>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1, V2, V3);

        AssertItems(View(reader), "0 Circles", "1 v2:Blink", "2 Circle Center=13,0", "1 /v2:Blink", "0 /Circles");
        Assert.IsEmpty(sink.Calls);
    }

    // ---- Ignorable elements ----

    [TestMethod]
    public void IgnoredElements_ReachTheSinkWithTheirChildIndex()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\">"
            + "<a/><v2:x/><b><v2:y/><c/><v2:y2/></b>text<v2:z/><d/><v2:last/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 b", "2 c", "1 /b", "1 'text'", "1 d", "0 /r");
        AssertItems(
            sink.Calls,
            "element 1 <v2:x xmlns:v2=\"" + V2 + "\" />",
            "element 0 <v2:y xmlns:v2=\"" + V2 + "\" />",
            "element 1 <v2:y2 xmlns:v2=\"" + V2 + "\" />",
            "element 2 <v2:z xmlns:v2=\"" + V2 + "\" />",
            "element 3 <v2:last xmlns:v2=\"" + V2 + "\" />");
    }

    [TestMethod]
    public void IgnoredElement_IsDeliveredWithItsWholeContent()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\">"
            + "<v2:note v2:k=\"a&#9;b&#10;c\" plain=\"x\">one &amp; two<!--c--><![CDATA[<d>]]><?pi data?><v2:in mc:Ignorable=\"zz\"/>"
            + "<o:other xmlns:o=\"urn:o\">&#13;</o:other></v2:note><after/></r>";
        var sink = new RecordingSink();
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 after", "0 /r");
        AssertItems(
            sink.Calls,
            "element 0 <v2:note v2:k=\"a&#x9;b&#xA;c\" plain=\"x\" xmlns:v2=\"" + V2 + "\">one &amp; two<!--c--><![CDATA[<d>]]><?pi data?>"
            + "<v2:in mc:Ignorable=\"zz\" xmlns:mc=\"" + Mc + "\" /><o:other xmlns:o=\"urn:o\">&#xD;</o:other></v2:note>");

        // Ignored content is not processed: the undeclared prefix inside it is not reported.
        Assert.IsEmpty(diagnostics.Diagnostics);
    }

    [TestMethod]
    public void ElementsOwnIgnorable_AppliesToTheElement()
    {
        string xml = "<r xmlns:mc=\"" + Mc + "\"><x:e xmlns:x=\"urn:x\" mc:Ignorable=\"x\"/><x:f xmlns:x=\"urn:x\"/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink);

        AssertItems(View(reader), "0 r", "1 x:f", "0 /r");
        AssertItems(sink.Calls, "element 0 <x:e xmlns:x=\"urn:x\" mc:Ignorable=\"x\" xmlns:mc=\"" + Mc + "\" />");
    }

    [TestMethod]
    public void IgnorableDeclaredInAnElement_DoesNotReachItsSiblings()
    {
        string xml = "<r " + Declarations + "><a mc:Ignorable=\"v2\"><v2:x/></a><b><v2:y/></b></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 /a", "1 b", "2 v2:y", "1 /b", "0 /r");
        AssertItems(sink.Calls, "element 0 <v2:x xmlns:v2=\"" + V2 + "\" />");
    }

    [TestMethod]
    public void IgnorablePrefixRedefinedInADescendant_IgnoresByNamespace()
    {
        // v2 names V2 where it is declared ignorable; below, the prefix names V3, which is neither ignorable nor removed.
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><a xmlns:v2=\"" + V3 + "\"><v2:x/></a><v2:y/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "2 v2:x", "1 /a", "0 /r");
        AssertItems(sink.Calls, "element 1 <v2:y xmlns:v2=\"" + V2 + "\" />");
    }

    [TestMethod]
    public void MceXmlAndNamespaceDeclarations_AreNeverIgnored()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"mc xml xmlns v2\" xml:lang=\"en-US\">"
            + "<mc:AlternateContent><mc:Choice Requires=\"v2\"><v2:c/></mc:Choice><mc:Fallback><f/></mc:Fallback></mc:AlternateContent></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(4, reader.AttributeCount);
        AssertItems(Attributes(reader), "xmlns=" + V1, "xmlns:mc=" + Mc, "xmlns:v2=" + V2, "xml:lang=en-US");
        AssertItems(View(reader), "1 f", "0 /r");

        // Nothing is ignored; the block itself is delivered for preservation, with its mc:Fallback selected.
        AssertItems(sink.Calls, "alternate 0 -1");
    }

    [TestMethod]
    public void IgnoredRootElement_LeavesAnEmptyView()
    {
        string xml = "<v2:doc " + Declarations + " mc:Ignorable=\"v2\"><a/></v2:doc>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        Assert.IsEmpty(View(reader));
        Assert.HasCount(1, sink.Calls);
        Assert.StartsWith("element 0 <v2:doc ", sink.Calls[0]);
        Assert.EndsWith("<a /></v2:doc>", sink.Calls[0]);
        Assert.AreEqual(ReadState.EndOfFile, reader.ReadState);
    }

    // ---- Ignorable attributes ----

    [TestMethod]
    public void IgnoredAttributes_AreHiddenAmongTheMceAttributes()
    {
        string xml =
            "<e " + Declarations + " xmlns:v3=\"" + V3 + "\" v2:a=\"1\" mc:Ignorable=\"v3 v2\" b=\"2\" v3:c=\"3\" d=\"4\" mc:ProcessContent=\"v2:w\" v2:f=\"5\"/>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        Assert.IsTrue(reader.Read());

        Assert.AreEqual(6, reader.AttributeCount);
        AssertItems(
            Attributes(reader),
            "xmlns=" + V1,
            "xmlns:mc=" + Mc,
            "xmlns:v2=" + V2,
            "xmlns:v3=" + V3,
            "b=2",
            "d=4");
        Assert.AreEqual("2", reader.GetAttribute(4));
        Assert.AreEqual("4", reader[5]);
        Assert.IsNull(reader.GetAttribute("v2:a"));
        Assert.IsNull(reader.GetAttribute("c", V3));
        Assert.IsFalse(reader.MoveToAttribute("v2:f"));
        Assert.IsFalse(reader.MoveToAttribute("a", V2));
        Assert.IsTrue(reader.MoveToAttribute("b"));
        Assert.IsTrue(reader.MoveToNextAttribute());
        Assert.AreEqual("d", reader.Name);
        Assert.IsFalse(reader.MoveToNextAttribute());
        AssertItems(
            sink.Calls,
            "attribute " + V2 + " a v2 1",
            "attribute " + V3 + " c v3 3",
            "attribute " + V2 + " f v2 5");
    }

    [TestMethod]
    public void IgnoredAttributes_OnAnElementWithoutMceAttributes_AreHidden()
    {
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><c v2:a=\"1\" b=\"2\"/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());

        Assert.AreEqual("c", reader.Name);
        Assert.AreEqual(1, reader.AttributeCount);
        Assert.IsTrue(reader.MoveToFirstAttribute());
        Assert.AreEqual("b", reader.Name);
        AssertItems(sink.Calls, "attribute " + V2 + " a v2 1");
    }

    [TestMethod]
    public void OuterXml_IsTheProcessedView()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\">"
            + "<a v2:x=\"1\" y=\"2\"/><v2:gone/><v2:w><b/>t</v2:w><c/></r>";
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);
        Assert.IsTrue(reader.Read());

        string outer = reader.ReadOuterXml();

        Assert.AreEqual(
            "<r xmlns=\"" + V1 + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\"><a y=\"2\" /><b />t<c /></r>",
            outer);
    }

    // ---- ProcessContent ----

    [TestMethod]
    public void ProcessContentWildcard_UnwrapsEveryElementOfTheNamespace()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:*\">"
            + "<v2:one k=\"1\"><a/></v2:one><v2:two><b/></v2:two></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 b", "0 /r");
        AssertItems(
            sink.Calls,
            "wrapper 0 <v2:one k=\"1\" xmlns:v2=\"" + V2 + "\">",
            "wrapper 1 <v2:two xmlns:v2=\"" + V2 + "\">");
    }

    [TestMethod]
    public void NestedProcessContentWrappers_LiftTheirChildrenToTheShownParent()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:outer\">"
            + "<first/>"
            + "<v2:outer mc:ProcessContent=\"v2:inner\">"
            + "<a/><v2:inner><b><c/></b><v2:skip/><v2:inner><d/></v2:inner></v2:inner><e/>"
            + "</v2:outer>"
            + "<v2:inner><f/></v2:inner>"
            + "<last/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(
            View(reader),
            "0 r",
            "1 first",
            "1 a",
            "1 b",
            "2 c",
            "1 /b",
            "1 d",
            "1 e",
            "1 last",
            "0 /r");

        // The ProcessContent of v2:outer covers its content only, so the v2:inner after it is left out with its child.
        string v2 = " xmlns:v2=\"" + V2 + "\"";
        AssertItems(
            sink.Calls,
            "wrapper 1 <v2:outer mc:ProcessContent=\"v2:inner\" xmlns:mc=\"" + Mc + "\"" + v2 + ">",
            "wrapper 2 <v2:inner" + v2 + ">",
            "element 3 <v2:skip" + v2 + " />",
            "wrapper 3 <v2:inner" + v2 + ">",
            "element 5 <v2:inner" + v2 + "><f xmlns=\"" + V1 + "\" /></v2:inner>");
    }

    [TestMethod]
    public void EmptyWrapper_ShowsNothing()
    {
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\"><a/><v2:w/><b/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 a", "1 b", "0 /r");
        AssertItems(sink.Calls, "wrapper 1 <v2:w" + " xmlns:v2=\"" + V2 + "\">");
    }

    [TestMethod]
    public void ProcessContentOfANamespaceThatIsNotIgnorable_KeepsTheElement()
    {
        string xml = "<r " + Declarations + " mc:ProcessContent=\"v2:w\"><v2:w><a/></v2:w></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        AssertItems(View(reader), "0 r", "1 v2:w", "2 a", "1 /v2:w", "0 /r");
        Assert.IsEmpty(sink.Calls);
    }

    [TestMethod]
    public void LiftedChildren_KeepTheWrappersContext()
    {
        string xml =
            "<r " + Declarations + " xmlns:v3=\"" + V3 + "\" mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\" xml:lang=\"en-US\">"
            + "<v2:w xml:lang=\"de-DE\" xml:space=\"preserve\" mc:Ignorable=\"v3\"><a v3:x=\"1\"/></v2:w><b v3:x=\"2\"/></r>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink, V1);

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("a", reader.Name);
        Assert.AreEqual(1, reader.Depth);
        Assert.AreEqual("de-DE", reader.XmlLang);
        Assert.AreEqual(XmlSpace.Preserve, reader.XmlSpace);
        Assert.AreEqual(0, reader.AttributeCount);

        Assert.IsTrue(reader.Read());
        Assert.AreEqual("b", reader.Name);
        Assert.AreEqual(1, reader.Depth);
        Assert.AreEqual("en-US", reader.XmlLang);
        Assert.AreEqual("2", reader.GetAttribute("x", V3));
        Assert.AreEqual(XmlNodeType.EndElement, NextNodeType(reader));
        Assert.AreEqual(0, reader.Depth);

        Assert.HasCount(2, sink.Calls);
        Assert.AreEqual("attribute " + V3 + " x v3 1", sink.Calls[1]);
    }

    [TestMethod]
    public void Skip_OverAShownElementWithLiftedContent_LandsOnTheNextSibling()
    {
        string xml =
            "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\">"
            + "<a><v2:w><b/></v2:w><v2:gone/></a><c/></r>";
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("a", reader.Name);

        reader.Skip();

        Assert.AreEqual("c", reader.Name);
        Assert.AreEqual(1, reader.Depth);
        Assert.AreEqual(2, reader.Contexts.Depth);
    }

    // ---- Sinks and defaults ----

    [TestMethod]
    public void SetPreservationSink_SwitchesFromTheNextNode()
    {
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:one/><a/><v2:two/><b/><v2:three/></r>";
        var first = new RecordingSink();
        var second = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(xml, scope, first, V1);

        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("a", reader.Name);
        reader.SetPreservationSink(null);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("b", reader.Name);
        reader.SetPreservationSink(second);
        AssertItems(View(reader), "0 /r");

        AssertItems(first.Calls, "element 0 <v2:one xmlns:v2=\"" + V2 + "\" />");
        AssertItems(second.Calls, "element 2 <v2:three xmlns:v2=\"" + V2 + "\" />");
    }

    [TestMethod]
    public void ReaderWithoutAnUnderstoodSet_UnderstandsTheDefaultSet()
    {
        // Neither of the Circles namespaces is in UnderstoodNamespaces.Default, so the ignorable one is left out and its wrapper lifted.
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\"><v2:w v2:a=\"1\"><b/></v2:w></r>";
        using OperationScope scope = NewScope();
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using var reader = new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), scope, PartName);

        AssertItems(View(reader), "0 r", "1 b", "0 /r");
    }

    [TestMethod]
    public void NullUnderstoodSet_IsRejected()
    {
        using OperationScope scope = NewScope();
        using var inner = XmlReader.Create(new StringReader("<r/>"));

        Assert.ThrowsExactly<ArgumentNullException>(() => _ = new MceXmlReader(inner, scope, null!, null, PartName));
    }

    // ---- Depth ----

    [TestMethod]
    public void DepthInsideIgnoredContent_CountsAgainstMaxXmlDepth()
    {
        var diagnostics = new CollectingDiagnosticsSink();
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(diagnostics, limits);
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:x><a>\n<b/></a></v2:x></r>";
        using MceXmlReader reader = Create(xml, scope, new RecordingSink(), V1);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => View(reader));

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(3L, exception.ConfiguredValue);
        Assert.AreEqual(4L, exception.ObservedValue);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(2, exception.Location?.Line);
        Assert.AreEqual(2, exception.Location?.Column);
        CollectionAssert.AreEqual(s_limitExceeded, diagnostics.Diagnostics.Select(static d => d.Code.Value).ToArray());
    }

    [TestMethod]
    public void DepthThroughLiftedWrappers_CountsTheInputDepth()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(limits: limits);
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\" mc:ProcessContent=\"v2:w\"><v2:w><v2:w><a/></v2:w></v2:w></r>";
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => View(reader));

        Assert.AreEqual(4L, exception.ObservedValue);
    }

    [TestMethod]
    public void IgnoredContentAtTheDepthLimit_IsRead()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(limits: limits);
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:x><a/></v2:x><b/></r>";
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        AssertItems(View(reader), "0 r", "1 b", "0 /r");
    }

    // ---- Names that XML reserves ----

    [TestMethod]
    public void IgnoredContentWithAnElementOfTheReservedPrefix_FailsAsACorruptDocumentWithPs0610()
    {
        // <xmlns:x/> is a name that the XML reader accepts and that the writer which copies the ignored element for the sink refuses.
        var diagnostics = new CollectingDiagnosticsSink();
        using OperationScope scope = NewScope(diagnostics);
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:x>\n<xmlns:y/></v2:x><b/></r>";
        using MceXmlReader reader = Create(xml, scope, new RecordingSink(), V1);

        CorruptDocumentException exception = Assert.ThrowsExactly<CorruptDocumentException>(() => View(reader));

        Assert.AreEqual("PS0610", exception.Code.Value);
        Assert.AreEqual(PartName, exception.Location?.PartName);
        Assert.AreEqual(2, exception.Location?.Line);
        Assert.AreEqual(2, exception.Location?.Column);
        Assert.IsNotNull(exception.InnerException, "The refusal of the writer is kept as the cause.");
        Diagnostic diagnostic = diagnostics.Diagnostics.Single();
        Assert.AreEqual("PS0610", diagnostic.Code.Value);
        Assert.AreEqual(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void IgnoredContentWithAnElementOfTheReservedPrefix_WithoutASink_IsLeftOutAsBefore()
    {
        // Without a sink nothing is copied, so there is no writer to refuse the name.
        using OperationScope scope = NewScope();
        string xml = "<r " + Declarations + " mc:Ignorable=\"v2\"><v2:x><xmlns:y/></v2:x><b/></r>";
        using MceXmlReader reader = Create(xml, scope, sink: null, V1);

        AssertItems(View(reader), "0 r", "1 b", "0 /r");
    }

    // ---- Over the safe reader ----

    [TestMethod]
    public void OverTheSafeReader_RemovesIgnoredContent()
    {
        string xml =
            "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\r\n"
            + "<p:sld xmlns:p=\"urn:p\" xmlns:mc=\"" + Mc + "\" xmlns:p14=\"urn:p14\" mc:Ignorable=\"p14\">"
            + "<p:cSld p14:x=\"1\"/><p14:creationId val=\"7\"/></p:sld>";
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using var input = new MemoryStream(Encoding.UTF8.GetBytes(xml));
        using var reader = new MceXmlReader(
            SafeXml.CreateReader(input, SafeXmlReaderOptions.Default, scope, PartName),
            scope,
            static namespaceUri => namespaceUri == "urn:p",
            sink,
            PartName);

        AssertItems(View(reader), "0 p:sld", "1 p:cSld", "0 /p:sld");
        AssertItems(
            sink.Calls,
            "attribute urn:p14 x p14 1",
            "element 1 <p14:creationId val=\"7\" xmlns:p14=\"urn:p14\" />");
    }

    private static List<string> Attributes(MceXmlReader reader)
    {
        var names = new List<string>();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                names.Add(reader.Name + "=" + reader.Value);
            }
            while (reader.MoveToNextAttribute());
        }

        _ = reader.MoveToElement();
        return names;
    }

    private static XmlNodeType NextNodeType(MceXmlReader reader)
    {
        Assert.IsTrue(reader.Read());
        return reader.NodeType;
    }

    // Records what the reader delivers, one line per call.
    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<string> Calls { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Calls.Add("element " + childIndex + " " + rawXml);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Calls.Add("attribute " + namespaceUri + " " + localName + " " + prefix + " " + value);
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Calls.Add("alternate " + childIndex + " " + record.SelectedChoice);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Calls.Add("wrapper " + childIndex + " " + rawStartTag);
        }
    }
}
