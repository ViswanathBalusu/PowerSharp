// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt.Editing;
using static PowerSharp.Tests.SmartArt.LayoutKit;
using static PowerSharp.Tests.SmartArt.Styles.StyledDiagram;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The shapes of a node and their overrides (T18.17.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-060")]
[Requirement("FR-SMA-061")]
[Requirement("FR-SMA-062")]
[Requirement("FR-SMA-063")]
[Requirement("FR-SMA-065")]
public sealed class NodeFormatTests
{
    [TestMethod]
    public void Primary_IsTheShapeThatTakesTheText_AndTheOthersFollow()
    {
        using LayoutKit.Deck deck = TwoShapes();
        SmartArtNodeFormat format = deck.Diagram.Nodes[0].Format;

        Assert.AreEqual("box", format.Primary.PresentationName);
        Assert.AreEqual("back box", string.Join(' ', format.Shapes.Select(static shape => shape.PresentationName)));
        Assert.AreEqual("back", format.GetShape("back")!.PresentationName);
        Assert.IsNull(format.GetShape("nothing"));
        Assert.IsFalse(format.HasOverrides);
    }

    [TestMethod]
    public void Overrides_AreWrittenToThePresentationPoint_AndResetRemovesThem()
    {
        using LayoutKit.Deck deck = TwoShapes();
        SmartArtNodeFormat format = deck.Diagram.Nodes[0].Format;
        SmartArtShapeFormat shape = format.Primary;

        shape.Fill = new SolidFill(ColorSpec.FromHex("112233"));
        shape.SetGeometry(PresetShape.Ellipse);
        shape.Placement = new CustomPlacement(ScaleX: new Ratio(150000), Angle: new Angle(5400000), CustomText: true);

        Assert.IsTrue(format.HasOverrides);
        string xml = EditingDeck.Xml(deck.Diagram);
        StringAssert.Contains(xml, "custScaleX=\"150000\"");
        StringAssert.Contains(xml, "custAng=\"5400000\"");
        StringAssert.Contains(xml, "custT=\"1\"");
        StringAssert.Contains(xml, "prst=\"ellipse\"");
        StringAssert.Contains(xml, "val=\"112233\"");
        SmartArtDiagram reloaded = EditingDeck.Reload(deck.Diagram, out PowerSharp.Presentation presentation);
        using (presentation)
        {
            SmartArtPoint point = reloaded.Data.Points.Single(point => point.ModelId == shape.Point.ModelId);
            Assert.AreEqual(PresetShape.Ellipse, ((PresetGeometry)point.ShapeProperties!.Geometry!).Preset);
            Assert.AreEqual(150000, point.PropertySet!.CustomPlacement!.ScaleX);
        }

        format.Reset();

        Assert.IsFalse(format.HasOverrides);
        Assert.IsNull(format.Primary.Fill);
        Assert.IsNull(format.Primary.Geometry);
        Assert.AreEqual(new CustomPlacement(), format.Primary.Placement);
        Assert.IsFalse(EditingDeck.Xml(deck.Diagram).Contains("cust", StringComparison.Ordinal));
    }

    private static LayoutKit.Deck TwoShapes()
    {
        var back = new LayoutNode { Name = "back", StyleLabel = "bgShp", Children = [new AlgorithmElement { Type = AlgorithmType.Space }, new ShapeElement { Type = "rect" }, Of(On("self", "node"))] };
        var box = new LayoutNode { Name = "box", StyleLabel = "node1", Children = Shown("box", On("self", "node")).Children };
        var deck = new LayoutKit.Deck("1 2", Node("root", Each(On("ch", "node"), back, box)));
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        return deck;
    }
}
