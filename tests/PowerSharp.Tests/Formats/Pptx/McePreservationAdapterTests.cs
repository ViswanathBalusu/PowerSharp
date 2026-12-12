// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx;

/// <summary>
/// Tests of <see cref="McePreservationAdapter"/> (T06.03.05): what the MCE reader leaves out of the processed view, and every
/// <c>mc:AlternateContent</c> block, becomes a <see cref="PreservedPayload"/> of the current model node, with its anchor, the namespace
/// declarations it needs from outside its text and the markup-compatibility context where it goes back. Expected namespaces and contexts
/// are read off the input documents by hand.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PKG-232")]
[Requirement("FR-PKG-233")]
[Requirement("FR-PKG-236")]
[Requirement("FR-PKG-240")]
[Requirement("FR-PKG-241")]
public sealed class McePreservationAdapterTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string P = "urn:test:p";
    private const string V2 = "urn:test:v2";
    private const string V3 = "urn:test:v3";
    private const string V4 = "urn:test:v4";

    private const string Root =
        "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\" xmlns:v3=\"" + V3 + "\" xmlns:v4=\"" + V4 + "\""
        + " mc:Ignorable=\"v2 v3\" mc:ProcessContent=\"v2:w\" mc:PreserveElements=\"v2:keep\">";

    private const string Document =
        Root
        + "<p:a v2:k=\"1\"/>"
        + "<v2:x mc:Ignorable=\"v4\"><v4:y/></v2:x>"
        + "<v2:w mc:Ignorable=\"v4\"><p:b/></v2:w>"
        + "<mc:AlternateContent><mc:Choice Requires=\"v3\"><p:c/></mc:Choice><mc:Fallback><p:d/></mc:Fallback></mc:AlternateContent>"
        + "</p:sld>";

    private static readonly string[] s_rootIgnorable = ["v2", "v3"];
    private static readonly string[] s_rootProcessContent = ["v2:w"];
    private static readonly string[] s_rootPreserveElements = ["v2:keep"];

    private static OperationScope NewScope(CollectingDiagnosticsSink? diagnostics = null, ResourceLimits? limits = null)
    {
        return new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(diagnostics ?? new CollectingDiagnosticsSink()));
    }

    private static MceXmlReader CreateReader(string xml, OperationScope scope)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        var options = new MceOptions { Understood = UnderstoodNamespaces.Default.With(P) };
        return new MceXmlReader(XmlReader.Create(new StringReader(xml), settings), options, sink: null, scope, PartName);
    }

    // Reads the document with an adapter on one node; returns the names of the processed view.
    private static List<string> ReadInto(string xml, TestNode node, OperationScope scope)
    {
        using MceXmlReader reader = CreateReader(xml, scope);
        var adapter = new McePreservationAdapter(reader, node, scope, PartName);
        reader.SetPreservationSink(adapter);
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

    private static string[] Declarations(PreservedPayload payload)
    {
        return payload.Namespaces.Select(static n => n.Prefix + "=" + n.NamespaceUri).ToArray();
    }

    private static void AssertItems(IEnumerable<string> actual, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, actual.ToArray());
    }

    private static void AssertRootContext(PreservedMceContext? mce, int? selectedChoice)
    {
        Assert.IsNotNull(mce);
        CollectionAssert.AreEqual(s_rootIgnorable, mce.Ignorable.ToArray());
        CollectionAssert.AreEqual(s_rootProcessContent, mce.ProcessContent.ToArray());
        Assert.IsEmpty(mce.MustUnderstand);
        CollectionAssert.AreEqual(s_rootPreserveElements, mce.PreserveElements.ToArray());
        Assert.IsEmpty(mce.PreserveAttributes);
        Assert.AreEqual(selectedChoice, mce.SelectedChoice);
    }

    // ---- Payloads ----

    [TestMethod]
    public void EveryDelivery_BecomesAPayloadOfTheNode_InDocumentOrder()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();

        AssertItems(ReadInto(Document, node, scope), "p:sld", "p:a", "p:b", "p:d");

        AssertItems(
            node.Preserved.Select(static p => p.Kind + " " + p.Prefix + ":" + p.LocalName + " " + p.Anchor),
            "Attribute v2:k Attributes",
            "Element v2:x BeforeChild(1)",
            "ProcessContentWrapper v2:w BeforeChild(1)",
            "AlternateContent mc:AlternateContent BeforeChild(2)");
        Assert.IsTrue(node.Preserved.All(static p => p.Format == PreservedFormat.Ooxml));
    }

    [TestMethod]
    public void Attribute_KeepsItsValueAndDeclaresItsPrefix()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(Document, node, scope);

        PreservedPayload attribute = node.Preserved.GetOfKind(PreservedAnchorKind.Attributes).Single();

        Assert.AreEqual(V2, attribute.NamespaceUri);
        Assert.AreEqual("1", attribute.Text);
        AssertItems(Declarations(attribute), "v2=" + V2, "v3=" + V3);
        AssertRootContext(attribute.Mce, selectedChoice: null);
    }

    [TestMethod]
    public void IgnoredElement_DeclaresThePrefixesItsMceValuesTakeFromOutside()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(Document, node, scope);

        PreservedPayload element = node.Preserved.Single(static p => p.Kind == PreservedKind.Element);

        Assert.AreEqual(V2, element.NamespaceUri);
        Assert.StartsWith("<v2:x ", element.Text);
        Assert.EndsWith("</v2:x>", element.Text);
        Assert.Contains("mc:Ignorable=\"v4\"", element.Text);

        // v4 of its own mc:Ignorable is declared further out; v2 and v3 are the prefixes of the context. Its own mc:Ignorable is in its text,
        // not in its context.
        AssertItems(Declarations(element), "v4=" + V4, "v2=" + V2, "v3=" + V3);
        AssertRootContext(element.Mce, selectedChoice: null);
    }

    [TestMethod]
    public void Wrapper_KeepsItsStartTag()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(Document, node, scope);

        PreservedPayload wrapper = node.Preserved.Single(static p => p.Kind == PreservedKind.ProcessContentWrapper);

        Assert.StartsWith("<v2:w ", wrapper.Text);
        Assert.EndsWith(">", wrapper.Text);
        Assert.DoesNotContain("</v2:w>", wrapper.Text);
        AssertItems(Declarations(wrapper), "v4=" + V4, "v2=" + V2, "v3=" + V3);
        AssertRootContext(wrapper.Mce, selectedChoice: null);
    }

    [TestMethod]
    public void AlternateContent_KeepsTheWholeBlockAndTheSelectedChoice()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(Document, node, scope);

        PreservedPayload block = node.Preserved.Single(static p => p.Kind == PreservedKind.AlternateContent);

        Assert.AreEqual(Mc, block.NamespaceUri);
        Assert.StartsWith("<mc:AlternateContent ", block.Text);
        Assert.Contains("<mc:Choice Requires=\"v3\"><p:c /></mc:Choice><mc:Fallback><p:d /></mc:Fallback></mc:AlternateContent>", block.Text);

        // The declarations in scope at the block, by prefix.
        AssertItems(Declarations(block), "mc=" + Mc, "p=" + P, "v2=" + V2, "v3=" + V3, "v4=" + V4);
        AssertRootContext(block.Mce, selectedChoice: PreservedMceContext.FallbackChoice);
    }

    [TestMethod]
    public void AlternateContentOutsideAnyMceValue_HasAContextWithTheSelectedChoiceOnly()
    {
        string xml =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\"><mc:AlternateContent><mc:Choice Requires=\"p\"><p:c/></mc:Choice></mc:AlternateContent></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(xml, node, scope);

        PreservedPayload block = node.Preserved.Single();

        Assert.IsNotNull(block.Mce);
        Assert.AreEqual(0, block.Mce.SelectedChoice);
        Assert.IsEmpty(block.Mce.Ignorable);
        AssertItems(Declarations(block), "mc=" + Mc, "p=" + P);
    }

    [TestMethod]
    public void TokensOfARedefinedPrefix_KeepTheInnermostBinding()
    {
        string xml =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\" mc:Ignorable=\"v2\">"
            + "<p:t xmlns:v2=\"" + V3 + "\" mc:Ignorable=\"v2\"><v2:x/></p:t></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(xml, node, scope);

        PreservedPayload element = node.Preserved.Single();

        Assert.AreEqual(V3, element.NamespaceUri);
        Assert.IsNotNull(element.Mce);
        AssertItems(element.Mce.Ignorable, "v2");
        AssertItems(Declarations(element), "v2=" + V3);
    }

    [TestMethod]
    public void PreserveAttributesAndMustUnderstand_AreKeptInTheContext()
    {
        string xml =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:v2=\"" + V2 + "\" mc:Ignorable=\"v2\" mc:PreserveAttributes=\"v2:k plain\">"
            + "<p:a mc:MustUnderstand=\"p\" v2:k=\"1\"/></p:sld>";
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        _ = ReadInto(xml, node, scope);

        PreservedPayload attribute = node.Preserved.Single();

        Assert.IsNotNull(attribute.Mce);
        AssertItems(attribute.Mce.PreserveAttributes, "v2:k", "plain");
        AssertItems(attribute.Mce.MustUnderstand, "p");
        AssertItems(Declarations(attribute), "v2=" + V2, "p=" + P);
    }

    // ---- Target ----

    [TestMethod]
    public void SetTarget_SendsLaterPayloadsToTheNewNode_WithTheChildIndexMapped()
    {
        var first = new TestNode("first");
        var second = new TestNode("second");
        using OperationScope scope = NewScope();
        using MceXmlReader reader = CreateReader(Document, scope);
        var adapter = new McePreservationAdapter(reader, first, scope, PartName);
        reader.SetPreservationSink(adapter);

        // p:sld, then p:a, whose ignored attribute goes to the first node.
        Assert.IsTrue(reader.Read());
        Assert.IsTrue(reader.Read());
        Assert.AreEqual("p:a", reader.Name);
        adapter.SetTarget(second, static index => index + 10);
        while (reader.Read())
        {
        }

        Assert.AreSame(second, adapter.Target);
        AssertItems(first.Preserved.Select(static p => p.Kind + " " + p.Anchor), "Attribute Attributes");
        AssertItems(
            second.Preserved.Select(static p => p.Kind + " " + p.Anchor),
            "Element BeforeChild(11)",
            "ProcessContentWrapper BeforeChild(11)",
            "AlternateContent BeforeChild(12)");
    }

    [TestMethod]
    public void Constructor_RejectsNulls()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = CreateReader(Document, scope);
        var node = new TestNode("n");

        Assert.ThrowsExactly<ArgumentNullException>(() => new McePreservationAdapter(null!, node, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McePreservationAdapter(reader, null!, scope));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McePreservationAdapter(reader, node, null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => new McePreservationAdapter(reader, node, scope).SetTarget(null!));
    }

    [TestMethod]
    public void MalformedRawXml_IsRejected()
    {
        using OperationScope scope = NewScope();
        using MceXmlReader reader = CreateReader(Document, scope);
        var node = new TestNode("n");
        var adapter = new McePreservationAdapter(reader, node, scope);

        Assert.ThrowsExactly<ArgumentException>(() => adapter.OnIgnoredElement("<v2:x>", 0));
        Assert.ThrowsExactly<ArgumentException>(() => adapter.OnIgnoredElement("text only", 0));
        Assert.IsFalse(node.HasPreserved);
    }

    // ---- Limit ----

    [TestMethod]
    public void PreservedBytes_CountTheUtf8SizeOfEveryPayload()
    {
        var node = new TestNode("slide");
        using OperationScope scope = NewScope();
        using MceXmlReader reader = CreateReader(Document, scope);
        var adapter = new McePreservationAdapter(reader, node, scope, PartName);
        reader.SetPreservationSink(adapter);
        while (reader.Read())
        {
        }

        long expected = node.Preserved.Sum(static p => (long)System.Text.Encoding.UTF8.GetByteCount(p.Text!));
        Assert.AreEqual(expected, adapter.PreservedBytes);
        Assert.AreEqual(node.Preserved.TotalBytes, adapter.PreservedBytes);
    }

    [TestMethod]
    public void MaxPreservedBytesPerPart_FailsThePayloadThatExceedsIt()
    {
        // The attribute value "1" is one byte; the ignored element after it is far larger than the rest of the budget.
        ResourceLimits limits = ResourceLimits.Server with { MaxPreservedBytesPerPart = 8 };
        var diagnostics = new CollectingDiagnosticsSink();
        var node = new TestNode("slide");
        using OperationScope scope = NewScope(diagnostics, limits);

        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => ReadInto(Document, node, scope));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
        Assert.AreEqual(8L, exception.ConfiguredValue);
        Assert.IsGreaterThan(8L, exception.ObservedValue);
        AssertItems(diagnostics.Diagnostics.Select(static d => d.Code.Value), "PS0511");
        AssertItems(node.Preserved.Select(static p => p.Kind.ToString()), "Attribute");
    }
}
