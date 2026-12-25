// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.SmartArt;
using PowerSharp.Testing;
using static PowerSharp.Tests.SmartArt.LayoutKit;

namespace PowerSharp.Tests.SmartArt;

/// <summary>Why nodes are hidden (T18.32.04, spec 18 section 6.16): one definition per reason.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-SMA-281")]
public sealed class HiddenReasonTests
{
    [TestMethod]
    public void NoIterationThatDeep_IsDepthNotShown()
    {
        using var deck = new Deck("A{B}", Node("root", Each("top", On("ch", "node"), Shown("item", On("self", "node")))));

        AssertHidden(deck, "B", HiddenReason.DepthNotShown, "layoutNode[@name='root']/forEach[@name='top']");
    }

    [TestMethod]
    public void FilterThatRemovesTheNode_IsTypeFiltered()
    {
        using var deck = new Deck("A", Node("root", Each("top", On("ch", "asst"), Shown("item", On("self", "node")))));

        AssertHidden(deck, "A", HiddenReason.TypeFiltered, "layoutNode[@name='root']/forEach[@name='top']");
    }

    [TestMethod]
    public void CountOfAnIteration_IsCountLimited()
    {
        using var deck = new Deck("A B C", Node("root", Each("top", On("ch", "node", count: "2"), Shown("item", On("self", "node")))));

        AssertHidden(deck, "C", HiddenReason.CountLimited, "layoutNode[@name='root']/forEach[@name='top']");
    }

    [TestMethod]
    public void BranchThatIsNotTaken_IsConditionExcluded()
    {
        LayoutElement all = Each("all", On("ch", "node"), Shown("item", On("self", "node")));
        using var deck = new Deck("A B", Node("root", Choose(null, If(On("ch", "node"), FunctionType.Count, FunctionOperator.LessThan, "2", all))));

        AssertHidden(deck, "B", HiddenReason.ConditionExcluded, "layoutNode[@name='root']/choose[1]/if[1]");
    }

    [TestMethod]
    public void DiagramThatShowsEverything_HasNoExplanations()
    {
        using var deck = new Deck("A B", Node("root", Each("top", On("ch", "node"), Shown("item", On("self", "node")))));

        Assert.IsEmpty(deck.Diagram.ExplainHiddenNodes());
    }

    private static void AssertHidden(Deck deck, string modelId, HiddenReason reason, string path)
    {
        SmartArtNode node = deck.Diagram.GetAllNodes().Single(found => found.ModelId == modelId);

        HiddenNodeExplanation why = deck.Diagram.ExplainHiddenNodes().Single(found => found.Node == node.Key);

        Assert.AreEqual((reason, path), (why.Reason, why.ElementPath));
    }
}
