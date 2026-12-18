// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Packaging.Tests.Mce;

/// <summary>
/// Tests of <see cref="MceXmlReader.ReadRawElement"/> (T21.03.01): an element of the processed view read as the raw XML of the input, with the
/// attributes the processed view hides and its content unprocessed, the scope of its parent, and the reader left at its end so that reading goes
/// on with the node after it. The documents are written by hand and the expected attributes, deliveries and positions are read off them.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-020")]
[Requirement("FR-PPTX-100")]
public sealed class RawElementTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string R = "urn:test:r";
    private const string V = "urn:test:v";
    private const string W = "urn:test:w";

    private const string Root = "<r xmlns=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:v=\"" + V + "\" xmlns:q=\"" + R + "\" mc:Ignorable=\"v\">";

    // b carries an attribute in an ignored namespace and markup-compatibility attributes of its own; inside it are an ignored element, an element
    // that its own mc:Ignorable makes ignorable, and a block. After it come an ignored element and a known one.
    private const string Document =
        Root
        + "<a/>"
        + "<b v:x=\"1\" mc:Ignorable=\"w\" mc:MustUnderstand=\"q\" xmlns:w=\"" + W + "\">"
        + "<v:i/><w:j/>"
        + "<mc:AlternateContent><mc:Choice Requires=\"v\"><c/></mc:Choice><mc:Fallback><d/></mc:Fallback></mc:AlternateContent>"
        + "</b>"
        + "<v:k/>"
        + "<e/>"
        + "</r>";

    private static OperationScope NewScope(ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static MceXmlReader Create(string xml, OperationScope scope, IMcePreservationSink? sink)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(R) };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink, scope, PartName);
    }

    private static void MoveTo(XmlReader reader, string localName)
    {
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
            {
                return;
            }
        }

        Assert.Fail("No element " + localName + " in the processed view.");
    }

    // The attributes of the root element of a fragment, other than namespace declarations, as {namespace}local=value in document order.
    private static string[] RootAttributes(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment });
        _ = reader.MoveToContent();
        var attributes = new List<string>();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (reader.NamespaceURI != "http://www.w3.org/2000/xmlns/")
                {
                    attributes.Add("{" + reader.NamespaceURI + "}" + reader.LocalName + "=" + reader.Value);
                }
            }
            while (reader.MoveToNextAttribute());
        }

        return [.. attributes];
    }

    // The elements of a fragment in document order as {namespace}local.
    private static string[] Elements(string xml)
    {
        using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { ConformanceLevel = ConformanceLevel.Fragment });
        var names = new List<string>();
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element)
            {
                names.Add("{" + reader.NamespaceURI + "}" + reader.LocalName);
            }
        }

        return [.. names];
    }

    [TestMethod]
    public void ReadRawElement_KeepsTheAttributesTheProcessedViewHides()
    {
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Document, scope, sink);
        MoveTo(reader, "b");

        // The processed view shows no attribute of b: v:x is ignored, the others are markup compatibility or declarations.
        Assert.IsNull(reader.GetAttribute("x", V));
        string xml = reader.ReadRawElement(out _);

        string[] expected = ["{" + V + "}x=1", "{" + Mc + "}Ignorable=w", "{" + Mc + "}MustUnderstand=q"];
        CollectionAssert.AreEqual(expected, RootAttributes(xml));
    }

    [TestMethod]
    public void ReadRawElement_KeepsTheContentUnprocessed_AndTheSinkReceivesNothingOfIt()
    {
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Document, scope, sink);
        MoveTo(reader, "b");
        int deliveriesBefore = sink.Events.Count;

        string xml = reader.ReadRawElement(out _);

        string[] expected =
        [
            "{" + R + "}b",
            "{" + V + "}i",
            "{" + W + "}j",
            "{" + Mc + "}AlternateContent",
            "{" + Mc + "}Choice",
            "{" + R + "}c",
            "{" + Mc + "}Fallback",
            "{" + R + "}d",
        ];
        CollectionAssert.AreEqual(expected, Elements(xml));
        Assert.HasCount(deliveriesBefore, sink.Events);
    }

    [TestMethod]
    public void ReadRawElement_LeavesTheReaderOnTheEndTag_AndReadingGoesOnAfterTheElement()
    {
        var sink = new RecordingSink();
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Document, scope, sink);
        MoveTo(reader, "b");

        _ = reader.ReadRawElement(out _);

        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("b", reader.LocalName);
        Assert.AreEqual(1, reader.Depth);

        // The ignored v:k follows a and b among the shown children of r: its child index is 2.
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("e", reader.LocalName);
        Assert.AreEqual(1, reader.Depth);
        Assert.AreEqual("ignored {" + V + "}k at 2", sink.Events[^1]);

        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.EndElement, reader.NodeType);
        Assert.AreEqual("r", reader.LocalName);
        Assert.IsFalse(reader.Read());
    }

    [TestMethod]
    public void ReadRawElement_GivesTheScopeOfTheParent_WithTheElementsOwnMustUnderstand()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Document, scope, new RecordingSink());
        MoveTo(reader, "b");

        _ = reader.ReadRawElement(out MceScope mce);

        // The root makes v ignorable; b's own mc:Ignorable (w) is in its text, not in the scope where it goes back.
        CollectionAssert.AreEqual(new[] { "v=" + V }, mce.Ignorable.Select(static p => p.Key + "=" + p.Value).ToArray());
        CollectionAssert.AreEqual(new[] { "q=" + R }, mce.MustUnderstand.Select(static p => p.Key + "=" + p.Value).ToArray());
    }

    [TestMethod]
    public void ReadRawElement_OnAnEmptyElement_StaysOnIt_AndReadingGoesOn()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Document, scope, new RecordingSink());
        MoveTo(reader, "a");

        string xml = reader.ReadRawElement(out _);

        CollectionAssert.AreEqual(new[] { "{" + R + "}a" }, Elements(xml));
        Assert.AreEqual(XmlNodeType.Element, reader.NodeType);
        Assert.AreEqual("a", reader.LocalName);
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("b", reader.LocalName);
    }

    [TestMethod]
    public void ReadRawElement_OnAnAttribute_ReadsItsElement()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Root + "<a n=\"1\"><f/></a></r>", scope, new RecordingSink());
        MoveTo(reader, "a");
        Assert.IsTrue(reader.MoveToFirstAttribute());

        string xml = reader.ReadRawElement(out _);

        CollectionAssert.AreEqual(new[] { "{" + R + "}a", "{" + R + "}f" }, Elements(xml));
    }

    [TestMethod]
    public void ReadRawElement_NotOnAnElement_Throws()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = Create(Root + "<a>text</a></r>", scope, new RecordingSink());
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => reader.ReadRawElement(out _));
        MoveTo(reader, "a");
        Assert.IsTrue(reader.Read());
        Assert.AreEqual(XmlNodeType.Text, reader.NodeType);

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => reader.ReadRawElement(out _));
    }

    [TestMethod]
    public void ReadRawElement_CountsTheDepthOfTheContent()
    {
        // The root is at depth 1 and a at depth 2; the limit of 3 lets f in and fails on g.
        ResourceLimits limits = ResourceLimits.Server with { MaxXmlDepth = 3 };
        using OperationScope scope = NewScope(limits);
        using MceXmlReader reader = Create(Root + "<a><f><g/></f></a></r>", scope, new RecordingSink());
        MoveTo(reader, "a");

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => reader.ReadRawElement(out _));

        Assert.AreEqual(LimitIds.MaxXmlDepth, exception.LimitId);
        Assert.AreEqual(4L, exception.ObservedValue);
    }

    private sealed class RecordingSink : IMcePreservationSink
    {
        public List<string> Events { get; } = [];

        public void OnIgnoredElement(string rawXml, int childIndex)
        {
            Events.Add("ignored " + Elements(rawXml)[0] + " at " + childIndex);
        }

        public void OnIgnoredAttribute(string namespaceUri, string localName, string prefix, string value)
        {
            Events.Add("attribute {" + namespaceUri + "}" + localName);
        }

        public void OnAlternateContent(AlternateContentRecord record, int childIndex)
        {
            Events.Add("block at " + childIndex);
        }

        public void OnProcessContentWrapper(string rawStartTag, int childIndex)
        {
            Events.Add("wrapper at " + childIndex);
        }
    }
}
