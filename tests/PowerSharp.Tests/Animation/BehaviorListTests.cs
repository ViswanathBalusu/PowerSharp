// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Animation;
using PowerSharp.Testing;

namespace PowerSharp.Tests.Animation;

/// <summary>
/// Tests of <see cref="BehaviorList"/>, <see cref="CommonTimeNode.Behaviors"/> and
/// <see cref="BehaviorNode.GetEffectiveTarget"/> (T20.05.06, chapter 20 section 3.5, FR-ANI-073, FR-ANI-074).
/// </summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-ANI-073")]
[Requirement("FR-ANI-074")]
public sealed class BehaviorListTests
{
    // The target kinds belong to T20.06.01; the tests need values that differ only in identity.
    private sealed record TestTarget(string Name) : AnimationTarget;

    private static readonly TestTarget s_shape = new("shape");
    private static readonly TestTarget s_other = new("other");

    private static ParallelTimeNode NewEffect(TimeNodeType type = TimeNodeType.ClickEffect)
    {
        var effect = new ParallelTimeNode();
        effect.Timing.NodeType = type;
        effect.Timing.PresetClass = EffectClass.Entrance;
        return effect;
    }

    // ---- The view ----

    [TestMethod]
    public void Behaviors_IsTheSameViewOnEveryCall_AndEmptyForANewContainer()
    {
        ParallelTimeNode effect = NewEffect();
        BehaviorList first = effect.Timing.Behaviors;

        Assert.AreSame(first, effect.Timing.Behaviors);
        Assert.AreEqual(0, first.Count);
        Assert.IsEmpty(first.ToArray());
        Assert.IsNull(effect.ChildrenOrNull, "Reading the view does not allocate the child list.");
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = effect.Timing.Behaviors[0]);
    }

    [TestMethod]
    public void Behaviors_ListsOnlyTheBehaviorsOfTheChildNodes_InOrder()
    {
        var container = new ParallelTimeNode();
        var set = new SetBehavior();
        var nested = new ParallelTimeNode();
        var animate = new AnimateBehavior();
        container.Timing.Children.Add(set);
        container.Timing.Children.Add(nested);
        container.Timing.Children.Add(animate);
        nested.Timing.Children.Add(new CommandBehavior());
        container.Timing.SubNodes.Add(new AnimateRotationBehavior());

        BehaviorList behaviors = container.Timing.Behaviors;

        Assert.AreEqual(2, behaviors.Count);
        Assert.AreSame(set, behaviors[0]);
        Assert.AreSame(animate, behaviors[1]);
        CollectionAssert.AreEqual(new BehaviorNode[] { set, animate }, behaviors.ToArray());
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = behaviors[2]);
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => _ = behaviors[-1]);
    }

    // ---- The creation methods ----

    [TestMethod]
    public void EveryCreationMethod_AppendsATypedAttachedBehavior()
    {
        ParallelTimeNode effect = NewEffect();
        BehaviorList behaviors = effect.Timing.Behaviors;

        AnimateBehavior animate = behaviors.AddAnimate(s_shape);
        AnimateColorBehavior color = behaviors.AddColor(s_shape);
        AnimateEffectBehavior filter = behaviors.AddEffect(s_shape);
        AnimateMotionBehavior motion = behaviors.AddMotion(s_shape);
        AnimateRotationBehavior rotation = behaviors.AddRotation(s_shape);
        AnimateScaleBehavior scale = behaviors.AddScale(s_shape);
        SetBehavior set = behaviors.AddSet(s_shape);
        CommandBehavior command = behaviors.AddCommand(s_shape);

        BehaviorNode[] expected = [animate, color, filter, motion, rotation, scale, set, command];
        CollectionAssert.AreEqual(expected, behaviors.ToArray());
        CollectionAssert.AreEqual(expected, effect.Timing.Children.ToArray());
        foreach (BehaviorNode behavior in expected)
        {
            Assert.AreSame(effect, behavior.Parent);
            Assert.AreSame(s_shape, behavior.Target);
        }
    }

    [TestMethod]
    public void CreatedBehaviors_DeclareNothingButTheTarget()
    {
        ParallelTimeNode effect = NewEffect();

        SetBehavior set = effect.Timing.Behaviors.AddSet(s_shape);

        Assert.IsNull(set.ToValue);
        Assert.IsNull(set.Additive);
        Assert.IsNull(set.Accumulate);
        Assert.IsNull(set.From);
        Assert.IsNull(set.To);
        Assert.IsNull(set.By);
        Assert.IsNull(set.Timing.Duration);
        Assert.AreEqual(0, set.AttributeNames.Count);
    }

    [TestMethod]
    public void CreatedBehaviors_GetFreshIds_WhenTheContainerIsInATiming()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        SlideTiming timing = slide.GetOrCreateTiming();
        ParallelTimeNode effect = NewEffect();
        timing.Root.Timing.Children.Add(effect);

        BehaviorList behaviors = effect.Timing.Behaviors;
        AnimateBehavior first = behaviors.AddAnimate(s_shape);
        SetBehavior second = behaviors.AddSet(s_shape);
        CommandBehavior third = behaviors.AddCommand(s_shape);

        uint[] ids = [effect.Timing.Id, first.Timing.Id, second.Timing.Id, third.Timing.Id];
        Assert.IsTrue(ids.All(static id => id != 0), "Every node has an ID.");
        Assert.AreEqual(ids.Length, ids.Distinct().Count());
        Assert.IsTrue(first.Timing.Id < second.Timing.Id && second.Timing.Id < third.Timing.Id);
        Assert.AreSame(second, timing.FindNode(second.Timing.Id));
    }

    [TestMethod]
    public void CreatedBehaviors_OfADetachedContainer_GetTheirIdsWhenTheContainerJoinsATiming()
    {
        ParallelTimeNode effect = NewEffect();
        SetBehavior set = effect.Timing.Behaviors.AddSet(s_shape);
        Assert.AreEqual(0u, set.Timing.Id);

        var timing = SlideTiming.Create();
        timing.Root.Timing.Children.Add(effect);

        Assert.AreNotEqual(0u, set.Timing.Id);
        Assert.AreSame(set, timing.FindNode(set.Timing.Id));
    }

    [TestMethod]
    public void EachCreation_RecordsOneChangeOfThePresentation()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        ParallelTimeNode effect = NewEffect();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(effect);

        long version = presentation.Version;
        effect.Timing.Behaviors.AddAnimate(s_shape);
        Assert.AreEqual(version + 1, presentation.Version, "The target is set before the attachment: one change, not two.");
        effect.Timing.Behaviors.AddSet();
        Assert.AreEqual(version + 2, presentation.Version);
        effect.Timing.Behaviors.AddCommand(s_other);
        Assert.AreEqual(version + 3, presentation.Version);
    }

    [TestMethod]
    public void CreationInALeaf_Throws_AndChangesNothing()
    {
        var leaf = new SetBehavior();

        Assert.ThrowsExactly<InvalidOperationException>(() => leaf.Timing.Behaviors.AddAnimate(s_shape));
        Assert.AreEqual(0, leaf.Timing.Behaviors.Count);
        Assert.IsNull(leaf.Timing.Behaviors.GetEffectiveTarget());
    }

    // ---- The target of the effect is preset ----

    [TestMethod]
    public void CreationWithoutATarget_PresetsTheTargetOfTheEffect()
    {
        ParallelTimeNode effect = NewEffect();
        BehaviorList behaviors = effect.Timing.Behaviors;
        Assert.IsNull(behaviors.GetEffectiveTarget());

        SetBehavior first = behaviors.AddSet(s_shape);
        AnimateBehavior second = behaviors.AddAnimate();
        AnimateColorBehavior third = behaviors.AddColor();
        AnimateEffectBehavior fourth = behaviors.AddEffect();
        AnimateMotionBehavior fifth = behaviors.AddMotion();
        AnimateRotationBehavior sixth = behaviors.AddRotation();
        AnimateScaleBehavior seventh = behaviors.AddScale();
        CommandBehavior eighth = behaviors.AddCommand();

        Assert.AreSame(s_shape, behaviors.GetEffectiveTarget());
        foreach (BehaviorNode behavior in new BehaviorNode[] { first, second, third, fourth, fifth, sixth, seventh, eighth })
        {
            Assert.AreSame(s_shape, behavior.Target, behavior.GetType().Name + " has an explicit target.");
        }
    }

    [TestMethod]
    public void CreationWithoutAnyKnownTarget_LeavesTheTargetAbsent()
    {
        ParallelTimeNode effect = NewEffect();

        SetBehavior set = effect.Timing.Behaviors.AddSet();

        Assert.IsNull(set.Target);
        Assert.IsNull(set.GetEffectiveTarget());
    }

    [TestMethod]
    public void AnExplicitTarget_WinsOverTheEffect()
    {
        ParallelTimeNode effect = NewEffect();
        BehaviorList behaviors = effect.Timing.Behaviors;
        _ = behaviors.AddSet(s_shape);

        AnimateBehavior other = behaviors.AddAnimate(s_other);

        Assert.AreSame(s_other, other.Target);
        Assert.AreSame(s_other, other.GetEffectiveTarget());
        Assert.AreSame(s_shape, behaviors.GetEffectiveTarget(), "The first explicit target is the one of the effect.");
    }

    [TestMethod]
    public void TheTargetOfTheEffect_IsTheFirstExplicitTargetInDocumentOrder()
    {
        ParallelTimeNode effect = NewEffect();
        var inChildren = new SetBehavior();
        var inSubNodes = new SetBehavior { Target = s_other };
        effect.Timing.SubNodes.Add(inSubNodes);
        effect.Timing.Children.Add(new AnimateBehavior());
        effect.Timing.Children.Add(inChildren);

        Assert.AreSame(s_other, effect.Timing.Behaviors.GetEffectiveTarget(), "Only the sub node has a target.");
        inChildren.Target = s_shape;
        Assert.AreSame(s_shape, effect.Timing.Behaviors.GetEffectiveTarget(), "The child nodes come before the sub nodes.");
    }

    // ---- Inheritance (FR-ANI-074) ----

    [TestMethod]
    public void ABehaviorWithoutATarget_InheritsTheTargetOfItsEffect_WithoutBeingChanged()
    {
        ParallelTimeNode effect = NewEffect();
        var declared = new SetBehavior { Target = s_shape };
        var inheriting = new AnimateBehavior();
        effect.Timing.Children.Add(declared);
        effect.Timing.Children.Add(inheriting);

        Assert.IsNull(inheriting.Target);
        Assert.AreSame(s_shape, inheriting.GetEffectiveTarget());
        Assert.IsNull(inheriting.Target, "Reading the effective target does not write it.");
        Assert.AreSame(s_shape, declared.GetEffectiveTarget());
    }

    [TestMethod]
    public void TheInheritance_WalksToTheNearestAncestorEffect_ThroughWrappers()
    {
        ParallelTimeNode outer = NewEffect(TimeNodeType.ClickEffect);
        var wrapper = new ParallelTimeNode();
        var inner = new SequenceTimeNode();
        var deep = new AnimateBehavior();
        outer.Timing.Children.Add(new SetBehavior { Target = s_shape });
        outer.Timing.Children.Add(wrapper);
        wrapper.Timing.Children.Add(inner);
        inner.Timing.Children.Add(deep);

        Assert.AreSame(s_shape, deep.GetEffectiveTarget());
        Assert.AreSame(s_shape, inner.Timing.Behaviors.GetEffectiveTarget());
        Assert.AreSame(s_shape, wrapper.Timing.Behaviors.GetEffectiveTarget());
    }

    [TestMethod]
    public void TheInheritance_StopsAtTheNearestEffect_NotAtAnOuterOne()
    {
        // A nested effect that has its own target does not take the target of the effect around it.
        ParallelTimeNode outer = NewEffect();
        ParallelTimeNode inner = NewEffect(TimeNodeType.WithEffect);
        var inheriting = new AnimateBehavior();
        outer.Timing.Children.Add(new SetBehavior { Target = s_shape });
        outer.Timing.Children.Add(inner);
        inner.Timing.Children.Add(new SetBehavior { Target = s_other });
        inner.Timing.Children.Add(inheriting);

        Assert.AreSame(s_other, inheriting.GetEffectiveTarget());
    }

    [TestMethod]
    public void TheInheritance_ContinuesToTheOuterEffect_WhenTheNearestHasNoTarget()
    {
        ParallelTimeNode outer = NewEffect();
        ParallelTimeNode inner = NewEffect(TimeNodeType.WithEffect);
        var inheriting = new AnimateBehavior();
        outer.Timing.Children.Add(inner);
        inner.Timing.Children.Add(inheriting);

        Assert.IsNull(inheriting.GetEffectiveTarget());

        outer.Timing.Children.Add(new SetBehavior { Target = s_shape });

        Assert.AreSame(s_shape, inheriting.GetEffectiveTarget());
    }

    [TestMethod]
    public void AnEffect_IsRecognizedByItsNodeTypeOrItsPreset()
    {
        foreach (TimeNodeType type in new[] { TimeNodeType.ClickEffect, TimeNodeType.WithEffect, TimeNodeType.AfterEffect })
        {
            var byType = new ParallelTimeNode();
            byType.Timing.NodeType = type;
            var otherGroup = new ParallelTimeNode();
            otherGroup.Timing.Children.Add(new SetBehavior { Target = s_other });
            var group = new ParallelTimeNode();
            group.Timing.Children.Add(otherGroup);
            group.Timing.Children.Add(byType);
            byType.Timing.Children.Add(new SetBehavior { Target = s_shape });
            var inheriting = new AnimateBehavior();
            byType.Timing.Children.Add(inheriting);

            Assert.AreSame(s_shape, inheriting.GetEffectiveTarget(), type + " is an effect, so the group above does not matter.");
        }

        var byPreset = new ParallelTimeNode();
        byPreset.Timing.PresetClass = EffectClass.Emphasis;
        var presetGroup = new ParallelTimeNode();
        presetGroup.Timing.Children.Add(new SetBehavior { Target = s_other });
        presetGroup.Timing.Children.Add(byPreset);
        byPreset.Timing.Children.Add(new SetBehavior { Target = s_shape });
        var presetInheriting = new AnimateBehavior();
        byPreset.Timing.Children.Add(presetInheriting);

        Assert.AreSame(s_shape, presetInheriting.GetEffectiveTarget());
    }

    [TestMethod]
    public void WithoutAnEffectAbove_TheContainerThatHoldsTheBehaviorIsTheEffect()
    {
        var container = new ParallelTimeNode();
        var inheriting = new AnimateBehavior();
        container.Timing.Children.Add(inheriting);
        Assert.IsNull(inheriting.GetEffectiveTarget());

        container.Timing.Children.Add(new SetBehavior { Target = s_shape });

        Assert.AreSame(s_shape, inheriting.GetEffectiveTarget());
        Assert.AreSame(s_shape, container.Timing.Behaviors.AddCommand().Target);
    }

    [TestMethod]
    public void ADetachedBehavior_HasNoEffectiveTargetOfItsOwn_AndTheOwnTargetStillCounts()
    {
        var behavior = new SetBehavior();
        Assert.IsNull(behavior.GetEffectiveTarget());

        behavior.Target = s_shape;

        Assert.AreSame(s_shape, behavior.GetEffectiveTarget());
    }

    [TestMethod]
    public void ReadingTheEffectiveTarget_RecordsNoChange_AndAllocatesNoList()
    {
        using var presentation = Presentation.Create();
        var slide = new Slide(presentation);
        presentation.PageIds.AssignNewId(slide);
        presentation.Slides.AttachLast(slide);
        ParallelTimeNode effect = NewEffect();
        var inheriting = new SetBehavior();
        slide.GetOrCreateTiming().Root.Timing.Children.Add(effect);
        effect.Timing.Children.Add(new AnimateBehavior { Target = s_shape });
        effect.Timing.Children.Add(inheriting);

        long version = presentation.Version;
        _ = inheriting.GetEffectiveTarget();
        _ = effect.Timing.Behaviors.GetEffectiveTarget();
        _ = effect.Timing.Behaviors.Count;

        Assert.AreEqual(version, presentation.Version);
        Assert.IsNull(inheriting.ChildrenOrNull);
        Assert.IsNull(inheriting.SubNodesOrNull);
    }
}
