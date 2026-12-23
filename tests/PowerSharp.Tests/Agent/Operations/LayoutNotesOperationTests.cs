// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.RichText;
using PowerSharp.Testing;
using PowerSharp.Tests.Formats.Pptx.Objects;
using PowerSharp.Tests.Import;
using static PowerSharp.Tests.Agent.Operations.DocumentOps;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>Tests of <c>applyLayout</c>, <c>setNotes</c> and <c>deleteNotes</c> (T07.19.03).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-402")]
public sealed class LayoutNotesOperationTests
{
    [TestMethod]
    public void ApplyLayout_LeavesOneRelationshipToALayout()
    {
        using Presentation deck = Deck();
        _ = Engine.Apply(deck, Read("""{ "op": "applyLayout", "slides": [ "@A", "@C" ], "layout": { "type": "twoObj" } }"""));
        byte[] saved = ImportDecks.Save(deck);

        foreach ((int number, string expected) in ((int, string)[])[(1, "Two Content"), (2, "Title and Content"), (3, "Two Content")])
        {
            string[] layouts = [.. ObjectDecks.Xml(saved, $"ppt/slides/_rels/slide{number}.xml.rels").Elements().Where(static element => element.Attribute("Type")!.Value.EndsWith("/slideLayout", StringComparison.Ordinal)).Select(static element => element.Attribute("Target")!.Value)];
            Assert.HasCount(1, layouts, $"slide {number}");
            Assert.AreEqual(expected, ObjectDecks.Xml(saved, "ppt/slideLayouts/" + Path.GetFileName(layouts[0])).Descendants().First(static element => element.Name.LocalName == "cSld").Attribute("name")!.Value);
        }
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyLayout_IsAsTheTypedCall()
    {
        _ = Same("""{ "op": "applyLayout", "slides": [ "@A", "@B" ], "layout": { "type": "twoObj" } }""", static deck =>
        {
            SlideLayout layout = deck.Masters[0].Layouts.FindByType(SlideLayoutType.TwoObjects)!;
            deck.Slides[0].ApplyLayout(layout);
            deck.Slides[1].ApplyLayout(layout);
        });
        _ = Same("""{ "op": "applyLayout", "slides": [ "@B" ], "layout": { "name": "title only" }, "resetPositions": false, "removeEmptyUnmatched": false }""", static deck =>
            deck.Slides[1].ApplyLayout(deck.Masters[0].Layouts.FindByName("Title Only")!, new ApplyLayoutOptions { ResetPositions = false, RemoveEmptyUnmatched = false }));
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void ApplyLayout_UnknownLayout_IsRefused()
    {
        OpError error = Error("""{ "op": "applyLayout", "slides": [ "@A" ], "layout": { "name": "Nope" } }""", "PSA0712", "/layout");
        StringAssert.Contains(error.Hint, "Blank (blank)", StringComparison.Ordinal);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SetNotes_ReplacesOrMakesTheNotes()
    {
        ApplyResult replaced = Same("""{ "op": "setNotes", "slide": "@A", "text": "New\nnotes" }""", static deck => deck.Slides[0].Notes!.Text = "New\nnotes");
        ApplyResult made = Same("""{ "op": "setNotes", "slide": "@B", "text": "First" }""", static deck => deck.Slides[1].EnsureNotes().Text = "First");

        Assert.IsEmpty(replaced.Operations[0].Created);
        StringAssert.StartsWith(made.Operations[0].Created.Single().ToString(), "notes:", StringComparison.Ordinal);
        _ = Same("""{ "op": "setNotes", "slide": "@A", "paragraphs": [ { "text": "Top" }, { "text": "Below", "level": 1 } ] }""", static deck =>
        {
            TextBody body = deck.Slides[0].Notes!.NotesText!;
            body.SetText("Top\nBelow");
            body.Paragraphs[1].Properties.Level = 1;
        });
    }

    [TestMethod]
    public void SetNotes_Append_KeepsTheOldParagraphs()
    {
        using Presentation deck = Deck();
        ApplyResult result = Engine.Apply(deck, Read(
            """
            { "op": "setNotes", "slide": "@A", "text": "More\nand more", "mode": "append" },
            { "op": "setNotes", "slide": "@A", "paragraphs": [ { "runs": [ { "text": "Bold", "bold": true } ] } ], "mode": "append" },
            { "op": "setNotes", "slide": "@B", "text": "Alone", "mode": "append" }
            """));

        Assert.AreEqual(ApplyStatus.Applied, result.Status, ErrorText(result));
        Assert.AreEqual("Notes of A\nMore\nand more\nBold", deck.Slides[0].Notes!.Text);
        Assert.IsTrue(deck.Slides[0].Notes!.NotesText!.Paragraphs[3].Items.OfType<Run>().Single().Properties.Bold);
        Assert.AreEqual("Alone", deck.Slides[1].Notes!.Text);
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void SetNotes_NeedsExactlyOneText()
    {
        _ = Error("""{ "op": "setNotes", "slide": "@A" }""", "PSA3805", "/text");
        _ = Error("""{ "op": "setNotes", "slide": "@A", "text": "A", "paragraphs": [ { "text": "B" } ] }""", "PSA3805", "/text");
    }

    [TestMethod]
    [Timeout(TestTimeouts.Slow)]
    public void DeleteNotes_RemovesThePage()
    {
        ApplyResult result = Same("""{ "op": "deleteNotes", "slide": "@A" }""", static deck => deck.Slides[0].RemoveNotes());
        StringAssert.StartsWith(result.Operations[0].Deleted.Single().ToString(), "notes:", StringComparison.Ordinal);

        using Presentation deck = Deck();
        long version = deck.Version;
        Assert.AreEqual(ApplyStatus.Applied, Engine.Apply(deck, Read("""{ "op": "deleteNotes", "slide": "@B" }""")).Status);
        Assert.AreEqual(version, deck.Version, "A slide without notes stays as it is.");
    }
}
