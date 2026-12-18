// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Conversion.Tests.Traversal;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Conversion.Tests.Text;

/// <summary>
/// Tests of the master, layout, notes and comment text of a slide (T34.07.03, FR-LOW-124 and FR-LOW-125, spec 34 section 4.7 and
/// chapter 07 RR-DOM-001 and RR-DOM-003). The model does not expose the text body of a shape, the notes slide of a slide or the
/// layout of a slide yet, so the tests hand them to the extractor through the traversal sources, as the other text tests do. The
/// comments are read from the public model. Expected texts and hashes are written out by hand; the hashes were computed with SHA-256
/// over the UTF-8 bytes outside the code under test.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-LOW-124")]
[Requirement("FR-LOW-125")]
public sealed class AuxiliaryTextTests
{
    private static Paragraph Para(string text)
    {
        var paragraph = new Paragraph();
        _ = paragraph.AppendRun(text);
        return paragraph;
    }

    /// <summary>A deck of one slide with a master that has one layout, plus the seams that bind them together.</summary>
    private sealed class Deck
    {
        private readonly Dictionary<string, IReadOnlyList<Paragraph>> _bodies = [];
        private NotesSlide? _notes;
        private bool _bound = true;

        internal Deck()
        {
            Presentation = TraversalDeck.NewPresentation();
            Master = TraversalDeck.AddMaster(Presentation, 1, "master");
            Layout = Master.Layouts[0];
            Slide = TraversalDeck.AddSlide(Presentation);
        }

        internal Presentation Presentation { get; }

        internal SlideMaster Master { get; }

        internal SlideLayout Layout { get; }

        internal Slide Slide { get; }

        internal AutoShape Add(SlideBase page, string name, string? text)
        {
            AutoShape shape = TraversalDeck.AddShape(page, name);
            if (text is not null)
            {
                _bodies[name] = [Para(text)];
            }

            return shape;
        }

        internal AutoShape Add(GroupShape group, string name, string text)
        {
            AutoShape shape = TraversalDeck.AddShape(group.Shapes, name);
            _bodies[name] = [Para(text)];
            return shape;
        }

        internal void SetBody(string name, params Paragraph[] paragraphs)
        {
            _bodies[name] = paragraphs;
        }

        internal NotesSlide AddNotes()
        {
            _notes = TraversalDeck.NewNotesSlide(Presentation, "notes");
            return _notes;
        }

        internal void Unbind()
        {
            _bound = false;
        }

        internal SlideText Extract(TextExtractionOptions? options = null)
        {
            var sources = new TraversalSources(_ => _notes, shape => _bodies.GetValueOrDefault(shape.Name))
            {
                LayoutOf = _ => _bound ? Layout : null,
            };
            return PresentationText.ExtractWith(Presentation, options ?? new TextExtractionOptions(), sources).Slides[0];
        }
    }

    // ---- Master and layout text (FR-LOW-124) ----

    [TestMethod]
    public void LayoutAndMasterText_AreTheTextOfTheirNonPlaceholderShapes_InZOrder()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutFirst", "Layout one");
        _ = deck.Add(deck.Layout, "layoutSecond", "Layout two");
        _ = deck.Add(deck.Master, "masterFirst", "Master one");
        _ = deck.Add(deck.Master, "masterSecond", "Master two");
        _ = deck.Add(deck.Slide, "own", "Body");

        SlideText text = deck.Extract();

