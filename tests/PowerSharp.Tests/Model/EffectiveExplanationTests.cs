using System.Globalization;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Model;

/// <summary>
/// Tests of effective-value explanations (T01.06.03, FR-ARC-030, spec 01 section 6.3): every level of the synthetic chain in
/// order with what it holds (absent, inherit, declared) and its value, the built-in default last, exactly one effective
/// step that agrees with resolution, and deterministic, culture-invariant text.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ARC-030")]
public sealed class EffectiveExplanationTests
{
    private static readonly SourceLevel[] s_chainLevels =
        [SourceLevel.Declared, SourceLevel.Layout, SourceLevel.Master, SourceLevel.Theme, SourceLevel.BuiltInDefault];

    // A run inherits from its paragraph at the same level (Declared), then from the paragraph's master.
    private static readonly ResolutionChain<StyledTestNode, int> s_runSize = ResolutionChain.Create<StyledTestNode, StyledTestNode, int>(
        "size",
        [
            new(SourceLevel.Declared, static run => run),
            new(SourceLevel.Declared, static run => run.Parent as StyledTestNode),
            new(SourceLevel.Master, static run => (run.Parent as StyledTestNode)?.Master),
        ],
        ResolutionChain.Nullable(static (StyledTestNode node) => node.Size),
        StyledTestChains.DefaultSize);

    // A non-integer property, to check culture-invariant text: the declared size in points, halved.
    private static readonly ResolutionChain<StyledTestNode, double> s_scale = ResolutionChain.Create<StyledTestNode, StyledTestNode, double>(
        "scale",
        StyledTestChains.Levels,
        static (StyledTestNode node, out double value) =>
        {
            value = node.Size.GetValueOrDefault() / 2.0;
            return node.Size.HasValue;
        },
        0.25);

    [TestMethod]
    public void Explain_SyntheticChain_ListsEveryLevelInOrderWithWhatItHolds()
    {
        var deck = new StyledTestDeck();
        deck.Shape.Layout = null;
        deck.Master.Size = 20;
        deck.Theme.Size = 10;

        EffectiveExplanation explanation = StyledTestChains.Size.Explain(deck.Shape);

        Assert.AreEqual("size", explanation.Property);
        CollectionAssert.AreEqual(s_chainLevels, explanation.Steps.Select(static step => step.Level).ToArray());
        CollectionAssert.AreEqual(
            new[]
            {
                new EffectiveExplanationStep(SourceLevel.Declared, deck.Shape, EffectiveStepState.Inherit, null, isEffective: false),
                new EffectiveExplanationStep(SourceLevel.Layout, null, EffectiveStepState.Absent, null, isEffective: false),
                new EffectiveExplanationStep(SourceLevel.Master, deck.Master, EffectiveStepState.Declared, 20, isEffective: true),
                new EffectiveExplanationStep(SourceLevel.Theme, deck.Theme, EffectiveStepState.Declared, 10, isEffective: false),
                new EffectiveExplanationStep(SourceLevel.BuiltInDefault, null, EffectiveStepState.Declared, StyledTestChains.DefaultSize, isEffective: false),
            },
            explanation.Steps.ToArray());
        Assert.AreEqual(2, explanation.EffectiveStepIndex);
        Assert.AreEqual(20, explanation.Value);
        Assert.AreEqual(SourceLevel.Master, explanation.Source);
        Assert.AreSame(deck.Master, explanation.SourceNode);
    }

    [TestMethod]
    public void Explain_NoLevelDeclares_TheBuiltInDefaultIsEffective()
    {
        var deck = new StyledTestDeck();

        EffectiveExplanation explanation = StyledTestChains.Font.Explain(deck.Shape);

        Assert.AreEqual(4, explanation.EffectiveStepIndex);
        Assert.AreEqual(StyledTestChains.DefaultFont, explanation.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, explanation.Source);
        Assert.IsNull(explanation.SourceNode);
        Assert.IsTrue(explanation.Steps.Take(4).All(static step => step.State == EffectiveStepState.Inherit && step.Value is null && !step.IsEffective));
    }

