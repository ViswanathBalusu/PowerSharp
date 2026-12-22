// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;
using PowerSharp.Tests.Agent.Transactions;
using static PowerSharp.Tests.Agent.Operations.ProbeEngine;
using static PowerSharp.Tests.Agent.Refs.RefFixtures;

namespace PowerSharp.Tests.Agent.Operations;

/// <summary>
/// Lint of the slides that a batch changed (T38.11.04, FR-AIX-035). The slides of the fixtures have no title placeholder, so the core rule
/// PSL3801 finds each slide that is checked.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIX-035")]
public sealed class LintStageTests
{
    private static readonly ApplyOptions s_lint = new(Lint: true);

    [TestMethod]
    public void Apply_WithLint_ChecksTheChangedSlidesOnly()
    {
        using Presentation deck = Deck(3);

        ApplyResult result = Create(Rename).Apply(deck, [new ProbeOperation { Target = ShapeRef(deck, 1), N = 1 }], s_lint);

        Assert.AreEqual(ApplyStatus.Applied, result.Status, string.Join("|", result.Errors));
        Assert.AreEqual("slide:" + Id(deck.Slides[1].Id), Slides(result));
        Assert.AreEqual(result.VersionAfter, result.Lint!.Version);
        Assert.IsEmpty(result.Lint.Notes);
    }

    [TestMethod]
    public void Apply_AddedSlide_IsChecked()
    {
        using Presentation deck = Deck(2);

        ApplyResult result = Create(static (_, context) => AddSlide(context.Presentation)).Apply(deck, [new ProbeOperation()], s_lint);

        Assert.AreEqual("slide:" + Id(deck.Slides[2].Id), Slides(result));
    }

    [TestMethod]
    public void Apply_DryRun_ReportsTheFindingsOfTheRealRunAndLeavesTheDeck()
    {
        using Presentation deck = Deck(2);
        DeckOperation[] batch = [new ProbeOperation()];
        OperationEngine engine = Create(static (_, context) => AddSlide(context.Presentation));
        long version = deck.Version;

        ApplyResult dry = engine.Apply(deck, batch, new ApplyOptions(DryRun: true, Lint: true));
        long after = deck.Version;
        int slides = deck.Slides.Count;
        ApplyResult real = engine.Apply(deck, batch, s_lint);

        Assert.AreEqual(version, after);
        Assert.AreEqual(version, dry.Lint!.Version);
        Assert.AreEqual(2, slides);
        Assert.AreNotEqual(string.Empty, Slides(dry));
        Assert.AreEqual(Findings(real), Findings(dry));
    }

    [TestMethod]
    public void Apply_NoChangeNoLintOrRejected_HasNoFindings()
    {
        using Presentation deck = Deck();
        OperationEngine idle = Create(static (_, _) => { });

        ApplyResult unchanged = idle.Apply(deck, [new ProbeOperation()], s_lint);
        ApplyResult empty = idle.Apply(deck, [], s_lint);
        ApplyResult off = Create(Rename).Apply(deck, [new ProbeOperation { Target = ShapeRef(deck), N = 1 }], new ApplyOptions(Lint: false));
        ApplyResult rejected = Create(static (_, _) => throw new InvalidOperationException()).Apply(deck, [new ProbeOperation()], s_lint);

        Assert.IsEmpty(unchanged.Lint!.Findings);
        Assert.IsEmpty(empty.Lint!.Findings);
        Assert.IsNull(off.Lint);
        Assert.IsNull(rejected.Lint);
    }

    [TestMethod]
    public void Apply_RuleThatThrowsOrChangesTheDeck_NeverFailsTheBatch()
    {
        using Presentation deck = Deck();
        DeckOperation[] batch = [new ProbeOperation { Target = ShapeRef(deck), N = 1 }];
        var throwing = new DeckLinter(new LintRuleRegistryBuilder().Add(new Rules(static _ => throw new InvalidOperationException("secret"))).Build());
        var changing = new DeckLinter(new LintRuleRegistryBuilder().Add(new Rules(static context => context.Slide.Hidden = true)).Build());

        ApplyResult first = Create(Rename, null, throwing).Apply(deck, batch, s_lint);
        var dump = new ModelStateDump();
        string before = dump.Dump(deck);
        ApplyResult second = Create(static (o, c) => c.ResolveTarget<PowerSharp.Shapes.Shape>(o.Target!).Name = "n2", null, changing).Apply(deck, batch, s_lint);

        Assert.AreEqual(ApplyStatus.Applied, first.Status);
        Assert.IsNotEmpty(first.Lint!.Notes);
        Assert.AreEqual(ApplyStatus.Applied, second.Status);
        Assert.AreEqual("n2", ShapeOf(deck).Name);
        Assert.IsFalse(deck.Slides[0].Hidden);
        ShapeOf(deck).Name = "n1";
        ModelStateDump.AssertSame(before, dump.Dump(deck));
    }

    private static string Slides(ApplyResult result)
    {
        return string.Join(",", result.Lint!.Findings.Where(static f => f.RuleId == "PSL3801").Select(static f => f.Ref));
    }

    private static string Findings(ApplyResult result)
    {
        return string.Join("|", result.Lint!.Findings.Select(static f => f.RuleId + f.Ref + f.Message));
    }

    private sealed class Rules(Action<LintContext> check) : ILintRuleModule, ILintRule
    {
        public string Name => "PowerSharp.Tests.Lint";

        public LintRuleDescriptor Descriptor { get; } = new("PSL3801", LintRuleTarget.Slide);

        IReadOnlyList<ILintRule> ILintRuleModule.Rules => [this];

        public void Check(LintContext context)
        {
            check(context);
        }
    }
}
