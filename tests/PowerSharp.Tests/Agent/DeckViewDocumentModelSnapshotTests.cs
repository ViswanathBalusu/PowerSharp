// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;
using PowerSharp.Tests.Formats.Pptx.Objects;

namespace PowerSharp.Tests.Agent;

/// <summary>Compares the description of five corpus decks at every level with golden files (T07.18.05).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-400")]
public sealed class DeckViewDocumentModelSnapshotTests
{
    [TestMethod]
    [DataRow("header-footer-all")]
    [DataRow("header-footer-notes")]
    [DataRow("hyperlink-custom-show")]
    [DataRow("comments-threaded-legacy")]
    [DataRow("properties")]
    public void EveryLevel_MatchesTheGolden(string name)
    {
        byte[] package = ObjectDecks.Fixture(name);
        foreach (DetailLevel detail in Enum.GetValues<DetailLevel>())
        {
            using Presentation deck = ObjectDecks.Load(package);
            using Presentation again = ObjectDecks.Load(package);
            var options = new DescribeOptions(detail);
            string json = deck.Describe(options).Deck.ToString();

            Assert.AreEqual(json, again.Describe(options).Deck.ToString(), "Two loads of one file are described differently.");
            string golden = name + "-" + detail.ToString().ToLowerInvariant();
            Snapshot.Match(json, golden, ".json");
            string prompt = deck.Describe(options).ToPromptText();
            Snapshot.Match(prompt[..prompt.LastIndexOf("version=", StringComparison.Ordinal)], golden + "-prompt");
        }
    }
}
