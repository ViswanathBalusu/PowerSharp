// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of the effective values of a time node and of the text iteration (T20.04.06, FR-ANI-030, FR-ANI-046, FR-ANI-047,
/// chapter 20 section 6.1).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-030")]
[Requirement("FR-ANI-046")]
[Requirement("FR-ANI-047")]
public sealed class EffectiveTimeNodeTests
{
    // A node that is not the root of its timing.
    private static ParallelTimeNode NewEffect()
    {
        var timing = new SlideTiming();
        timing.SetRoot(new ParallelTimeNode());
        var effect = new ParallelTimeNode();
        timing.Root.Children.Add(effect);
        return effect;
    }

    // ---- Defaults of section 6.1 (FR-ANI-030) ----

    [TestMethod]
    public void GetEffective_NothingDeclared_AppliesEveryDefault_AndReportsNoneDeclared()
    {
        EffectiveTimeNode effective = NewEffect().Timing.GetEffective();

        Assert.IsNull(effective.Duration.Value, "A container without dur takes its duration from its children.");
        Assert.AreEqual(RepeatCount.One, effective.RepeatCount.Value);
        Assert.IsNull(effective.RepeatDuration.Value);
        Assert.AreEqual(Ratio.One, effective.Speed.Value);
        Assert.AreEqual(Ratio.Zero, effective.Accelerate.Value);
        Assert.AreEqual(Ratio.Zero, effective.Decelerate.Value);
        Assert.IsFalse(effective.AutoReverse.Value);
        Assert.AreEqual(TimeNodeRestart.Always, effective.Restart.Value);
        Assert.AreEqual(TimeNodeFill.Remove, effective.Fill.Value);
        Assert.AreEqual(TimeNodeSync.CanSlip, effective.SyncBehavior.Value);
        Assert.IsNull(effective.MasterRelation.Value);
        Assert.IsTrue(effective.Display.Value);

        EffectiveProperty<TimeValue?>[] timeValues = [effective.Duration, effective.RepeatDuration];
        Assert.IsTrue(timeValues.All(static p => !p.IsDeclared));
        Assert.IsFalse(effective.RepeatCount.IsDeclared);
        Assert.IsFalse(effective.Speed.IsDeclared);
        Assert.IsFalse(effective.Accelerate.IsDeclared);
        Assert.IsFalse(effective.Decelerate.IsDeclared);
        Assert.IsFalse(effective.AutoReverse.IsDeclared);
        Assert.IsFalse(effective.Restart.IsDeclared);
        Assert.IsFalse(effective.Fill.IsDeclared);
        Assert.IsFalse(effective.SyncBehavior.IsDeclared);
        Assert.IsFalse(effective.MasterRelation.IsDeclared);
        Assert.IsFalse(effective.Display.IsDeclared);
    }

    [TestMethod]
    public void GetEffective_DeclaredValues_WinOverTheDefaults_AndAreReportedAsDeclared()
    {
        ParallelTimeNode effect = NewEffect();
        CommonTimeNode timing = effect.Timing;
        timing.Duration = TimeValue.FromMilliseconds(500);
        timing.RepeatCount = RepeatCount.FromCount(2.5);
        timing.RepeatDuration = TimeValue.Indefinite;
        timing.Speed = new Ratio(-50_000);
        timing.Accelerate = new Ratio(30_000);
        timing.Decelerate = new Ratio(20_000);
        timing.AutoReverse = true;
        timing.Restart = TimeNodeRestart.Never;
        timing.Fill = TimeNodeFill.Hold;
        timing.SyncBehavior = TimeNodeSync.Locked;
        timing.MasterRelation = MasterRelation.NextClick;
        timing.Display = false;

        EffectiveTimeNode effective = timing.GetEffective();

        Assert.AreEqual(TimeValue.FromMilliseconds(500), effective.Duration.Value);
        Assert.AreEqual(RepeatCount.FromCount(2.5), effective.RepeatCount.Value);
        Assert.AreEqual(TimeValue.Indefinite, effective.RepeatDuration.Value);
        Assert.AreEqual(new Ratio(-50_000), effective.Speed.Value);
        Assert.AreEqual(new Ratio(30_000), effective.Accelerate.Value);
        Assert.AreEqual(new Ratio(20_000), effective.Decelerate.Value);
        Assert.IsTrue(effective.AutoReverse.Value);
        Assert.AreEqual(TimeNodeRestart.Never, effective.Restart.Value);
        Assert.AreEqual(TimeNodeFill.Hold, effective.Fill.Value);
        Assert.AreEqual(TimeNodeSync.Locked, effective.SyncBehavior.Value);
        Assert.AreEqual(MasterRelation.NextClick, effective.MasterRelation.Value);
        Assert.IsFalse(effective.Display.Value);

        Assert.IsTrue(effective.Duration.IsDeclared);
        Assert.IsTrue(effective.RepeatCount.IsDeclared);
        Assert.IsTrue(effective.RepeatDuration.IsDeclared);
        Assert.IsTrue(effective.Speed.IsDeclared);
        Assert.IsTrue(effective.Accelerate.IsDeclared);
        Assert.IsTrue(effective.Decelerate.IsDeclared);
        Assert.IsTrue(effective.AutoReverse.IsDeclared);
        Assert.IsTrue(effective.Restart.IsDeclared);
        Assert.IsTrue(effective.Fill.IsDeclared);
        Assert.IsTrue(effective.SyncBehavior.IsDeclared);
        Assert.IsTrue(effective.MasterRelation.IsDeclared);
        Assert.IsTrue(effective.Display.IsDeclared);
    }

