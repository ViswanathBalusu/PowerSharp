// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Packaging.Mce;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Pptx.Preservation;

/// <summary>
/// Tests of <see cref="PreservedXmlEmitter"/> (T21.03.02): payloads are written back at their anchors as the text the reader captured, byte for
/// byte; the root declares the prefixes they need; <c>mc:Ignorable</c> lists exactly the ignorable namespaces that the payloads use, together with the
/// writer's own (SR-PPTX-040); and <c>mc:MustUnderstand</c> goes back on the element that carried it, never on the root (SR-PPTX-042). The expected
/// texts are the literal payload texts; the expected declarations and markup-compatibility values are read back from the output with the framework's
/// XML reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPTX-105")]
[Requirement("SR-PPTX-040")]
[Requirement("SR-PPTX-042")]
[Requirement("FR-PPTX-061")]
public sealed class PreservedXmlEmitterTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string V = "urn:test:v";
    private const string W = "urn:test:w";
    private const string X = "urn:test:x";
    private const string U = "urn:test:u";
    private const string Other = "urn:test:other";

    // ---- helpers --------------------------------------------------------------------------------------------------------------------------

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new CollectingDiagnosticsSink()));
    }

    private static PreservedPayload Element(PreservedAnchor anchor, string? namespaceUri, string localName, string text, string? prefix, PreservedNamespace[]? namespaces = null, PreservedMceContext? mce = null)
    {
        // Without declarations given, the text needs the declaration of its own prefix from outside, as when it was read under the root that made it.
        namespaces ??= prefix is null || namespaceUri is null ? [] : [new PreservedNamespace(prefix, namespaceUri)];
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Element, anchor, namespaceUri, localName, text, prefix, namespaces, mce);
    }

    private static PreservedPayload Attribute(string? namespaceUri, string localName, string value, string? prefix, PreservedNamespace[]? namespaces = null, PreservedMceContext? mce = null)
    {
        return PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, namespaceUri, localName, value, prefix, namespaces, mce);
    }

    private static PreservedMceContext Ignorable(params string[] prefixes)
    {
        return new PreservedMceContext(ignorable: prefixes);
    }

    // Writes a slide part: the root p:sld with a and r registered, then a p:cSld for the node "cSld" with its attribute payloads, and the gaps of the
    // slide node around it. The namespaces callback registers more on the root before the emitter starts it.
    private static string Write(
        PreservedXmlEmitter emitter,
        TestNode slide,
        TestNode? cSld = null,
        Action<NamespaceOrder>? namespaces = null,
        OperationScope? scope = null)
    {
        using OperationScope? owned = scope is null ? NewScope() : null;
        var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope ?? owned!, PartName))
        {
            _ = emitter.Plan(slide);
            if (cSld is not null)
            {
                _ = emitter.Plan(cSld);
            }

            var order = new NamespaceOrder("p", P);
            _ = order.UseKnown("a");
            _ = order.UseKnown("r");
            namespaces?.Invoke(order);
            emitter.StartRoot(writer, "sld", order);
            _ = emitter.WriteGap(writer.Writer, slide, 0);
            writer.StartElement("p", "cSld");
            if (cSld is not null)
            {
                _ = emitter.WriteAttributes(writer.Writer, cSld);
            }

            writer.EndElement();
            _ = emitter.WriteGap(writer.Writer, slide, 1);
            writer.EndElement();
            writer.Complete();
        }

        return new UTF8Encoding(false).GetString(stream.ToArray()).TrimStart('\uFEFF');
    }

    // Reads the output and gives the attributes of the first element with the local name, with each prefix resolved where the element stands.
    private static XmlReader ReadTo(string xml, string localName)
    {
        var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == localName)
            {
                return reader;
            }
        }

        reader.Dispose();
        Assert.Fail("No element " + localName + " in the output.");
        return null!;
    }

    // The namespaces that an mc:Ignorable (or mc:MustUnderstand) on the element names, in the order of its tokens.
    private static string[] ResolvedTokens(string xml, string localName, string attribute)
    {
        using XmlReader reader = ReadTo(xml, localName);
        string? value = reader.GetAttribute(attribute, Mc);
        if (value is null)
        {
            return [];
        }

        return value.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(token => reader.LookupNamespace(token) ?? "(undeclared " + token + ")").ToArray();
    }

    private static string? RootAttribute(string xml, string localName, string namespaceUri)
    {
        using XmlReader reader = ReadTo(xml, "sld");
        return reader.GetAttribute(localName, namespaceUri);
    }

    private static string[] RootDeclarations(string xml)
    {
        using XmlReader reader = ReadTo(xml, "sld");
        var declarations = new List<string>();
        if (reader.MoveToFirstAttribute())
        {
            do
            {
                if (reader.NamespaceURI == "http://www.w3.org/2000/xmlns/")
                {
                    declarations.Add(reader.LocalName + "=" + reader.Value);
                }
            }
            while (reader.MoveToNextAttribute());
        }

        return declarations.ToArray();
    }

    private static McePartContext ReadContext(string root, OperationScope scope)
    {
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(root + "</p:sld>")), PartName, ownsStream: true);
        while (reader.Read())
        {
        }

        return reader.Mce.PartContext;
    }

    // ---- element payloads --------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ElementPayload_IsWrittenAsItsTextByteForByte_AtItsGap()
    {
        // Single quotes, extra white space, an entity reference and a comment: a writer that re-serialized the element would change each of them.
        const string Source = "<v:thing  b='2' a=\"1\"><!-- kept --><v:x>&amp;&#65;</v:x></v:thing>";
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), V, "thing", Source, "v", [new PreservedNamespace("v", V)], Ignorable("v")));
        using OperationScope scope = NewScope();
        var emitter = new PreservedXmlEmitter(scope);

        string xml = Write(emitter, slide);

        StringAssert.Contains(xml, "<p:cSld />" + Source + "</p:sld>");
        Assert.AreEqual(1, emitter.PlannedCount);
        CollectionAssert.AreEqual(new[] { V }, ResolvedTokens(xml, "sld", "Ignorable"));
        CollectionAssert.AreEqual(new[] { "p=" + P, "a=" + A, "r=" + R, "mc=" + Mc, "v=" + V }, RootDeclarations(xml));
    }

    [TestMethod]
    public void ElementPayloads_AtTheSameAnchor_KeepTheirOrder_AndGapsComeAfterThenBefore()
    {
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(0), P, "one", "<p:one/>", "p"));
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), P, "three", "<p:three/>", "p"));
        slide.Preserved.Add(Element(PreservedAnchor.AfterChild(0), P, "two", "<p:two/>", "p"));
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), P, "four", "<p:four/>", "p"));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide);

        StringAssert.Contains(xml, "><p:one/><p:cSld /><p:two/><p:three/><p:four/></p:sld>");
    }

    [TestMethod]
    public void PayloadInAKnownNamespace_WithoutContext_AddsNoMarkupCompatibility()
    {
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), P, "extra", "<p:extra n=\"1\"/>", "p"));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide);

        CollectionAssert.AreEqual(new[] { "p=" + P, "a=" + A, "r=" + R }, RootDeclarations(xml));
        Assert.IsNull(RootAttribute(xml, "Ignorable", Mc));
        Assert.DoesNotContain("mc:", xml);
    }

    [TestMethod]
    public void Ignorable_ListsOnlyTheIgnorableNamespacesThatPayloadsUse()
    {
        // The context made v and w ignorable; the payload uses v only, so w is neither listed nor declared (FR-PPTX-061).
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(
            PreservedAnchor.BeforeChild(1), V, "thing", "<v:thing/>", "v", [new PreservedNamespace("v", V), new PreservedNamespace("w", W)], Ignorable("v", "w")));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide);

        Assert.AreEqual("v", RootAttribute(xml, "Ignorable", Mc));
        CollectionAssert.AreEqual(new[] { "p=" + P, "a=" + A, "r=" + R, "mc=" + Mc, "v=" + V }, RootDeclarations(xml));
    }

    [TestMethod]
    public void Ignorable_WithoutReadContext_IsAlphabetical_AndHoldsTheWritersOwn()
    {
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(0), W, "b", "<w:b/>", "w", [new PreservedNamespace("w", W)], Ignorable("w")));
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), V, "a", "<v:a/>", "v", [new PreservedNamespace("v", V)], Ignorable("v")));
        var emitter = new PreservedXmlEmitter(NewScope());
        emitter.UseIgnorable("x", X);

        string xml = Write(emitter, slide, namespaces: order => order.Use("x", X));

        Assert.AreEqual("v w x", RootAttribute(xml, "Ignorable", Mc));
    }

    [TestMethod]
    public void Ignorable_WithReadContext_KeepsTheOrderOfThePartAsRead_ThenAddsNewTokens()
    {
        using OperationScope scope = NewScope();
        McePartContext read = ReadContext(
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:w=\"" + W + "\" xmlns:v=\"" + V + "\" mc:Ignorable=\"w v\">", scope);
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(0), V, "a", "<v:a/>", "v", [new PreservedNamespace("v", V)], Ignorable("w", "v")));
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), W, "b", "<w:b/>", "w", [new PreservedNamespace("w", W)], Ignorable("w", "v")));
        var emitter = new PreservedXmlEmitter(scope, read, PartName);
        emitter.UseIgnorable("x", X);

        string xml = Write(emitter, slide, namespaces: order => order.Use("x", X), scope: scope);

        Assert.AreEqual("w v x", RootAttribute(xml, "Ignorable", Mc));
    }

    [TestMethod]
    public void ElementPayload_WhosePrefixTheRootBindsElsewhere_DeclaresItOnItsOwnStartTag()
    {
        // The root binds v to another namespace; the payload's text names v without declaring it (the declaration was on the source root).
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), V, "thing", "<v:thing a=\"1\"><v:x/></v:thing>", "v", [new PreservedNamespace("v", V)], Ignorable("v")));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide, namespaces: order => order.Use("v", Other));

        StringAssert.Contains(xml, "<v:thing xmlns:v=\"" + V + "\" a=\"1\"><v:x/></v:thing>");
        using (XmlReader reader = ReadTo(xml, "thing"))
        {
            Assert.AreEqual(V, reader.NamespaceURI);
        }

        // mc:Ignorable still names V, under a prefix that the root binds to it.
        CollectionAssert.AreEqual(new[] { V }, ResolvedTokens(xml, "sld", "Ignorable"));
    }

    [TestMethod]
    public void ElementPayload_ThatDeclaresItsPrefixItself_IsNotChanged_WhenTheRootBindsItElsewhere()
    {
        const string Source = "<v:thing xmlns:v=\"urn:test:v\"/>";
        var slide = new TestNode("slide");
        slide.Preserved.Add(Element(PreservedAnchor.BeforeChild(1), V, "thing", Source, "v"));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide, namespaces: order => order.Use("v", Other));

        StringAssert.Contains(xml, "<p:cSld />" + Source + "</p:sld>");
    }

    // ---- attribute payloads -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void AttributePayloads_GoIntoTheStartTagOfTheirElement_InOrder()
    {
        var slide = new TestNode("slide");
        var cSld = new TestNode("cSld");
        cSld.Preserved.Add(Attribute(U, "foo", "a<\"&", "u", [new PreservedNamespace("u", U)], Ignorable("u")));
        cSld.Preserved.Add(Attribute(null, "bar", "x", null));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide, cSld);

        StringAssert.Contains(xml, "<p:cSld u:foo=\"a&lt;&quot;&amp;\" bar=\"x\" />");
        Assert.AreEqual("u", RootAttribute(xml, "Ignorable", Mc));
        CollectionAssert.AreEqual(new[] { "p=" + P, "a=" + A, "r=" + R, "mc=" + Mc, "u=" + U }, RootDeclarations(xml));
    }

    [TestMethod]
    public void AttributePayload_WhosePrefixTheRootBindsElsewhere_IsRenamed_AndDeclaredOnItsElement()
    {
        var slide = new TestNode("slide");
        var cSld = new TestNode("cSld");
        cSld.Preserved.Add(Attribute(U, "foo", "1", "u", [new PreservedNamespace("u", U)]));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide, cSld, order => order.Use("u", Other));

        StringAssert.Contains(xml, "<p:cSld xmlns:u1=\"" + U + "\" u1:foo=\"1\" />");
        using XmlReader reader = ReadTo(xml, "cSld");
        Assert.AreEqual("1", reader.GetAttribute("foo", U));
    }

    [TestMethod]
    public void AttributePayloads_OfTheSameName_AreWrittenOnce_WithTheFirstValue()
    {
        // Two payloads without a namespace and two in one namespace with different prefixes; XML allows each name once on an element.
        var element = new TestNode("cSld");
        element.Preserved.Add(Attribute(null, "na", "1", null));
        element.Preserved.Add(Attribute("urn:e", "na", "2", "e", [new PreservedNamespace("e", "urn:e")]));
        element.Preserved.Add(Attribute(null, "na", "3", null));
        element.Preserved.Add(Attribute("urn:e", "na", "4", "f", [new PreservedNamespace("f", "urn:e")]));

        string xml = Write(new PreservedXmlEmitter(NewScope()), new TestNode("slide"), element);

        XElement written = XDocument.Parse(xml).Descendants(XName.Get("cSld", P)).Single();
        Assert.AreEqual("1", (string?)written.Attribute("na"));
        Assert.AreEqual("2", (string?)written.Attribute(XName.Get("na", "urn:e")));
        Assert.AreEqual(2, written.Attributes().Count(static attribute => !attribute.IsNamespaceDeclaration));
    }

    [TestMethod]
    public void MustUnderstand_OfAKnownElement_GoesBackOnTheElement_NotOnTheRoot()
    {
        // Read: the recorder keeps the element's own mc:MustUnderstand as an attribute payload of its node (SR-PPTX-042).
        string source =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:mc=\"" + Mc + "\" xmlns:a=\"" + A + "\">"
            + "<p:cSld mc:MustUnderstand=\"a\"/></p:sld>";
        using OperationScope scope = NewScope();
        var slide = new TestNode("slide");
        var cSld = new TestNode("cSld");
        var context = new PptxReadContext(scope);
        using (PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(source)), PartName, ownsStream: true))
        {
            var recorder = new PreservedXmlRecorder(reader, slide, scope);
            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "cSld")
                {
                    using PreservedXmlRecorder.FrameScope frame = recorder.Enter(cSld);
                    Assert.AreEqual(1, recorder.RecordUnknownAttributes(static (ns, local) => false));
                }
            }

            recorder.Complete();
        }

        PreservedPayload mustUnderstand = cSld.Preserved.Single();
        Assert.AreEqual(Mc, mustUnderstand.NamespaceUri);
        Assert.AreEqual("MustUnderstand", mustUnderstand.LocalName);
        Assert.AreEqual("a", mustUnderstand.Text);

        // Write: on p:cSld, with a declared, and no mc:MustUnderstand on the root.
        var emitter = new PreservedXmlEmitter(scope);
        string xml = Write(emitter, slide, cSld, scope: scope);

        Assert.IsNull(RootAttribute(xml, "MustUnderstand", Mc));
        CollectionAssert.AreEqual(new[] { A }, ResolvedTokens(xml, "cSld", "MustUnderstand"));
    }

    // ---- what is not written, and misuse -----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void ProcessContentWrapper_AndPayloadsOfOtherFormats_AreNotWritten()
    {
        var slide = new TestNode("slide");
        slide.Preserved.Add(PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.ProcessContentWrapper, PreservedAnchor.BeforeChild(1), V, "wrap", "<v:wrap>", "v", [new PreservedNamespace("v", V)], Ignorable("v")));
        slide.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Odf, PreservedKind.Element, PreservedAnchor.BeforeChild(1), "urn:odf", "x", "<o:x xmlns:o=\"urn:odf\"/>", "o"));
        var emitter = new PreservedXmlEmitter(NewScope());

        string xml = Write(emitter, slide);

        Assert.AreEqual(0, emitter.PlannedCount);
        StringAssert.EndsWith(xml, "<p:cSld /></p:sld>");
        Assert.IsNull(RootAttribute(xml, "Ignorable", Mc));
    }

    [TestMethod]
    public void UnplannedPayload_AndPlanningAfterTheRoot_Throw()
    {
        using OperationScope scope = NewScope();
        var emitter = new PreservedXmlEmitter(scope);
        PreservedPayload payload = Element(PreservedAnchor.BeforeChild(0), P, "x", "<p:x/>", "p");
        using var writer = new PptxXmlWriter(new MemoryStream(), scope, PartName);

        Assert.ThrowsExactly<InvalidOperationException>(() => emitter.WritePayload(writer.Writer, payload));
        emitter.StartRoot(writer, "sld", new NamespaceOrder("p", P));

        Assert.IsTrue(emitter.IsRootWritten);
        Assert.ThrowsExactly<InvalidOperationException>(() => emitter.WritePayload(writer.Writer, payload));
        Assert.ThrowsExactly<InvalidOperationException>(() => emitter.Plan(payload));
        Assert.ThrowsExactly<InvalidOperationException>(() => emitter.StartRoot(writer, "sld", new NamespaceOrder("p", P)));
    }

    [TestMethod]
    public void MalformedPayloadText_IsRefusedWhenPlanned()
    {
        var emitter = new PreservedXmlEmitter(NewScope());

        Assert.ThrowsExactly<ArgumentException>(() => emitter.Plan(Element(PreservedAnchor.BeforeChild(0), V, "x", "<v:x>", "v", [new PreservedNamespace("v", V)])));
    }

    [TestMethod]
    public void WritePreserved_HasTheShapeOfTheExtensionListPayloadWriter()
    {
        const string Source = "<p:ext uri=\"{00000000-0000-0000-0000-000000000001}\"><v:data xmlns:v=\"urn:test:v\"/></p:ext>";
        var extension = PreservedPayload.CreateXml(
            PreservedFormat.Ooxml, PreservedKind.Extension, PreservedAnchor.ExtensionList, P, "ext", Source, "p", [new PreservedNamespace("p", P)], extensionUri: "{00000000-0000-0000-0000-000000000001}");
        using OperationScope scope = NewScope();
        var emitter = new PreservedXmlEmitter(scope);
        Assert.IsTrue(emitter.Plan(extension));
        var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, PartName))
        {
            emitter.StartRoot(writer, "sld", new NamespaceOrder("p", P));
            writer.StartElement("p", "extLst");
            var write = new PptxPreservedPayloadWriter(emitter.WritePreserved);
            write(writer, extension);
            writer.EndElement();
            writer.EndElement();
            writer.Complete();
        }

        StringAssert.EndsWith(Encoding.UTF8.GetString(stream.ToArray()), "<p:extLst>" + Source + "</p:extLst></p:sld>");
    }

    // ---- round trip and determinism -----------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void RecordedPayloads_ReadBackFromTheOutput_HaveTheSameText()
    {
        string source =
            "<p:sld xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:v=\"" + V + "\" mc:Ignorable=\"v\">"
            + "<v:first  k='1'/><p:cSld/><v:second><v:in>t</v:in></v:second><p:extra/></p:sld>";
        using OperationScope scope = NewScope();
        TestNode first = Record(source, scope);
        Assert.HasCount(3, first.Preserved);

        string written = Write(new PreservedXmlEmitter(scope), first, scope: scope);
        TestNode second = Record(written, scope);

        CollectionAssert.AreEqual(first.Preserved.Select(static p => p.Text).ToArray(), second.Preserved.Select(static p => p.Text).ToArray());
        CollectionAssert.AreEqual(first.Preserved.Select(static p => p.Anchor).ToArray(), second.Preserved.Select(static p => p.Anchor).ToArray());
        Assert.AreEqual("v", RootAttribute(written, "Ignorable", Mc));
        Assert.AreEqual(written, Write(new PreservedXmlEmitter(scope), first, scope: scope));
    }

    // Records the children of the slide's root other than p:cSld into a node.
    private static TestNode Record(string xml, OperationScope scope)
    {
        var node = new TestNode("slide");
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, node, scope);
        var table = new PptxElementHandlerTable([new PptxElementHandlerRow([PartKind.Slide], null, "cSld", 7, static (_, _, _) => { })]);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "sld"))
        {
        }

        _ = table.ReadChildren(context, reader, PartKind.Slide, node, recorder.UnhandledChild);
        while (reader.Read())
        {
        }

        recorder.Complete();
        return node;
    }
}
