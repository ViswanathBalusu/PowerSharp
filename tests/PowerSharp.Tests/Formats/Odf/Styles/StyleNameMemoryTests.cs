// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Model;

namespace PowerSharp.Tests.Formats.Odf.Styles;

/// <summary>
/// Tests of <see cref="StyleNameMemory"/> (T23.03.05, FR-ODP-058): the style names an element used are kept as <c>Odf</c> attribute payloads of its model
/// node, named after the attribute that carried them, so the writer can read them back and reuse them (FR-ODP-371). The expected payload fields are the
/// ones the preservation model defines for an attribute (spec 01 section 6.4).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ODP-058")]
public sealed class StyleNameMemoryTests
{
    private const string Draw = "urn:oasis:names:tc:opendocument:xmlns:drawing:1.0";
    private const string Text = "urn:oasis:names:tc:opendocument:xmlns:text:1.0";

    private sealed class Run : IDisposable
    {
        public Run(ResourceLimits? limits = null)
        {
            Sink = new CollectingDiagnosticsSink();
            Scope = new OperationScope(limits ?? ResourceLimits.Server, new DiagnosticsReporter(Sink));
            Memory = new StyleNameMemory(Scope, "content.xml");
        }

        public CollectingDiagnosticsSink Sink { get; }

        public OperationScope Scope { get; }

        public StyleNameMemory Memory { get; }

        public void Dispose()
        {
            Scope.Dispose();
        }
    }

