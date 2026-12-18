// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.Parts;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;
using BuilderPart = PowerSharp.Testing.Builders.OpcPart;
using OpcBuilder = PowerSharp.Testing.Builders.OpcBuilder;

namespace PowerSharp.Tests.Formats.Pptx.Shapes;

/// <summary>
/// Tests of the alternate-content read of a shape tree (T09.02.06, SR-SHP-070, SR-SHP-075, FR-SHP-009): which branch is modeled, the
/// <see cref="AlternateContentInfo"/> of the shape (block, required namespaces of the selected choice, kind of the fallback shape), prefixes that are declared on
/// the block, on an ancestor of it or on the choice, shapes in groups, ignorable attributes and malformed blocks. The expected names, namespaces and kinds are
/// written out here from the XML of each test and the rules of spec 09 section 5.6, not taken from the reader.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SHP-070")]
[Requirement("SR-SHP-075")]
[Requirement("FR-SHP-009")]
public sealed class AlternateContentReaderTests
{
    private const string PartName = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Thm15 = "http://schemas.microsoft.com/office/thememl/2012/main";
    private const string Future = "urn:test:future";
    private const string Other = "urn:test:other";

    private const string Header =
        "<p:nvGrpSpPr><p:cNvPr id=\"1\" name=\"\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr>"
        + "<p:grpSpPr><a:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"0\" cy=\"0\"/><a:chOff x=\"0\" y=\"0\"/><a:chExt cx=\"0\" cy=\"0\"/></a:xfrm></p:grpSpPr>";

    private const string RootNamespaces =
        "xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:a16=\"" + A16 + "\"";

    // ---- harness ----

    private sealed class Run
    {
        public required ShapeTree Tree { get; init; }

        public required AlternateContentLayout Layout { get; init; }

        public required RecordingDiagnosticsSink Sink { get; init; }

        public required int Described { get; init; }
    }

    // Reads a slide whose root declares rootNamespaces and whose p:spTree carries treeAttributes, as the page mapper does: the shape tree, the completion of the
    // preserver and then the alternate-content read of the layout.
    private static Run Read(string treeContent, string rootNamespaces = RootNamespaces, string treeAttributes = "", string rootAttributes = "")
    {
        string xml = "<p:sld " + rootNamespaces + " " + rootAttributes + "><p:cSld><p:spTree " + treeAttributes + ">" + treeContent + "</p:spTree></p:cSld></p:sld>";
        var sink = new RecordingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        _ = new ShapeTreeReader(context, reader, recorder, preserver, NonVisualSeams()).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout layout = preserver.Complete(static (writer, node) => writer.WriteElementString("p", "sp", P, string.Empty));
        int described = AlternateContentShapeReader.Apply(layout, scope, PartName);
        return new Run { Tree = tree, Layout = layout, Sink = sink, Described = described };
    }

    // Registers readers of the non-visual properties that read p:cNvPr into Id and Name, as T09.02.04 does.
    private static ShapeTreeSeams NonVisualSeams()
    {
        ShapeChildReader read = (services, reader, shape) =>
        {
            while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "cNvPr"))
            {
            }

