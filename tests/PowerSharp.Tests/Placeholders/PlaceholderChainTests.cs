// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.CompilerServices;
using PowerSharp.Shapes;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Placeholders;

/// <summary>
/// Tests of the placeholder chain and its levels in the effective-value resolver: the parent and the ordered chain of layout,
/// notes and slide placeholders, the cache per presentation version and its invalidation, and the <c>Layout</c> and
/// <c>Master</c> source levels of a synthetic property group (T07.02.04, FR-DOM-105, FR-DOM-106).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-DOM-105")]
[Requirement("FR-DOM-106")]
public sealed class PlaceholderChainTests
{
    private static readonly Guid s_seed = new("3d6a0f52-91c4-4b7e-8e15-0c2f7b94a6d1");

    /// <summary>The declarations of the synthetic property group <c>weight</c>: a value per shape, absent means "inherit".</summary>
    private static readonly ConditionalWeakTable<Shape, StrongBox<int>> s_weights = [];

    private static readonly ResolutionChain<Shape, int> s_weight = ResolutionChain.Create(
        "weight",
        [new LevelProvider<Shape, Shape>(SourceLevel.Declared, static shape => shape), ChainLevels.LayoutPlaceholder, ChainLevels.MasterPlaceholder],
        static (Shape shape, out int value) =>
        {
            bool declared = s_weights.TryGetValue(shape, out StrongBox<int>? box);
            value = declared ? box!.Value : 0;
            return declared;
        },
        -1);

    /// <summary>A presentation with one master and one layout.</summary>
    private sealed class Deck
    {
        public Deck()
        {
            Presentation = Presentation.Create(new CreateOptions { IdSeed = s_seed });
            Master = AddMaster();
            Layout = new SlideLayout(Presentation);
            Presentation.PageIds.AssignNewId(Layout);
            Master.Layouts.AttachLast(Layout);
        }

        public Presentation Presentation { get; }

        public SlideMaster Master { get; }

        public SlideLayout Layout { get; }

        public SlideMaster AddMaster()
        {
            var master = new SlideMaster(Presentation);
            Presentation.PageIds.AssignNewId(master);
            Presentation.Masters.AttachLast(master);
            return master;
        }

        public Slide AddSlide()
        {
            var slide = new Slide(Presentation);
            Presentation.PageIds.AssignNewId(slide);
            Presentation.Slides.AttachLast(slide);
            return slide;
        }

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

    private static T Declare<T>(T shape, int weight)
        where T : Shape
    {
        s_weights.AddOrUpdate(shape, new StrongBox<int>(weight));
        return shape;
    }

    // ---- Parent and chain (FR-DOM-105) ----

    [TestMethod]
    public void LayoutPlaceholder_ChainIsItsMasterPlaceholder()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.CenteredTitle);

        Assert.AreSame(title, onLayout.GetPlaceholderParent());
        CollectionAssert.AreEqual(new Shape[] { title }, onLayout.GetPlaceholderChain().ToArray());

