// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.RichText;
using System.IO;
using PowerSharp.AgentInterface.Operations.Text;
using PowerSharp.Formatting;
using System.Collections.Generic;
using System.Text.Json;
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

    [TestMethod]
    public void SetSmartArtNodeFormat_AppliesFillLineAndEffectsToTheSelectedShapes()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");
        var operation = new SetSmartArtNodeFormatOperation
        {
            Target = plan,
            Shape = "all",
            Fill = new FillSpecJson(JsonElement.Parse("\"accent2\"")),
            Line = new LineSpecJson(JsonElement.Parse("""{ "width": "2pt" }""")),
            Effects = new EffectsSpecJson(JsonElement.Parse("""{ "glow": { "radius": "4pt", "color": "accent3" } }""")),
        };

        _ = Applied(presentation, operation);

        Assert.IsNotEmpty(Node(presentation, "Plan").Format.Shapes);
        foreach (SmartArtShapeFormat shape in Node(presentation, "Plan").Format.Shapes)
        {
            Assert.IsInstanceOfType<SolidFill>(shape.Fill);
            Assert.AreEqual(25400L, shape.Line!.Width!.Value.Emu);
            Assert.IsInstanceOfType<EffectList>(shape.Effects);
        }

        Assert.IsNull(Node(presentation, "Build").Format.Primary.Fill);
        _ = Applied(presentation, new SetSmartArtNodeFormatOperation { Target = plan, Reset = true, Fill = new FillSpecJson(JsonElement.Parse("\"none\"")) });
        SmartArtShapeFormat primary = Node(presentation, "Plan").Format.Primary;
        Assert.IsInstanceOfType<NoFill>(primary.Fill);
        Assert.IsNull(primary.Line);
    }

    [TestMethod]
    public void SetSmartArtNodeText_TakesParagraphs()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");
        IReadOnlyList<TextParagraphJson> paragraphs = [new() { Text = "Think" }, new() { Text = "Write" }];

        _ = Applied(presentation, new SetSmartArtNodeTextOperation { Target = plan, Paragraphs = paragraphs });

        SmartArtNode node = Frame(presentation).Diagram.Nodes[0];
        Assert.AreEqual("Think|Write", string.Join('|', node.Text.Paragraphs.Select(static paragraph => paragraph.Text)));
        Assert.AreEqual("PSA3805", Error(presentation, new SetSmartArtNodeTextOperation { Target = plan }).Code);
    }

    [TestMethod]
    public void TheGenericTextOperations_WorkOnNodeText()
    {
        using Presentation presentation = Deck();
        string plan = NodeRef(presentation, "Plan");
        string Lines()
        {
            return string.Join('|', Frame(presentation).Diagram.Nodes[0].Text.Paragraphs.Select(static paragraph => paragraph.Text));
        }

        _ = Applied(presentation, new SetTextOperation { Target = plan + "/text", Text = "Design work", ExpectText = "Plan" });
        Assert.AreEqual("Design work", Lines());
        _ = Applied(presentation, new InsertTextOperation { Target = plan + "/text/para:0@0..0", Text = "Good " });
        Assert.AreEqual("Good Design work", Lines());
        _ = Applied(presentation, new DeleteTextOperation { Target = plan + "/text/para:0@0..5" });
        Assert.AreEqual("Design work", Lines());
        _ = Applied(presentation, new InsertParagraphOperation { Target = plan + "/text", Text = "Review" });
        Assert.AreEqual("Design work|Review", Lines());
        _ = Applied(presentation, new DeleteParagraphOperation { Target = plan + "/text/para:1" });
        _ = Applied(presentation, new SetTextOperation { Target = plan + "/text/para:0", Text = "Design study" });
        Assert.AreEqual("Design study", Lines());
        Assert.AreEqual("PSA3802", Error(presentation, new SetTextOperation { Target = plan + "/text", Text = "x", ExpectText = "Plan" }).Code);

        using var reopened = Presentation.Load(new MemoryStream(ObjectDecks.Save(presentation)));
        Assert.AreEqual("Design study", SmartArtTextScope.TextOf(Frame(reopened).Diagram.Nodes[0]));
        Assert.AreEqual("Design study,-Scope,Build", Tree(presentation));
    }
}