    [TestMethod]
    public void Explain_EveryCombinationOfDeclaringLevels_AgreesWithResolveAndHasOneEffectiveStep()
    {
        SourceLevel[] levels = [SourceLevel.Declared, SourceLevel.Layout, SourceLevel.Master, SourceLevel.Theme];
        for (int mask = 0; mask < 16; mask++)
        {
            var deck = new StyledTestDeck();
            for (int bit = 0; bit < levels.Length; bit++)
            {
                if ((mask & (1 << bit)) != 0)
                {
                    deck.LevelNode(levels[bit]).Size = 10 + bit;
                }
            }

            EffectiveExplanation explanation = StyledTestChains.Size.Explain(deck.Shape);
            EffectiveValue<int> resolved = StyledTestChains.Size.ResolveCached(deck.Shape);

            string because = "mask " + mask.ToString(CultureInfo.InvariantCulture);
            Assert.AreEqual(resolved.Value, explanation.Value, because);
            Assert.AreEqual(resolved.Source, explanation.Source, because);
            Assert.AreSame(resolved.SourceNode, explanation.SourceNode, because);
            Assert.AreEqual(1, explanation.Steps.Count(static step => step.IsEffective), because);
            Assert.IsTrue(explanation.Steps[explanation.EffectiveStepIndex].IsEffective, because);
            for (int bit = 0; bit < levels.Length; bit++)
            {
                bool declares = (mask & (1 << bit)) != 0;
                EffectiveExplanationStep step = explanation.Steps[bit];
                Assert.AreEqual(declares ? EffectiveStepState.Declared : EffectiveStepState.Inherit, step.State, because);
                Assert.AreEqual(declares ? (object)(10 + bit) : null, step.Value, because);
            }
        }
    }

    [TestMethod]
    public void Explain_OptionalPropertyDeclaredAsNone_ReportsADeclaredNull()
    {
        var deck = new StyledTestDeck();
        deck.Master.SetEffect("glow");
        deck.Layout.SetEffect(null);

        EffectiveExplanation explanation = StyledTestChains.Effect.Explain(deck.Shape);

        Assert.AreEqual(1, explanation.EffectiveStepIndex);
        Assert.AreEqual(EffectiveStepState.Declared, explanation.Steps[1].State);
        Assert.IsNull(explanation.Value);
        Assert.AreSame(deck.Layout, explanation.SourceNode);
        Assert.AreEqual("glow", explanation.Steps[2].Value);
        Assert.IsFalse(explanation.Steps[2].IsEffective);
        Assert.AreEqual(
            "effect = null (Layout, StyledTestNode 'layout')\n"
            + "  1. Declared: StyledTestNode 'shape' inherits\n"
            + "  2. Layout: StyledTestNode 'layout' declares null (effective)\n"
            + "  3. Master: StyledTestNode 'master' declares glow\n"
            + "  4. Theme: StyledTestNode 'theme' inherits\n"
            + "  5. BuiltInDefault: null",
            explanation.ToString());
    }

    [TestMethod]
    public void Explain_SameLevelFromTwoNodes_ReportsEachContributingNode()
    {
        var deck = new StyledTestDeck();
        StyledTestNode paragraph = deck.Shape;
        StyledTestNode run = paragraph.AdoptChild(new StyledTestNode("run"));
        deck.Master.Size = 40;
        paragraph.Size = 30;

        EffectiveExplanation explanation = s_runSize.Explain(run);

        Assert.AreSame(run, explanation.Steps[0].Node);
        Assert.AreEqual(EffectiveStepState.Inherit, explanation.Steps[0].State);
        Assert.AreSame(paragraph, explanation.Steps[1].Node);
        Assert.IsTrue(explanation.Steps[1].IsEffective);
        Assert.AreEqual(SourceLevel.Declared, explanation.Source);
        Assert.AreSame(paragraph, explanation.SourceNode);
        Assert.AreEqual(40, explanation.Steps[2].Value);
    }

