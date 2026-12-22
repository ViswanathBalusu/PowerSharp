// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.History;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.HeaderFooter;

/// <summary>Tests of <see cref="PresentationHeaderFooter"/> and <c>ApplyHeaderFooterToDependents</c> (T07.06.04, FR-DOM-127, FR-DOM-128, spec 07 section 6.2 step 4).</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-127")]
[Requirement("FR-DOM-128")]
public sealed class PresentationHeaderFooterTests
{
    private static readonly Guid s_seed = new("0b1f6f0e-33a1-4f0a-9d65-2f0a7c1b9e11");

    [TestMethod]
    public void Apply_Slides_SetsItemsAndTextAndFlagsOfMastersAndLayouts()
    {
        var deck = new Deck();

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterText: "Acme", SlideNumberVisible: true));

        foreach (Slide slide in new[] { deck.TitleSlide, deck.ContentSlide })
        {
            Assert.AreEqual("Acme", slide.HeaderFooter.FooterText);
            Assert.IsTrue(slide.HeaderFooter.IsSlideNumberVisible);
            Assert.IsFalse(slide.HeaderFooter.IsDateTimeVisible);
        }

        var expected = new HeaderFooterFlags(SlideNumber: true, Header: false, Footer: true, DateTime: false);
        Assert.AreEqual(expected, deck.Master.HeaderFooter);
        Assert.AreEqual(expected, deck.TitleLayout.HeaderFooter);
        Assert.AreEqual(expected, deck.ContentLayout.HeaderFooter);
    }

    [TestMethod]
    public void Apply_ExcludeTitleSlides_LeavesTitleSlidesAndTurnsTitleLayoutsOff()
    {
        var deck = new Deck();

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: true, ExcludeTitleSlides: true));

        Assert.IsFalse(deck.TitleSlide.HeaderFooter.IsFooterVisible);
        Assert.IsTrue(deck.ContentSlide.HeaderFooter.IsFooterVisible);
        Assert.AreEqual(new HeaderFooterFlags(false, false, false, false), deck.TitleLayout.HeaderFooter);
        Assert.AreEqual(new HeaderFooterFlags(false, false, true, false), deck.ContentLayout.HeaderFooter);
    }

    [TestMethod]
    public void Apply_Hide_DeletesItemsAndKeepsTheOtherFlags()
    {
        var deck = new Deck();
        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: true, DateTimeVisible: true));

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: false, FooterText: "unused"));

        Assert.IsFalse(deck.ContentSlide.HeaderFooter.IsFooterVisible);
        Assert.IsTrue(deck.ContentSlide.HeaderFooter.IsDateTimeVisible);
        Assert.AreEqual(new HeaderFooterFlags(false, false, false, true), deck.Master.HeaderFooter);
    }

    [TestMethod]
    public void Apply_Notes_SetsNotesSlidesAndNotesMasterOnly()
    {
        var deck = new Deck();

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(HeaderText: "Head", Scope: HeaderFooterScope.Notes));

        Assert.AreEqual("Head", deck.Notes.HeaderFooter.HeaderText);
        Assert.AreEqual(new HeaderFooterFlags(false, true, false, false), deck.NotesMaster.HeaderFooter);
        Assert.IsNull(deck.Master.HeaderFooter);
        Assert.AreEqual(0, deck.ContentSlide.Shapes.Shapes.Count);
    }

    [TestMethod]
    public void Apply_Handouts_WritesTextAndFlagsWithoutDeletingPlaceholders()
    {
        var deck = new Deck();
        AutoShape header = Add(deck.Handout, PlaceholderType.Header, 1);
        AutoShape footer = Add(deck.Handout, PlaceholderType.Footer, 2);

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: false, HeaderText: "H", Scope: HeaderFooterScope.Handouts));

        Assert.AreEqual("H", Text(header));
        CollectionAssert.AreEqual(new Shape[] { header, footer }, deck.Handout.Shapes.Shapes.ToArray());
        Assert.AreEqual(new HeaderFooterFlags(false, true, false, false), deck.Handout.HeaderFooter);
        Assert.IsNull(deck.Master.HeaderFooter);
    }

    [TestMethod]
    public void Apply_HeaderOnSlides_Throws()
    {
        var deck = new Deck();

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(HeaderVisible: false)));
    }

    [TestMethod]
    public void Apply_ItemNoPageOffers_ChangesNothing()
    {
        var deck = new Deck();
        var bare = new Slide(deck.Presentation);
        deck.Presentation.PageIds.AssignNewId(bare);
        deck.Presentation.Slides.AttachLast(bare);
        long version = deck.Presentation.VersionStamp.Current;

        _ = Assert.ThrowsExactly<InvalidOperationException>(() => deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: true)));

        Assert.AreEqual(version, deck.Presentation.VersionStamp.Current);
        Assert.AreEqual(0, deck.ContentSlide.Shapes.Shapes.Count);
        Assert.IsNull(deck.Master.HeaderFooter);
    }

    [TestMethod]
    public void Apply_IsOneUndoStep()
    {
        var deck = new Deck();
        PresentationHistory history = deck.Presentation.EnableHistory(HistoryOptions.Default);

        deck.Presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: true, Scope: HeaderFooterScope.All));

        Assert.AreEqual(1, history.ChangeSets.Count);
        _ = history.Undo();
        Assert.AreEqual(0, deck.ContentSlide.Shapes.Shapes.Count);
        Assert.IsNull(deck.Master.HeaderFooter);
    }

    [TestMethod]
    public void ApplyToDependents_OfALayout_ChangesItsSlidesOnly()
    {
        var deck = new Deck();

        deck.ContentLayout.ApplyHeaderFooterToDependents(new HeaderFooterSettings(FooterText: "Local"));

        Assert.AreEqual("Local", deck.ContentSlide.HeaderFooter.FooterText);
        Assert.IsFalse(deck.TitleSlide.HeaderFooter.IsFooterVisible);
        Assert.AreEqual(new HeaderFooterFlags(false, false, true, false), deck.ContentLayout.HeaderFooter);
        Assert.IsNull(deck.TitleLayout.HeaderFooter);
        Assert.IsNull(deck.Master.HeaderFooter);
    }

    [TestMethod]
    public void ApplyToDependents_OfAMaster_WritesMasterLayoutsAndSlides()
    {
        var deck = new Deck();

        deck.Master.ApplyHeaderFooterToDependents(new HeaderFooterSettings(FooterText: "All"));

        Assert.AreEqual("All", deck.TitleSlide.HeaderFooter.FooterText);
        Assert.AreEqual("All", deck.ContentSlide.HeaderFooter.FooterText);
        Assert.AreEqual("All", Text(deck.MasterFooter));
        Assert.AreEqual(new HeaderFooterFlags(false, false, true, false), deck.Master.HeaderFooter);
        Assert.AreEqual(new HeaderFooterFlags(false, false, true, false), deck.TitleLayout.HeaderFooter);
    }

    private static string Text(AutoShape shape)
    {
        return string.Concat(shape.TextBody!.Paragraphs[0].Items.OfType<Run>().Select(static r => r.Text));
    }

    private static AutoShape Add(SlideBase page, PlaceholderType type, uint index)
    {
        var shape = new AutoShape { Placeholder = new Placeholder(type, index) };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    // One master with a title layout and a content layout, a slide of each, notes on the content slide, a notes master and a handout master.
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(Master);
            Presentation.Masters.AttachLast(Master);
            MasterFooter = Add(Master, PlaceholderType.Footer, 11);
            _ = Add(Master, PlaceholderType.DateTime, 10);
            _ = Add(Master, PlaceholderType.SlideNumber, 12);
            TitleLayout = NewLayout(SlideLayoutType.Title);
            ContentLayout = NewLayout(SlideLayoutType.Custom);
            TitleSlide = NewSlide(TitleLayout);
            ContentSlide = NewSlide(ContentLayout);
            NotesMaster = new NotesMaster(Presentation);
            _ = Presentation.SetNotesMaster(NotesMaster);
            _ = Add(NotesMaster, PlaceholderType.Header, 1);
            _ = Add(NotesMaster, PlaceholderType.Footer, 2);
            Notes = new NotesSlide(Presentation);
            ContentSlide.Notes = Notes;
            Handout = new HandoutMaster(Presentation);
            _ = Presentation.SetHandoutMaster(Handout);
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public AutoShape MasterFooter { get; }

        public SlideLayout TitleLayout { get; }

        public SlideLayout ContentLayout { get; }

        public Slide TitleSlide { get; }

        public Slide ContentSlide { get; }

        public NotesMaster NotesMaster { get; }

        public NotesSlide Notes { get; }

        public HandoutMaster Handout { get; }

        private SlideLayout NewLayout(SlideLayoutType type)
        {
            var layout = new SlideLayout(Presentation) { LayoutType = type };
            Presentation.PageIds.AssignNewId(layout);
            Master.Layouts.AttachLast(layout);
            return layout;
        }

        private Slide NewSlide(SlideLayout layout)
        {
            var slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(slide);
            Presentation.Slides.AttachLast(slide);
            slide.Layout = layout;
            return slide;
        }
    }
}
