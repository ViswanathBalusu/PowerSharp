// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Text;
using System.Xml;
using PowerSharp.Formats.Pptx;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Opc;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;
using PowerSharp.Testing;
using PowerSharp.Testing.Diagnostics;

namespace PowerSharp.Tests.Formats.Pptx.DrawingML;

/// <summary>
/// Tests of <see cref="EffectDag"/> and its mapping (<see cref="EffectDagMapping"/>, T10.03.03). The expected records are worked out from the attribute definitions of ECMA-376
/// Part 1 section 20.1.8 and the units of spec 10 section 3.2 (1/100,000 for percentages, 1/60,000 degree for angles, EMU for coordinates).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-FMT-129")]
[Requirement("SR-FMT-060")]
[Requirement("SR-FMT-070")]
public sealed class EffectDagTests
{
    private const string SlidePart = "/ppt/slides/slide1.xml";
    private const string P = "http://schemas.openxmlformats.org/presentationml/2006/main";
    private const string A = "http://schemas.openxmlformats.org/drawingml/2006/main";
    private const string StrictA = "http://purl.oclc.org/ooxml/drawingml/main";
    private const string R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Mc = "http://schemas.openxmlformats.org/markup-compatibility/2006";
    private const string ImageType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/image";

    private const string Red = "<a:srgbClr val=\"FF0000\"/>";
    private const string Blue = "<a:srgbClr val=\"0000FF\"/>";
    private const string RedFill = "<a:solidFill>" + Red + "</a:solidFill>";

    private static readonly ColorSpec s_red = ColorSpec.FromSrgb(0xFF, 0x00, 0x00);
    private static readonly ColorSpec s_blue = ColorSpec.FromSrgb(0x00, 0x00, 0xFF);
    private static readonly ImageReference s_png = new(BlobId.Compute(Encoding.UTF8.GetBytes("png bytes")), "image/png", "/ppt/media/image1.png");

    private static readonly char[] s_nameEnd = [' ', '/', '>'];