    [TestMethod]
    public void Explain_DefaultDependsOnElement_ReportsTheElementsDefault()
    {
        var chain = new ResolutionChain<StyledTestNode, int>(
            "size",
            static node => node.Name.StartsWith("title", StringComparison.Ordinal) ? 44 : StyledTestChains.DefaultSize,
            ResolutionStep<StyledTestNode, int>.FromLevel(StyledTestChains.Levels[0], ResolutionChain.Nullable(static (StyledTestNode node) => node.Size)));

        EffectiveExplanation title = chain.Explain(new StyledTestNode("title 1"));

        Assert.AreEqual(2, title.Steps.Count);
        Assert.AreEqual(44, title.Value);
        Assert.AreEqual(SourceLevel.BuiltInDefault, title.Source);
    }

    [TestMethod]
    public void Explain_DetachedElement_ExplainsWithoutAPresentation()
    {
        var lone = new StyledTestNode("lone") { Size = 12 };

        EffectiveExplanation explanation = StyledTestChains.Size.Explain(lone);

        Assert.AreEqual(12, explanation.Value);
        Assert.AreEqual(EffectiveStepState.Absent, explanation.Steps[1].State);
        Assert.AreEqual(EffectiveStepState.Absent, explanation.Steps[2].State);
        Assert.AreEqual(EffectiveStepState.Absent, explanation.Steps[3].State);
    }

    [TestMethod]
    public void Explain_IsPureAndDeterministic()
    {
        var deck = new StyledTestDeck();
        deck.Layout.Size = 30;
        deck.Theme.Size = 12;
        long version = deck.Presentation.Version;

        string first = StyledTestChains.Size.Explain(deck.Shape).ToString();
        string second = StyledTestChains.Size.Explain(deck.Shape).ToString();

        Assert.AreEqual(first, second);
        Assert.AreEqual(version, deck.Presentation.Version);
        Assert.AreEqual(0, EffectiveCache.CountCurrent(deck.Shape), "Explaining does not populate the cache.");
    }

    [TestMethod]
    public void ToString_UnderAnyCulture_IsInvariantAndListsEveryStep()
    {
        var deck = new StyledTestDeck();
        deck.Shape.Size = 3;
        deck.Master.Size = 41;
        deck.Shape.Layout = null;
        var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        comma.NumberFormat.NumberDecimalSeparator = ",";
        CultureInfo culture = CultureInfo.CurrentCulture;
        string text;
        string step;
        try
        {
            CultureInfo.CurrentCulture = comma;
            EffectiveExplanation explanation = s_scale.Explain(deck.Shape);
            text = explanation.ToString();
            step = explanation.Steps[2].ToString();
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }

        Assert.AreEqual(
            "scale = 1.5 (Declared, StyledTestNode 'shape')\n"
            + "  1. Declared: StyledTestNode 'shape' declares 1.5 (effective)\n"
            + "  2. Layout: absent\n"
            + "  3. Master: StyledTestNode 'master' declares 20.5\n"
            + "  4. Theme: StyledTestNode 'theme' inherits\n"
            + "  5. BuiltInDefault: 0.25",
            text);
        Assert.AreEqual("Master: StyledTestNode 'master' declares 20.5", step);
    }

    [TestMethod]
    public void Steps_AreReadOnly()
    {
        EffectiveExplanation explanation = StyledTestChains.Size.Explain(new StyledTestNode("lone"));

        Assert.IsNotInstanceOfType<EffectiveExplanationStep[]>(explanation.Steps);
        Assert.ThrowsExactly<NotSupportedException>(() => ((IList<EffectiveExplanationStep>)explanation.Steps)[0] = default);
    }

    [TestMethod]
    public void StepAndValueText_UseStableTokens()
    {
        Assert.AreEqual("Theme: declares true", new EffectiveExplanationStep(SourceLevel.Theme, null, EffectiveStepState.Declared, true, false).ToString());
        Assert.AreEqual("Layout: inherits", new EffectiveExplanationStep(SourceLevel.Layout, null, EffectiveStepState.Inherit, null, false).ToString());
        Assert.AreEqual("Declared: absent", default(EffectiveExplanationStep).ToString());
        Assert.AreEqual("false (Master)", new EffectiveValue<bool>(false, SourceLevel.Master, null).ToString());
    }
}
