// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Pictures;
using PowerSharp.AgentInterface.Operations.SmartArt;
using PowerSharp.Primitives;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.SmartArt;
using static PowerSharp.Tests.Agent.Operations.SmartArt.SmartArtOps;

namespace PowerSharp.Tests.Agent.Operations.SmartArt;

/// <summary>Text, format and picture of a node (T18.25.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-315")]
[Requirement("FR-SMA-316")]
[Requirement("FR-SMA-317")]
public sealed class NodeContentOperationTests
{
    [TestMethod]
    public void SetSmartArtNodeText_HonoursTheExpectedText()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");

        Assert.AreEqual("PSA3802", Error(presentation, new SetSmartArtNodeTextOperation { Target = plan, Text = "Think", ExpectText = "Other" }).Code);
        ApplyResult result = Applied(presentation, new SetSmartArtNodeTextOperation { Target = plan, Text = "Think", ExpectText = "Plan" });

        Assert.AreEqual("Think,-Scope,Build", Tree(presentation));
        Assert.IsTrue(result.Operations[0].Changed.Any(reference => reference.ToString() == plan));
    }

    [TestMethod]
    public void SetSmartArtNodeFormat_ResetsThenChanges()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");

        _ = Applied(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Geometry = "ellipse", Placement = new() { ScaleX = 150 } });
        SmartArtShapeFormat shape = Node(presentation, "Plan").Format.Primary;
        Assert.IsNotNull(shape.Geometry);
        Assert.AreEqual(Ratio.FromPercent(150), shape.Placement.ScaleX);
        _ = Applied(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Reset = true, Placement = new() { ScaleY = 50 } });
        shape = Node(presentation, "Plan").Format.Primary;
        Assert.IsNull(shape.Geometry);
        Assert.IsNull(shape.Placement.ScaleX);
        Assert.AreEqual(Ratio.FromPercent(50), shape.Placement.ScaleY);

        Assert.AreEqual("PSA1812", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Shape = "nothing", Reset = true }).Code);
        Assert.AreEqual("PSA1814", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Geometry = "blob" }).Code);
        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan }).Code);
        Assert.AreEqual("PSA3806", Error(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Placement = new() { Degrees = 4_000 } }).Code);
    }

    [TestMethod]
    public void SetSmartArtNodePicture_NeedsAPictureShape()
    {
        using Presentation presentation = Deck();
        ImageSourceSpecJson image = Png();

        Assert.AreEqual("PSA1815", Error(presentation, new SetSmartArtNodePictureOperation { Target = NodeRef(presentation, "Plan"), Image = image }).Code);
    }

    // No library layout with a picture shape is available yet, so the layout is one of the test.
    [TestMethod]
    public void SetSmartArtNodePicture_PutsThePictureIntoThePictureShape()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(
            LayoutKit.On("ch", "node"),
            LayoutKit.Shown("caption", LayoutKit.On("self", "node")),
            LayoutKit.Node("image", new ShapeElement { Type = "rect", PicturePlaceholder = true }, LayoutKit.Of()))));
        SmartArtNode node = deck.Diagram.Nodes[1];

        ApplyResult result = Applied(deck.Presentation, new SetSmartArtNodePictureOperation { Target = ElementRef.Of(node).ToString(), Image = Png() });

        CollectionAssert.AreEqual(ObjectDecks.Png, node.Picture!.Image!.Value.Resolve(deck.Presentation).ReadAllBytes().ToArray());
        Assert.IsNull(deck.Diagram.Nodes[0].Picture);
        Assert.IsNotEmpty(result.Operations[0].Changed);
    }

    [TestMethod]
    public void LintAndValidation_DoNotBuildPresentationPoints()
    {
        using var deck = new LayoutKit.Deck("A B", LayoutKit.Node("root", LayoutKit.Each(LayoutKit.On("ch", "node"), LayoutKit.Shown("item", LayoutKit.On("self", "node")))));
        long version = deck.Presentation.Version;
        int points = deck.Data.Points.Count;

        _ = new PowerSharp.AgentInterface.Lint.DeckLinter().Lint(deck.Presentation);
        OpError error = Error(deck.Presentation, new SetSmartArtNodePictureOperation { Target = ElementRef.Of(deck.Diagram.Nodes[0]).ToString(), Image = Png() });

        Assert.AreEqual("PSA1815", error.Code);
        Assert.AreEqual((version, points), (deck.Presentation.Version, deck.Data.Points.Count));
    }

    private static ImageSourceSpecJson Png()
    {
        return new ImageSourceSpecJson { DataUri = "data:image/png;base64," + Convert.ToBase64String(ObjectDecks.Png) };
    }
}
