// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Linq;
using System.Threading;
using PowerSharp.Formats.Pptx.SmartArt;
using PowerSharp.Primitives.Limits;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.SmartArt;
using PowerSharp.Tests.SmartArt.Editing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>The limits of diagrams (T18.08.05) and that a build which breaks one, or is cancelled, changes nothing (T18.10.07).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-410")]
[Requirement("FR-SMA-411")]
[Requirement("FR-SMA-412")]
[Requirement("FR-SMA-414")]
public sealed class LimitTests
{
    [TestMethod]
    [DataRow(5, "")]
    [DataRow(4, "PS1808")]
    public void Points_AreLimited(int most, string expected)
    {
        // The document point, a node with its two transitions, and the connection.
        var deck = new SmartArtDeck { Data = EditingDeck.Data("A") };
        using Presentation presentation = deck.Load(new LoadOptions { Limits = ResourceLimits.Server with { SmartArtMaxPoints = most } });

        Assert.AreEqual(expected, deck.SmartArtCodes);
    }

    [TestMethod]
    [DataRow(4, "")]
    [DataRow(3, "PS1808")]
    public void DefinitionDepth_IsLimited(int most, string expected)
    {
        // The root layout node is level 1, the node in the loop level 3 and the one below it level 4.
        const string Layout = "<dgm:layoutNode name=\"root\"><dgm:forEach axis=\"ch\"><dgm:layoutNode name=\"a\"><dgm:layoutNode name=\"b\"/></dgm:layoutNode></dgm:forEach></dgm:layoutNode>";
        var deck = new SmartArtDeck { LayoutContent = Layout };
        using Presentation presentation = deck.Load(new LoadOptions { Limits = ResourceLimits.Server with { SmartArtMaxDefinitionDepth = most } });
        SmartArtDiagram diagram = SmartArtDeck.FrameOf(presentation).Diagram;

        LayoutDefinition? layout = diagram.Definitions!.Layout;

        Assert.AreEqual(expected.Length > 0, layout is null);
        Assert.AreEqual(expected, deck.SmartArtCodes);
        Assert.AreEqual(expected.Length == 0, diagram.RebuildPresentation());
    }

    [TestMethod]
    public void BuildBeyondALimit_KeepsTheOldPoints()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Leaf("item")));
        using var deck = new Deck("A B C", root);
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
        string xml = EditingDeck.Xml(deck.Diagram);
        deck.Diagram.Limits = ResourceLimits.Server with { SmartArtMaxPresentationPoints = 3 };

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root), deck.Diagram.Limits);

        Assert.AreEqual((nameof(ResourceLimits.SmartArtMaxPresentationPoints), 3L), (build.Limit!.Name, build.Limit.Value));
        Assert.IsFalse(deck.Diagram.RebuildPresentation());
        Assert.AreEqual(xml, EditingDeck.Xml(deck.Diagram));
        Assert.IsTrue(deck.Diagram.GetAllNodes().All(static node => !node.IsHidden), "The points that there are tell what is hidden.");
        deck.Diagram.Limits = ResourceLimits.Server with { SmartArtMaxPresentationPoints = 4 };
        Assert.IsTrue(deck.Diagram.RebuildPresentation());
    }

    [TestMethod]
    public void IterationResults_AreLimited()
    {
        LayoutNode root = Node("root", Each(On("ch", "node"), Leaf("item")));
        using var deck = new Deck("A B C");

        PresentationBuild build = PresentationTreeBuilder.Build(deck.Data, new LayoutDefinition(root), ResourceLimits.Server with { SmartArtMaxIterationResults = 2 });

        Assert.AreEqual((nameof(ResourceLimits.SmartArtMaxIterationResults), 2L), (build.Limit!.Name, build.Limit.Value));
        Assert.IsNull(build.Root);
    }

    [TestMethod]
    public void Cancellation_ChangesNothing()
    {
        using var deck = new Deck("A", Node("root", Leaf("x")));
        string xml = EditingDeck.Xml(deck.Diagram);
        long version = deck.Presentation.Version;

        _ = Assert.ThrowsExactly<OperationCanceledException>(() => deck.Diagram.RebuildPresentation(cancellationToken: new CancellationToken(true)));

        Assert.AreEqual((xml, version), (EditingDeck.Xml(deck.Diagram), deck.Presentation.Version));
    }
}
