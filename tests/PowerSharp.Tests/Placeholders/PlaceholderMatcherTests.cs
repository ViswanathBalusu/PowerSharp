// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the placeholder matcher: slide placeholders on their layout, layout placeholders on their master and notes-slide
/// placeholders on the notes master, with the type classes, the type fallback, the declared absence of a counterpart, the
/// explanation, <c>PS0710</c> and the per-version cache (T07.02.03, FR-DOM-101 to FR-DOM-104, FR-DOM-110, FR-DOM-111, spec 07
/// section 6.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-101")]
[Requirement("FR-DOM-102")]
[Requirement("FR-DOM-103")]
[Requirement("FR-DOM-104")]
[Requirement("FR-DOM-110")]
public sealed class PlaceholderMatcherTests
{
    private static readonly Guid s_seed = new("8b1f4d27-6c3e-4a95-9d02-f3a7c5e10b68");

    private static readonly PlaceholderType[] s_bodyClass =
    [
        PlaceholderType.Body, PlaceholderType.Subtitle, PlaceholderType.Object, PlaceholderType.Chart, PlaceholderType.Table,
        PlaceholderType.ClipArt, PlaceholderType.Diagram, PlaceholderType.Media, PlaceholderType.Picture, PlaceholderType.Unknown,
    ];

    /// <summary>A presentation with one master, one layout and a collecting editing sink; the notes master is added on demand.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Sink = new CollectingDiagnosticsSink();
            Presentation.EditDiagnostics = new DiagnosticsReporter(Sink);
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

        public CollectingDiagnosticsSink Sink { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public Slide Slide { get; }

        public NotesMaster AddNotesMaster()
        {
            var notesMaster = new NotesMaster(Presentation);
            _ = Presentation.SetNotesMaster(notesMaster);
            return notesMaster;
        }
    }

    // ---- Fixtures ----

    private static AutoShape AddPlaceholder(SlideBase page, PlaceholderType type, uint? index = null)
    {
        var shape = new AutoShape { Placeholder = new Placeholder(type, index) };
        page.Shapes.Shapes.Add(shape);
        return shape;
    }

    private static string[] Codes(CollectingDiagnosticsSink sink)
    {
        return [.. sink.Diagnostics.Select(static d => d.Code.ToString())];
    }

    private static string Ref(Shape shape)
    {
        Slide slide = shape.FindAncestor<Slide>()!;
        return "slide:" + slide.Id.ToString(CultureInfo.InvariantCulture) + "/shape:" + shape.Id.ToString(CultureInfo.InvariantCulture);
    }

    // ---- Slide on layout: index (FR-DOM-102, step 2) ----