    [TestMethod]
    public void RecordShape_KeepsEachNameAsAnAttributePayload()
    {
        using var run = new Run();
        var node = new TestNode("shape");

        int count = run.Memory.RecordShape(node, new OdfShapeStyleRefs("pr1", "gr3", "P7", OdfStyleSource.Content));

        Assert.AreEqual(3, count);
        Assert.AreEqual(3, node.Preserved.Count);
        PreservedPayload graphic = node.Preserved.Single(static p => p.LocalName == "style-name" && p.NamespaceUri == Draw);
        Assert.AreEqual(PreservedFormat.Odf, graphic.Format);
        Assert.AreEqual(PreservedKind.Attribute, graphic.Kind);
        Assert.AreEqual(PreservedAnchor.Attributes, graphic.Anchor);
        Assert.AreEqual("gr3", graphic.Text);
        Assert.AreEqual("draw", graphic.Prefix);
        Assert.AreEqual(new PreservedNamespace("draw", Draw), graphic.Namespaces.Single());
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Presentation, "style-name", out string presentation));
        Assert.AreEqual("pr1", presentation);
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Draw, "text-style-name", out string textStyle));
        Assert.AreEqual("P7", textStyle);
    }

    [TestMethod]
    public void RecordParagraph_KeepsTheStyleTheClassesAndTheConditionalName()
    {
        using var run = new Run();
        var node = new TestNode("p");

        int count = run.Memory.RecordParagraph(node, new OdfParagraphStyleRefs("P2", "Cls1 Cls2", "Cond", OdfStyleSource.Content));

        Assert.AreEqual(3, count);
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Text, "style-name", out string style));
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Text, "class-names", out string classes));
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Text, "cond-style-name", out string cond));
        Assert.AreEqual(("P2", "Cls1 Cls2", "Cond"), (style, classes, cond), "the list of class names is kept as written");
        Assert.IsTrue(node.Preserved.All(static p => p.NamespaceUri == Text));
    }

    [TestMethod]
    public void RecordSpan_KeepsTheTextStyle()
    {
        using var run = new Run();
        var node = new TestNode("span");

        Assert.AreEqual(1, run.Memory.RecordSpan(node, new OdfSpanStyleRefs("T4", OdfStyleSource.Content)));

        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Text, "style-name", out string name));
        Assert.AreEqual("T4", name);
    }

    [TestMethod]
    public void Record_AbsentAndEmptyNames_RecordNothing()
    {
        using var run = new Run();
        var node = new TestNode("n");

        Assert.IsFalse(run.Memory.Record(node, OdfNamespace.Draw, "style-name", null));
        Assert.IsFalse(run.Memory.Record(node, OdfNamespace.Draw, "style-name", string.Empty));
        Assert.AreEqual(0, run.Memory.RecordShape(node, new OdfShapeStyleRefs(null, null, null, OdfStyleSource.Content)));

        Assert.IsFalse(node.HasPreserved);
        Assert.IsFalse(StyleNameMemory.TryGet(node, OdfNamespace.Draw, "style-name", out string name));
        Assert.AreEqual(string.Empty, name);
        Assert.AreEqual(0, run.Memory.RecordedBytes);
    }

    [TestMethod]
    public void Record_ForAnAttributeTheNodeAlreadyHas_ReplacesTheEarlierName()
    {
        using var run = new Run();
        var node = new TestNode("n");

        Assert.IsTrue(run.Memory.Record(node, OdfNamespace.Draw, "style-name", "gr1"));
        Assert.IsTrue(run.Memory.Record(node, OdfNamespace.Draw, "style-name", "gr2"));

        Assert.AreEqual(1, node.Preserved.Count);
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Draw, "style-name", out string name));
        Assert.AreEqual("gr2", name);
    }

    [TestMethod]
    public void TryGet_IgnoresPayloadsThatAreNotOdfStyleNames()
    {
        using var run = new Run();
        var node = new TestNode("n");
        node.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Ooxml, PreservedKind.Attribute, PreservedAnchor.Attributes, Draw, "style-name", "ooxml"));
        node.Preserved.Add(PreservedPayload.CreateXml(PreservedFormat.Odf, PreservedKind.Element, PreservedAnchor.PartLevel, Draw, "style-name", "<x/>"));

        Assert.IsFalse(StyleNameMemory.TryGet(node, OdfNamespace.Draw, "style-name", out _));
    }

    [TestMethod]
    public void RecordFrom_ReadsEveryStyleReferenceOfTheElementTheReaderIsOn()
    {
        using var run = new Run();
        var node = new TestNode("frame");
        string xml = "<draw:frame xmlns:draw=\"" + Draw + "\" xmlns:presentation=\"urn:oasis:names:tc:opendocument:xmlns:presentation:1.0\" "
            + "xmlns:text=\"" + Text + "\" draw:style-name=\"gr1\" presentation:style-name=\"pr2\" draw:name=\"Title\" text:style-name=\"x\"/>";
        using XmlReader reader = OdfXmlReaderFactory.Create(new MemoryStream(new UTF8Encoding(false).GetBytes(xml)), run.Scope, "content.xml");
        while (reader.Read() && reader.NodeType != XmlNodeType.Element)
        {
        }

        int count = run.Memory.RecordFrom(reader, node);

        Assert.AreEqual(3, count, "draw:name is not a style reference");
        Assert.AreEqual("frame", reader.LocalName, "the reader was not moved");
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Draw, "style-name", out string graphic));
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Presentation, "style-name", out string presentation));
        Assert.IsTrue(StyleNameMemory.TryGet(node, OdfNamespace.Text, "style-name", out string text));
        Assert.AreEqual(("gr1", "pr2", "x"), (graphic, presentation, text));
    }

    [TestMethod]
    public void Record_PastTheLimitOfPreservedBytes_FailsWithPS0511BeforeAddingThePayload()
    {
        ResourceLimits limits = ResourceLimits.Server with { MaxPreservedBytesPerPart = 10 };
        using var run = new Run(limits);
        var node = new TestNode("n");

        Assert.IsTrue(run.Memory.Record(node, OdfNamespace.Draw, "style-name", "123456"));
        ResourceLimitExceededException exception = Assert.ThrowsExactly<ResourceLimitExceededException>(() => run.Memory.Record(node, OdfNamespace.Presentation, "style-name", "78901"));

        Assert.AreEqual(LimitIds.MaxPreservedBytesPerPart, exception.LimitId);
        Assert.AreEqual(1, node.Preserved.Count);
        Assert.AreEqual(6, run.Memory.RecordedBytes);
    }

    [TestMethod]
    public void Arguments_AreChecked()
    {
        using var run = new Run();
        var node = new TestNode("n");

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new StyleNameMemory(null!));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => run.Memory.Record(null!, OdfNamespace.Draw, "style-name", "a"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Memory.Record(node, OdfNamespace.Draw, string.Empty, "a"));
        _ = Assert.ThrowsExactly<ArgumentException>(() => run.Memory.Record(node, OdfNamespace.Unknown, "style-name", "a"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => StyleNameMemory.TryGet(null!, OdfNamespace.Draw, "style-name", out _));
    }
}