        PlaceholderChainLinks links = PlaceholderChain.GetLinks(onLayout);
        Assert.IsNull(links.Layout);
        Assert.AreSame(title, links.Master);
    }

    [TestMethod]
    public void NotesSlidePlaceholder_ChainIsItsNotesMasterPlaceholderAtTheMasterLevel()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        AutoShape body = AddPlaceholder(notesMaster, PlaceholderType.Body, 1);
        var notes = new NotesSlide(deck.Presentation);
        AutoShape onNotes = AddPlaceholder(notes, PlaceholderType.Body, 1);

        Assert.AreSame(body, onNotes.GetPlaceholderParent());
        CollectionAssert.AreEqual(new Shape[] { body }, onNotes.GetPlaceholderChain().ToArray());
        Assert.IsNull(PlaceholderChain.FindLayoutPlaceholder(onNotes));
        Assert.AreSame(body, PlaceholderChain.FindMasterPlaceholder(onNotes));
    }

    [TestMethod]
    public void SlidePlaceholder_ChainRunsThroughTheLayoutToTheMaster()
    {
        // Slides are bound to their layout with the slide factory (T07.09.01); until then the first link is matched here.
        var deck = new Deck();
        AutoShape masterBody = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape layoutBody = AddPlaceholder(deck.Layout, PlaceholderType.Object, 13);
        AutoShape onSlide = AddPlaceholder(deck.AddSlide(), PlaceholderType.Object, 13);

        PlaceholderChainLinks links = PlaceholderChain.Build(onSlide, PlaceholderMatcher.Match(onSlide, deck.Layout).Parent);

        CollectionAssert.AreEqual(new Shape[] { layoutBody, masterBody }, links.Links.ToArray());
        Assert.AreSame(layoutBody, links.Layout);
        Assert.AreSame(masterBody, links.Master);
    }

    [TestMethod]
    public void SlidePlaceholder_ChainStopsAtALayoutPlaceholderWithoutParent()
    {
        var deck = new Deck();
        AutoShape layoutHeader = AddPlaceholder(deck.Layout, PlaceholderType.Header, 2);
        AutoShape onSlide = AddPlaceholder(deck.AddSlide(), PlaceholderType.Header, 2);

        PlaceholderChainLinks links = PlaceholderChain.Build(onSlide, PlaceholderMatcher.Match(onSlide, deck.Layout).Parent);

        CollectionAssert.AreEqual(new Shape[] { layoutHeader }, links.Links.ToArray());
        Assert.AreSame(layoutHeader, links.Layout);
        Assert.IsNull(links.Master);
    }

    [TestMethod]
    public void Build_WithoutAParent_IsEmpty_AndNeverLinksTheShapeItself()
    {
        var deck = new Deck();
        AutoShape onMaster = AddPlaceholder(deck.Master, PlaceholderType.Title);

        Assert.AreSame(PlaceholderChainLinks.Empty, PlaceholderChain.Build(onMaster, null));
        Assert.IsEmpty(PlaceholderChain.Build(onMaster, onMaster).Links);
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.Build(null!, onMaster));
    }

    [TestMethod]
    public void ShapesWithoutParent_HaveAnEmptyChain()
    {
        var deck = new Deck();
        AutoShape onMaster = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape orphan = AddPlaceholder(deck.Layout, PlaceholderType.Header);
        var plain = new AutoShape();
        deck.Layout.Shapes.Shapes.Add(plain);
        var detached = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Title) };

        foreach (Shape shape in new Shape[] { onMaster, orphan, plain, detached })
        {
            Assert.IsNull(shape.GetPlaceholderParent());
            Assert.IsEmpty(shape.GetPlaceholderChain());
            Assert.IsNull(PlaceholderChain.FindLayoutPlaceholder(shape));
            Assert.IsNull(PlaceholderChain.FindMasterPlaceholder(shape));
        }
    }

    [TestMethod]
    public void Chain_IsReadOnly()
    {
        var deck = new Deck();
        _ = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        Assert.IsTrue(((ICollection<Shape>)onLayout.GetPlaceholderChain()).IsReadOnly);
    }

    [TestMethod]
    public void NullShape_IsRejected()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.GetParent(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.GetChain(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.FindLayoutPlaceholder(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => PlaceholderChain.FindMasterPlaceholder(null!));
    }

    // ---- The cache (FR-DOM-105, FR-ARC-031) ----

    [TestMethod]
    public void Chain_UnmodifiedPresentation_IsReusedAndRecordsNothing()
    {
        var deck = new Deck();
        AutoShape body = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);
        long version = deck.Presentation.Version;

        IReadOnlyList<Shape> first = onLayout.GetPlaceholderChain();
        IReadOnlyList<Shape> second = onLayout.GetPlaceholderChain();

        Assert.AreSame(first, second);
        Assert.AreSame(PlaceholderChain.GetLinks(onLayout), PlaceholderChain.GetLinks(onLayout));
        Assert.AreSame(body, onLayout.GetPlaceholderParent());
        Assert.AreSame(PlaceholderMatcher.Bind(onLayout).Parent, onLayout.GetPlaceholderParent());
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(2, EffectiveCache.CountCurrent(onLayout), "The binding and the chain are the cached groups of the shape.");
    }

    [TestMethod]
    public void Chain_DetachedShape_IsComputedEveryTimeAndNotCached()
    {
        var shape = new AutoShape { Placeholder = new Placeholder(PlaceholderType.Body, 1) };

        _ = shape.GetPlaceholderChain();

        Assert.IsFalse(EffectiveCache.IsTracked(shape));
    }

    [TestMethod]
    public void Chain_AfterTheLayoutMovesToAnotherMaster_FollowsTheNewMaster()
    {
        var deck = new Deck();
        AutoShape oldTitle = AddPlaceholder(deck.Master, PlaceholderType.Title);
        SlideMaster other = deck.AddMaster();
        AutoShape newTitle = AddPlaceholder(other, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        IReadOnlyList<Shape> before = onLayout.GetPlaceholderChain();
        Assert.IsTrue(deck.Master.Layouts.DetachItem(deck.Layout));
        other.Layouts.AttachLast(deck.Layout);
        IReadOnlyList<Shape> after = onLayout.GetPlaceholderChain();

        CollectionAssert.AreEqual(new Shape[] { oldTitle }, before.ToArray());
        CollectionAssert.AreEqual(new Shape[] { newTitle }, after.ToArray());
        Assert.AreNotSame(before, after);
        Assert.AreSame(newTitle, onLayout.GetPlaceholderParent());
        Assert.AreSame(newTitle, PlaceholderChain.FindMasterPlaceholder(onLayout));
    }

    [TestMethod]
    public void Chain_AfterTheLayoutPlaceholderChangesItsMarker_IsWalkedAgain()
    {
        var deck = new Deck();
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape footer = AddPlaceholder(deck.Master, PlaceholderType.Footer, 3);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        Assert.AreSame(title, PlaceholderChain.FindMasterPlaceholder(onLayout));

        onLayout.Placeholder = new Placeholder(PlaceholderType.Footer, 3);
        Assert.AreSame(footer, PlaceholderChain.FindMasterPlaceholder(onLayout));

        onLayout.Placeholder = null;
        Assert.IsEmpty(onLayout.GetPlaceholderChain());
    }

    [TestMethod]
    public void Chain_AfterTheMasterGainsOrLosesTheCounterpart_IsWalkedAgain()
    {
        var deck = new Deck();
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Body, 1);

        Assert.IsEmpty(onLayout.GetPlaceholderChain());

        AutoShape body = AddPlaceholder(deck.Master, PlaceholderType.Body, 1);
        Assert.AreSame(body, Assert.ContainsSingle(onLayout.GetPlaceholderChain()));

        Assert.IsTrue(deck.Master.Shapes.Shapes.Remove(body));
        Assert.IsEmpty(onLayout.GetPlaceholderChain());
    }

    // ---- Levels of the resolver (FR-DOM-106) ----

    [TestMethod]
    public void PlaceholderLevels_ReportLayoutThenMaster()
    {
        ReadOnlySpan<LevelProvider<Shape, Shape>> levels = ChainLevels.Placeholders;

        Assert.AreEqual(2, levels.Length);
        Assert.AreEqual(SourceLevel.Layout, levels[0].Level);
        Assert.AreEqual(SourceLevel.Master, levels[1].Level);
        Assert.AreEqual(SourceLevel.Layout, ChainLevels.LayoutPlaceholder.Level);
        Assert.AreEqual(SourceLevel.Master, ChainLevels.MasterPlaceholder.Level);
    }

    [TestMethod]
    public void SyntheticGroup_InheritedFromTheMasterPlaceholder_ReportsTheMasterLevel()
    {
        var deck = new Deck();
        AutoShape title = Declare(AddPlaceholder(deck.Master, PlaceholderType.Title), 44);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        EffectiveValue<int> value = s_weight.ResolveCached(onLayout);
        EffectiveExplanation explanation = s_weight.Explain(onLayout);

        Assert.AreEqual(44, value.Value);
        Assert.AreEqual(SourceLevel.Master, value.Source);
        Assert.AreSame(title, value.SourceNode);
        Assert.AreEqual(
            "weight = 44 (Master, " + title.DiagnosticName + ")\n"
            + "  1. Declared: " + onLayout.DiagnosticName + " inherits\n"
            + "  2. Layout: absent\n"
            + "  3. Master: " + title.DiagnosticName + " declares 44 (effective)\n"
            + "  4. BuiltInDefault: -1",
            explanation.ToString());
    }

    [TestMethod]
    public void SyntheticGroup_NotesPlaceholder_InheritsFromTheNotesMasterAtTheMasterLevel()
    {
        var deck = new Deck();
        NotesMaster notesMaster = deck.AddNotesMaster();
        AutoShape body = Declare(AddPlaceholder(notesMaster, PlaceholderType.Body, 1), 12);
        AutoShape onNotes = AddPlaceholder(new NotesSlide(deck.Presentation), PlaceholderType.Body, 1);

        EffectiveValue<int> value = s_weight.Resolve(onNotes);

        Assert.AreEqual(new EffectiveValue<int>(12, SourceLevel.Master, body), value);
    }

    [TestMethod]
    public void SyntheticGroup_DeclaredValue_HidesTheMasterLevel()
    {
        var deck = new Deck();
        AutoShape title = Declare(AddPlaceholder(deck.Master, PlaceholderType.Title), 44);
        AutoShape onLayout = Declare(AddPlaceholder(deck.Layout, PlaceholderType.Title), 30);

        EffectiveExplanation explanation = s_weight.Explain(onLayout);

        Assert.AreEqual(SourceLevel.Declared, explanation.Source);
        Assert.AreEqual(30, explanation.Value);
        Assert.AreEqual(EffectiveStepState.Declared, explanation.Steps[2].State, "The hidden master value is still explained.");
        Assert.AreSame(title, explanation.Steps[2].Node);
    }

    [TestMethod]
    public void SyntheticGroup_WithoutAnyLink_FallsBackToTheBuiltInDefault()
    {
        var deck = new Deck();
        AutoShape onMaster = AddPlaceholder(deck.Master, PlaceholderType.Title);

        EffectiveExplanation explanation = s_weight.Explain(onMaster);

        Assert.AreEqual(SourceLevel.BuiltInDefault, explanation.Source);
        Assert.AreEqual(-1, explanation.Value);
        Assert.AreEqual(EffectiveStepState.Absent, explanation.Steps[1].State);
        Assert.AreEqual(EffectiveStepState.Absent, explanation.Steps[2].State);
    }

    [TestMethod]
    public void SyntheticGroup_CachedValue_FollowsAChangeOfTheChain()
    {
        var deck = new Deck();
        AutoShape title = Declare(AddPlaceholder(deck.Master, PlaceholderType.Title), 44);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);

        Assert.AreEqual(SourceLevel.Master, s_weight.ResolveCached(onLayout).Source);

        Assert.IsTrue(deck.Master.Shapes.Shapes.Remove(title));

        Assert.AreEqual(new EffectiveValue<int>(-1, SourceLevel.BuiltInDefault, null), s_weight.ResolveCached(onLayout));
    }

    [TestMethod]
    public void GenericLevels_LocateTheNodeOfTheLinkForAnyContext()
    {
        var deck = new Deck();
        AutoShape title = AddPlaceholder(deck.Master, PlaceholderType.Title);
        AutoShape onLayout = AddPlaceholder(deck.Layout, PlaceholderType.Title);
        var group = new GroupShape();
        deck.Layout.Shapes.Shapes.Add(group);

        // The context is any node that leads to a shape; here a group stands for the shape whose placeholder is resolved.
        LevelProvider<GroupShape, Shape> master = ChainLevels.Master<GroupShape, Shape>(_ => onLayout, static placeholder => placeholder);
        LevelProvider<GroupShape, Shape> layout = ChainLevels.Layout<GroupShape, Shape>(_ => onLayout, static placeholder => placeholder);
        LevelProvider<GroupShape, Shape> withoutNode = ChainLevels.Master<GroupShape, Shape>(_ => onLayout, static _ => null);
        LevelProvider<GroupShape, Shape> withoutShape = ChainLevels.Master<GroupShape, Shape>(static _ => null, static placeholder => placeholder);

        Assert.AreEqual(SourceLevel.Master, master.Level);
        Assert.AreEqual(SourceLevel.Layout, layout.Level);
        Assert.AreSame(title, master.Locate(group));
        Assert.IsNull(layout.Locate(group));
        Assert.IsNull(withoutNode.Locate(group));
        Assert.IsNull(withoutShape.Locate(group));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChainLevels.Layout<GroupShape, Shape>(null!, static placeholder => placeholder));
        Assert.ThrowsExactly<ArgumentNullException>(() => ChainLevels.Master<GroupShape, Shape>(static _ => null, null!));
    }
}
