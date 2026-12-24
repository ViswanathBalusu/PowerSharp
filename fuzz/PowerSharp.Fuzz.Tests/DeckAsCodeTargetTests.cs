// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.DeckAsCode;
using PowerSharp.Fuzz.Targets;
using PowerSharp.Testing;

namespace PowerSharp.Fuzz.Tests;

/// <summary>The fuzz target of decks as code.</summary>
[TestClass]
[TestCategory(TestCategories.Fuzz)]
[Requirement("FR-ENH-406")]
public sealed class DeckAsCodeTargetTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void Run_TenThousandMutations_FindNothing()
    {
        var target = new DeckAsCodeTarget();
        var options = new FuzzCampaignOptions { Seed = 40_05_04, MaxInputs = target.Seeds.Count + 10_000, MaxDuration = Timeout.InfiniteTimeSpan };

        FuzzCampaignResult result = new Engine().Run(target, options);

        Assert.IsEmpty(result.Findings, string.Join('\n', result.Findings.Select(static finding => finding.Message)));
        Assert.AreEqual(options.MaxInputs, result.Executions);
    }

    [TestMethod]
    public void Seeds_AreDecks_AndFitAnInput()
    {
        var target = new DeckAsCodeTarget();

        Assert.IsTrue(target.Seeds.All(static seed => seed.Length <= FuzzCampaignOptions.DefaultMaxInputLength));
        foreach (ReadOnlyMemory<byte> seed in target.Seeds.Take(2))
        {
            using Presentation deck = DeckAsCodeImporter.FromSingleFile(Encoding.UTF8.GetString(seed.Span));
            Assert.HasCount(1, deck.Slides);
        }
    }

    [TestMethod]
    public void MarkupThatIsNestedDeeperThanADeck_IsRefused()
    {
        string seed = Encoding.UTF8.GetString(new DeckAsCodeTarget().Seeds[0].Span);
        string deep = seed.Replace("<p:grpSpPr/>", string.Concat(Enumerable.Repeat("<p:x>", 200_000)) + string.Concat(Enumerable.Repeat("</p:x>", 200_000)), StringComparison.Ordinal);

        Assert.AreEqual("slides/0001-256.json", Assert.ThrowsExactly<DeckAsCodeException>(() => DeckAsCodeImporter.FromSingleFile(deep)).File);
    }
}
