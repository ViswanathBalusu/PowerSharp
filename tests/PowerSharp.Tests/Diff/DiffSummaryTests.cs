// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Testing;
using PowerSharp.Testing.Snapshots;

namespace PowerSharp.Tests.Diff;

/// <summary>Tests of the Markdown summary of a deck diff (T40.02.03, FR-ENH-009).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-009")]
public sealed class DiffSummaryTests
{
    [TestMethod]
    [DataRow("text-changed")]
    [DataRow("slide-removed")]
    [DataRow("properties-changed")]
    public void TheSummary_IsTheOneOfTheSnapshot(string name)
    {
        string summary = DiffFixtureBuilder.All.Single(fixture => fixture.Name == name).Diff().ToMarkdown();

        Snapshot.Match(summary, name, ".md");
    }

    [TestMethod]
    public void NoChanges_SaySo()
    {
        Assert.AreEqual("# Changes\n\nNo changes.\n", DeckDiff.Empty.ToMarkdown());
    }

    [TestMethod]
    public void TextOfTheDeck_StaysTextInItsLine()
    {
        var slide = ElementRef.Parse("slide:257");
        var diff = new DeckDiff(
            [DiffChange.Added(DiffElementKind.Shape, slide.Append(RefStep.Shape(4)), ChangeSink.Quote("a\n# Heading\n| x | y |\n- <b>[link](https://example.com)</b> `code` www.example.com"))],
            [new DiffSlide(slide, slide, 1, "One\n## Two")]);

        string[] lines = diff.ToMarkdown().Split('\n');

        Assert.HasCount(1, lines.Where(static line => line.StartsWith("# ", StringComparison.Ordinal)));
        Assert.HasCount(1, lines.Where(static line => line.StartsWith("## ", StringComparison.Ordinal)));
        Assert.HasCount(1, lines.Where(static line => line.StartsWith("- ", StringComparison.Ordinal)));
        Assert.Contains("## Slide 1: One \\#\\# Two", lines);
        Assert.Contains("\\<b\\>\\[link\\]\\(https\\:", lines.Single(static line => line.StartsWith("- ", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void LongText_IsShortened_AndNoSurrogatePairIsSplit()
    {
        string text = DiffSummaryWriter.Escape(new string('a', DiffSummaryWriter.MaxTextLength - 1) + "\U0001F600 and more");

        Assert.AreEqual(new string('a', DiffSummaryWriter.MaxTextLength - 1) + "\u2026", text);
    }
}