    [TestMethod]
    public void GetEffective_ADeclaredDefault_StaysDeclared()
    {
        // FR-ANI-031: a value equal to its default is declared, and the effective view says so.
        CommonTimeNode timing = NewEffect().Timing;
        timing.Speed = Ratio.One;
        timing.Fill = TimeNodeFill.Remove;
        timing.Display = true;
        timing.RepeatCount = RepeatCount.One;

        EffectiveTimeNode effective = timing.GetEffective();

        Assert.AreEqual(Ratio.One, effective.Speed.Value);
        Assert.IsTrue(effective.Speed.IsDeclared);
        Assert.IsTrue(effective.Fill.IsDeclared);
        Assert.IsTrue(effective.Display.IsDeclared);
        Assert.IsTrue(effective.RepeatCount.IsDeclared);

        timing.Speed = null;
        Assert.IsFalse(timing.GetEffective().Speed.IsDeclared);
    }

    [TestMethod]
    public void GetEffective_UnknownTokens_AreDeclaredWithTheUnknownMember()
    {
        CommonTimeNode timing = NewEffect().Timing;
        timing.SetFillFromToken("sticky");

        EffectiveProperty<TimeNodeFill> fill = timing.GetEffective().Fill;

        Assert.AreEqual(TimeNodeFill.Unknown, fill.Value);
        Assert.IsTrue(fill.IsDeclared);
    }

    [TestMethod]
    public void GetEffective_Restart_IsNeverForTheRoot_AndAlwaysForOtherNodes()
    {
        var timing = new SlideTiming();
        ParallelTimeNode root = timing.Root;
        var effect = new ParallelTimeNode();
        root.Children.Add(effect);

        Assert.AreEqual(TimeNodeRestart.Never, new SlideTiming().Root.Timing.GetEffective().Restart.Value);
        Assert.AreEqual(TimeNodeRestart.Always, effect.Timing.GetEffective().Restart.Value);
        Assert.AreEqual(TimeNodeRestart.Always, new ParallelTimeNode().Timing.GetEffective().Restart.Value, "A detached node is no root.");

        // The root declares it, as PowerPoint writes it; undeclared, the default is the same.
        root.Timing.Restart = null;
        Assert.AreEqual(TimeNodeRestart.Never, root.Timing.GetEffective().Restart.Value);
        Assert.IsFalse(root.Timing.GetEffective().Restart.IsDeclared);

        // A node that declares nodeType tmRoot is treated as the root also when it is not in a timing.
        var marked = new ParallelTimeNode();
        marked.Timing.NodeType = TimeNodeType.TimingRoot;
        Assert.AreEqual(TimeNodeRestart.Never, marked.Timing.GetEffective().Restart.Value);
    }

    [TestMethod]
    public void GetEffective_IsASnapshot()
    {
        CommonTimeNode timing = NewEffect().Timing;
        EffectiveTimeNode before = timing.GetEffective();

        timing.Duration = TimeValue.FromMilliseconds(10);

        Assert.IsFalse(before.Duration.IsDeclared);
        Assert.IsTrue(timing.GetEffective().Duration.IsDeclared);
        Assert.AreEqual(before, NewEffect().Timing.GetEffective(), "Equal inputs give equal values.");
    }

    // ---- Iteration (FR-ANI-046, FR-ANI-047) ----

    [TestMethod]
    public void TextIteration_Fraction_IsExactlyOneInterval()
    {
        var iteration = new TextIteration(IterationUnit.Word, backwards: true, Ratio.FromPercent(25));

        Assert.AreEqual(IterationUnit.Word, iteration.Unit);
        Assert.IsTrue(iteration.Backwards);
        Assert.AreEqual(Ratio.FromPercent(25), iteration.IntervalFraction);
        Assert.IsNull(iteration.IntervalTime);
        Assert.IsFalse(iteration.IsIntervalDefaulted);
    }

