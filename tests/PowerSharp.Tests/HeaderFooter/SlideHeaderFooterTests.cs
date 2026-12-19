// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.AgentInterface.History;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.HeaderFooter;

/// <summary>
/// Tests of <see cref="SlideHeaderFooter"/> (T07.06.02, FR-DOM-121, FR-DOM-122, FR-DOM-126, spec 07 section 6.2): visibility is the presence of a placeholder of the item's type; showing
/// copies the placeholder of the layout, the master or the notes master with the same index; hiding deletes it; header items work on notes slides only. The deck does not bind
/// its slide to the layout, so the tests that show an item on a slide supply the layout through the <see cref="HeaderFooterSeams"/> of the view, and the tests of the public path check the
/// slide without a layout and with one. The expected IDs, names and texts are worked out by hand from the rules of the class (the ID of a new shape is the next free ID of its tree, the name takes the new ID less one).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-121")]
[Requirement("FR-DOM-122")]
[Requirement("FR-DOM-126")]
public sealed class SlideHeaderFooterTests
{
    private static readonly Guid s_seed = new("5b8d2c1e-7a34-4f69-8e0d-1c9a63b7f245");

    // ---- visibility reads presence ---------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_WithoutPlaceholders_ShowsNothing()
    {
        var deck = new Deck();
        SlideHeaderFooter view = deck.View();

        Assert.IsFalse(view.IsFooterVisible);
        Assert.IsFalse(view.IsSlideNumberVisible);
        Assert.IsFalse(view.IsDateTimeVisible);
    }

    [TestMethod]
    public void Slide_VisibilityReadsThePlaceholderOfEachType()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        SlideHeaderFooter view = deck.View();

