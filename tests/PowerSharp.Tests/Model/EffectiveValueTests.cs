using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of effective values and resolution chains (T01.06.01, FR-ARC-030, FR-ARC-031, spec 01 section 6.3): a synthetic
/// chain of declared, layout, master and theme levels over <see cref="StyledTestNode"/>, with missing levels, "inherit"
/// against "set to the default". Caching is tested in <see cref="EffectiveCacheTests"/>, explanations in
/// <see cref="EffectiveExplanationTests"/>.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-030")]
public sealed class EffectiveValueTests
{
    private const int DefaultSize = 18;
    private const string DefaultFont = "Calibri";

    // The levels of the synthetic family, declared once the way an area chapter declares its levels.
    private static readonly LevelProvider<StyledTestNode, StyledTestNode>[] s_levels =
    [
        new(SourceLevel.Declared, static node => node),
        new(SourceLevel.Layout, static node => node.Layout),
        new(SourceLevel.Master, static node => node.Master),
        new(SourceLevel.Theme, static node => node.Theme),
    ];

    // A run inherits from its paragraph at the same level (Declared), then from the paragraph's master.
    private static readonly LevelProvider<StyledTestNode, StyledTestNode>[] s_runLevels =
    [
        new(SourceLevel.Declared, static run => run),
        new(SourceLevel.Declared, static run => run.Parent as StyledTestNode),
        new(SourceLevel.Master, static run => (run.Parent as StyledTestNode)?.Master),
    ];

    private static readonly ResolutionChain<StyledTestNode, int> s_size = ResolutionChain.Create(
        "size", s_levels, ResolutionChain.Nullable(static (StyledTestNode node) => node.Size), DefaultSize);

    private static readonly ResolutionChain<StyledTestNode, string> s_font = ResolutionChain.Create(
        "font", s_levels, ResolutionChain.Reference(static (StyledTestNode node) => node.Font), DefaultFont);

    private static readonly ResolutionChain<StyledTestNode, string?> s_effect = ResolutionChain.Create<StyledTestNode, StyledTestNode, string?>(
        "effect", s_levels, static (StyledTestNode node, out string? value) => node.TryGetEffect(out value), null);

    private static readonly ResolutionChain<StyledTestNode, int> s_runSize = ResolutionChain.Create(
        "size", s_runLevels, ResolutionChain.Nullable(static (StyledTestNode node) => node.Size), DefaultSize);

    // ---- Fixtures ----

    private sealed record Deck(
        Presentation Presentation,
        StyledTestNodeCollection Nodes,
        StyledTestNode Theme,
        StyledTestNode Master,
        StyledTestNode Layout,
        StyledTestNode Shape);

    /// <summary>A presentation holding a theme, a master placeholder, a layout placeholder and a slide shape linked to them.</summary>
    private static Deck NewDeck()
    {
        var presentation = new Presentation();
        var nodes = new StyledTestNodeCollection(presentation);
        StyledTestNode theme = nodes.Add(new StyledTestNode("theme"));
        StyledTestNode master = nodes.Add(new StyledTestNode("master"));
        StyledTestNode layout = nodes.Add(new StyledTestNode("layout"));
        StyledTestNode shape = nodes.Add(new StyledTestNode("shape"));
        shape.Layout = layout;
        shape.Master = master;
        shape.Theme = theme;
        return new Deck(presentation, nodes, theme, master, layout, shape);
    }

    private static StyledTestNode LevelNode(Deck deck, SourceLevel level)
    {
        return level switch
        {
            SourceLevel.Declared => deck.Shape,
            SourceLevel.Layout => deck.Layout,
            SourceLevel.Master => deck.Master,
            SourceLevel.Theme => deck.Theme,
            _ => throw new ArgumentOutOfRangeException(nameof(level)),
        };
    }

    // ---- First declared level wins and reports itself ----

    [TestMethod]
    public void Resolve_DeclaredOnElement_ReportsDeclaredAndTheElement()
    {
        Deck deck = NewDeck();
        deck.Shape.Size = 24;
        deck.Layout.Size = 32;

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(24, size.Value);
        Assert.AreEqual(SourceLevel.Declared, size.Source);
        Assert.AreSame(deck.Shape, size.SourceNode);
    }

    [TestMethod]
    [DataRow(SourceLevel.Layout)]
    [DataRow(SourceLevel.Master)]
    [DataRow(SourceLevel.Theme)]
    public void Resolve_OnlyOneLevelDeclares_ReportsThatLevelAndNode(SourceLevel level)
    {
        Deck deck = NewDeck();
        StyledTestNode declaring = LevelNode(deck, level);
        declaring.Size = 40;

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(40, size.Value);
        Assert.AreEqual(level, size.Source);
        Assert.AreSame(declaring, size.SourceNode);
    }

    [TestMethod]
    public void Resolve_SeveralLevelsDeclare_StrongestWins()
    {
        Deck deck = NewDeck();
        deck.Theme.Size = 10;
        deck.Master.Size = 20;
        deck.Layout.Size = 30;

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(30, size.Value);
        Assert.AreEqual(SourceLevel.Layout, size.Source);
    }

