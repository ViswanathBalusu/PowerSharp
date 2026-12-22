// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.Formats.Pptx.SmartArt;

/// <summary>The same input and the same edits give the same bytes (T18.07.06).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("SR-SMA-124")]
[Requirement("TR-SMA-016")]
public sealed class DeterminismTests
{
    [TestMethod]
    public void EditedDiagrams_AreSavedAlike()
    {
        SavedDeck first = Edit();
        SavedDeck second = Edit();

        Assert.IsTrue(first.Package.AsSpan().SequenceEqual(second.Package));
        string[] ids = [.. first.Xml("ppt/diagrams/data1.xml").Descendants().Select(static element => element.Attribute("modelId")?.Value).OfType<string>()];
        Assert.HasCount(ids.Length, ids.Distinct());
        Assert.IsGreaterThan(10, ids.Count(static id => id.StartsWith('{')), "The edits made IDs.");
    }

    [TestMethod]
    public void CopiedAndAddedDiagrams_AreSavedAlike()
    {
        SavedDeck first = Copy();

        Assert.IsTrue(first.Package.AsSpan().SequenceEqual(Copy().Package));
        Assert.Contains("data2", first.Diagrams);
    }

    [TestMethod]
    public void IdsOfADiagram_DoNotDependOnAnotherDiagram()
    {
        using var alone = new Deck("A");
        using var beside = new Deck("A");
        var other = new SmartArtFrame();
        beside.Presentation.Slides[0].Shapes.Shapes.AttachLast(other);
        other.Diagram.Data.PointList.Items.AttachLast(new SmartArtPoint("9", PointType.Document));
        _ = other.Diagram.AddNode();

        Assert.AreEqual(alone.Diagram.AddNode().ModelId, beside.Diagram.AddNode().ModelId);
    }

    private static SavedDeck Edit()
    {
        using var deck = new Deck("A{B} C", Layout());
        SmartArtDiagram diagram = deck.Diagram;
        diagram.AddNode("new").AddChild("below");
        diagram.Nodes[0].SetPicture(deck.Presentation.Images.Add(SmartArtDeck.Png(7)));
        diagram.Nodes[1].Demote();
        diagram.SetReversed(true);
        diagram.SetNodes([new SmartArtNodeSpec("first", [new SmartArtNodeSpec(null, Key: diagram.Nodes[0].Key)]), new SmartArtNodeSpec("second")]);
        Assert.IsTrue(diagram.RebuildPresentation());
        return SavedDeck.Save(deck.Presentation);
    }

    private static SavedDeck Copy()
    {
        using var deck = new Deck("A{B} C", Layout());
        var copy = (SmartArtFrame)deck.Presentation.Slides[0].Shapes.Shapes.InsertClone(1, SmartArtDeck.FrameOf(deck.Presentation));
        SmartArtDiagram diagram = copy.Diagram;
        _ = diagram.AddNode("only here");
        Assert.IsTrue(diagram.RebuildPresentation());
        return SavedDeck.Save(deck.Presentation);
    }

    private static LayoutNode Layout()
    {
        return Node("root", Each(On("ch", "node"), Shown("item", On("desOrSelf", "node")), Node("image", new ShapeElement { Type = "rect", PicturePlaceholder = true }, Of())));
    }
}
