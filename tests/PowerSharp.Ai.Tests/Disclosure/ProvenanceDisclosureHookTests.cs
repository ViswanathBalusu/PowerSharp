// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Disclosure;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Disclosure;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ENH-163")]
public sealed class ProvenanceDisclosureHookTests
{
    [TestMethod]
    public void EveryRefOfTheSet_IsRecorded()
    {
        using Presentation deck = DisclosureDecks.Create();
        AiChange[] changes = [new(ElementRef.Of(deck.Slides[0]), AiChangeKind.Generated), new(ElementRef.Of(DisclosureDecks.ShapeOf(deck)), AiChangeKind.Edited)];
        int shapes = deck.Slides[0].Shapes.Shapes.Count;

        _ = DisclosureDispatcher.Run(deck, "generateDeck", "model-2", new DisclosureOptionsOfTests { Disclosure = new ProvenanceDisclosureHook() }, _ => changes);

        AiChangeSet set = AiContentMarking.GetChangeSets(deck).Single();
        CollectionAssert.AreEqual(changes, set.Changes.ToArray());
        Assert.AreEqual("model-2", set.ModelId);
        Assert.AreEqual(DisclosureDecks.Time, set.Time);
        Assert.HasCount(shapes, deck.Slides[0].Shapes.Shapes, "The visible text is optional.");
    }

    [TestMethod]
    public void TheVisibleText_ComesWithItsOptions()
    {
        using Presentation deck = DisclosureDecks.Create();
        var hook = new ProvenanceDisclosureHook(new DisclosureOptions { Text = "Made with AI" });

        _ = DisclosureDispatcher.Run(deck, "rename", null, new DisclosureOptionsOfTests { Disclosure = hook }, DisclosureDecks.Rename);

        Assert.AreEqual(DisclosureStamper.ShapeName, DisclosureDecks.ShapeOf(deck).Name);
    }
}