    // One fixture or more for each of the 30 elements of EG_Effect, in schema order, with the record that its attributes define.
    private static readonly (string Xml, DagEffect Expected)[] s_fixtures =
    [
        ("<a:cont/>", new DagContainer(new EffectContainer())),
        ("<a:cont type=\"tree\" name=\"n\"><a:grayscl/></a:cont>", new DagContainer(new EffectContainer(EffectContainerType.Tree, "n", [new DagImageEffect(new GrayscaleEffect())]))),
        ("<a:effect ref=\"fillLine\"/>", new DagEffectReference("fillLine")),
        ("<a:alphaBiLevel thresh=\"40000\"/>", new DagImageEffect(new AlphaBiLevelEffect(new Ratio(40_000)))),
        ("<a:alphaCeiling/>", new DagImageEffect(new AlphaCeilingEffect())),
        ("<a:alphaFloor/>", new DagImageEffect(new AlphaFloorEffect())),
        ("<a:alphaInv>" + Red + "</a:alphaInv>", new DagImageEffect(new AlphaInverseEffect(s_red))),
        (
            "<a:alphaMod><a:cont type=\"tree\"><a:relOff tx=\"1000\"/></a:cont></a:alphaMod>",
            new DagImageEffect(new AlphaModulateEffect(new EffectContainer(EffectContainerType.Tree, null, [new DagRelativeOffset(new Ratio(1_000))])))),
        ("<a:alphaModFix amt=\"35000\"/>", new DagImageEffect(new AlphaModulateFixedEffect(new Ratio(35_000)))),
        ("<a:alphaOutset rad=\"-12700\"/>", new DagAlphaOutset(new Length(-12_700))),
        ("<a:alphaOutset/>", new DagAlphaOutset(Length.Zero)),
        ("<a:alphaRepl a=\"25000\"/>", new DagImageEffect(new AlphaReplaceEffect(new Ratio(25_000)))),
        ("<a:biLevel thresh=\"50000\"/>", new DagImageEffect(new BiLevelEffect(new Ratio(50_000)))),
        ("<a:blend blend=\"mult\"><a:cont name=\"b\"/></a:blend>", new DagBlend(BlendMode.Multiply, new EffectContainer(EffectContainerType.Sibling, "b"))),
        ("<a:blur rad=\"63500\" grow=\"0\"/>", new DagListEffect(new EffectList(Blur: new Blur(new Length(63_500), false)))),
        (
            "<a:clrChange useA=\"0\"><a:clrFrom>" + Red + "</a:clrFrom><a:clrTo>" + Blue + "</a:clrTo></a:clrChange>",
            new DagImageEffect(new ColorChangeEffect(s_red, s_blue, false))),
        ("<a:clrRepl>" + Blue + "</a:clrRepl>", new DagImageEffect(new ColorReplaceEffect(s_blue))),
        ("<a:duotone>" + Red + Blue + "</a:duotone>", new DagImageEffect(new DuotoneEffect(s_red, s_blue))),
        ("<a:fill>" + RedFill + "</a:fill>", new DagFill(Fill.Solid(s_red))),
        ("<a:fill><a:grpFill/></a:fill>", new DagFill(Fill.Group)),
        ("<a:fill><a:blipFill><a:blip r:embed=\"rId1\"/></a:blipFill></a:fill>", new DagFill(new PictureFill(new Blip(s_png)))),
        ("<a:fillOverlay blend=\"screen\">" + RedFill + "</a:fillOverlay>", new DagListEffect(new EffectList(FillOverlay: new FillOverlay(Fill.Solid(s_red), BlendMode.Screen)))),
        ("<a:glow rad=\"1000\">" + Red + "</a:glow>", new DagListEffect(new EffectList(Glow: new Glow(s_red, new Length(1_000))))),
        ("<a:grayscl/>", new DagImageEffect(new GrayscaleEffect())),
        ("<a:hsl hue=\"5400000\" sat=\"-20000\" lum=\"30000\"/>", new DagImageEffect(new HslEffect(new Angle(5_400_000), new Ratio(-20_000), new Ratio(30_000)))),
        (
            "<a:innerShdw blurRad=\"1\" dist=\"2\" dir=\"3\">" + Blue + "</a:innerShdw>",
            new DagListEffect(new EffectList(InnerShadow: new InnerShadow(s_blue, new Length(1), new Length(2), new Angle(3))))),
        ("<a:lum bright=\"70000\" contrast=\"-70000\"/>", new DagImageEffect(new LuminanceEffect(new Ratio(70_000), new Ratio(-70_000)))),
        (
            "<a:outerShdw dist=\"38100\" dir=\"2700000\">" + Red + "</a:outerShdw>",
            new DagListEffect(new EffectList(OuterShadow: OuterShadow.Default(s_red) with { Distance = new Length(38_100), Direction = new Angle(2_700_000) }))),
        (
            "<a:prstShdw prst=\"shdw1\" dist=\"5\" dir=\"6\">" + Red + "</a:prstShdw>",
            new DagListEffect(new EffectList(PresetShadow: new PresetShadow(PresetShadowKind.Shadow1, s_red, new Length(5), new Angle(6))))),
        ("<a:reflection dist=\"7\"/>", new DagListEffect(new EffectList(Reflection: Reflection.Default with { Distance = new Length(7) }))),
        ("<a:relOff tx=\"-25000\" ty=\"150000\"/>", new DagRelativeOffset(new Ratio(-25_000), new Ratio(150_000))),
        ("<a:relOff/>", new DagRelativeOffset(Ratio.Zero, Ratio.Zero)),
        ("<a:softEdge rad=\"5\"/>", new DagListEffect(new EffectList(SoftEdge: new SoftEdge(new Length(5))))),
        ("<a:tint hue=\"10800000\" amt=\"-50000\"/>", new DagImageEffect(new TintEffect(new Angle(10_800_000), new Ratio(-50_000)))),
        (
            "<a:xfrm sx=\"50000\" sy=\"-100000\" kx=\"60000\" ky=\"-120000\" tx=\"12700\" ty=\"-25400\"/>",
            new DagTransform(new Ratio(50_000), new Ratio(-100_000), new Angle(60_000), new Angle(-120_000), new Length(12_700), new Length(-25_400))),
        ("<a:xfrm/>", new DagTransform(Ratio.One, Ratio.One)),
    ];

