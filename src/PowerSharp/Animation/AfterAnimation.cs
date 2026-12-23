// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Animation;

/// <summary>The kinds of <see cref="AfterAnimation"/>.</summary>
public enum AfterAnimationKind
{
    /// <summary>What was animated stays as it is.</summary>
    None,

    /// <summary>It takes a color with the next click.</summary>
    Dim,

    /// <summary>It goes when the effect ends.</summary>
    HideAfterAnimation,

    /// <summary>It goes with the next click.</summary>
    HideOnNextClick,
}

/// <summary>What happens to what an effect animated when the effect is over (FR-ANI-210).</summary>
public sealed record AfterAnimation
{
    private AfterAnimation(AfterAnimationKind kind, ColorSpec? color)
    {
        Kind = kind;
        Color = color;
    }

    /// <summary>Gets the kind.</summary>
    public AfterAnimationKind Kind { get; }

    /// <summary>Gets the color of <see cref="AfterAnimationKind.Dim"/>, and <see langword="null"/> for the others.</summary>
    public ColorSpec? Color { get; }

    /// <summary>Gets the one that does nothing.</summary>
    public static AfterAnimation None { get; } = new(AfterAnimationKind.None, null);

    /// <summary>Gets the one that hides at the end of the effect.</summary>
    public static AfterAnimation HideAfterAnimation { get; } = new(AfterAnimationKind.HideAfterAnimation, null);

    /// <summary>Gets the one that hides with the next click.</summary>
    public static AfterAnimation HideOnNextClick { get; } = new(AfterAnimationKind.HideOnNextClick, null);

    /// <summary>Makes one that gives a color with the next click.</summary>
    /// <param name="color">The color.</param>
    /// <returns>The after-animation.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    public static AfterAnimation Dim(ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        return new(AfterAnimationKind.Dim, color);
    }

    // The nodes are those that PowerPoint writes (slides "after ..." of team-authored/animations-builds; docs/animation/preset-capture.md).
    internal static AfterAnimation Read(TimeNode effect)
    {
        return effect.SubNodesOrNull?.LastOrDefault(static node => node.Timing.IsAfterEffect == true) switch
        {
            AnimateColorBehavior { ToColor: { } color } => Dim(color),
            SetBehavior set when set.AttributeNames.Contains(AnimatedAttribute.StyleVisibility) => set.Timing.MasterRelation == MasterRelation.NextClick ? HideOnNextClick : HideAfterAnimation,
            _ => None,
        };
    }

    internal void Write(TimeNode effect)
    {
        foreach (TimeNode old in (effect.SubNodesOrNull ?? Enumerable.Empty<TimeNode>()).Where(static node => node.Timing.IsAfterEffect == true).ToArray())
        {
            _ = effect.SubNodes.Remove(old);
        }

        BehaviorNode node;
        switch (Kind)
        {
            case AfterAnimationKind.None:
                return;
            case AfterAnimationKind.Dim:
                node = new AnimateColorBehavior { ColorSpace = ColorAnimationSpace.Rgb, Direction = ColorAnimationDirection.Clockwise, ToColor = Color };
                node.AttributeNames.Add(AnimatedAttribute.PptC);
                break;
            default:
                node = new SetBehavior { ToValue = new StringVariant("hidden") };
                node.AttributeNames.Add(AnimatedAttribute.StyleVisibility);
                break;
        }

        node.Target = BehaviorTargets.Resolve(effect);
        node.Override = BehaviorOverride.ChildStyle;
        node.Timing.Duration = TimeValue.FromMilliseconds(1);
        node.Timing.Fill = TimeNodeFill.Hold;
        node.Timing.Display = false;
        node.Timing.IsAfterEffect = true;
        node.Timing.MasterRelation = Kind == AfterAnimationKind.HideAfterAnimation ? MasterRelation.SameClick : MasterRelation.NextClick;
        if (Kind == AfterAnimationKind.HideAfterAnimation)
        {
            node.Timing.StartConditions.Add(new TimeCondition(TriggerEvent.End, TimeValue.Zero, new TimeNodeReference(effect.Timing.Id)));
        }

        effect.SubNodes.Add(node);
    }
}