        Assert.IsTrue(view.IsFooterVisible);
        Assert.IsFalse(view.IsSlideNumberVisible, "A title placeholder is not a slide number.");
        Assert.IsFalse(view.IsDateTimeVisible);

        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.SlideNumber, 12);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.DateTime, 10);

        Assert.IsTrue(view.IsSlideNumberVisible);
        Assert.IsTrue(view.IsDateTimeVisible);
    }

    [TestMethod]
    public void NotesSlide_VisibilityIncludesTheHeader()
    {
        var deck = new Deck();
        NotesSlide notes = deck.NewNotesSlide();
        _ = Deck.AddPlaceholder(notes, PlaceholderType.Header);

        Assert.IsTrue(notes.HeaderFooter.IsHeaderVisible);
        Assert.IsFalse(notes.HeaderFooter.IsFooterVisible);
    }

    [TestMethod]
    public void HeaderFooter_IsTheSameViewOnEveryCall()
    {
        var deck = new Deck();
        NotesSlide notes = deck.NewNotesSlide();

        SlideHeaderFooter slideView = deck.Slide.HeaderFooter;
        SlideHeaderFooter notesView = notes.HeaderFooter;

        Assert.AreSame(slideView, deck.Slide.HeaderFooter);
        Assert.AreSame(notesView, notes.HeaderFooter);
        Assert.AreNotSame(slideView, notesView);
    }

    [TestMethod]
    public void View_OfAPageThatIsNotASlideOrNotesSlide_Throws()
    {
        var deck = new Deck();

        _ = Assert.ThrowsExactly<ArgumentException>(() => new SlideHeaderFooter(deck.Layout));
        _ = Assert.ThrowsExactly<ArgumentNullException>(() => new SlideHeaderFooter(null!));
    }

    // ---- showing an item on a slide ------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_ShowFooter_CopiesTheLayoutPlaceholderWithTheSameIndexAndNoOtherContent()
    {
        var deck = new Deck();
        AutoShape source = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11, name: "Footer Placeholder 4");
        _ = Deck.AddPlaceholder(deck.Master, PlaceholderType.Footer, 3, name: "Footer Placeholder 3");
        SlideHeaderFooter view = deck.View();

        view.SetFooterVisible(true);

        Shape shown = Assert.ContainsSingle(deck.Slide.Shapes.Shapes);
        Assert.AreNotSame(source, shown);
        Assert.AreEqual(new Placeholder(PlaceholderType.Footer, 11), shown.Placeholder);
        Assert.IsTrue(view.IsFooterVisible);
        Assert.AreEqual(ShapeKind.AutoShape, shown.Kind);
    }

    [TestMethod]
    public void Slide_ShowEachItem_CopiesThePlaceholderOfItsType()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.DateTime, 10);
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.SlideNumber, 12);
        SlideHeaderFooter view = deck.View();

        view.SetDateTimeVisible(true);
        view.SetFooterVisible(true);
        view.SetSlideNumberVisible(true);

        string[] types = [.. deck.Slide.Shapes.Shapes.Select(static s => s.Placeholder!.Value.Type + ":" + s.Placeholder.Value.Index)];
        Assert.AreEqual("DateTime:10,Footer:11,SlideNumber:12", string.Join(",", types));
    }

    [TestMethod]
    public void Slide_ShowItem_CopiesOrientationAndSizeButNotTheCustomPromptFlag()
    {
        var deck = new Deck();
        AutoShape source = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        source.Placeholder = new Placeholder(PlaceholderType.Footer, 11, PlaceholderOrientation.Vertical, PlaceholderSize.Quarter, HasCustomPrompt: true);

        deck.View().SetFooterVisible(true);

        Shape shown = Assert.ContainsSingle(deck.Slide.Shapes.Shapes);
        Assert.AreEqual(new Placeholder(PlaceholderType.Footer, 11, PlaceholderOrientation.Vertical, PlaceholderSize.Quarter), shown.Placeholder);
    }

    [TestMethod]
    public void Slide_ShowItem_CopiesTheLocks()
    {
        var deck = new Deck();
        AutoShape source = Deck.AddPlaceholder(deck.Layout, PlaceholderType.SlideNumber, 12);
        source.Locks = ShapeLockFlags.Grouping;

        deck.View().SetSlideNumberVisible(true);

        Assert.AreEqual(ShapeLockFlags.Grouping, deck.Slide.Shapes.Shapes.Single().Locks);
    }

    [TestMethod]
    public void Slide_ShowItemTheLayoutLacks_FallsBackToTheMaster()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Master, PlaceholderType.SlideNumber, 12);

        deck.View().SetSlideNumberVisible(true);

        Assert.AreEqual(new Placeholder(PlaceholderType.SlideNumber, 12), deck.Slide.Shapes.Shapes.Single().Placeholder);
    }

    [TestMethod]
    public void Slide_ShowItemThatBothHave_TakesTheLayoutsIndex()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.DateTime, 20);
        _ = Deck.AddPlaceholder(deck.Master, PlaceholderType.DateTime, 10);

        deck.View().SetDateTimeVisible(true);

        Assert.AreEqual(20u, deck.Slide.Shapes.Shapes.Single().Placeholder!.Value.Index);
    }

    [TestMethod]
    public void Slide_ShowItemThatIsAlreadyShown_ChangesNothing()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 11);
        long version = deck.Version;

        deck.View().SetFooterVisible(true);

        Assert.AreEqual(1, deck.Slide.Shapes.Shapes.Count);
        Assert.AreEqual(version, deck.Version);
    }

    [TestMethod]
    public void Slide_ShowItemNoPageOffers_ThrowsAndChangesNothing()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        long version = deck.Version;
        string before = Deck.Snapshot(deck.Slide);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => deck.View().SetDateTimeVisible(true));

        StringAssert.Contains(error.Message, "Date Placeholder");
        Assert.AreEqual(before, Deck.Snapshot(deck.Slide));
        Assert.AreEqual(version, deck.Version, "Nothing is recorded when the item cannot be shown.");
    }

    [TestMethod]
    public void Slide_ShowItemThroughThePublicApi_CopiesThePlaceholderOfTheLayoutTheSlideIsBoundTo()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Master, PlaceholderType.Footer, 3);
        deck.Slide.Layout = deck.Layout;

        deck.Slide.HeaderFooter.SetFooterVisible(true);

        Assert.IsTrue(deck.Slide.HeaderFooter.IsFooterVisible);
        Assert.AreEqual(11u, deck.Slide.Shapes.Shapes.Single().Placeholder?.Index);
    }

    [TestMethod]
    public void Slide_ShowItemThroughThePublicApi_NeedsALayout()
    {
        // Without a layout nothing is reachable, so showing an item reports that, while reading and hiding work.
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Master, PlaceholderType.Footer, 3);

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Slide.HeaderFooter.SetFooterVisible(true));

        StringAssert.Contains(error.Message, "no layout");
        Assert.IsFalse(deck.Slide.HeaderFooter.IsFooterVisible);
        deck.Slide.HeaderFooter.SetFooterVisible(false);
        Assert.AreEqual(0, deck.Slide.Shapes.Shapes.Count);
    }

    // ---- hiding ------------------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_HideItem_DeletesEveryPlaceholderOfItsTypeAndNothingElse()
    {
        var deck = new Deck();
        AutoShape title = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 13);
        AutoShape number = Deck.AddPlaceholder(deck.Slide, PlaceholderType.SlideNumber, 12);

        deck.View().SetFooterVisible(false);

        CollectionAssert.AreEqual(new[] { title, number }, deck.Slide.Shapes.Shapes.ToArray());
        Assert.IsFalse(deck.View().IsFooterVisible);
        Assert.IsTrue(deck.View().IsSlideNumberVisible);
    }

    [TestMethod]
    public void Slide_HideItemThatIsHidden_ChangesNothing()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        long version = deck.Version;

        deck.View().SetDateTimeVisible(false);

        Assert.AreEqual(version, deck.Version);
        Assert.AreEqual(1, deck.Slide.Shapes.Shapes.Count);
    }

    // ---- IDs and names --------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_ShowAndHideRepeatedly_KeepsShapeIdsUnique()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.DateTime, 10);
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.SlideNumber, 12);
        AutoShape title = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        SlideHeaderFooter view = deck.View();

        for (int round = 0; round < 3; round++)
        {
            view.SetDateTimeVisible(true);
            view.SetFooterVisible(true);
            view.SetSlideNumberVisible(true);
            view.SetFooterVisible(false);
            view.SetFooterVisible(true);
            view.SetDateTimeVisible(false);
        }

        uint[] ids = [.. deck.Slide.Shapes.Shapes.Select(static s => s.Id)];
        Assert.AreEqual(ids.Length, ids.Distinct().Count(), "IDs: " + string.Join(", ", ids));
        Assert.IsTrue(ids.All(static id => id != 0));
        Assert.IsTrue(deck.Slide.Shapes.Shapes.Contains(title));
        Assert.AreEqual(title.Id, deck.Slide.Shapes.Shapes[0].Id, "The existing shape keeps its ID.");
    }

    [TestMethod]
    public void Slide_ShowItem_GetsAnIdThatNoOtherShapeOfThePageHas()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        AutoShape first = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        AutoShape second = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Body, 1);

        deck.View().SetFooterVisible(true);

        Shape shown = deck.Slide.Shapes.Shapes[2];
        Assert.AreNotEqual(first.Id, shown.Id);
        Assert.AreNotEqual(second.Id, shown.Id);
        Assert.AreNotEqual(0u, shown.Id);
    }

    [TestMethod]
    public void Slide_ShowItem_NumbersTheNameLikePowerPointDoes()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11, name: "Footer Placeholder 4");
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.DateTime, 10, name: "Date");
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.SlideNumber, 12, name: string.Empty);
        SlideHeaderFooter view = deck.View();

        view.SetFooterVisible(true);
        view.SetDateTimeVisible(true);
        view.SetSlideNumberVisible(true);

        Shape footer = deck.Slide.Shapes.Shapes[0];
        Shape date = deck.Slide.Shapes.Shapes[1];
        Shape number = deck.Slide.Shapes.Shapes[2];
        Assert.AreEqual("Footer Placeholder " + (footer.Id - 1).ToString(CultureInfo.InvariantCulture), footer.Name);
        Assert.AreEqual("Date", date.Name, "A name without a trailing number is kept.");
        Assert.AreEqual("Slide Number Placeholder " + (number.Id - 1).ToString(CultureInfo.InvariantCulture), number.Name);
    }

    [TestMethod]
    [DataRow("Footer Placeholder 4", PlaceholderType.Footer, 9u, "Footer Placeholder 8")]
    [DataRow("Footer Placeholder", PlaceholderType.Footer, 9u, "Footer Placeholder")]
    [DataRow("Date Placeholder 12 ", PlaceholderType.DateTime, 5u, "Date Placeholder 12 ")]
    [DataRow("Slide Number 7", PlaceholderType.SlideNumber, 2u, "Slide Number 1")]
    [DataRow("7", PlaceholderType.SlideNumber, 2u, "7")]
    [DataRow("", PlaceholderType.Header, 6u, "Header Placeholder 5")]
    public void NameOfCopy_ReplacesTheTrailingNumberByTheNewIdLessOne(string source, PlaceholderType type, uint id, string expected)
    {
        Assert.AreEqual(expected, HeaderFooterItems.NameOfCopy(source, type, id));
    }

    // ---- text and fields ----------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_ShowItem_CopiesTextRunsLineBreaksAndFieldsWithNewFieldIds()
    {
        var deck = new Deck();
        var source = new TextShape { Placeholder = new Placeholder(PlaceholderType.SlideNumber, 12) };
        deck.Layout.Shapes.Shapes.Add(source);
        Paragraph sourceParagraph = source.EnsureTextBody().Paragraphs[0];
        _ = sourceParagraph.AppendRun("Page ");
        TextField sourceField = sourceParagraph.AppendField(FieldType.SlideNumber);
        sourceField.CachedText = "\u2039#\u203A";
        _ = sourceParagraph.AppendLineBreak();
        _ = sourceParagraph.AppendRun("of the deck");
        TextBody sourceBody = source.TextBody!;
        _ = sourceBody.AddParagraph().AppendRun("Second paragraph");

        deck.View(createCopy: static original => original is TextShape ? new TextShape() : null).SetSlideNumberVisible(true);

        var shown = (TextShape)deck.Slide.Shapes.Shapes.Single();
        TextBody body = shown.TextBody!;
        Assert.AreEqual(2, body.Paragraphs.Count);
        InlineItem[] items = [.. body.Paragraphs[0].Items];
        Assert.AreEqual(4, items.Length);
        Assert.AreEqual("Page ", ((Run)items[0]).Text);
        var field = (TextField)items[1];
        Assert.AreEqual(FieldType.SlideNumber, field.Type);
        Assert.AreEqual("\u2039#\u203A", field.CachedText);
        Assert.AreNotEqual(sourceField.Id, field.Id, "The copy of a field has a GUID of its own.");
        Assert.AreNotEqual(Guid.Empty, field.Id);
        Assert.IsInstanceOfType<LineBreak>(items[2]);
        Assert.AreEqual("of the deck", ((Run)items[3]).Text);
        Assert.AreEqual("Second paragraph", ((Run)body.Paragraphs[1].Items.Single()).Text);

        // The source keeps its own text.
        Assert.AreEqual(4, sourceParagraph.Items.Count);
        Assert.AreSame(sourceField, sourceParagraph.Items[1]);
    }

    [TestMethod]
    public void Slide_ShowItemWhoseSourceHasNoText_CopiesTheShapeWithoutABody()
    {
        var deck = new Deck();
        var source = new TextShape { Placeholder = new Placeholder(PlaceholderType.Footer, 11) };
        deck.Layout.Shapes.Shapes.Add(source);

        deck.View(createCopy: static original => original is TextShape ? new TextShape() : null).SetFooterVisible(true);

        Assert.IsNull(((TextShape)deck.Slide.Shapes.Shapes.Single()).TextBody);
    }

    [TestMethod]
    public void Slide_ShowItemWhoseSourceKindCannotBeCopied_ThrowsAndChangesNothing()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        long version = deck.Version;

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => deck.View(createCopy: static _ => null).SetFooterVisible(true));

        StringAssert.Contains(error.Message, "cannot be copied");
        Assert.AreEqual(0, deck.Slide.Shapes.Shapes.Count);
        Assert.AreEqual(version, deck.Version);
    }

    // ---- header items -----------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_HeaderItem_IsRejectedByGetterAndSetter()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Header, 5);
        SlideHeaderFooter view = deck.View();

        InvalidOperationException getter = Assert.ThrowsExactly<InvalidOperationException>(() => _ = view.IsHeaderVisible);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => view.SetHeaderVisible(true));
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => view.SetHeaderVisible(false));

        StringAssert.Contains(getter.Message, "notes slides only");
        Assert.AreEqual(0, deck.Slide.Shapes.Shapes.Count);
    }

    // ---- notes slides ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void NotesSlide_ShowEachItem_CopiesThePlaceholderOfTheNotesMaster()
    {
        var deck = new Deck();
        NotesMaster master = deck.AddNotesMaster();
        _ = Deck.AddPlaceholder(master, PlaceholderType.Header, 2);
        _ = Deck.AddPlaceholder(master, PlaceholderType.DateTime, 1);
        _ = Deck.AddPlaceholder(master, PlaceholderType.Footer, 4);
        _ = Deck.AddPlaceholder(master, PlaceholderType.SlideNumber, 5);
        _ = Deck.AddPlaceholder(master, PlaceholderType.SlideImage, 3);
        NotesSlide notes = deck.NewNotesSlide();
        SlideHeaderFooter view = notes.HeaderFooter;

        view.SetHeaderVisible(true);
        view.SetDateTimeVisible(true);
        view.SetFooterVisible(true);
        view.SetSlideNumberVisible(true);

        string[] shown = [.. notes.Shapes.Shapes.Select(static s => s.Placeholder!.Value.Type + ":" + s.Placeholder.Value.Index)];
        Assert.AreEqual("Header:2,DateTime:1,Footer:4,SlideNumber:5", string.Join(",", shown));
        Assert.IsTrue(view.IsHeaderVisible && view.IsDateTimeVisible && view.IsFooterVisible && view.IsSlideNumberVisible);
    }

    [TestMethod]
    public void NotesSlide_HideEachItem_DeletesItsPlaceholder()
    {
        var deck = new Deck();
        _ = deck.AddNotesMaster();
        NotesSlide notes = deck.NewNotesSlide();
        AutoShape image = Deck.AddPlaceholder(notes, PlaceholderType.SlideImage, 3);
        foreach (PlaceholderType type in new[] { PlaceholderType.Header, PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber })
        {
            _ = Deck.AddPlaceholder(notes, type, 9);
        }

        SlideHeaderFooter view = notes.HeaderFooter;
        view.SetHeaderVisible(false);
        view.SetDateTimeVisible(false);
        view.SetFooterVisible(false);
        view.SetSlideNumberVisible(false);

        CollectionAssert.AreEqual(new[] { image }, notes.Shapes.Shapes.ToArray());
    }

    [TestMethod]
    public void NotesSlide_ShowItemTheNotesMasterLacks_Throws()
    {
        var deck = new Deck();
        NotesMaster master = deck.AddNotesMaster();
        _ = Deck.AddPlaceholder(master, PlaceholderType.Footer, 4);
        NotesSlide notes = deck.NewNotesSlide();

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => notes.HeaderFooter.SetHeaderVisible(true));

        StringAssert.Contains(error.Message, "notes master has no Header Placeholder");
        Assert.AreEqual(0, notes.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void NotesSlide_ShowItemWithoutANotesMaster_Throws()
    {
        var deck = new Deck();
        NotesSlide notes = deck.NewNotesSlide();

        InvalidOperationException error = Assert.ThrowsExactly<InvalidOperationException>(() => notes.HeaderFooter.SetFooterVisible(true));

        StringAssert.Contains(error.Message, "no notes master");
    }

    // ---- one undo step ------------------------------------------------------------------------------------------------------------------------------------------

    [TestMethod]
    public void Slide_ShowItem_IsOneUndoStep()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11, name: "Footer Placeholder 4");
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        _ = deck.Slide.Comments;
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);
        string before = Deck.Snapshot(deck.Slide);

        deck.View().SetFooterVisible(true);

        Assert.AreEqual(1, history.ChangeSets.Count, "Copying, naming and numbering the shape are one change.");
        Assert.AreNotEqual(before, Deck.Snapshot(deck.Slide));
        _ = history.Undo();
        Assert.AreEqual(before, Deck.Snapshot(deck.Slide));
        Assert.AreEqual(0, history.ChangeSets.Count);
        _ = history.Redo();
        Assert.AreEqual(2, deck.Slide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Slide_HideItem_IsOneUndoStep()
    {
        var deck = new Deck();
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Title);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 11);
        _ = Deck.AddPlaceholder(deck.Slide, PlaceholderType.Footer, 13);
        _ = deck.Slide.Comments;
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);
        string before = Deck.Snapshot(deck.Slide);

        deck.View().SetFooterVisible(false);

        Assert.AreEqual(1, history.ChangeSets.Count, "Both placeholders go in one change.");
        Assert.AreEqual(1, deck.Slide.Shapes.Shapes.Count);
        _ = history.Undo();
        Assert.AreEqual(before, Deck.Snapshot(deck.Slide));
        Assert.AreEqual(0, history.ChangeSets.Count);
    }

    // ---- the deck of the tests ---------------------------------------------------------------------------------------------------------------------------

    /// <summary>A presentation with one master, one layout and one slide; the slide is not bound to the layout.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            Layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(Layout);
            Master.Layouts.AttachLast(Layout);
            Slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(Slide);
            Presentation.Slides.AttachLast(Slide);
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public long Version => Presentation.VersionStamp.Current;

        public static AutoShape AddPlaceholder(SlideBase page, PlaceholderType type, uint? index = null, string? name = null)
        {
            var shape = new AutoShape { Placeholder = new Placeholder(type, index) };
            page.Shapes.Shapes.Add(shape);
            if (name is not null)
            {
                shape.Name = name;
            }

            return shape;
        }

        // The ID, name and placeholder of each shape of the page, in order.
        public static string Snapshot(SlideBase page)
        {
            return string.Join(
                ";",
                page.Shapes.Shapes.Select(static s => s.Id.ToString(CultureInfo.InvariantCulture) + "|" + s.Name + "|" + s.Placeholder?.Type + ":" + s.Placeholder?.Index));
        }

        // The view of the slide with its layout supplied.
        public SlideHeaderFooter View(Func<Shape, Shape?>? createCopy = null)
        {
            var seams = new HeaderFooterSeams(_ => Layout, createCopy ?? HeaderFooterSeams.Default.CreateCopy);
            return new SlideHeaderFooter(Slide, seams);
        }

        public NotesMaster AddNotesMaster()
        {
            var notesMaster = new NotesMaster(Presentation);
            _ = Presentation.SetNotesMaster(notesMaster);
            return notesMaster;
        }

        public NotesSlide NewNotesSlide()
        {
            return new NotesSlide(Presentation);
        }
    }

    /// <summary>A shape that hosts a text body the way an auto shape will (chapter 11).</summary>
    private sealed class TextShape : Shape, ITextBodyOwner
    {
        private TextBody? _textBody;

        public override ShapeKind Kind => ShapeKind.TextBox;

        public TextBody? TextBody => _textBody;

        public TextBody EnsureTextBody()
        {
            return TextBodyOwner.Ensure(this);
        }

        void ITextBodyOwner.SetTextBody(TextBody? body)
        {
            SetChild(ref _textBody, body);
        }
    }
}