    // ---- helpers ----------------------------------------------------------------------------------------------------------------------

    private static RelationshipCollection ReadRelationships()
    {
        var relationships = new RelationshipCollection(PartName.Parse(SlidePart));
        _ = relationships.Add(ImageType, "../media/image1.png", TargetMode.Internal, "rId1");
        _ = relationships.Add(ImageType, "https://example.com/a.png", TargetMode.External, "rId7");
        return relationships;
    }

    private static RelationshipBlipHost ReadHost()
    {
        return new RelationshipBlipHost(ReadRelationships(), static part => string.Equals(part.Value, s_png.PartName, StringComparison.Ordinal) ? s_png : null);
    }

    private static RelationshipBlipWriteHost WriteHost(RelationshipCollection relationships)
    {
        return new RelationshipBlipWriteHost(relationships, static image => image.PartName is { } name ? PartName.Parse(name) : null);
    }

    private static EffectDag ReadDocument(string document, out RecordingDiagnosticsSink sink)
    {
        sink = new RecordingDiagnosticsSink();
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(sink));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes(document)), SlidePart, ownsStream: true);
        while (reader.Read())
        {
            if (EffectDagMapping.IsEffectDag(reader))
            {
                EffectDag dag = EffectDagMapping.Read(context, reader, ReadHost());

                // The reader stays on the element, so that the reader of the container goes on with the sibling.
                Assert.AreEqual("effectDag", reader.LocalName);
                Assert.IsTrue(reader.NodeType == XmlNodeType.EndElement || reader.IsEmptyElement);
                Assert.IsTrue(reader.Read());
                Assert.AreEqual("after", reader.LocalName);
                return dag;
            }
        }

        Assert.Fail("The fixture has no a:effectDag.");
        return null!;
    }

    private static EffectDag Read(string dag, out RecordingDiagnosticsSink sink, string rootAttributes = "")
    {
        return ReadDocument(
            "<p:root xmlns:p=\"" + P + "\" xmlns:a=\"" + A + "\" xmlns:r=\"" + R + "\" xmlns:mc=\"" + Mc + "\" xmlns:x=\"urn:example\"" + rootAttributes + ">" + dag + "<p:after/></p:root>",
            out sink);
    }

    private static EffectDag ReadClean(string dag)
    {
        EffectDag result = Read(dag, out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        return result;
    }

    private static DagEffect ReadChild(string child, out RecordingDiagnosticsSink sink)
    {
        EffectDag dag = Read("<a:effectDag>" + child + "</a:effectDag>", out sink);
        return dag.Root.Children.Single();
    }

    // Writes <p:root ...>BODY</p:root> and returns what is inside the root.
    private static string Write(Action<PptxXmlWriter> body)
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        using var stream = new MemoryStream();
        using (var writer = new PptxXmlWriter(stream, scope, SlidePart))
        {
            var namespaces = new NamespaceOrder("p", P);
            _ = namespaces.UseKnown("a");
            _ = namespaces.UseKnown("r");
            writer.StartRoot("root", namespaces);
            body(writer);
            writer.EndElement();
            writer.Complete();
        }

        string text = Encoding.UTF8.GetString(stream.ToArray());
        int open = text.IndexOf('>', text.IndexOf("<p:root", StringComparison.Ordinal));
        int close = text.LastIndexOf("</p:root>", StringComparison.Ordinal);
        return text.Substring(open + 1, close - open - 1);
    }

    private static string WriteDag(EffectDag dag, RelationshipCollection? relationships = null)
    {
        return Write(writer => Assert.IsTrue(EffectDagMapping.Write(writer, dag, WriteHost(relationships ?? new RelationshipCollection(PartName.Parse(SlidePart))))));
    }

    // Raw elements carry the declarations of the prefixes they use, which the fixtures declare on the root, and end an empty element with a space.
    private static string Plain(string xml)
    {
        return xml.Replace(" />", "/>", StringComparison.Ordinal)
            .Replace(" xmlns:a=\"" + A + "\"", string.Empty, StringComparison.Ordinal)
            .Replace(" xmlns:r=\"" + R + "\"", string.Empty, StringComparison.Ordinal)
            .Replace(" xmlns:mc=\"" + Mc + "\"", string.Empty, StringComparison.Ordinal)
            .Replace(" xmlns:x=\"urn:example\"", string.Empty, StringComparison.Ordinal);
    }

    private static string Nested(int depth)
    {
        // The root is the first container.
        return "<a:effectDag>" + string.Concat(Enumerable.Repeat("<a:cont>", depth - 1)) + string.Concat(Enumerable.Repeat("</a:cont>", depth - 1)) + "</a:effectDag>";
    }

    private static EffectContainer NestedContainer(int depth)
    {
        var container = new EffectContainer();
        for (int i = 1; i < depth; i++)
        {
            container = new EffectContainer(children: [new DagContainer(container)]);
        }

        return container;
    }

    // ---- the tree ---------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Fixtures_CoverTheThirtyElementsOfTheGroup()
    {
        string[] expected =
        [
            "alphaBiLevel", "alphaCeiling", "alphaFloor", "alphaInv", "alphaMod", "alphaModFix", "alphaOutset", "alphaRepl", "biLevel", "blend", "blur", "clrChange", "clrRepl",
            "cont", "duotone", "effect", "fill", "fillOverlay", "glow", "grayscl", "hsl", "innerShdw", "lum", "outerShdw", "prstShdw", "reflection", "relOff", "softEdge", "tint", "xfrm",
        ];
        string[] covered = [.. s_fixtures.Select(static f => f.Xml.Substring(3, f.Xml.IndexOfAny(s_nameEnd, 3) - 3)).Distinct().Order(StringComparer.Ordinal)];
        CollectionAssert.AreEqual(expected, covered);
    }

    [TestMethod]
    public void Read_MapsEachElementToItsRecord()
    {
        foreach ((string xml, DagEffect expected) in s_fixtures)
        {
            EffectDag dag = ReadClean("<a:effectDag>" + xml + "</a:effectDag>");
            Assert.AreEqual(expected, dag.Root.Children.Single(), xml);
            Assert.IsTrue(dag.IsComplete, xml);
        }
    }

    [TestMethod]
    public void Read_AllElements_KeepDocumentOrder()
    {
        (string Xml, DagEffect Expected)[] reversed = [.. s_fixtures.Reverse()];
        EffectDag dag = ReadClean("<a:effectDag type=\"tree\">" + string.Concat(reversed.Select(static f => f.Xml)) + "</a:effectDag>");
        CollectionAssert.AreEqual(reversed.Select(static f => f.Expected).ToArray(), dag.Root.Children.ToArray());
    }

    [TestMethod]
    public void Read_ContainerAttributes_OfTheRootAndNestedContainers()
    {
        EffectDag dag = ReadClean(
            "<a:effectDag type=\"tree\" name=\"root\"><a:cont type=\"sib\" name=\"inner\"><a:cont/></a:cont><a:cont type=\"tree\"/></a:effectDag>");
        var expected = new EffectContainer(
            EffectContainerType.Tree,
            "root",
            [
                new DagContainer(new EffectContainer(EffectContainerType.Sibling, "inner", [new DagContainer(new EffectContainer())])),
                new DagContainer(new EffectContainer(EffectContainerType.Tree)),
            ]);
        Assert.AreEqual(expected, dag.Root);
    }

    [TestMethod]
    public void Read_EmptyElement_IsASiblingContainerWithoutChildren()
    {
        Assert.AreEqual(new EffectContainer(EffectContainerType.Sibling, null), ReadClean("<a:effectDag/>").Root);
    }

    [TestMethod]
    public void Read_StrictNamespace_ReadsTheSameTree()
    {
        EffectDag dag = ReadDocument(
            "<p:root xmlns:p=\"http://purl.oclc.org/ooxml/presentationml/main\" xmlns:a=\"" + StrictA + "\"><a:effectDag><a:relOff tx=\"10%\"/></a:effectDag><p:after/></p:root>",
            out RecordingDiagnosticsSink sink);
        sink.AssertNone();
        Assert.AreEqual(new DagRelativeOffset(new Ratio(10_000)), dag.Root.Children.Single());
    }

    [TestMethod]
    public void Read_NotOnTheElement_Throws()
    {
        using var scope = new OperationScope(ResourceLimits.Server, new DiagnosticsReporter(new RecordingDiagnosticsSink()));
        var context = new PptxReadContext(scope);
        using PptxPartReader reader = context.OpenStream(new MemoryStream(Encoding.UTF8.GetBytes("<a:effectLst xmlns:a=\"" + A + "\"/>")), SlidePart, ownsStream: true);
        Assert.IsTrue(reader.Read());
        _ = Assert.ThrowsExactly<ArgumentException>(() => EffectDagMapping.Read(context, reader, ReadHost()));
    }

    // ---- damaged and foreign content ----------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_UnknownContainerType_IsSiblingWithPS1002AtItsPlace()
    {
        EffectDag dag = Read("\n\n<a:effectDag>\n<a:cont type=\"stack\"/></a:effectDag>", out RecordingDiagnosticsSink sink);
        Assert.AreEqual(new DagContainer(new EffectContainer()), dag.Root.Children.Single());
        Diagnostic diagnostic = sink.Only("PS1002");
        Assert.AreEqual(SlidePart, diagnostic.Location!.PartName);
        Assert.AreEqual("p:root/a:effectDag/a:cont/@type", diagnostic.Location.XmlPath);
        Assert.AreEqual(3, diagnostic.Location.Line, "The element that was read starts on the third line.");
    }

    [TestMethod]
    public void Read_MissingRequiredValues_UseTheDefaultsWithPS0410()
    {
        Assert.AreEqual(new DagEffectReference(null), ReadChild("<a:effect/>", out RecordingDiagnosticsSink sink));
        _ = sink.Only("PS0410");

        Assert.AreEqual(new DagBlend(BlendMode.Over, new EffectContainer()), ReadChild("<a:blend><a:cont/></a:blend>", out sink));
        _ = sink.Only("PS0410");

        Assert.AreEqual(new DagBlend(BlendMode.Darken, new EffectContainer()), ReadChild("<a:blend blend=\"darken\"/>", out sink));
        _ = sink.Only("PS0410");

        Assert.AreEqual(new DagFill(Fill.None), ReadChild("<a:fill/>", out sink));
        _ = sink.Only("PS0410");
    }

    [TestMethod]
    public void Read_UnknownBlendMode_IsOverWithPS1002()
    {
        Assert.AreEqual(new DagBlend(BlendMode.Over, new EffectContainer()), ReadChild("<a:blend blend=\"burn\"><a:cont/></a:blend>", out RecordingDiagnosticsSink sink));
        _ = sink.Only("PS1002");
    }

    [TestMethod]
    public void Read_ElementOutsideTheGroup_IsLeftOutAndWrittenBack()
    {
        const string Xml = "<a:effectDag><a:bogus v=\"1\"/><a:grayscl/><x:thing>t</x:thing></a:effectDag>";
        EffectDag dag = Read(Xml, out _);
        CollectionAssert.AreEqual(new DagEffect[] { new DagImageEffect(new GrayscaleEffect()) }, dag.Root.Children.ToArray());
        Assert.IsFalse(dag.IsComplete);
        Assert.AreEqual(Xml, Plain(WriteDag(dag)));
    }

    [TestMethod]
    public void Read_ElementOutsideTheGroup_InTheContainerOfANestedPicture_MakesTheTreeIncomplete()
    {
        const string Xml = "<a:effectDag><a:fill><a:blipFill><a:blip r:embed=\"rId1\"><a:alphaMod><a:cont><a:bogus/></a:cont></a:alphaMod></a:blip></a:blipFill></a:fill></a:effectDag>";
        Assert.IsFalse(Read(Xml, out _).IsComplete);
    }

    [TestMethod]
    public void Read_AlternateContent_TakesTheBranchOfThePartAndKeepsTheText()
    {
        const string Xml = "<a:effectDag><mc:AlternateContent><mc:Choice Requires=\"x\"><x:new/></mc:Choice><mc:Fallback><a:softEdge rad=\"9\"/></mc:Fallback></mc:AlternateContent></a:effectDag>";
        EffectDag dag = ReadClean(Xml);
        Assert.AreEqual(new DagListEffect(new EffectList(SoftEdge: new SoftEdge(new Length(9)))), dag.Root.Children.Single());
        Assert.IsTrue(dag.IsComplete);
        Assert.AreEqual(Xml, Plain(WriteDag(dag)));
    }

    [TestMethod]
    public void Read_IgnorableContentOfThePart_IsIgnoredInsideTheGraph()
    {
        EffectDag dag = Read("<a:effectDag><x:hint/><a:grayscl x:note=\"1\"/></a:effectDag>", out RecordingDiagnosticsSink sink, " mc:Ignorable=\"x\"");
        sink.AssertNone();
        Assert.AreEqual(new DagImageEffect(new GrayscaleEffect()), dag.Root.Children.Single());
        Assert.IsTrue(dag.IsComplete);
        StringAssert.Contains(WriteDag(dag), "x:note=\"1\"");
    }

    // ---- limits -----------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Read_NestedToTheLimit_IsRead()
    {
        EffectDag dag = ReadClean(Nested(32));
        Assert.IsTrue(dag.IsComplete);
        Assert.AreEqual(NestedContainer(32), dag.Root);
    }

    [TestMethod]
    public void Read_NestedDeeperThanTheLimit_IsPreservedWithoutATreeAndReportsPS1004()
    {
        EffectDag dag = Read(Nested(33), out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1004");
        Assert.AreEqual(0, dag.Root.Children.Count);
        Assert.IsFalse(dag.IsComplete);

        // <a:cont></a:cont> keeps its spelling: the text of the file is what is written.
        Assert.AreEqual(Nested(33), Plain(WriteDag(dag)));
    }

    [TestMethod]
    public void Read_ContainersInsideBlendsAndPictures_CountTowardsTheLimit()
    {
        const string Open = "<a:fill><a:blipFill><a:blip r:embed=\"rId1\"><a:alphaMod><a:cont><a:blend blend=\"over\"><a:cont>";
        const string Close = "</a:cont></a:blend></a:cont></a:alphaMod></a:blip></a:blipFill></a:fill>";

        // 1 + 2 * 15 = 31 containers are within the limit, 1 + 2 * 16 = 33 are not.
        EffectDag within = ReadClean("<a:effectDag>" + string.Concat(Enumerable.Repeat(Open, 15)) + string.Concat(Enumerable.Repeat(Close, 15)) + "</a:effectDag>");
        Assert.IsTrue(within.IsComplete);
        Assert.AreEqual(31, within.Root.Depth);

        EffectDag beyond = Read("<a:effectDag>" + string.Concat(Enumerable.Repeat(Open, 16)) + string.Concat(Enumerable.Repeat(Close, 16)) + "</a:effectDag>", out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1004");
        Assert.IsFalse(beyond.IsComplete);
    }

    [TestMethod]
    public void Read_MoreElementsThanTheLimit_IsPreservedWithoutATree()
    {
        // The root counts as one element.
        EffectDag within = ReadClean("<a:effectDag>" + string.Concat(Enumerable.Repeat("<a:grayscl/>", 9_999)) + "</a:effectDag>");
        Assert.AreEqual(9_999, within.Root.Children.Count);

        string over = "<a:effectDag type=\"tree\" name=\"big\">" + string.Concat(Enumerable.Repeat("<a:grayscl/>", 10_000)) + "</a:effectDag>";
        EffectDag beyond = Read(over, out RecordingDiagnosticsSink sink);
        _ = sink.Only("PS1004");
        Assert.AreEqual(new EffectContainer(EffectContainerType.Tree, "big"), beyond.Root);
        Assert.AreEqual(over, Plain(WriteDag(beyond)));
    }

    [TestMethod]
    public void EffectContainer_CannotBeNestedDeeperThanTheLimit()
    {
        EffectContainer deepest = NestedContainer(32);
        Assert.AreEqual(32, deepest.Depth);
        _ = Assert.ThrowsExactly<ArgumentException>(() => new EffectContainer(children: [new DagContainer(deepest)]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new EffectContainer(children: [new DagBlend(BlendMode.Over, deepest)]));
        _ = Assert.ThrowsExactly<ArgumentException>(() => new EffectContainer() with { Children = [new DagImageEffect(new AlphaModulateEffect(deepest))] });
        _ = Assert.ThrowsExactly<ArgumentException>(
            () => new EffectContainer(children: [new DagFill(new PictureFill(new Blip(s_png, effects: [new AlphaModulateEffect(deepest)])))]));
    }

    // ---- writing ------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Write_UnchangedGraph_IsVerbatim()
    {
        string[] fixtures =
        [
            "<a:effectDag/>",
            "<a:effectDag type=\"sib\"></a:effectDag>",
            "<a:effectDag  name = 'q'>\r\n  <!-- c --><a:relOff ty=\"0\"   tx=\"0\"/><?pi v?>&#x41;</a:effectDag>",
            "<a:effectDag>" + string.Concat(s_fixtures.Select(static f => f.Xml)) + "</a:effectDag>",
        ];

        foreach (string fixture in fixtures)
        {
            // The relationships of the part that is written are those of the part that was read.
            EffectDag dag = Read(fixture, out _);
            Assert.AreEqual(dag.Source.Xml, WriteDag(dag, ReadRelationships()), fixture);
        }

        string all = fixtures[^1];
        Assert.AreEqual(all, Plain(WriteDag(ReadClean(all), ReadRelationships())));
    }

    [TestMethod]
    public void Write_ToAnotherPart_GivesTheRelationshipsOfThatPart()
    {
        const string Xml = "<a:effectDag><a:fill><a:blipFill><a:blip r:embed=\"{0}\"/></a:blipFill></a:fill><a:fill><a:blipFill><a:blip r:link=\"{1}\"/></a:blipFill></a:fill>"
            + "<a:fill><a:blipFill><a:blip r:embed=\"{0}\"/></a:blipFill></a:fill></a:effectDag>";
        EffectDag dag = ReadClean(string.Format(CultureInfo.InvariantCulture, Xml, "rId1", "rId7"));

        var relationships = new RelationshipCollection(PartName.Parse("/ppt/slides/slide2.xml"));
        _ = relationships.Add("http://schemas.openxmlformats.org/officeDocument/2006/relationships/slideLayout", "../slideLayouts/slideLayout1.xml", TargetMode.Internal, "rId1");
        string written = Plain(WriteDag(dag, relationships));

        Relationship image = relationships.Single(static r => r.Target.EndsWith("image1.png", StringComparison.Ordinal));
        Relationship link = relationships.Single(static r => r.TargetMode == TargetMode.External);
        Assert.AreEqual(3, relationships.Count);
        Assert.AreNotEqual("rId1", image.Id);
        Assert.AreEqual("https://example.com/a.png", link.Target);
        Assert.AreEqual(string.Format(CultureInfo.InvariantCulture, Xml, image.Id, link.Id), written);
    }

    [TestMethod]
    public void Write_UnresolvedRelationship_IsLeftOutOfAPartThatDoesNotHaveIt()
    {
        EffectDag dag = Read("<a:effectDag><a:fill><a:blipFill><a:blip r:embed=\"rId99\"/></a:blipFill></a:fill></a:effectDag>", out _);
        Assert.AreEqual("<a:effectDag><a:fill><a:blipFill><a:blip/></a:blipFill></a:fill></a:effectDag>", Plain(WriteDag(dag)));
    }

    [TestMethod]
    public void Write_Null_WritesNothing()
    {
        _ = Write(static writer =>
        {
            Assert.IsFalse(EffectDagMapping.Write(writer, null, WriteHost(new RelationshipCollection())));
            writer.StartElement("a", "x");
            writer.EndElement();
        });
    }

    [TestMethod]
    public void WriteContainer_FromTheModel_GivesTheGoldenXmlAndReadsBack()
    {
        // Attributes at their default are left out of a container that code made; the other fixtures are in the writer's spelling.
        string[] defaults = ["<a:alphaOutset rad=\"0\"/>"];
        (string Xml, DagEffect Expected)[] fixtures = [.. s_fixtures.Where(f => !defaults.Contains(f.Xml))];
        var container = new EffectContainer(EffectContainerType.Tree, "m", [.. fixtures.Select(static f => f.Expected)]);
        RelationshipCollection relationships = ReadRelationships();

        string written = Plain(Write(writer => EffectDagMapping.WriteContainer(writer, container, WriteHost(relationships), "a")));

        EffectDag back = ReadClean("<a:effectDag>" + written + "</a:effectDag>");
        Assert.AreEqual(new DagContainer(container), back.Root.Children.Single());
        StringAssert.StartsWith(written, "<a:cont type=\"tree\" name=\"m\"><a:cont/><a:cont type=\"tree\" name=\"n\"><a:grayscl/></a:cont><a:effect ref=\"fillLine\"/>");
        StringAssert.Contains(written, "<a:alphaOutset rad=\"-12700\"/><a:alphaOutset/>");
        StringAssert.Contains(written, "<a:blend blend=\"mult\"><a:cont name=\"b\"/></a:blend><a:blur rad=\"63500\" grow=\"0\"/>");
        StringAssert.Contains(written, "<a:fill>" + RedFill + "</a:fill><a:fill><a:grpFill/></a:fill>");
        StringAssert.Contains(written, "<a:relOff tx=\"-25000\" ty=\"150000\"/><a:relOff/>");
        StringAssert.EndsWith(written, "<a:xfrm sx=\"50000\" sy=\"-100000\" kx=\"60000\" ky=\"-120000\" tx=\"12700\" ty=\"-25400\"/><a:xfrm/></a:cont>");
    }

    // ---- the records -------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Equality_IsThatOfTheTree_UnlessTheTreeIsNotComplete()
    {
        EffectDag first = ReadClean("<a:effectDag><a:alphaOutset/></a:effectDag>");
        EffectDag same = ReadClean("<a:effectDag type=\"sib\"><a:alphaOutset rad=\"0\"></a:alphaOutset></a:effectDag>");
        Assert.AreEqual(first, same);
        Assert.AreEqual(first.GetHashCode(), same.GetHashCode());
        Assert.AreNotEqual(first, ReadClean("<a:effectDag><a:alphaOutset rad=\"1\"/></a:effectDag>"));

        EffectDag bogus = Read("<a:effectDag><a:bogus1/></a:effectDag>", out _);
        Assert.AreEqual(bogus, Read("<a:effectDag><a:bogus1/></a:effectDag>", out _));
        Assert.AreNotEqual(bogus, Read("<a:effectDag><a:bogus2/></a:effectDag>", out _));
    }

    [TestMethod]
    public void EffectDag_HasNoPublicWayToCreateOrEditIt()
    {
        Assert.AreEqual(0, typeof(EffectDag).GetConstructors().Length);
        Assert.IsTrue(typeof(EffectDag).GetProperties().All(static property => property.SetMethod is null));
    }

    [TestMethod]
    public void DagListEffect_DeclaresExactlyOneEffect()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new DagListEffect(EffectList.Empty));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new DagListEffect(new EffectList(Blur: Blur.Default, SoftEdge: new SoftEdge(new Length(1)))));
        _ = Assert.ThrowsExactly<ArgumentNullException>(static () => new DagListEffect(null!));
    }
}