    [TestMethod]
    public void TextIteration_Time_IsExactlyOneInterval()
    {
        var iteration = new TextIteration(IterationUnit.Letter, backwards: false, TimeValue.FromMilliseconds(40));

        Assert.AreEqual(IterationUnit.Letter, iteration.Unit);
        Assert.IsFalse(iteration.Backwards);
        Assert.IsNull(iteration.IntervalFraction);
        Assert.AreEqual(TimeValue.FromMilliseconds(40), iteration.IntervalTime);
    }

    [TestMethod]
    public void TextIteration_BothIntervalsOrNeither_Throws()
    {
        Assert.Throws<ArgumentException>(() => new TextIteration(IterationUnit.Element, false, Ratio.One, TimeValue.Zero));
        Assert.Throws<ArgumentException>(() => new TextIteration(IterationUnit.Element, false, null, null));
    }

    [TestMethod]
    public void TextIteration_InvalidArguments_Throw()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextIteration((IterationUnit)3, false, Ratio.One));
        Assert.Throws<ArgumentOutOfRangeException>(() => new TextIteration(IterationUnit.Element, false, new Ratio(-1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => TextIteration.WithDefaultInterval((IterationUnit)(-1)));

        // Zero and more than 100% are valid ST_PositivePercentage values.
        Assert.AreEqual(Ratio.Zero, new TextIteration(IterationUnit.Element, false, Ratio.Zero).IntervalFraction);
        Assert.AreEqual(new Ratio(250_000), new TextIteration(IterationUnit.Element, false, new Ratio(250_000)).IntervalFraction);
    }

    [TestMethod]
    public void TextIteration_DefaultInterval_IsTenPercent_AndRemembersThatTheFileHadNone()
    {
        var iteration = TextIteration.WithDefaultInterval();

        Assert.AreEqual(IterationUnit.Element, iteration.Unit);
        Assert.IsFalse(iteration.Backwards);
        Assert.AreEqual(Ratio.FromPercent(10), iteration.IntervalFraction);
        Assert.AreEqual(TextIteration.DefaultIntervalFraction, iteration.IntervalFraction);
        Assert.IsNull(iteration.IntervalTime);
        Assert.IsTrue(iteration.IsIntervalDefaulted);

        TextIteration declared = new(IterationUnit.Element, false, Ratio.FromPercent(10));
        Assert.IsFalse(declared.IsIntervalDefaulted);
        Assert.AreNotEqual(iteration, declared, "A declared 10% is written; a defaulted one is not.");
        Assert.AreEqual(IterationUnit.Letter, TextIteration.WithDefaultInterval(IterationUnit.Letter, true).Unit);
        Assert.IsTrue(TextIteration.WithDefaultInterval(IterationUnit.Letter, true).Backwards);
    }

    [TestMethod]
    public void TextIteration_HasValueEquality()
    {
        var a = new TextIteration(IterationUnit.Word, true, Ratio.FromPercent(5));

        Assert.AreEqual(a, new TextIteration(IterationUnit.Word, true, Ratio.FromPercent(5)));
        Assert.AreEqual(a.GetHashCode(), new TextIteration(IterationUnit.Word, true, Ratio.FromPercent(5)).GetHashCode());
        Assert.AreNotEqual(a, new TextIteration(IterationUnit.Word, false, Ratio.FromPercent(5)));
        Assert.AreNotEqual(a, new TextIteration(IterationUnit.Letter, true, Ratio.FromPercent(5)));
        Assert.AreNotEqual(a, new TextIteration(IterationUnit.Word, true, TimeValue.FromMilliseconds(5)));
    }

    [TestMethod]
    public void TextIteration_CopyCannotBreakTheRule()
    {
        // No member has a setter or init accessor, so a copy cannot change an interval into two or none.
        foreach (System.Reflection.PropertyInfo property in typeof(TextIteration).GetProperties().Where(static p => p.Name != "EqualityContract"))
        {
            Assert.IsNull(property.SetMethod, property.Name);
        }
    }

    [TestMethod]
    public void Iterate_IsAnOptionalProperty_OfTheCommonTimeNode()
    {
        CommonTimeNode timing = new ParallelTimeNode().Timing;
        Assert.IsNull(timing.Iterate);

        var iteration = new TextIteration(IterationUnit.Letter, false, Ratio.FromPercent(10));
        timing.Iterate = iteration;
        Assert.AreSame(iteration, timing.Iterate);

        timing.Iterate = null;
        Assert.IsNull(timing.Iterate);
    }
}