        Assert.AreEqual("Layout one\nLayout two", text.LayoutText);
        Assert.AreEqual("Master one\nMaster two", text.MasterText);
        Assert.AreEqual("Body", text.Text);
    }

    [TestMethod]
    public void PlaceholdersOfLayoutAndMaster_AreNeverDrawn_SoTheirPromptTextIsNotExtracted()
    {
        var deck = new Deck();
        deck.Add(deck.Layout, "layoutTitle", "Click to edit the title").Placeholder = new Placeholder(PlaceholderType.Title);
        deck.Add(deck.Layout, "layoutFooter", "Footer prompt").Placeholder = new Placeholder(PlaceholderType.Footer, 11);
        _ = deck.Add(deck.Layout, "layoutLogo", "Acme");
        deck.Add(deck.Master, "masterBody", "Click to edit the text").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        deck.Add(deck.Master, "masterSlideNumber", "7").Placeholder = new Placeholder(PlaceholderType.SlideNumber, 12);
        _ = deck.Add(deck.Master, "masterBrand", "Confidential");

        SlideText text = deck.Extract();

        Assert.AreEqual("Acme", text.LayoutText);
        Assert.AreEqual("Confidential", text.MasterText);
    }

    [TestMethod]
    public void GroupsOnLayoutAndMaster_AreWalkedDepthFirst()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "before", "a");
        GroupShape group = TraversalDeck.AddGroup(deck.Layout, "group");
        _ = deck.Add(group, "inside1", "b");
        GroupShape nested = TraversalDeck.AddGroup(group.Shapes, "nested");
        _ = deck.Add(nested, "inside2", "c");
        _ = deck.Add(deck.Layout, "after", "d");

        Assert.AreEqual("a\nb\nc\nd", deck.Extract().LayoutText);
    }

    [TestMethod]
    public void HiddenShapes_AndTheChildrenOfHiddenGroups_AreNotDrawnAndNotExtracted()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "shown", "shown");
        deck.Add(deck.Layout, "hidden", "hidden").IsHidden = true;
        GroupShape hiddenGroup = TraversalDeck.AddGroup(deck.Layout, "hiddenGroup");
        hiddenGroup.IsHidden = true;
        _ = deck.Add(hiddenGroup, "child", "child of hidden group");
        GroupShape shownGroup = TraversalDeck.AddGroup(deck.Layout, "shownGroup");
        _ = deck.Add(shownGroup, "visibleChild", "child of shown group");
        deck.Add(shownGroup, "hiddenChild", "hidden child").IsHidden = true;
        deck.Add(deck.Master, "masterHidden", "master hidden").IsHidden = true;

        SlideText text = deck.Extract();

        Assert.AreEqual("shown\nchild of shown group", text.LayoutText);
        Assert.AreEqual(string.Empty, text.MasterText);
    }

    [TestMethod]
    public void ShapesWithoutTextOnLayoutAndMaster_ContributeNothing()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "line", null);
        _ = deck.Add(deck.Layout, "emptyText", string.Empty);
        _ = deck.Add(deck.Master, "decoration", null);

        SlideText text = deck.Extract();

        Assert.AreEqual(string.Empty, text.LayoutText);
        Assert.AreEqual(string.Empty, text.MasterText);
    }

    [TestMethod]
    public void SlideShowMasterShapesOff_DrawsNeitherLayoutNorMasterShapes()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");
        deck.Slide.ShowMasterShapes = false;

        SlideText text = deck.Extract();

        Assert.AreEqual(string.Empty, text.LayoutText);
        Assert.AreEqual(string.Empty, text.MasterText);
    }

    [TestMethod]
    public void LayoutShowMasterShapesOff_DrawsTheLayoutShapesButNotTheMasterShapes()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");
        deck.Layout.ShowMasterShapes = false;

        SlideText text = deck.Extract();

        Assert.AreEqual("L", text.LayoutText);
        Assert.AreEqual(string.Empty, text.MasterText);
    }

    [TestMethod]
    public void ASlideWithoutALayout_HasNoLayoutAndNoMasterText()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");
        deck.Unbind();

        SlideText text = deck.Extract();

        Assert.AreEqual(string.Empty, text.LayoutText);
        Assert.AreEqual(string.Empty, text.MasterText);
    }

    [TestMethod]
    public void TheOptionsSwitchMasterAndLayoutTextOffIndependently()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");

        SlideText noMaster = deck.Extract(new TextExtractionOptions(IncludeMasterText: false));
        SlideText noLayout = deck.Extract(new TextExtractionOptions(IncludeLayoutText: false));
        SlideText neither = deck.Extract(new TextExtractionOptions(IncludeMasterText: false, IncludeLayoutText: false));

        Assert.AreEqual("L", noMaster.LayoutText);
        Assert.AreEqual(string.Empty, noMaster.MasterText);
        Assert.AreEqual(string.Empty, noLayout.LayoutText);
        Assert.AreEqual("M", noLayout.MasterText);
        Assert.AreEqual(string.Empty, neither.LayoutText);
        Assert.AreEqual(string.Empty, neither.MasterText);
    }

    [TestMethod]
    public void TheLayoutAndMasterTextAreNotPartOfTheSlideText()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");

        Assert.AreEqual(string.Empty, deck.Extract().Text);
    }

    // ---- Notes text (FR-LOW-125) ----

    [TestMethod]
    public void NotesText_IsTheTextOfTheBodyPlaceholdersOnly()
    {
        var deck = new Deck();
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "image", "image alt").Placeholder = new Placeholder(PlaceholderType.SlideImage);
        deck.Add(notes, "body", "Speaker note").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        deck.Add(notes, "number", "3").Placeholder = new Placeholder(PlaceholderType.SlideNumber, 5);
        deck.Add(notes, "header", "Header text").Placeholder = new Placeholder(PlaceholderType.Header, 2);
        _ = deck.Add(notes, "stray", "Stray shape");

        Assert.AreEqual("Speaker note", deck.Extract().NotesText);
    }

    [TestMethod]
    public void NotesText_JoinsParagraphsByLineFeed_AndHasNoTrailingLineFeed()
    {
        var deck = new Deck();
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "body", null).Placeholder = new Placeholder(PlaceholderType.Body, 1);
        deck.SetBody("body", Para("first"), Para("second"), new Paragraph(), new Paragraph());

        Assert.AreEqual("first\nsecond", deck.Extract().NotesText);
    }

    [TestMethod]
    public void NotesText_FollowsDocumentOrderOfSeveralBodyPlaceholders()
    {
        var deck = new Deck();
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "bodyA", "A").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        deck.Add(notes, "bodyB", "B").Placeholder = new Placeholder(PlaceholderType.Body, 13);

        Assert.AreEqual("A\nB", deck.Extract().NotesText);
    }

    [TestMethod]
    public void AnEmptyNotesBody_ASlideWithoutNotes_AndTheNotesOption_GiveTheEmptyString()
    {
        var deck = new Deck();
        Assert.AreEqual(string.Empty, deck.Extract().NotesText);

        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "body", null).Placeholder = new Placeholder(PlaceholderType.Body, 1);
        deck.SetBody("body", new Paragraph());
        Assert.AreEqual(string.Empty, deck.Extract().NotesText);

        deck.SetBody("body", Para("kept out"));
        Assert.AreEqual("kept out", deck.Extract().NotesText);
        Assert.AreEqual(string.Empty, deck.Extract(new TextExtractionOptions(IncludeNotes: false)).NotesText);
    }

    [TestMethod]
    public void TheNotesTextIsNotPartOfTheSlideText()
    {
        var deck = new Deck();
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "body", "note").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        _ = deck.Add(deck.Slide, "own", "slide");

        SlideText text = deck.Extract();

        Assert.AreEqual("slide", text.Text);
        Assert.AreEqual("note", text.NotesText);
    }

    // ---- Comments text (FR-LOW-125) ----

    [TestMethod]
    public void Comments_AreOneLineEachAsAuthorColonText_RepliesIndentedByTwoSpaces()
    {
        var deck = new Deck();
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada Lovelace", "AL");
        CommentAuthor bob = deck.Presentation.CommentAuthors.Add("Bob", "B");
        Comment first = deck.Slide.Comments.Add(ada, "Check this");
        _ = first.AddReply(bob, "Done");
        _ = first.AddReply(ada, "Thanks");
        _ = deck.Slide.Comments.Add(bob, "Second thread");

        string text = deck.Extract().CommentsText;

        Assert.AreEqual("Ada Lovelace: Check this\n  Bob: Done\n  Ada Lovelace: Thanks\nBob: Second thread", text);
    }

    [TestMethod]
    public void AReplyToAReply_IsFlattenedByTheModel_SoItIsIndentedByTwoSpacesOnly()
    {
        var deck = new Deck();
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        Comment top = deck.Slide.Comments.Add(ada, "top");
        Comment reply = top.AddReply(ada, "reply");
        _ = reply.AddReply(ada, "reply to reply");

        Assert.AreEqual("Ada: top\n  Ada: reply\n  Ada: reply to reply", deck.Extract().CommentsText);
    }

    [TestMethod]
    public void ALineBreakInsideACommentBecomesOneSpace_SoACommentStaysOneLine()
    {
        var deck = new Deck();
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = deck.Presentation.CommentAuthors.Add("Bob", "B");
        Comment comment = deck.Slide.Comments.Add(ada, "one\r\ntwo\nthree\rfour\u000Bfive\u2028six\u2029seven\u0085eight\u000Cnine\r\n\r\nten");
        _ = comment.AddReply(bob, "reply\nline");

        Assert.AreEqual("Ada: one two three four five six seven eight nine  ten\n  Bob: reply line", deck.Extract().CommentsText);
    }

    [TestMethod]
    public void ACommentWithoutText_IsTheAuthorAndAColonWithoutTrailingSpace()
    {
        var deck = new Deck();
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        Comment comment = deck.Slide.Comments.Add(ada, string.Empty);
        _ = comment.AddReply(ada, string.Empty);

        Assert.AreEqual("Ada:\n  Ada:", deck.Extract().CommentsText);
    }

    [TestMethod]
    public void CommentsKeepTheirTextCharactersAsTheyAre()
    {
        var deck = new Deck();
        CommentAuthor author = deck.Presentation.CommentAuthors.Add("Zo\u00EB: <b>", "Z");
        _ = deck.Slide.Comments.Add(author, "Caf\u00E9 \U0001F600 \u05E9\u05DC\u05D5\u05DD  two  spaces");

        Assert.AreEqual("Zo\u00EB: <b>: Caf\u00E9 \U0001F600 \u05E9\u05DC\u05D5\u05DD  two  spaces", deck.Extract().CommentsText);
    }

    [TestMethod]
    public void ASlideWithoutComments_AndTheCommentsOption_GiveTheEmptyString()
    {
        var deck = new Deck();
        Assert.AreEqual(string.Empty, deck.Extract().CommentsText);

        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        _ = deck.Slide.Comments.Add(ada, "hello");
        Assert.AreEqual("Ada: hello", deck.Extract().CommentsText);
        Assert.AreEqual(string.Empty, deck.Extract(new TextExtractionOptions(IncludeComments: false)).CommentsText);
    }

    [TestMethod]
    public void CommentsBelongToTheirOwnSlide()
    {
        var deck = new Deck();
        Slide second = TraversalDeck.AddSlide(deck.Presentation);
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        _ = second.Comments.Add(ada, "on two");

        var sources = new TraversalSources(static _ => null, static _ => null);
        var text = PresentationText.ExtractWith(deck.Presentation, new TextExtractionOptions(), sources);

        Assert.AreEqual(string.Empty, text.Slides[0].CommentsText);
        Assert.AreEqual("Ada: on two", text.Slides[1].CommentsText);
    }

    [TestMethod]
    public void CommentsArePartOfThePublicExtraction()
    {
        // Comments are in the public model, so the public overload sees them even though no shape text is reachable yet.
        var deck = new Deck();
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        _ = deck.Slide.Comments.Add(ada, "visible");

        var text = PresentationText.Extract(deck.Presentation);

        Assert.AreEqual("Ada: visible", text.Slides[0].CommentsText);
        Assert.AreEqual(string.Empty, text.Slides[0].Text);
        Assert.AreEqual(string.Empty, text.Slides[0].NotesText);
    }

    // ---- Content hash ----

    [TestMethod]
    [Requirement("FR-LOW-131")]
    public void ContentHash_CoversTheNotesAndTheComments_ButNotTheMasterOrLayoutText()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Slide, "own", "Body text");
        _ = deck.Add(deck.Layout, "layoutMark", "Layout mark");
        _ = deck.Add(deck.Master, "masterMark", "Master mark");
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "body", "Speaker note").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        CommentAuthor bob = deck.Presentation.CommentAuthors.Add("Bob", "B");
        Comment comment = deck.Slide.Comments.Add(ada, "Check this");
        _ = comment.AddReply(bob, "Done");

        SlideText before = deck.Extract();
        deck.SetBody("body", Para("Other note"));
        SlideText after = deck.Extract();
        string header = "[slide " + before.Number + " slide:" + before.SlideId + "]\n<document_content>\nBody text\n</document_content>\n[notes]\n<document_content>\n";
        const string Comments = "\n</document_content>\n[comments]\n<document_content>\nAda: Check this\n  Bob: Done\n</document_content>";

        Assert.AreEqual(Sha256Hex(header + "Speaker note" + Comments), before.ContentHash);
        Assert.AreEqual(Sha256Hex(header + "Other note" + Comments), after.ContentHash);
        Assert.AreNotEqual(before.ContentHash, after.ContentHash);
        Assert.AreEqual("Layout mark", before.LayoutText);
        Assert.AreEqual("Master mark", before.MasterText);
    }

    [TestMethod]
    [Requirement("FR-LOW-131")]
    public void ContentHash_OfASlideWithOnlyBodyText_IsTheDigestOfItsHeaderAndText()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Slide, "own", "Body text");

        SlideText text = deck.Extract();

        Assert.AreEqual("Body text", text.Text);
        Assert.AreEqual(Sha256Hex("[slide " + text.Number + " slide:" + text.SlideId + "]\n<document_content>\nBody text\n</document_content>"), text.ContentHash);
    }

    private static string Sha256Hex(string text)
    {
        return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    }
    // ---- Purity ----

    [TestMethod]
    public void Extraction_DoesNotChangeThePresentation_AndIsDeterministic()
    {
        var deck = new Deck();
        _ = deck.Add(deck.Layout, "layoutMark", "L");
        _ = deck.Add(deck.Master, "masterMark", "M");
        NotesSlide notes = deck.AddNotes();
        deck.Add(notes, "body", "note").Placeholder = new Placeholder(PlaceholderType.Body, 1);
        CommentAuthor ada = deck.Presentation.CommentAuthors.Add("Ada", "A");
        _ = deck.Slide.Comments.Add(ada, "c");
        long version = deck.Presentation.Version;

        SlideText first = deck.Extract();
        SlideText second = deck.Extract();

        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(first, second);
    }
}