            shape.Id = uint.Parse(reader.GetAttribute("id")!, System.Globalization.CultureInfo.InvariantCulture);
            shape.Name = reader.GetAttribute("name")!;
            return true;
        };
        return new ShapeTreeSeams()
            .RegisterChild(ShapeElementKind.Sp, "nvSpPr", read)
            .RegisterChild(ShapeElementKind.CxnSp, "nvCxnSpPr", read)
            .RegisterChild(ShapeElementKind.GrpSp, "nvGrpSpPr", read)
            .RegisterChild(ShapeElementKind.GraphicFrame, "nvGraphicFramePr", read);
    }

    private static string Sp(int id, string name, string attributes = "", string cNvSpPr = "<p:cNvSpPr/>")
    {
        return "<p:sp " + attributes + "><p:nvSpPr><p:cNvPr id=\"" + id + "\" name=\"" + name + "\"/>" + cNvSpPr + "<p:nvPr/></p:nvSpPr><p:spPr/></p:sp>";
    }

    private static string Cxn(int id, string name)
    {
        return "<p:cxnSp><p:nvCxnSpPr><p:cNvPr id=\"" + id + "\" name=\"" + name + "\"/><p:cNvCxnSpPr/><p:nvPr/></p:nvCxnSpPr><p:spPr/></p:cxnSp>";
    }

    private static string Choice(string requires, string content, string attributes = "")
    {
        return "<mc:Choice Requires=\"" + requires + "\" " + attributes + ">" + content + "</mc:Choice>";
    }

    private static string Fallback(string content)
    {
        return "<mc:Fallback>" + content + "</mc:Fallback>";
    }

    private static string Block(params string[] branches)
    {
        return "<mc:AlternateContent>" + string.Concat(branches) + "</mc:AlternateContent>";
    }

    private static void AssertNames(ShapeCollection shapes, params string[] expected)
    {
        CollectionAssert.AreEqual(expected, shapes.Select(shape => shape.Name).ToArray());
    }

    private static Shape Named(ShapeCollection shapes, string name)
    {
        return shapes.Single(shape => shape.Name == name);
    }

    private static void AssertRequired(AlternateContentInfo info, params (string Prefix, string Namespace)[] expected)
    {
        CollectionAssert.AreEqual(
            expected.Select(pair => new PreservedNamespace(pair.Prefix, pair.Namespace)).ToArray(),
            info.RequiredNamespaces.ToArray());
    }

    // ---- the selected branch (SR-SHP-070) ----

    [TestMethod]
    public void Read_SupportedChoice_IsModeledAndDescribed()
    {
        Run run = Read(
            Header
            + Sp(2, "Before")
            + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Sp(3, "Fallback")))
            + Sp(5, "After"));

        AssertNames(run.Tree.Shapes, "Before", "Chosen", "After");
        Assert.AreEqual(1, run.Described);
        Assert.IsNull(run.Tree.Shapes[0].AlternateContent);
        Assert.IsNull(run.Tree.Shapes[2].AlternateContent);

        AlternateContentInfo info = run.Tree.Shapes[1].AlternateContent!;
        Assert.IsFalse(info.IsFallbackSelected);
        AssertRequired(info, ("a16", A16));
        Assert.AreEqual(ShapeKind.AutoShape, info.FallbackKind);
        Assert.AreEqual(PreservedKind.AlternateContent, info.Block.Kind);
        Assert.AreEqual(0, info.Block.Mce!.SelectedChoice);
        Assert.AreSame(run.Layout.Blocks.Single().Payload, info.Block);
        run.Sink.AssertNone(DiagnosticSeverity.Warning);
    }

    [TestMethod]
    public void Read_TheWholeElementIsPreservedWithEveryBranch()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Cxn(3, "Fallback"))));

        PreservedPayload block = run.Tree.Shapes.Single().AlternateContent!.Block;
        Assert.AreSame(block, run.Tree.Preserved.Single(payload => payload.Kind == PreservedKind.AlternateContent));
        Assert.IsTrue(block.Text!.Contains("name=\"Chosen\"", StringComparison.Ordinal), "The selected branch is in the block.");
        Assert.IsTrue(block.Text.Contains("<p:cxnSp", StringComparison.Ordinal), "The other branch is in the block.");
        Assert.IsTrue(block.Text.Contains("name=\"Fallback\"", StringComparison.Ordinal));
        Assert.IsTrue(block.Text.Contains("Requires=\"a16\"", StringComparison.Ordinal));
    }

    [TestMethod]
    public void Read_UnsupportedChoice_ModelsTheFallback()
    {
        string content = Header
            + Block(
                Choice("fut", Sp(3, "Chosen"), "xmlns:fut=\"" + Future + "\""),
                Fallback(Cxn(3, "Fallback")));
        Run run = Read(content);

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Fallback", shape.Name);
        Assert.IsInstanceOfType<Connector>(shape);
        AlternateContentInfo info = shape.AlternateContent!;
        Assert.IsTrue(info.IsFallbackSelected);
        Assert.AreEqual(0, info.RequiredNamespaces.Count);
        Assert.AreEqual(ShapeKind.Connector, info.FallbackKind, "The kind of the fallback is the kind of the modeled shape.");
        Assert.AreEqual(PreservedMceContext.FallbackChoice, info.Block.Mce!.SelectedChoice);
    }

    [TestMethod]
    public void Read_SecondChoiceSupported_IsTheOneModeled()
    {
        string content = Header
            + Block(
                Choice("fut", Sp(3, "First"), "xmlns:fut=\"" + Future + "\""),
                Choice("a16", Sp(3, "Second")),
                Choice("a16", Sp(3, "Third")),
                Fallback(Sp(3, "Fallback", cNvSpPr: "<p:cNvSpPr txBox=\"1\"/>")));
        Run run = Read(content);

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Second", shape.Name, "The first choice whose prefixes are all supported wins, not the last and not the fallback.");
        AlternateContentInfo info = shape.AlternateContent!;
        Assert.IsFalse(info.IsFallbackSelected);
        Assert.AreEqual(1, info.Block.Mce!.SelectedChoice, "Index among the choices, from 0.");
        AssertRequired(info, ("a16", A16));
        Assert.AreEqual(ShapeKind.TextBox, info.FallbackKind);
    }

    [TestMethod]
    public void Read_ChoiceWithOneUnsupportedPrefix_IsNotSelected()
    {
        string content = Header
            + Block(
                Choice("a16 fut", Sp(3, "Both"), "xmlns:fut=\"" + Future + "\""),
                Fallback(Sp(3, "Fallback")));
        Run run = Read(content);

        Assert.AreEqual("Fallback", run.Tree.Shapes.Single().Name);
        Assert.IsTrue(run.Tree.Shapes.Single().AlternateContent!.IsFallbackSelected);
    }

    [TestMethod]
    public void Read_ChoiceWithSeveralSupportedPrefixes_ListsThemInAttributeOrder()
    {
        Run run = Read(
            Header + Block(Choice("thm a16", Sp(3, "Chosen"), "xmlns:thm=\"" + Thm15 + "\""), Fallback(Sp(3, "Fallback"))));

        AlternateContentInfo info = run.Tree.Shapes.Single().AlternateContent!;
        AssertRequired(info, ("thm", Thm15), ("a16", A16));
    }

    [TestMethod]
    public void Read_NoFallback_GivesNoFallbackKind()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen"))));

        AlternateContentInfo info = run.Tree.Shapes.Single().AlternateContent!;
        Assert.IsNull(info.FallbackKind);
        Assert.IsFalse(info.IsFallbackSelected);
    }

    [TestMethod]
    public void Read_NoSupportedBranch_ModelsNothingAndDescribesNothing()
    {
        string content = Header
            + Sp(2, "Plain")
            + Block(Choice("fut", Sp(3, "Chosen"), "xmlns:fut=\"" + Future + "\""));
        Run run = Read(content);

        AssertNames(run.Tree.Shapes, "Plain");
        Assert.AreEqual(0, run.Described);
        Assert.IsNull(run.Tree.Shapes.Single().AlternateContent);
        Assert.AreEqual(1, run.Tree.Preserved.Count(payload => payload.Kind == PreservedKind.AlternateContent), "The block is preserved anyway.");
        run.Sink.AssertCodes("PS2111");
    }

    [TestMethod]
    public void Read_ChoiceWithEmptyBranch_ModelsNothing()
    {
        Run run = Read(Header + Block(Choice("a16", string.Empty), Fallback(Sp(3, "Fallback"))));

        Assert.AreEqual(0, run.Tree.Shapes.Count);
        Assert.AreEqual(0, run.Described);
    }

    // ---- the kind of the fallback ----

    [TestMethod]
    public void Read_FallbackKinds_AreDecidedFromTheFallbackShape()
    {
        const string TableUri = "http://schemas.openxmlformats.org/drawingml/2006/table";
        const string ChartUri = "http://schemas.openxmlformats.org/drawingml/2006/chart";
        const string OtherUri = "http://example.com/unknown";
        string Frame(string uri)
        {
            return "<p:graphicFrame><p:nvGraphicFramePr><p:cNvPr id=\"3\" name=\"F\"/><p:cNvGraphicFramePr/><p:nvPr/></p:nvGraphicFramePr>"
                + "<p:xfrm><a:off x=\"0\" y=\"0\"/><a:ext cx=\"1\" cy=\"1\"/></p:xfrm><a:graphic><a:graphicData uri=\"" + uri + "\"/></a:graphic></p:graphicFrame>";
        }

        string Pic(string media)
        {
            return "<p:pic><p:nvPicPr><p:cNvPr id=\"3\" name=\"P\"/><p:cNvPicPr/><p:nvPr>" + media + "</p:nvPr></p:nvPicPr><p:blipFill/><p:spPr/></p:pic>";
        }

        (string Fallback, ShapeKind Expected)[] cases =
        [
            (Sp(3, "S"), ShapeKind.AutoShape),
            (Sp(3, "S", cNvSpPr: "<p:cNvSpPr txBox=\"true\"/>"), ShapeKind.TextBox),
            (Sp(3, "S", cNvSpPr: "<p:cNvSpPr txBox=\"0\"/>"), ShapeKind.AutoShape),
            (Cxn(3, "C"), ShapeKind.Connector),
            ("<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"G\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/></p:grpSp>", ShapeKind.Group),
            (Pic(string.Empty), ShapeKind.Picture),
            (Pic("<a:videoFile r:link=\"rId1\"/>"), ShapeKind.Video),
            (Pic("<a:quickTimeFile r:link=\"rId1\"/>"), ShapeKind.Video),
            (Pic("<a:audioFile r:link=\"rId1\"/>"), ShapeKind.Audio),
            (Pic("<a:wavAudioFile r:embed=\"rId1\"/>"), ShapeKind.Audio),
            (Frame(TableUri), ShapeKind.Table),
            (Frame(ChartUri), ShapeKind.Chart),
            (Frame(OtherUri), ShapeKind.UnknownGraphicFrame),
            ("<p:contentPart r:id=\"rId9\"/>", ShapeKind.UnknownContentPart),
            ("<f:hologram xmlns:f=\"urn:future\"/>", ShapeKind.UnknownShape),
        ];

        foreach ((string fallback, ShapeKind expected) in cases)
        {
            Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen")), Fallback(fallback)));

            Assert.AreEqual(expected, run.Tree.Shapes.Single().AlternateContent!.FallbackKind, fallback);
        }
    }

    [TestMethod]
    public void Read_FallbackKind_IsOfTheFirstElementOfTheFallback()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Cxn(3, "First") + Sp(4, "Second"))));

        Assert.AreEqual(ShapeKind.Connector, run.Tree.Shapes.Single().AlternateContent!.FallbackKind);
    }

    [TestMethod]
    public void Read_EmptyFallback_GivesNoFallbackKind()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen")), "<mc:Fallback/>"));

        Assert.IsNull(run.Tree.Shapes.Single().AlternateContent!.FallbackKind);
    }

    // ---- where the prefixes are declared ----

    [TestMethod]
    public void Read_PrefixDeclaredOnTheRoot_IsResolved()
    {
        string root = RootNamespaces + " xmlns:q=\"" + A16 + "\"";
        Run run = Read(Header + Block(Choice("q", Sp(3, "Chosen")), Fallback(Sp(3, "Fallback"))), root);

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Chosen", shape.Name);
        AssertRequired(shape.AlternateContent!, ("q", A16));
    }

    [TestMethod]
    public void Read_PrefixDeclaredOnTheShapeTree_IsResolved()
    {
        Run run = Read(
            Header + Block(Choice("q", Sp(3, "Chosen")), Fallback(Sp(3, "Fallback"))),
            treeAttributes: "xmlns:q=\"" + A16 + "\"");

        Assert.AreEqual("Chosen", run.Tree.Shapes.Single().Name);
        AssertRequired(run.Tree.Shapes.Single().AlternateContent!, ("q", A16));
    }

    [TestMethod]
    public void Read_PrefixDeclaredOnTheBlock_IsResolved()
    {
        string content = Header
            + "<mc:AlternateContent xmlns:q=\"" + A16 + "\">"
            + Choice("q", Sp(3, "Chosen"))
            + Fallback(Sp(3, "Fallback"))
            + "</mc:AlternateContent>";
        Run run = Read(content);

        Assert.AreEqual("Chosen", run.Tree.Shapes.Single().Name);
        AssertRequired(run.Tree.Shapes.Single().AlternateContent!, ("q", A16));
    }

    [TestMethod]
    public void Read_PrefixDeclaredOnTheChoice_IsResolvedInTheScopeOfTheChoice()
    {
        // Two choices use the same prefix for different namespaces: the first resolves it to an unsupported one, the second to a supported one.
        string content = Header
            + Block(
                Choice("q", Sp(3, "First"), "xmlns:q=\"" + Future + "\""),
                Choice("q", Sp(3, "Second"), "xmlns:q=\"" + A16 + "\""),
                Fallback(Sp(3, "Fallback")));
        Run run = Read(content);

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Second", shape.Name);
        AssertRequired(shape.AlternateContent!, ("q", A16));
    }

    [TestMethod]
    public void Read_PrefixDeclaredOnTheChoiceShadowsAnOuterDeclaration()
    {
        string root = RootNamespaces + " xmlns:q=\"" + A16 + "\"";
        string content = Header
            + Block(
                Choice("q", Sp(3, "First"), "xmlns:q=\"" + Future + "\""),
                Fallback(Sp(3, "Fallback")));
        Run run = Read(content, root);

        Assert.AreEqual("Fallback", run.Tree.Shapes.Single().Name, "On the choice q is the future namespace, which is not supported.");
    }

    [TestMethod]
    public void Read_PrefixesDeclaredAtSeveralLevels_AreAllResolved()
    {
        string root = RootNamespaces + " xmlns:one=\"" + A16 + "\"";
        string content = Header
            + "<mc:AlternateContent xmlns:two=\"" + Thm15 + "\">"
            + Choice("one two three", Sp(3, "Chosen"), "xmlns:three=\"" + Other + "\"")
            + Choice("one two", Sp(3, "Next"))
            + Fallback(Sp(3, "Fallback"))
            + "</mc:AlternateContent>";
        Run run = Read(content, root, "xmlns:unused=\"urn:test:unused\"");

        // The first choice requires a namespace that is not supported; the second requires one declared on the root and one on the block.
        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Next", shape.Name);
        AssertRequired(shape.AlternateContent!, ("one", A16), ("two", Thm15));
    }

    [TestMethod]
    public void Read_PrefixDeclaredOnAnAncestorGroup_IsResolvedForABlockInTheGroup()
    {
        string content = Header
            + "<p:grpSp xmlns:q=\"" + A16 + "\"><p:nvGrpSpPr><p:cNvPr id=\"2\" name=\"Group\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>"
            + Sp(3, "Inside")
            + Block(Choice("q", Sp(4, "Chosen")), Fallback(Cxn(4, "Fallback")))
            + "</p:grpSp>";
        Run run = Read(content);

        var group = (GroupShape)run.Tree.Shapes.Single();
        AssertNames(group.Shapes, "Inside", "Chosen");
        Assert.IsNull(group.Shapes[0].AlternateContent);
        AlternateContentInfo info = group.Shapes[1].AlternateContent!;
        AssertRequired(info, ("q", A16));
        Assert.AreEqual(ShapeKind.Connector, info.FallbackKind);
        Assert.AreSame(group.Preserved.Single(payload => payload.Kind == PreservedKind.AlternateContent), info.Block, "The block belongs to the group that holds it.");
        Assert.AreEqual(0, run.Tree.Preserved.Count(payload => payload.Kind == PreservedKind.AlternateContent));
    }

    [TestMethod]
    public void Read_BlockHoldingAGroup_DescribesTheGroup()
    {
        string group = "<p:grpSp><p:nvGrpSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvGrpSpPr/><p:nvPr/></p:nvGrpSpPr><p:grpSpPr/>" + Sp(4, "Child") + "</p:grpSp>";
        Run run = Read(Header + Block(Choice("a16", group), Fallback(Sp(3, "Fallback"))));

        var shape = (GroupShape)run.Tree.Shapes.Single();
        Assert.AreEqual("Chosen", shape.Name);
        Assert.IsNotNull(shape.AlternateContent);
        Assert.IsNull(shape.Shapes.Single().AlternateContent, "A shape inside the selected shape is not in the block.");
        Assert.AreEqual(1, run.Described);
    }

    [TestMethod]
    public void Read_DefaultNamespaceOnTheRoot_DoesNotChangeTheOutcome()
    {
        string root = "xmlns=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:q=\"" + A16 + "\"";
        string content = Header.Replace("<p:", "<", StringComparison.Ordinal).Replace("</p:", "</", StringComparison.Ordinal)
            + Block(Choice("q", Sp(3, "Chosen").Replace("<p:", "<", StringComparison.Ordinal).Replace("</p:", "</", StringComparison.Ordinal)));
        string xml = "<sld " + root + "><cSld><spTree>" + content + "</spTree></cSld></sld>";

        var sink = new RecordingDiagnosticsSink();
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        var tree = new ShapeTree();
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(xml)), PartName, ownsStream: true);
        var recorder = new PreservedXmlRecorder(reader, tree, scope);
        var preserver = new AlternateContentPreserver(recorder, reader);
        while (reader.Read() && !(reader.NodeType == XmlNodeType.Element && reader.LocalName == "spTree"))
        {
        }

        _ = new ShapeTreeReader(context, reader, recorder, preserver, NonVisualSeams()).Read(tree);
        while (reader.Read())
        {
        }

        AlternateContentLayout layout = preserver.Complete(static (writer, node) => writer.WriteElementString("p", "sp", P, string.Empty));
        _ = AlternateContentShapeReader.Apply(layout, scope, PartName);

        Assert.AreEqual("Chosen", tree.Shapes.Single().Name);
        AssertRequired(tree.Shapes.Single().AlternateContent!, ("q", A16));
    }

    // ---- nested blocks and several shapes ----

    [TestMethod]
    public void Read_NestedBlock_DescribesTheShapeWithTheInnerBlock()
    {
        string inner = Block(Choice("a16", Sp(3, "Inner")), Fallback(Sp(3, "InnerFallback")));
        Run run = Read(Header + Block(Choice("a16", inner), Fallback(Sp(3, "Outer"))));

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Inner", shape.Name);
        Assert.AreEqual(1, run.Described, "The outer block has no shape at its own level.");
        Assert.AreSame(run.Layout.Blocks.Single(block => block.Level == 2).Payload, shape.AlternateContent!.Block);
        Assert.AreEqual(2, run.Layout.Blocks.Length);
    }

    [TestMethod]
    public void Read_TwoBlocks_AreDescribedEachWithItsOwn()
    {
        string content = Header
            + Block(Choice("a16", Sp(3, "One")), Fallback(Cxn(3, "OneFallback")))
            + Block(Choice("fut", Sp(4, "Two"), "xmlns:fut=\"" + Future + "\""), Fallback(Sp(4, "TwoFallback")));
        Run run = Read(content);

        AssertNames(run.Tree.Shapes, "One", "TwoFallback");
        Assert.AreEqual(2, run.Described);
        AlternateContentInfo one = run.Tree.Shapes[0].AlternateContent!;
        AlternateContentInfo two = run.Tree.Shapes[1].AlternateContent!;
        Assert.AreNotSame(one.Block, two.Block);
        Assert.AreEqual(ShapeKind.Connector, one.FallbackKind);
        Assert.IsFalse(one.IsFallbackSelected);
        Assert.IsTrue(two.IsFallbackSelected);
        Assert.AreEqual(ShapeKind.AutoShape, two.FallbackKind);
    }

    [TestMethod]
    public void Read_SeveralShapesInTheSelectedBranch_ReadsAllAndDescribesTheFirst()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "First") + Sp(4, "Second")), Fallback(Sp(3, "Fallback"))));

        AssertNames(run.Tree.Shapes, "First", "Second");
        Assert.IsNotNull(Named(run.Tree.Shapes, "First").AlternateContent);
        Assert.IsNull(Named(run.Tree.Shapes, "Second").AlternateContent);
        Assert.AreEqual(1, run.Described);
        Diagnostic diagnostic = run.Sink.Only("PS0652");
        Assert.AreEqual(PartName, diagnostic.Location?.PartName);
    }

    [TestMethod]
    public void Read_TheDescriptionIsAppliedOnce()
    {
        Run run = Read(Header + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Sp(3, "Fallback"))));
        AlternateContentInfo before = run.Tree.Shapes.Single().AlternateContent!;
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        int again = AlternateContentShapeReader.Apply(run.Layout, scope, PartName);

        Assert.AreEqual(0, again);
        Assert.AreSame(before, run.Tree.Shapes.Single().AlternateContent);
    }

    // ---- mc:Ignorable (SR-SHP-075) ----

    [TestMethod]
    public void Read_IgnorableAttributesOnShapeElements_AreHonoured()
    {
        string root = RootNamespaces + " xmlns:x=\"urn:test:x\" mc:Ignorable=\"x\"";
        string content = Header
            + Sp(2, "Plain", "x:note=\"kept\"")
            + Block(Choice("a16", Sp(3, "Chosen", "x:note=\"in the branch\"")), Fallback(Sp(3, "Fallback")));
        Run run = Read(content, root);

        AssertNames(run.Tree.Shapes, "Plain", "Chosen");
        run.Sink.AssertNone(DiagnosticSeverity.Warning);
        Assert.IsNotNull(run.Tree.Shapes[1].AlternateContent);
        PreservedPayload note = run.Tree.Shapes[0].Preserved.Single(payload => payload.Kind == PreservedKind.Attribute);
        Assert.AreEqual("note", note.LocalName);
        Assert.AreEqual("urn:test:x", note.NamespaceUri);
        Assert.AreEqual("kept", note.Text);
        PreservedPayload inBranch = run.Tree.Shapes[1].Preserved.Single(payload => payload.Kind == PreservedKind.Attribute);
        Assert.AreEqual("in the branch", inBranch.Text, "An ignorable attribute of the shape of the selected branch is kept on that shape.");
    }

    [TestMethod]
    public void Read_IgnorableDeclaredOnTheShapeElement_AppliesToItsAttributes()
    {
        string content = Header
            + Sp(2, "Plain", "xmlns:x=\"urn:test:x\" mc:Ignorable=\"x\" x:note=\"kept\"")
            + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Sp(3, "Fallback")));
        Run run = Read(content);

        Assert.AreEqual(2, run.Tree.Shapes.Count);
        run.Sink.AssertNone(DiagnosticSeverity.Warning);
        PreservedPayload note = run.Tree.Shapes[0].Preserved.Single(payload => payload.Kind == PreservedKind.Attribute);
        Assert.AreEqual("note", note.LocalName);
        Assert.AreEqual("kept", note.Text);
    }

    [TestMethod]
    public void Read_IgnorableDeclaredOnTheBlock_AppliesInsideTheSelectedBranch()
    {
        string content = Header
            + "<mc:AlternateContent xmlns:x=\"urn:test:x\" mc:Ignorable=\"x\">"
            + Choice("a16", Sp(3, "Chosen", "x:note=\"deep\""))
            + Fallback(Sp(3, "Fallback"))
            + "</mc:AlternateContent>";
        Run run = Read(content);

        Shape shape = run.Tree.Shapes.Single();
        Assert.AreEqual("Chosen", shape.Name);
        run.Sink.AssertNone(DiagnosticSeverity.Warning);
        Assert.AreEqual("deep", shape.Preserved.Single(payload => payload.Kind == PreservedKind.Attribute).Text);
        Assert.IsTrue(shape.AlternateContent!.Block.Text!.Contains("mc:Ignorable=\"x\"", StringComparison.Ordinal), "The original attributes stay in the preserved block.");
    }

    [TestMethod]
    public void Read_IgnorableElementInTheBranch_IsKeptAndTheShapeIsStillModeled()
    {
        string root = RootNamespaces + " xmlns:x=\"urn:test:x\" mc:Ignorable=\"x\"";
        string shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"3\" name=\"Chosen\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><x:note>kept</x:note></p:sp>";
        Run run = Read(Header + Block(Choice("a16", shape), Fallback(Sp(3, "Fallback"))), root);

        Shape modeled = run.Tree.Shapes.Single();
        Assert.AreEqual("Chosen", modeled.Name);
        Assert.IsNotNull(modeled.AlternateContent);
        run.Sink.AssertNone(DiagnosticSeverity.Warning);
        Assert.IsTrue(modeled.Preserved.Any(payload => payload.Text?.Contains("kept", StringComparison.Ordinal) == true), "The ignorable element is kept on the shape.");
    }

    [TestMethod]
    public void Read_NonIgnorableUnknownElement_IsStillKeptAndReported()
    {
        string shape = "<p:sp><p:nvSpPr><p:cNvPr id=\"2\" name=\"Plain\"/><p:cNvSpPr/><p:nvPr/></p:nvSpPr><p:spPr/><x:note xmlns:x=\"urn:test:x\">kept</x:note></p:sp>";
        Run run = Read(Header + shape);

        Assert.AreEqual("Plain", run.Tree.Shapes.Single().Name);
        Assert.IsTrue(run.Tree.Shapes.Single().Preserved.Any(payload => payload.Text?.Contains("kept", StringComparison.Ordinal) == true));
        Assert.IsTrue(run.Sink.Codes.Contains("PS0653"), "An element in an unknown namespace that nothing declares ignorable is reported by the markup-compatibility reader.");
    }

    // ---- through the page mapper ----

    [TestMethod]
    public void SlidePartMapper_Read_DescribesTheShapesOfAlternateContent()
    {
        const string Odr = R + "/";
        const string Pml = "application/vnd.openxmlformats-officedocument.presentationml.";
        string slideXml = "<p:sld " + RootNamespaces + "><p:cSld><p:spTree>"
            + Header + Sp(2, "Plain") + Block(Choice("a16", Sp(3, "Chosen")), Fallback(Cxn(3, "Fallback")))
            + "</p:spTree></p:cSld></p:sld>";
        var builder = new OpcBuilder();
        builder.AddPackageRelationship(Odr + "officeDocument", "ppt/presentation.xml");
        var presentation = new BuilderPart(
            "/ppt/presentation.xml",
            Pml + "presentation.main+xml",
            "<p:presentation xmlns:p=\"" + P + "\" xmlns:r=\"" + R + "\"><p:sldMasterIdLst><p:sldMasterId id=\"2147483648\" r:id=\"rId1\"/></p:sldMasterIdLst>"
            + "<p:sldIdLst><p:sldId id=\"256\" r:id=\"rId2\"/></p:sldIdLst><p:sldSz cx=\"12192000\" cy=\"6858000\"/><p:notesSz cx=\"6858000\" cy=\"9144000\"/></p:presentation>");
        presentation.AddRelationship(Odr + "slideMaster", "slideMasters/slideMaster1.xml", id: "rId1");
        presentation.AddRelationship(Odr + "slide", "slides/slide1.xml", id: "rId2");
        builder.AddPart(presentation);
        var master = new BuilderPart("/ppt/slideMasters/slideMaster1.xml", Pml + "slideMaster+xml", "<x/>");
        master.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        builder.AddPart(master);
        var layout = new BuilderPart("/ppt/slideLayouts/slideLayout1.xml", Pml + "slideLayout+xml", "<x/>");
        layout.AddRelationship(Odr + "slideMaster", "../slideMasters/slideMaster1.xml", id: "rId1");
        builder.AddPart(layout);
        var slidePart = new BuilderPart(PartName, Pml + "slide+xml", slideXml);
        slidePart.AddRelationship(Odr + "slideLayout", "../slideLayouts/slideLayout1.xml", id: "rId1");
        builder.AddPart(slidePart);

        using var source = new MemoryStream(builder.Build());
        var sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        using var package = OpcPackage.Open(source, PackageReadOptions.Default, scope);
        var graph = PartGraph.Build(package, scope);
        PartGraphNode node = graph.GetNode(PowerSharp.Packaging.Opc.PartName.Parse(PartName))!;
        var context = new PptxReadContext(scope);
        var slide = new Slide(new Presentation());
        using PptxPartReader reader = context.OpenPart(node.Part);

        _ = SlidePartMapper.Read(context, reader, slide, node, null, PageReadOptions.Default with { ShapeSeams = NonVisualSeams() });

        AssertNames(slide.Shapes.Shapes, "Plain", "Chosen");
        Assert.IsNull(slide.Shapes.Shapes[0].AlternateContent);
        AlternateContentInfo info = slide.Shapes.Shapes[1].AlternateContent!;
        AssertRequired(info, ("a16", A16));
        Assert.AreEqual(ShapeKind.Connector, info.FallbackKind);
    }

    // ---- guards ----

    [TestMethod]
    public void Apply_ArgumentsAreChecked()
    {
        var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));

        _ = Assert.ThrowsExactly<ArgumentNullException>(() => AlternateContentShapeReader.Apply(null!, scope, PartName));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => AlternateContentShapeReader.Apply(AlternateContentLayout.Empty, null!, PartName));
        Assert.AreEqual(0, AlternateContentShapeReader.Apply(AlternateContentLayout.Empty, scope, null));
    }
}