    [TestMethod]
    public void Resolve_NoLevelDeclares_ReturnsBuiltInDefaultWithoutNode()
    {
        Deck deck = NewDeck();

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(DefaultSize, size.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, size.Source);
        Assert.IsNull(size.SourceNode);
    }

    // ---- Missing levels ----

    [TestMethod]
    public void Resolve_LayoutLevelMissing_SkipsToMaster()
    {
        Deck deck = NewDeck();
        deck.Shape.Layout = null;
        deck.Master.Size = 28;

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(28, size.Value);
        Assert.AreEqual(SourceLevel.Master, size.Source);
        Assert.AreSame(deck.Master, size.SourceNode);
    }

    [TestMethod]
    public void Resolve_EveryUpperLevelMissing_UsesDeclaredThenDefault()
    {
        var lone = new StyledTestNode("lone");

        EffectiveValue<int> before = s_size.Resolve(lone);
        lone.Size = 12;
        EffectiveValue<int> after = s_size.Resolve(lone);

        Assert.AreEqual(new EffectiveValue<int>(DefaultSize, SourceLevel.BuiltInDefault, null), before);
        Assert.AreEqual(new EffectiveValue<int>(12, SourceLevel.Declared, lone), after);
    }

    // ---- "Inherit" against "set to the default" ----

    [TestMethod]
    public void Resolve_ValueSetToTheDefault_StopsAtTheDeclaringLevel()
    {
        Deck deck = NewDeck();
        deck.Master.Size = 40;
        deck.Shape.Size = DefaultSize;

        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(DefaultSize, size.Value);
        Assert.AreEqual(SourceLevel.Declared, size.Source);
        Assert.AreSame(deck.Shape, size.SourceNode);
    }

    [TestMethod]
    public void Resolve_ValueClearedToInherit_FallsThroughToTheNextLevel()
    {
        Deck deck = NewDeck();
        deck.Master.Size = 40;
        deck.Shape.Size = DefaultSize;

        deck.Shape.Size = null;
        EffectiveValue<int> size = s_size.Resolve(deck.Shape);

        Assert.AreEqual(40, size.Value);
        Assert.AreEqual(SourceLevel.Master, size.Source);
    }

    [TestMethod]
    public void Resolve_ReferenceProperty_NullInherits()
    {
        Deck deck = NewDeck();
        deck.Theme.Font = "Aptos";

        EffectiveValue<string> inherited = s_font.Resolve(deck.Shape);
        deck.Layout.Font = "Georgia";
        EffectiveValue<string> fromLayout = s_font.Resolve(deck.Shape);

        Assert.AreEqual(new EffectiveValue<string>("Aptos", SourceLevel.Theme, deck.Theme), inherited);
        Assert.AreEqual(new EffectiveValue<string>("Georgia", SourceLevel.Layout, deck.Layout), fromLayout);
    }

    [TestMethod]
    public void Resolve_OptionalPropertyDeclaredAsNone_StopsInheritance()
    {
        Deck deck = NewDeck();
        deck.Master.SetEffect("glow");
        deck.Layout.SetEffect(null);

        EffectiveValue<string?> none = s_effect.Resolve(deck.Shape);
        deck.Layout.ClearEffect();
        EffectiveValue<string?> inherited = s_effect.Resolve(deck.Shape);

        Assert.IsNull(none.Value);
        Assert.AreEqual(SourceLevel.Layout, none.Source);
        Assert.AreSame(deck.Layout, none.SourceNode);
        Assert.AreEqual(new EffectiveValue<string?>("glow", SourceLevel.Master, deck.Master), inherited);
    }

    // ---- A level visited twice; context-dependent defaults ----

    [TestMethod]
    public void Resolve_SameLevelFromTwoNodes_ReportsTheContributingNode()
    {
        Deck deck = NewDeck();
        StyledTestNode paragraph = deck.Shape;
        StyledTestNode run = paragraph.AdoptChild(new StyledTestNode("run"));
        deck.Master.Size = 40;
        paragraph.Size = 30;

        EffectiveValue<int> fromParagraph = s_runSize.Resolve(run);
        run.Size = 20;
        EffectiveValue<int> fromRun = s_runSize.Resolve(run);

        Assert.AreEqual(new EffectiveValue<int>(30, SourceLevel.Declared, paragraph), fromParagraph);
        Assert.AreEqual(new EffectiveValue<int>(20, SourceLevel.Declared, run), fromRun);
    }

    [TestMethod]
    public void Resolve_DefaultDependsOnElement_UsesTheElement()
    {
        var chain = new ResolutionChain<StyledTestNode, int>(
            "size",
            static node => node.Name.StartsWith("title", StringComparison.Ordinal) ? 44 : DefaultSize,
            ResolutionStep<StyledTestNode, int>.FromLevel(s_levels[0], ResolutionChain.Nullable(static (StyledTestNode node) => node.Size)));

        Assert.AreEqual(44, chain.Resolve(new StyledTestNode("title 1")).Value);
        Assert.AreEqual(DefaultSize, chain.Resolve(new StyledTestNode("body 1")).Value);
    }

