// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using PowerSharp.Pictures;
using PowerSharp.Primitives;
using PowerSharp.RichText;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt.Editing;

/// <summary>The assistant flag, the text and the picture of a node (T18.09.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-030")]
[Requirement("FR-SMA-048")]
[Requirement("FR-SMA-049")]
[Requirement("FR-SMA-064")]
public sealed class NodeContentTests
{
    [TestMethod]
    public void SetAssistant_KeepsTheNode()
    {
        using var deck = new Deck("A{B} C");
        SmartArtNode node = deck.Diagram.Nodes[0];
        SmartArtNodeKey key = node.Key;

        node.SetAssistant(true);

        Assert.AreEqual((SmartArtNodeKind.Assistant, "A", key, "A{B} C"), (node.Kind, node.ModelId, node.Key, EditingDeck.Outline(deck.Diagram)));
        SmartArtDiagram reloaded = EditingDeck.Reload(deck.Diagram, out Presentation presentation);
        using (presentation)
        {
            Assert.IsTrue(reloaded.FindNodeByModelId("A")!.IsAssistant);
        }

        node.SetAssistant(false);
        Assert.IsFalse(node.IsAssistant);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Diagram.Document.SetAssistant(true));
    }

    [TestMethod]
    public void SetText_GivesEveryLineTheFormatOfTheFirstRun()
    {
        using var deck = new Deck("A");
        SmartArtNode node = deck.Diagram.AddNode("one\ntwo");
        node.Text.Paragraphs[0].Runs.First().Properties.Bold = true;
        node.Text.Paragraphs[1].Runs.First().Properties.Italic = true;

        node.SetText("x\ny\nz");

        Assert.AreEqual("x True , y True , z True ", string.Join(", ", node.Text.Paragraphs.Select(static paragraph =>
        {
            Run run = paragraph.Runs.Single();
            return run.Text + " " + run.Properties.Bold + " " + run.Properties.Italic;
        })));
        node.SetText("only");
        Assert.AreEqual("only", node.Text.GetPlainText());
        Assert.HasCount(1, node.Text.Paragraphs);
    }

    [TestMethod]
    public void SetText_RefusesABadTextBeforeAnyChange()
    {
        using var deck = new Deck("A");
        SmartArtNode node = deck.Diagram.AddNode("one\ntwo");
        string xml = EditingDeck.Xml(deck.Diagram);

        _ = Assert.ThrowsExactly<ArgumentException>(() => node.SetText("a\u0001"));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => node.SetText(null!));

        Assert.AreEqual(xml, EditingDeck.Xml(deck.Diagram));
    }

    [TestMethod]
    public void DeclaredFontSize_IsKeptByTheTextShapes()
    {
        // The picture shape shows the node as well, but not its text.
        using var deck = new Deck("A B", Node("root", Each(On("ch", "node"), Leaf("mark"), Shown("item", On("self", "node")))));
        SmartArtNode node = deck.Diagram.Nodes[0];
        node.SetText("one");
        Assert.IsFalse(deck.Diagram.Data.Points.Any(static point => point.Type == PointType.Presentation));

        node.Text.Paragraphs[0].Runs.First().Properties.Size = Length.FromPoints(20);

        Assert.AreEqual("item@A", CustomTexts(deck.Data));
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        Assert.AreEqual("item@A", CustomTexts(deck.Data));

        // The flag belongs to the size, not to the text.
        node.SetText("two\nthree");
        Assert.AreEqual("item@A", CustomTexts(deck.Data));
        deck.Diagram.Nodes[1].SetText("four");
        Assert.AreEqual("item@A", CustomTexts(deck.Data));
    }

    [TestMethod]
    public void SetPicture_FillsThePlaceholderOfTheNode()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Shown("caption", On("self", "node")), Node("image", new ShapeElement { Type = "rect", PicturePlaceholder = true }, Of())));
        using var deck = new Deck("A B", root);
        SmartArtNode node = deck.Diagram.Nodes[1];
        Assert.IsNull(node.Picture);
        PresentationImage image = deck.Presentation.Images.Add(SmartArtDeck.Png(9));

        node.SetPicture(image);

        Assert.AreEqual(("image", image.Id), (node.Picture!.PresentationName, node.Picture.Image!.Value.Id));
        Assert.IsNull(deck.Diagram.Nodes[0].Picture);
        Assert.AreEqual(string.Empty, EditingDeck.Violations(deck.Diagram));
        using Presentation reloaded = SmartArtDeck.Reload(deck.Presentation);
        SmartArtNodePicture? saved = SmartArtDeck.FrameOf(reloaded).Diagram.Nodes[1].Picture;
        Assert.AreEqual(("image", image.Id), (saved!.PresentationName, saved.Image!.Value.Id));
    }

    [TestMethod]
    public void SetPicture_NeedsAPlaceholder()
    {
        using var deck = new Deck("A", Node("root", Each(On("ch", "node"), Shown("item", On("self", "node")))));
        PresentationImage image = deck.Presentation.Images.Add(SmartArtDeck.Png(9));

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Diagram.Nodes[0].SetPicture(image));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => deck.Diagram.Nodes[0].SetPicture(null!));
    }

    private static string CustomTexts(SmartArtDataModel data)
    {
        return string.Join(' ', data.Points.Where(static point => point.PropertySet?.CustomPlacement?.CustomText == true)
            .Select(static point => point.PropertySet!.PresentationName + "@" + point.PropertySet.PresentationAssociationId));
    }
}
