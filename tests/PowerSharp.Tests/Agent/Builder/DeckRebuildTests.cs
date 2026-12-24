// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Linq;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Views;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Agent.Builder;

/// <summary>An outline that is built into a deck that is there already (spec 41, FR-AGT-138).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-138")]
public sealed class DeckRebuildTests
{
    private const string Before = """{ "slides": [ { "title": "Old" } ], "sections": [ { "name": "First", "slides": [ { "title": "Older" } ] } ] }""";
    private const string After = """{ "title": "Plan", "slides": [ { "title": "New", "subtitle": "x" } ], "sections": [ { "name": "Second", "slides": [ { "title": "Goals", "bullets": [ { "text": "Grow" } ] } ] } ] }""";

    [TestMethod]
    public void Rebuild_ReplacesSlidesAndSections_AndIsOneUndo()
    {
        using Presentation deck = Deck();
        string[] before = Titles(deck);
        (BuildReport report, ApplyResult? result) = Rebuild(deck, After);

        Assert.IsTrue(result!.Succeeded, string.Join("; ", report.Errors));
        CollectionAssert.AreEqual((string[])["New", "Goals"], Titles(deck));
        CollectionAssert.AreEqual((string[])["Default Section", "Second"], deck.Sections.Select(static section => section.Name).ToArray());
        Assert.AreEqual("Plan", deck.Properties.Core.Title);
        Assert.HasCount(2, report.Slides);
        CollectionAssert.AreEqual(deck.Slides.Select(ElementRef.Of).ToArray(), report.Slides.Select(static slide => slide.Slides[0].Ref).ToArray());

        deck.History!.Undo();
        CollectionAssert.AreEqual(before, Titles(deck));
        CollectionAssert.AreEqual((string[])["Default Section", "First"], deck.Sections.Select(static section => section.Name).ToArray());
    }

    [TestMethod]
    public void Rebuild_OutlineThatCannotBeBuilt_LeavesTheDeckAsItWas()
    {
        using Presentation deck = Deck();
        string[] before = Titles(deck);
        long version = deck.Version;
        (BuildReport report, _) = Rebuild(deck, """{ "theme": "minimal", "slides": [ { "title": "New" }, { "title": "x", "image": { "source": "missing" } } ] }""");
        Assert.IsNotEmpty(report.Errors);
        CollectionAssert.AreEqual(before, Titles(deck));
        CollectionAssert.AreEqual((string[])["Default Section", "First"], deck.Sections.Select(static section => section.Name).ToArray());
        Assert.IsFalse(deck.History!.CanUndo);
        Assert.AreEqual(version, deck.Version);
    }

    private static Presentation Deck()
    {
        Presentation deck = DeckBuilder.Build(DeckOutline.FromJson(Before)).Presentation!;
        _ = deck.EnableHistory(HistoryOptions.Default);
        return deck;
    }

    private static (BuildReport Report, ApplyResult? Result) Rebuild(Presentation deck, string outline)
    {
        return DeckBuilder.Rebuild(deck, DeckOutline.FromJson(outline), new BuildOptions(), ApplyOptions.Default, default);
    }

    private static string[] Titles(Presentation deck)
    {
        return [.. deck.Slides.Select(static slide => slide.Shapes.Descendants().OfType<AutoShape>().First().TextBody!.GetPlainText())];
    }
}
