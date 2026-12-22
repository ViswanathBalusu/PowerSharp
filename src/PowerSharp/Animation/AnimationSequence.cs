// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

/// <summary>
/// The effects of a slide that play one after another, as the animation pane of PowerPoint shows them (spec 20 section 3.6, FR-ANI-140 to FR-ANI-156). It is a view: it holds nothing itself,
/// and two views of the same sequence are equal. An edit of a sequence whose structure is not the one of PowerPoint throws until <see cref="SlideTiming.Normalize"/> has brought it into that form.
/// </summary>
[ModelHierarchy]
public abstract partial class AnimationSequence
{
    private protected AnimationSequence(SlideTiming timing)
    {
        Timing = timing;
    }

    /// <summary>Gets the node of the sequence, or <see langword="null"/> while there is none.</summary>
    public abstract SequenceTimeNode? Node { get; }

    /// <summary>Gets the effects in the order in which they play.</summary>
    public IReadOnlyList<AnimationEffect> Effects => Node is { Parent: not null } node ? [.. EffectNodes.NodesOf(node).Where(BehaviorTargets.IsEffect).OfType<ParallelTimeNode>().Select(effect => new AnimationEffect(Timing, effect))] : [];

    internal SlideTiming Timing { get; }

    /// <summary>Gets the effects that animate a shape or a part of it.</summary>
    /// <param name="target">The shape.</param>
    /// <returns>The effects in order.</returns>
    public IReadOnlyList<AnimationEffect> GetEffects(Shape target)
    {
        ArgumentNullException.ThrowIfNull(target);
        return IsOnPage(target) ? [.. Effects.Where(effect => EffectNodes.ShapeOf(effect.Node) == target.Id)] : [];
    }

    /// <summary>Gets the number of effects that animate a shape or a part of it.</summary>
    /// <param name="target">The shape.</param>
    /// <returns>The number.</returns>
    public int GetEffectCount(Shape target)
    {
        return GetEffects(target).Count;
    }

    /// <summary>Gets the effects that animate a paragraph by itself or with others. Effects of the whole shape are not among them.</summary>
    /// <param name="paragraph">The paragraph.</param>
    /// <returns>The effects in order.</returns>
    public IReadOnlyList<AnimationEffect> GetEffects(Paragraph paragraph)
    {
        ArgumentNullException.ThrowIfNull(paragraph);
        if (paragraph.FindAncestor<TextBody>() is not { Parent: Shape shape } body || !IsOnPage(shape))
        {
            return [];
        }

        int index = body.Paragraphs.TakeWhile(other => !ReferenceEquals(other, paragraph)).Count();
        return [.. Effects.Where(effect => effect.Target is ShapeTarget { Sub: ParagraphRangeSubTarget range } target && target.ShapeId == shape.Id && range.Start <= index && index <= range.End)];
    }

    /// <inheritdoc/>
    public sealed override bool Equals(object? obj)
    {
        return obj is AnimationSequence other && GetType() == other.GetType() && ReferenceEquals(Identity, other.Identity);
    }

    /// <inheritdoc/>
    public sealed override int GetHashCode()
    {
        return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Identity);
    }

    // What the view stands for.
    private protected abstract object Identity { get; }

    // Gets the node, and puts it into the timing when it is not there.
    internal abstract SequenceTimeNode GetOrAddNode();

    private bool IsOnPage(Shape shape)
    {
        return shape.HasId && ReferenceEquals(shape.FindAncestor<SlideBase>(), Timing.FindAncestor<SlideBase>());
    }
}