    // ---- Purity and explainability ----

    [TestMethod]
    public void Resolve_UnmodifiedModel_IsPureAndDoesNotChangeTheVersion()
    {
        Deck deck = NewDeck();
        deck.Master.Size = 26;
        long version = deck.Presentation.Version;

        EffectiveValue<int> first = s_size.Resolve(deck.Shape);
        EffectiveValue<int> second = s_size.Resolve(deck.Shape);

        Assert.AreEqual(first, second);
        Assert.AreEqual(version, deck.Presentation.Version);
    }

    [TestMethod]
    public void Steps_ListLevelsInOrder_AndTellAbsentFromInheritFromDeclared()
    {
        Deck deck = NewDeck();
        deck.Shape.Layout = null;
        deck.Theme.Size = 14;
        ReadOnlySpan<ResolutionStep<StyledTestNode, int>> steps = s_size.Steps;

        LevelResult<int> declared = steps[0].Lookup(deck.Shape);
        LevelResult<int> layout = steps[1].Lookup(deck.Shape);
        LevelResult<int> theme = steps[3].Lookup(deck.Shape);

        Assert.AreEqual("size", s_size.Property);
        CollectionAssert.AreEqual(
            new[] { SourceLevel.Declared, SourceLevel.Layout, SourceLevel.Master, SourceLevel.Theme },
            steps.ToArray().Select(static step => step.Level).ToArray());
        Assert.IsTrue(declared.Exists);
        Assert.IsFalse(declared.IsDeclared);
        Assert.AreSame(deck.Shape, declared.Node);
        Assert.IsFalse(layout.Exists);
        Assert.IsNull(layout.Node);
        Assert.IsTrue(theme.IsDeclared);
        Assert.AreEqual(14, theme.Value);
        Assert.AreSame(deck.Theme, theme.Node);
    }

    // ---- Allocation ----

    [TestMethod]
    public void Resolve_ValueTypeProperty_AllocatesNothing()
    {
        Deck deck = NewDeck();
        deck.Theme.Size = 11;
        s_size.Resolve(deck.Shape);
        s_size.ResolveCached(deck.Shape);
        int sum = 0;

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 100; i++)
        {
            sum += s_size.Resolve(deck.Shape).Value;
            sum += s_size.ResolveCached(deck.Shape).Value;
        }

        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.AreEqual(0L, allocated);
        Assert.AreEqual(2200, sum);
    }

    // ---- EffectiveValue ----

    [TestMethod]
    public void EffectiveValue_Equality_ComparesValueLevelAndNodeIdentity()
    {
        var a = new StyledTestNode("a");
        var b = new StyledTestNode("b");
        var value = new EffectiveValue<int>(5, SourceLevel.Master, a);

        Assert.IsTrue(value == new EffectiveValue<int>(5, SourceLevel.Master, a));
        Assert.AreEqual(value.GetHashCode(), new EffectiveValue<int>(5, SourceLevel.Master, a).GetHashCode());
        Assert.IsTrue(value != new EffectiveValue<int>(6, SourceLevel.Master, a));
        Assert.IsTrue(value != new EffectiveValue<int>(5, SourceLevel.Layout, a));
        Assert.IsTrue(value != new EffectiveValue<int>(5, SourceLevel.Master, b));
        Assert.IsFalse(value.Equals((object)5));
    }

    [TestMethod]
    public void EffectiveValue_ToString_ShowsInvariantValueAndLevel()
    {
        Assert.AreEqual("1.5 (Master)", new EffectiveValue<double>(1.5, SourceLevel.Master, null).ToString());
        Assert.AreEqual("Aptos (Theme)", new EffectiveValue<string>("Aptos", SourceLevel.Theme, null).ToString());
        Assert.AreEqual("null (Layout)", new EffectiveValue<string?>(null, SourceLevel.Layout, null).ToString());
        Assert.AreEqual("18 (BuiltInDefault)", new EffectiveValue<int>(18, SourceLevel.BuiltInDefault, null).ToString());
    }

    // ---- Argument validation ----

    [TestMethod]
    public void Resolve_NullContext_Throws()
    {
        Assert.ThrowsExactly<ArgumentNullException>(() => s_size.Resolve(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_size.ResolveCached(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => s_size.Explain(null!));
    }

    [TestMethod]
    public void Chain_EmptyPropertyOrUninitializedStep_Throws()
    {
        Assert.ThrowsExactly<ArgumentException>(() => new ResolutionChain<StyledTestNode, int>(string.Empty, 0));
        Assert.ThrowsExactly<ArgumentException>(() => new ResolutionChain<StyledTestNode, int>("size", 0, default(ResolutionStep<StyledTestNode, int>)));
        Assert.ThrowsExactly<ArgumentException>(() => ResolutionChain.Create(
            "size",
            new LevelProvider<StyledTestNode, StyledTestNode>[1],
            ResolutionChain.Nullable(static (StyledTestNode node) => node.Size),
            0));
    }
}
