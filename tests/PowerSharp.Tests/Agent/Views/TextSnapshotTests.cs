// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tests.Agent.Views;

/// <summary>
/// Golden JSON of every detail level for two decks (T11.17.04): the deck of the text field tests, and one that the outline builder writes, whose text inherits from its
/// layouts and master. The snapshots are made with <c>POWERSHARP_UPDATE_SNAPSHOTS=1</c> and reviewed.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("TR-TXT-013")]
public sealed class TextSnapshotTests
{
    [TestMethod]
    [DataRow(DetailLevel.Outline)]
    [DataRow(DetailLevel.Content)]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Style)]
    [DataRow(DetailLevel.Full)]
    public void TextFeatures(DetailLevel detail)
    {
        using Presentation presentation = TextViewDeck.New();

        Match(presentation, detail, "features");
    }

    [TestMethod]
    [DataRow(DetailLevel.Outline)]
    [DataRow(DetailLevel.Content)]
    [DataRow(DetailLevel.Layout)]
    [DataRow(DetailLevel.Style)]
    [DataRow(DetailLevel.Full)]
    public void Placeholders(DetailLevel detail)
    {
        using Presentation presentation = DeckBuilder.Build(DeckOutline.FromJson("""
            { "title": "Results", "slides": [ { "title": "What changed", "body": "Revenue grew in every region" } ] }
            """)).Presentation!;

        Match(presentation, detail, "outline");
    }

    private static void Match(Presentation presentation, DetailLevel detail, string deck)
    {
        string json = presentation.Describe(new DescribeOptions(detail)).Deck.ToString();

        Assert.AreEqual(json, presentation.Describe(new DescribeOptions(detail)).Deck.ToString());
        Snapshot.Match(json, name: deck + "-" + detail.ToString().ToLowerInvariant(), extension: ".json");

        // The last line holds the version and the entity tag, which names the presentation instance.
        string prompt = presentation.Describe(new DescribeOptions(detail)).ToPromptText();
        Snapshot.Match(prompt[..(prompt.LastIndexOf("version=", System.StringComparison.Ordinal))], name: deck + "-" + detail.ToString().ToLowerInvariant() + "-prompt", extension: ".txt");
    }
}
