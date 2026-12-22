// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Rendering.SmartArt;
using PowerSharp.Rendering.Tests.SmartArt.Oracle;
using PowerSharp.Shapes.Geometry;
using PowerSharp.Testing;

namespace PowerSharp.Rendering.Tests.SmartArt;

[TestClass]
[Requirement("FR-SMA-181")]
public sealed class OutputShapeTests
{
    public static IEnumerable<object[]> Observed => ObservedCases.Names("engine/output");

    public static IEnumerable<object[]> Connectors => ObservedCases.Names("engine/connectors");

    // Order, hidden shapes, lines and turned shapes.
    [TestMethod]
    [DynamicData(nameof(Observed))]
    public void Shapes_AreThoseOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/output", name);
    }

    [TestMethod]
    [DynamicData(nameof(Connectors))]
    public void Connectors_AreThoseOfPowerPoint(string name)
    {
        ObservedCases.Check("engine/connectors", name);
    }

    [TestMethod]
    public void Preset_TakesItsAdjustments()
    {
        PresetGeometry geometry = One("<shape type=\"roundRect\"><adjLst><adj idx=\"1\" val=\"0.1\"/><adj idx=\"9\" val=\"1\"/></adjLst></shape>").Geometry as PresetGeometry ?? throw new AssertFailedException();
        Assert.AreEqual(PresetShape.RoundRectangle, geometry.Preset);
        Assert.AreEqual(10_000, geometry.DescribeAdjustments().Single().Value);
    }

    [TestMethod]
    public void Attributes_AreKept()
    {
        OutputShape shape = One("<shape type=\"ellipse\" lkTxEntry=\"1\" blipPhldr=\"1\" r:blip=\"rId7\" hideGeom=\"1\"/>");
        Assert.AreEqual((true, true, true, "rId7"), (shape.LocksText, shape.IsPicturePlaceholder, shape.HidesGeometry, shape.PictureRelationshipId));
        shape = One("<shape type=\"ellipse\" r:blip=\"\"/>");
        Assert.AreEqual((false, false, false, null), (shape.LocksText, shape.IsPicturePlaceholder, shape.HidesGeometry, shape.PictureRelationshipId));
    }

    [TestMethod]
    public void Rotation_TurnsTheShape()
    {
        Assert.AreEqual(Angle.FromDegrees(180), One("<shape type=\"rect\" rot=\"180\"/>").Rotation);
        Assert.AreEqual(Angle.FromDegrees(270), One("<shape type=\"rect\" rot=\"-90\"/>").Rotation);
    }

    [TestMethod]
    [DataRow("<shape type=\"none\"/>")]
    [DataRow("<shape/>")]
    [DataRow("")]
    public void NoType_GivesNoShape(string shape)
    {
        using var diagram = new TestDiagram(Layout(shape), TestDiagram.Nodes(1));
        Assert.IsEmpty(diagram.Run());
    }

    [TestMethod]
    [Requirement("FR-SMA-184")]
    [DataRow("<alg type=\"lin\"/>", "<shape type=\"rect\"/>", "")]
    [DataRow("<alg type=\"spiral\"/>", "<shape type=\"rect\"/>", "PS1810")]
    [DataRow("<alg type=\"lin\"><param type=\"linDir\" val=\"fromX\"/></alg>", "<shape type=\"rect\"/>", "PS1810")]
    [DataRow("<alg type=\"lin\"/>", "<shape type=\"cloudy\"/>", "PS1810")]
    public void UnknownValues_AreReportedAndReplaced(string algorithm, string shape, string codes)
    {
        using var diagram = new TestDiagram(Layout(shape).Replace("<alg type=\"lin\"/>", algorithm, StringComparison.Ordinal), TestDiagram.Nodes(1));
        Assert.AreEqual(PresetGeometry.Create(PresetShape.Rectangle), diagram.Run().Single().Geometry);
        Assert.AreEqual(codes, diagram.Codes);
    }

    [TestMethod]
    [DataRow("", "", "a b c")]
    [DataRow("zOrderOff=\"4\"", "", "b c a")]
    [DataRow("", "zOrderOff=\"-4\"", "c a b")]
    [DataRow("zOrderOff=\"99\"", "", "b c a")]
    public void ZOrder_FollowsTheOffsets(string first, string last, string expected)
    {
        Assert.AreEqual(expected, Order(string.Empty, first, last));
    }

    [TestMethod]
    [DataRow("", "back a b c")]
    [DataRow("chOrder=\"t\"", "c b a back")]
    public void ChildOrder_PutsTheItemsBelowOrAbove(string order, string expected)
    {
        Assert.AreEqual(expected, Order(order, string.Empty, string.Empty, "<shape type=\"rect\"/>"));
    }

    [TestMethod]
    [Timeout(60_000)]
    [Requirement("FR-SMA-185")]
    public void Layout_IsTheSameEveryTime()
    {
        const string Definition = """
            <layoutNode name="root"><alg type="cycle"/><constrLst><constr type="w" for="ch" val="37"/><constr type="h" for="ch" refType="w" refFor="ch" refForName="a" fact="0.31"/><constr type="primFontSz" for="ch" op="equ" val="60"/></constrLst>
            <forEach axis="ch" ptType="node"><layoutNode name="a"><alg type="tx"/><shape type="roundRect"/><presOf axis="self"/><ruleLst><rule type="primFontSz" val="5"/></ruleLst></layoutNode></forEach></layoutNode>
            """;
        string? first = null;
        for (int i = 0; i < 100; i++)
        {
            using var diagram = new TestDiagram(Definition, TestDiagram.Nodes(7));
            string shapes = string.Join('|', diagram.Run().Select(static shape => FormattableString.Invariant(
                $"{shape.Bounds.X.Emu} {shape.Bounds.Y.Emu} {shape.Bounds.Width.Emu} {shape.Bounds.Height.Emu} {shape.Rotation.Degrees} {shape.Block.PrimaryPt}")));
            first ??= shapes;
            Assert.AreEqual(first, shapes);
        }
    }

    private static string Order(string order, string first, string last, string shape = "")
    {
        using var diagram = new TestDiagram(
            $"""
            <layoutNode name="back" {order}><alg type="lin"/>{shape}<layoutNode name="a"><alg type="tx"/><shape type="rect" {first}/></layoutNode>
            <layoutNode name="b"><alg type="tx"/><shape type="rect"/></layoutNode><layoutNode name="c"><alg type="tx"/><shape type="rect" {last}/></layoutNode></layoutNode>
            """,
            TestDiagram.Nodes(1));
        return string.Join(' ', diagram.Run().Select(static output => output.Item.Name));
    }

    private static OutputShape One(string shape)
    {
        using var diagram = new TestDiagram(Layout(shape), TestDiagram.Nodes(1));
        return diagram.Run().Single();
    }

    private static string Layout(string shape)
    {
        return $"<layoutNode name=\"root\"><alg type=\"lin\"/><layoutNode name=\"a\"><alg type=\"tx\"/>{shape}<presOf axis=\"ch\" ptType=\"node\"/></layoutNode></layoutNode>";
    }
}