    [TestMethod]
    public void Slide_IndexMatch_BindsTheLayoutPlaceholderWithTheSameIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Title);
        AutoShape first = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        AutoShape second = AddPlaceholder(deck.Layout, PlaceholderType.Body, 2);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Body, 2);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(second, binding.Parent);
        Assert.AreSame(deck.Layout, binding.Counterpart);
        Assert.AreSame(onSlide, binding.Shape);
        CollectionAssert.AreEqual(new Shape[] { second }, binding.Candidates.ToArray());
        Assert.AreNotSame(first, binding.Parent);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Slide_AbsentIndex_ReadsAsZeroOnBothSides()
    {
        var deck = new Deck();
        AutoShape explicitZero = AddPlaceholder(deck.Layout, PlaceholderType.Title, 0);
        AutoShape absent = AddPlaceholder(deck.Layout, PlaceholderType.Body);

        AutoShape titleSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);
        AutoShape zeroSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title, 0);

        Assert.AreSame(explicitZero, PlaceholderMatcher.Match(titleSlide, deck.Layout).Parent, "An absent idx on the slide is 0.");
        CollectionAssert.AreEqual(new Shape[] { explicitZero, absent }, PlaceholderMatcher.Match(zeroSlide, deck.Layout).Candidates.ToArray(), "An absent idx on the layout is 0 too.");
        Assert.AreSame(explicitZero, PlaceholderMatcher.Match(zeroSlide, deck.Layout).Parent, "The first of the equal indexes in z-order wins.");
    }

    [TestMethod]
    public void Slide_IndexMatch_IgnoresTheType()
    {
        var deck = new Deck();
        AutoShape chart = AddPlaceholder(deck.Layout, PlaceholderType.Chart, 3);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Picture, 3);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(chart, binding.Parent);
    }

    [TestMethod]
    public void Slide_IndexMatch_TakesPrecedenceOverTheTypeFallback()
    {
        var deck = new Deck();
        AutoShape titleByType = AddPlaceholder(deck.Layout, PlaceholderType.Title, 0);
        AutoShape byIndex = AddPlaceholder(deck.Layout, PlaceholderType.Object, 5);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title, 5);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(byIndex, binding.Parent);
        Assert.AreNotSame(titleByType, binding.Parent);
    }

    [TestMethod]
    public void Slide_DuplicateIndexOnTheLayout_TakesTheFirstInZOrderAndListsAllCandidates()
    {
        var deck = new Deck();
        AutoShape back = AddPlaceholder(deck.Layout, PlaceholderType.Body, 4);
        AutoShape front = AddPlaceholder(deck.Layout, PlaceholderType.Object, 4);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Body, 4);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreSame(back, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { back, front }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void Slide_PlaceholderInAGroupOfTheLayout_TakesPartInPaintOrder()
    {
        var deck = new Deck();
        AutoShape top = AddPlaceholder(deck.Layout, PlaceholderType.Body, 9);
        var group = new GroupShape();
        var inGroup = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Body, 8) };
        group.Shapes.Add(inGroup);
        deck.Layout.Shapes.Shapes.Insert(0, group);
        AutoShape onSlide8 = AddPlaceholder(deck.Slide, PlaceholderType.Body, 8);
        AutoShape onSlide9 = AddPlaceholder(deck.Slide, PlaceholderType.Body, 9);

        Assert.AreSame(inGroup, PlaceholderMatcher.Match(onSlide8, deck.Layout).Parent);
        Assert.AreSame(top, PlaceholderMatcher.Match(onSlide9, deck.Layout).Parent);
    }

    // ---- Slide on layout: no counterpart (FR-DOM-101, step 1) ----

    [TestMethod]
    public void Slide_IndexOf4294967295_HasNoParentEvenWhenALayoutPlaceholderHasTheIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Title);
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Body, Placeholder.NoLayoutCounterpart);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title, Placeholder.NoLayoutCounterpart);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreSame(deck.Layout, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics, "The index is the file's own statement, not a repair.");
    }

    // ---- Slide on layout: type fallback (step 3) ----

    [TestMethod]
    [DataRow(PlaceholderType.Title, PlaceholderType.CenteredTitle)]
    [DataRow(PlaceholderType.CenteredTitle, PlaceholderType.Title)]
    [DataRow(PlaceholderType.Title, PlaceholderType.Title)]
    [DataRow(PlaceholderType.DateTime, PlaceholderType.DateTime)]
    [DataRow(PlaceholderType.Footer, PlaceholderType.Footer)]
    [DataRow(PlaceholderType.SlideNumber, PlaceholderType.SlideNumber)]
    [DataRow(PlaceholderType.Header, PlaceholderType.Header)]
    [DataRow(PlaceholderType.SlideImage, PlaceholderType.SlideImage)]
    public void Slide_NoIndexMatch_TitleAndSingletonClassesFallBackToTheClassOnTheLayout(PlaceholderType onSlideType, PlaceholderType onLayoutType)
    {
        var deck = new Deck();
        AutoShape onLayout = AddPlaceholder(deck.Layout, onLayoutType, 40);
        AutoShape onSlide = AddPlaceholder(deck.Slide, onSlideType, 41);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.TypeFallback, binding.Rule);
        Assert.AreSame(onLayout, binding.Parent);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
        Assert.AreEqual(Ref(onSlide), deck.Sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    public void Slide_TypeFallback_TakesTheFirstOfTheClassInZOrder()
    {
        var deck = new Deck();
        AutoShape first = AddPlaceholder(deck.Layout, PlaceholderType.CenteredTitle, 10);
        AutoShape second = AddPlaceholder(deck.Layout, PlaceholderType.Title, 11);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title, 12);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreSame(first, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { first, second }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void Slide_TypeFallback_DoesNotCrossSingletonClasses()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.DateTime, 10);
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Footer, 11);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.SlideNumber, 12);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
    }

    [TestMethod]
    public void Slide_TypeFallback_DoesNotCrossBetweenTitleAndBody()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title, 12);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onSlide, deck.Layout).Rule);
    }

    // ---- Slide on layout: unmatched (step 4) ----

    [TestMethod]
    [DataRow(PlaceholderType.Body)]
    [DataRow(PlaceholderType.Subtitle)]
    [DataRow(PlaceholderType.Object)]
    [DataRow(PlaceholderType.Chart)]
    [DataRow(PlaceholderType.Table)]
    [DataRow(PlaceholderType.ClipArt)]
    [DataRow(PlaceholderType.Diagram)]
    [DataRow(PlaceholderType.Media)]
    [DataRow(PlaceholderType.Picture)]
    [DataRow(PlaceholderType.Unknown)]
    public void Slide_BodyClass_HasNoFallbackAndIsReportedWhenTheIndexIsMissing(PlaceholderType type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Object, 2);
        var onSlide = new AutoShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderType.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 7) };
        deck.Slide.Shapes.Shapes.Add(onSlide);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreSame(deck.Layout, binding.Counterpart);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
        Assert.AreEqual(Ref(onSlide), deck.Sink.Diagnostics[0].ElementRef);
    }

    [TestMethod]
    public void Slide_UnknownType_BindsByIndexOnly()
    {
        var deck = new Deck();
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Object, 6);
        var cameo = new AutoShape { Placeholder = Placeholder.FromTypeToken("cameo", 6) };
        deck.Slide.Shapes.Shapes.Add(cameo);

        PlaceholderBinding binding = PlaceholderMatcher.Match(cameo, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.Index, binding.Rule);
        Assert.AreSame(onLayout, binding.Parent);
    }

    [TestMethod]
    public void Slide_LayoutWithoutPlaceholders_HasNoParentAndNoCandidates()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Slide_ShapesOnTheLayoutThatAreNotPlaceholders_AreNeverCandidates()
    {
        var deck = new Deck();
        deck.Layout.Shapes.Shapes.Add(new AutoShape());
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onSlide, deck.Layout).Rule);
    }

    // ---- Layout on master (FR-DOM-103) ----

    [TestMethod]
    [DataRow(PlaceholderType.Title)]
    [DataRow(PlaceholderType.CenteredTitle)]
    public void Layout_TitleClass_BindsTheMasterTitle(PlaceholderType type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, type, 0);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(title, binding.Parent);
        Assert.AreSame(deck.Master, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Layout_ParentOfTheTitleClass_IsOfTypeTitleExactly()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.CenteredTitle);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Layout_BodyClass_BindsTheMasterBodyWhateverTheTypeAndTheIndex()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape body = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);

        foreach (PlaceholderType type in s_bodyClass)
        {
            var onLayout = new AutoShape { Placeholder = Placeholder.FromTypeToken(type == PlaceholderType.Unknown ? "cameo" : PlaceholderTokens.ToToken(type), 17) };
            deck.Layout.Shapes.Shapes.Add(onLayout);

            PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

            Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule, type.ToString());
            Assert.AreSame(body, binding.Parent, type.ToString());
        }
    }

    [TestMethod]
    [DataRow(PlaceholderType.DateTime)]
    [DataRow(PlaceholderType.Footer)]
    [DataRow(PlaceholderType.SlideNumber)]
    public void Layout_Singletons_BindTheMasterPlaceholderOfTheSameType(PlaceholderType type)
    {
        var deck = new Deck();
        PlaceholderType[] singletons = [PlaceholderType.DateTime, PlaceholderType.Footer, PlaceholderType.SlideNumber];
        var onMaster = new Dictionary<PlaceholderType, AutoShape>();
        uint index = 10;
        foreach (PlaceholderType each in singletons)
        {
            onMaster[each] = AddPlaceholder(deck.Master, each, index++);
        }

        AutoShape onLayout = AddPlaceholder(deck.Layout, type, 99);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(onMaster[type], binding.Parent);
        Assert.HasCount(1, binding.Candidates);
    }

    [TestMethod]
    [DataRow(PlaceholderType.Header)]
    [DataRow(PlaceholderType.SlideImage)]
    public void Layout_HeaderAndSlideImage_HaveNoParentOnAMasterEvenWhenOneHoldsThem(PlaceholderType type)
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, type);
        AutoShape onLayout = AddPlaceholder(deck.Layout, type);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Layout_TakesTheFirstMasterPlaceholderInZOrder()
    {
        var deck = new Deck();
        AutoShape first = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape second = AddPlaceholder(deck.Master, PlaceholderType.Body, 2);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 2);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreSame(first, binding.Parent);
        CollectionAssert.AreEqual(new Shape[] { first, second }, binding.Candidates.ToArray());
    }

    // ---- Notes slide on notes master (FR-DOM-104) ----

    [TestMethod]
    [DataRow(PlaceholderType.Body)]
    [DataRow(PlaceholderType.SlideImage)]
    [DataRow(PlaceholderType.Header)]
    [DataRow(PlaceholderType.DateTime)]
    [DataRow(PlaceholderType.Footer)]
    [DataRow(PlaceholderType.SlideNumber)]
    public void NotesSlide_BindsTheNotesMasterPlaceholderOfTheSameType(PlaceholderType type)
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        PlaceholderType[] types =
        [
            PlaceholderType.SlideImage, PlaceholderType.Body, PlaceholderType.Header, PlaceholderType.DateTime,
            PlaceholderType.Footer, PlaceholderType.SlideNumber,
        ];
        var onMaster = new Dictionary<PlaceholderType, AutoShape>();
        uint index = 0;
        foreach (PlaceholderType each in types)
        {
            onMaster[each] = AddPlaceholder(notesMaster, each, index++);
        }

        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, type, 50);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onNotes, notesMaster, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.Type, binding.Rule);
        Assert.AreSame(onMaster[type], binding.Parent);
        Assert.AreSame(notesMaster, binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    [DataRow(PlaceholderType.Object)]
    [DataRow(PlaceholderType.Title)]
    [DataRow(PlaceholderType.Picture)]
    public void NotesSlide_TypeWithoutAnEqualOnTheNotesMaster_HasNoParent(PlaceholderType type)
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        _ = AddPlaceholder(notesMaster, PlaceholderType.Body, 1);
        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, type, 1);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onNotes, notesMaster, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(binding.Candidates);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void NotesSlide_UnknownType_IsNotBoundByType()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        var onMaster = new AutoShape { Placeholder = Placeholder.FromTypeToken("cameo", 1) };
        notesMaster.Shapes.Shapes.Add(onMaster);
        var notes = new NotesSlide(deck.Presentation);
        var onNotes = new AutoShape { Placeholder = Placeholder.FromTypeToken("cameo", 1) };
        notes.Shapes.Shapes.Add(onNotes);

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Match(onNotes, notesMaster).Rule);
    }

    // ---- Nothing to match ----

    [TestMethod]
    public void NoCounterpartPage_GivesNoParentAndReportsNothing()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, null, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(binding.Candidates);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void ShapeThatIsNotAPlaceholder_HasNoParentAndReportsNothing()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Title);
        var plain = new AutoShape();
        deck.Slide.Shapes.Shapes.Add(plain);

        PlaceholderBinding binding = PlaceholderMatcher.Match(plain, deck.Layout, deck.Presentation.EditDiagnostics);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Match_CounterpartThatNoPlaceholderIsBasedOn_IsRejected()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);

        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, deck.Slide));
        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, new NotesSlide(deck.Presentation)));
        Assert.ThrowsExactly<ArgumentException>(() => PlaceholderMatcher.Match(onSlide, new HandoutMaster(deck.Presentation)));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderMatcher.Match(null!, deck.Layout));
    }

    [TestMethod]
    public void Match_WithoutAReporter_ReportsNothing()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Body, 3);

        PlaceholderBinding binding = PlaceholderMatcher.Match(onSlide, deck.Layout);

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(deck.Sink.Diagnostics);
    }

    [TestMethod]
    public void Binding_Candidates_AreReadOnly()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Body, 1);

        IReadOnlyList<Shape> candidates = PlaceholderMatcher.Match(onSlide, deck.Layout).Candidates;

        Assert.IsTrue(((ICollection<Shape>)candidates).IsReadOnly);
    }

    // ---- Type classes (spec 07 section 6.1) ----

    [TestMethod]
    public void ClassOf_MapsEveryTypeToItsClass()
    {
        foreach (PlaceholderType type in Enum.GetValues<PlaceholderType>())
        {
            PlaceholderTypeClass expected = type switch
            {
                PlaceholderType.Title or PlaceholderType.CenteredTitle => PlaceholderTypeClass.Title,
                PlaceholderType.DateTime => PlaceholderTypeClass.DateTime,
                PlaceholderType.Footer => PlaceholderTypeClass.Footer,
                PlaceholderType.SlideNumber => PlaceholderTypeClass.SlideNumber,
                PlaceholderType.Header => PlaceholderTypeClass.Header,
                PlaceholderType.SlideImage => PlaceholderTypeClass.SlideImage,
                _ => PlaceholderTypeClass.Body,
            };

            Assert.AreEqual(expected, PlaceholderMatcher.ClassOf(type), type.ToString());
        }

        CollectionAssert.AreEquivalent(
            s_bodyClass,
            Enum.GetValues<PlaceholderType>().Where(static type => PlaceholderMatcher.ClassOf(type) == PlaceholderTypeClass.Body).ToArray());
    }

    // ---- The page that is searched ----

    [TestMethod]
    public void FindCounterpart_LayoutIsMatchedAgainstItsMaster_NotesSlideAgainstTheNotesMaster()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);
        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, PlaceholderType.Body, 1);

        Assert.AreSame(deck.Master, PlaceholderMatcher.FindCounterpart(onLayout));
        Assert.AreSame(notesMaster, PlaceholderMatcher.FindCounterpart(onNotes));
    }

    [TestMethod]
    public void FindCounterpart_SlideIsMatchedAgainstTheLayoutItIsBoundTo()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);
        deck.Slide.Layout = deck.Layout;

        Assert.AreSame(deck.Layout, PlaceholderMatcher.FindCounterpart(onSlide));
    }

    [TestMethod]
    public void FindCounterpart_PagesWithoutOne_GiveNull()
    {
        var deck = new Deck();
        AutoShape onSlide = AddPlaceholder(deck.Slide, PlaceholderType.Title);
        AutoShape onMaster = AddPlaceholder(deck.Master, PlaceholderType.Title);
        var layout = new SlideLayout(deck.Presentation);
        AutoShape onLooseLayout = AddPlaceholder(layout, PlaceholderType.Title);
        NotesMaster notesMaster = deck.AddNotesMaster();
        AutoShape onNotesMaster = AddPlaceholder(notesMaster, PlaceholderType.Body, 1);

        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onSlide), "The slide is not bound to a layout.");
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onMaster));
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onLooseLayout), "A layout that is not in a master has nothing to match.");
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(new AutoShape { Placeholder = new Placeholder() }));
        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onNotesMaster));
    }

    [TestMethod]
    public void FindCounterpart_NotesSlideOfAPresentationWithoutANotesMaster_GivesNull()
    {
        var deck = new Deck();
        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, PlaceholderType.Body, 1);

        Assert.IsNull(PlaceholderMatcher.FindCounterpart(onNotes));
        Assert.IsNull(PlaceholderMatcher.Bind(onNotes).Counterpart);
        Assert.IsEmpty(deck.Sink.Diagnostics, "A missing notes master is repaired and reported elsewhere (PS0711).");
    }

    // ---- The cache (FR-DOM-105, FR-ARC-031) ----

    [TestMethod]
    public void Bind_UnmodifiedPresentation_ReturnsTheSameBindingAndReportsOnce()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        AutoShape orphan = AddPlaceholder(deck.Layout, PlaceholderType.Header);

        PlaceholderBinding first = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding second = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding firstOrphan = PlaceholderMatcher.Bind(orphan);
        PlaceholderBinding secondOrphan = PlaceholderMatcher.Bind(orphan);

        Assert.AreSame(first, second);
        Assert.AreSame(firstOrphan, secondOrphan);
        Assert.AreEqual(PlaceholderBindingRule.TypeClass, first.Rule);
        Assert.AreEqual(PlaceholderBindingRule.None, firstOrphan.Rule);
        Assert.AreEqual("PS0710", Assert.ContainsSingle(deck.Sink.Diagnostics).Code.ToString());
    }

    [TestMethod]
    public void Bind_AfterAChangeOfTheMaster_MatchesAgain()
    {
        var deck = new Deck();
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);

        PlaceholderBinding before = PlaceholderMatcher.Bind(onLayout);
        AutoShape body = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        PlaceholderBinding after = PlaceholderMatcher.Bind(onLayout);

        Assert.AreEqual(PlaceholderBindingRule.None, before.Rule);
        Assert.AreEqual(PlaceholderBindingRule.TypeClass, after.Rule);
        Assert.AreSame(body, after.Parent);
        Assert.AreNotSame(before, after);
    }

    [TestMethod]
    public void Bind_AfterTheMarkerOfTheShapeChanges_MatchesAgain()
    {
        var deck = new Deck();
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape date = AddPlaceholder(deck.Master, PlaceholderType.DateTime, 2);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        Assert.AreSame(title, PlaceholderMatcher.Bind(onLayout).Parent);

        onLayout.Placeholder = new Placeholder(PlaceholderType.DateTime, 2);

        Assert.AreSame(date, PlaceholderMatcher.Bind(onLayout).Parent);

        onLayout.Placeholder = null;

        Assert.AreEqual(PlaceholderBindingRule.None, PlaceholderMatcher.Bind(onLayout).Rule);
    }

    [TestMethod]
    public void Bind_AfterTheMasterPlaceholdersAreReordered_FollowsTheNewZOrder()
    {
        var deck = new Deck();
        AutoShape first = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape second = AddPlaceholder(deck.Master, PlaceholderType.Body, 2);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);

        Assert.AreSame(first, PlaceholderMatcher.Bind(onLayout).Parent);

        deck.Master.Shapes.Shapes.Move(1, 0);

        Assert.AreSame(second, PlaceholderMatcher.Bind(onLayout).Parent);
    }

    [TestMethod]
    public void Bind_AgreesWithMatch()
    {
        var deck = new Deck();
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.CenteredTitle, 0);

        PlaceholderBinding cached = PlaceholderMatcher.Bind(onLayout);
        PlaceholderBinding direct = PlaceholderMatcher.Match(onLayout, deck.Master);

        Assert.AreEqual(direct.Rule, cached.Rule);
        Assert.AreSame(direct.Parent, cached.Parent);
        Assert.AreSame(title, cached.Parent);
        CollectionAssert.AreEqual(direct.Candidates.ToArray(), cached.Candidates.ToArray());
    }

    // ---- ExplainPlaceholderBinding (FR-DOM-110) ----

    [TestMethod]
    public void ExplainPlaceholderBinding_OnALayoutShape_NamesTheRuleTheParentAndTheCandidates()
    {
        var deck = new Deck();
        AutoShape back = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape front = AddPlaceholder(deck.Master, PlaceholderType.Body, 2);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Subtitle, 1);

        PlaceholderBinding binding = onLayout.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.TypeClass, binding.Rule);
        Assert.AreSame(back, binding.Parent);
        Assert.AreSame(deck.Master, binding.Counterpart);
        CollectionAssert.AreEqual(new Shape[] { back, front }, binding.Candidates.ToArray());
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_OnANotesShape_UsesTheNotesMaster()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        AutoShape body = AddPlaceholder(notesMaster, PlaceholderType.Body, 1);
        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, PlaceholderType.Body, 1);

        PlaceholderBinding binding = onNotes.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.Type, binding.Rule);
        Assert.AreSame(body, binding.Parent);
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_ReportsNothingAndRecordsNothing()
    {
        var deck = new Deck();
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Header);
        long version = deck.Presentation.Version;

        PlaceholderBinding binding = onLayout.ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsEmpty(deck.Sink.Diagnostics);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void ExplainPlaceholderBinding_OnAShapeThatIsNotAPlaceholder_IsNone()
    {
        PlaceholderBinding binding = new AutoShape().ExplainPlaceholderBinding();

        Assert.AreEqual(PlaceholderBindingRule.None, binding.Rule);
        Assert.IsNull(binding.Parent);
        Assert.IsNull(binding.Counterpart);
        Assert.IsEmpty(binding.Candidates);
    }
}
