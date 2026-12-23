// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Shapes;
using PowerSharp.Testing;
using PowerSharp.Tests.Import;

namespace PowerSharp.Tests.Agent;

/// <summary>Tests of the refs of pages, sections and comments (T07.18.01).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-401")]
public sealed class DocumentModelRefTests
{
    private static Presentation Deck()
    {
        Presentation deck = ImportDecks.Create();
        _ = deck.Sections.Add("One", deck.Slides[0]);
        _ = deck.Sections.Add("Two", deck.Slides[1]);
        return deck;
    }

    private static void BothWays(Presentation deck, object node, string text)
    {
        Assert.AreEqual(text, ElementRef.Of(node).ToString());
        RefResolution resolution = RefResolver.Default.Resolve(deck, ElementRef.Parse(text));
        Assert.IsTrue(resolution.Succeeded, resolution.ToString());
        Assert.AreSame(node, resolution.Node);
    }

    private static void Fails(Presentation deck, string text, string ancestor)
    {
        RefError? error = RefResolver.Default.Resolve(deck, ElementRef.Parse(text)).Error;
        Assert.IsNotNull(error);
        Assert.AreEqual(RefErrorReason.NotFound, error.Reason);
        Assert.AreEqual(ancestor, error.NearestAncestor.ToString());
        StringAssert.Contains(error.Message, "'" + ancestor + "'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void EveryScope_ResolvesAndIsWrittenBack()
    {
        using Presentation deck = Deck();
        Slide slide = deck.Slides[0];

        BothWays(deck, deck, "deck");
        BothWays(deck, slide, "slide:" + slide.Id);
        BothWays(deck, slide.Layout!, "layout:" + slide.Layout!.Id);
        BothWays(deck, deck.Masters[0], "master:" + deck.Masters[0].Id);
        BothWays(deck, slide.Notes!, "notes:" + slide.Id);
        BothWays(deck, deck.NotesMaster!, "notesMaster");
        BothWays(deck, deck.Sections[0], "section:" + deck.Sections[0].RefNumber);
        BothWays(deck, deck.Sections[1], "section:" + deck.Sections[1].RefNumber);
    }

    [TestMethod]
    public void InsideNotes_ShapesAndTextHaveRefs()
    {
        using Presentation deck = Deck();
        Slide slide = deck.Slides[0];
        var body = (Shape)slide.Notes!.NotesText!.Owner!;

        BothWays(deck, body, "notes:" + slide.Id + "/shape:" + body.Id);
        BothWays(deck, slide.Notes.NotesText!.Paragraphs[0], "notes:" + slide.Id + "/shape:" + body.Id + "/text/para:0");
    }

    [TestMethod]
    public void MissingNotes_NameTheSlide()
    {
        using Presentation deck = Deck();
        string slide = "slide:" + deck.Slides[1].Id;

        Fails(deck, "notes:" + deck.Slides[1].Id, slide);
        Fails(deck, "notes:" + deck.Slides[1].Id + "/shape:2", slide);
        Fails(deck, "notes:9999", "deck");
        Slide first = deck.Slides[0];
        NotesSlide notes = first.Notes!;
        first.RemoveNotes();
        Fails(deck, "notes:" + first.Id, "slide:" + first.Id);
        Assert.IsFalse(RefResolver.Default.TryOf(notes, out _));
    }

    [TestMethod]
    public void Comments_ResolveUntilTheyAreDeleted()
    {
        using Presentation deck = Deck();
        Slide slide = deck.Slides[0];
        Comment comment = slide.Comments[0];
        Comment reply = comment.Replies[0];
        string text = "slide:" + slide.Id + "/comment:" + comment.RefNumber;

        BothWays(deck, comment, text);
        BothWays(deck, reply, "slide:" + slide.Id + "/comment:" + reply.RefNumber);
        Fails(deck, "slide:" + deck.Slides[1].Id + "/comment:" + comment.RefNumber, "slide:" + deck.Slides[1].Id);
        comment.Remove();
        Fails(deck, text, "slide:" + slide.Id);
        Fails(deck, "slide:" + slide.Id + "/comment:" + reply.RefNumber, "slide:" + slide.Id);
    }

    [TestMethod]
    public void MissingPagesAndSections_NameTheDeck()
    {
        using Presentation deck = Deck();
        Fails(deck, "slide:9999", "deck");
        Fails(deck, "layout:1", "deck");
        Fails(deck, "master:1", "deck");
        Fails(deck, "handoutMaster", "deck");
        Fails(deck, "section:77", "deck");
        Section section = deck.Sections[1];
        string text = "section:" + section.RefNumber;
        deck.Sections.Remove(section);
        Fails(deck, text, "deck");
        Assert.IsFalse(RefResolver.Default.TryOf(section, out _));
    }

    [TestMethod]
    public void TheWrongKindOfPage_IsNamed()
    {
        using Presentation deck = Deck();
        uint slide = deck.Slides[0].Id;
        RefError error = RefResolver.Default.Resolve(deck, ElementRef.Parse("layout:" + slide)).Error!;
        StringAssert.Contains(error.Message, "address it as 'slide:" + slide + "'", StringComparison.Ordinal);
    }

    [TestMethod]
    public void Aliases_BecomeCanonicalRefs()
    {
        using Presentation deck = Deck();
        Slide slide = deck.Slides[0];
        Shape title = slide.Shapes.Shapes[0];

        Assert.AreEqual("slide:" + slide.Id, RefAliases.Normalize(deck, "slide#1").Ref!.ToString());
        Assert.AreEqual("slide:" + slide.Id + "/shape:" + title.Id, RefAliases.Normalize(deck, "slide#1/shape#1").Ref!.ToString());
        Assert.AreEqual("slide:" + slide.Id + "/comment:" + slide.Comments[0].RefNumber, RefAliases.Normalize(deck, "slide#1/comment:" + slide.Comments[0].RefNumber).Ref!.ToString());
        Assert.AreEqual("notes:" + slide.Id, RefAliases.Normalize(deck, "notes:" + slide.Id).Ref!.ToString());
        Assert.AreEqual("section:" + deck.Sections[1].RefNumber, RefAliases.Normalize(deck, "section:" + deck.Sections[1].RefNumber).Ref!.ToString());
    }
}
