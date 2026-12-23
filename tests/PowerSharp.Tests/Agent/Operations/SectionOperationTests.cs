// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of the operations on sections (T07.19.04).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class SectionOperationTests
{
    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddSection_AtASlide_AtAnIndexAndAtTheEnd()
    {
        ApplyResult result = Same("""{ "op": "addSection", "name": "Three", "firstSlide": "@C" }""", static deck => deck.Sections.Add("Three", deck.Slides[2]));
        Assert.AreEqual("section:3", result.Operations[0].Created.Single().ToString());
        Assert.AreEqual("section:2", result.Operations[0].Changed.Single().ToString());
        _ = Same("""{ "op": "addSection", "name": "First", "index": 0 }""", static deck => deck.Sections.AddEmpty("First", 0));
        _ = Same("""{ "op": "addSection", "name": "Last" }""", static deck => deck.Sections.Append("Last"));
    }

    [TestMethod]
    public void AddSection_ToADeckWithoutSections_AlsoReportsTheDefaultSection()
    {
        using Presentation deck = Deck();
        deck.Sections.Clear();
        ApplyResult result = Engine.Apply(deck, Read("""{ "op": "addSection", "name": "Rest", "firstSlide": "@B" }"""));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        CollectionAssert.AreEqual((string[])["Default Section", "Rest"], deck.Sections.Select(static section => section.Name).ToArray());
        Assert.HasCount(2, result.Operations[0].Created);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void AddSection_WithSlideAndIndex_IsRefused()
    {
        _ = Error("""{ "op": "addSection", "name": "X", "firstSlide": "@C", "index": 0 }""", "PSA0716", "/index");
        _ = Error("""{ "op": "addSection", "name": "X", "index": 3 }""", "PSA3806", "/index");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void RenameAndMove_AreAsTheTypedCalls()
    {
        _ = Same("""{ "op": "renameSection", "section": "@2", "name": "Outlook" }""", static deck => deck.Sections[1].Name = "Outlook");
        _ = Same("""{ "op": "moveSection", "section": "@2", "position": 0 }""", static deck => deck.Sections.Move(deck.Sections[1], 0));
        _ = Error("""{ "op": "moveSection", "section": "@2", "position": 2 }""", "PSA3806", "/position");
        _ = Error("""{ "op": "renameSection", "section": "section:7", "name": "X" }""", "PSA3803", "/section");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DeleteSection_KeepsOrDeletesTheSlides()
    {
        ApplyResult kept = Same("""{ "op": "deleteSection", "section": "@2" }""", static deck => deck.Sections.Remove(deck.Sections[1]));
        ApplyResult deleted = Same("""{ "op": "deleteSection", "section": "@2", "deleteSlides": true }""", static deck => deck.Sections.Remove(deck.Sections[1], SectionRemoval.DeleteSlides));

        Assert.HasCount(1, kept.Operations[0].Deleted);
        Assert.HasCount(3, deleted.Operations[0].Deleted);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void MoveSlidesToSection_TakesStartEndOrAPosition()
    {
        _ = Same("""{ "op": "moveSlidesToSection", "slides": [ "@A" ], "section": "@2", "position": "start" }""", static deck => deck.Sections.MoveSlides([deck.Slides[0]], deck.Sections[1], 0));
        _ = Same("""{ "op": "moveSlidesToSection", "slides": [ "@A" ], "section": "@2" }""", static deck => deck.Sections.MoveSlides([deck.Slides[0]], deck.Sections[1]));
        ApplyResult result = Same("""{ "op": "moveSlidesToSection", "slides": [ "@A" ], "section": "@2", "position": 1 }""", static deck => deck.Sections.MoveSlides([deck.Slides[0]], deck.Sections[1], 1));
        CollectionAssert.IsSubsetOf((string[])["section:1", "section:2"], result.Operations[0].Changed.Select(static item => item.ToString()).ToArray());

        // Slides of the section itself do not count.
        _ = Error("""{ "op": "moveSlidesToSection", "slides": [ "@B" ], "section": "@2", "position": 2 }""", "PSA3806", "/position");
    }
}
