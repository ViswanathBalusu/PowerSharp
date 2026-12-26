// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Ppt;
using PowerSharp.Tests.SecurityScanning;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>What DeckView says about a presentation that was read from a binary file (T22.25.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-PPT-500")]
public sealed class PptDeckViewContributorTests
{
    [TestMethod]
    [DataRow("ppt-basic")]
    [DataRow("ppt-round-trip")]
    public void TheDeckNode_MatchesTheGolden(string name)
    {
        using Presentation deck = PptCorpus.Load(name);

        Assert.AreEqual("ppt", ViewJson.Member(deck, DetailLevel.Outline, "sourceFormat")?.GetString());
        Assert.IsNull(ViewJson.Member(deck, DetailLevel.Outline, "ppt"));
        JsonElement ppt = ViewJson.Member(deck, DetailLevel.Full, "ppt")!.Value;
        Assert.IsGreaterThan(0, ppt.GetProperty("userEdits").GetInt32());
        Snapshot.Match(ppt.GetRawText(), name, ".json");
        Assert.IsNull(ViewJson.Member(deck, DetailLevel.Outline, "format"));
    }

    [TestMethod]
    public void EveryLossOfAShape_IsOnTheShapeAndInTheReport()
    {
        using Presentation deck = PptCorpus.Load("ppt-round-trip");

        foreach ((ModelNode node, _) in deck.PptLoad!.Approximated)
        {
            Assert.IsTrue(ElementRef.TryOf(node, out ElementRef? reference));
            Assert.Contains(reference, deck.LoadReport.Conversion.Losses.Select(static loss => loss.Target));
        }

        var root = JsonElement.Parse(deck.Describe(new DescribeOptions(DetailLevel.Full)).ToJson());
        Assert.HasCount(deck.PptLoad.Approximated.Count, ViewJson.All(root, "legacy").ToArray());
    }

    [TestMethod]
    public void AnotherDeck_HasNoObject()
    {
        using Presentation deck = ScanDecks.Create();

        Assert.IsNull(ViewJson.Member(deck, DetailLevel.Full, "ppt"));
    }
}
