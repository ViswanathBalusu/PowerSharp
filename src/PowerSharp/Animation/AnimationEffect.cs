// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Animation;

/// <summary>What starts an effect.</summary>
public enum EffectTrigger
{
    /// <summary>A click; in an interactive sequence, a click on the shape that starts it.</summary>
    OnClick,

    /// <summary>The start of the effect before it. The first effect of a slide starts with the slide.</summary>
    WithPrevious,

    /// <summary>The end of the effects before it. The first effect of a slide starts with the slide.</summary>
    AfterPrevious,
}

/// <summary>An effect of an <see cref="AnimationSequence"/>. It is a view of one node, and two views of the same node are equal.</summary>
public sealed partial class AnimationEffect
{
    private readonly SlideTiming _timing;

    internal AnimationEffect(SlideTiming timing, ParallelTimeNode node)
    {
        _timing = timing;
        Node = node;
    }

    /// <summary>Gets the node.</summary>
    public ParallelTimeNode Node { get; }

    /// <summary>Gets the sequence that has the effect.</summary>
    /// <exception cref="InvalidOperationException">The effect was removed.</exception>
    public AnimationSequence Sequence => FindSequence() ?? throw Removed();

    /// <summary>Gets what identifies the preset in the file. It need not be in the catalog.</summary>
    public EffectPresetKey Preset => new(Node.Timing.PresetClass ?? EffectClass.Unknown, Node.Timing.PresetId ?? 0, Node.Timing.PresetSubtype ?? 0);

    /// <summary>Gets the entry of the catalog, or <see langword="null"/> for a preset that it does not have.</summary>
    public EffectPreset? PresetInfo => Node.Timing.PresetClass is { } effectClass && Node.Timing.PresetId is { } id ? EffectPresets.Find(effectClass, id) : null;

    /// <summary>Gets what the effect animates, or <see langword="null"/> when none of its behaviors has a target.</summary>
    public AnimationTarget? Target => BehaviorTargets.Resolve(Node);

    /// <summary>Gets when the effect starts and how it runs.</summary>
    public EffectTiming Timing => new(this);

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is AnimationEffect other && ReferenceEquals(Node, other.Node);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(Node);
    }

    // Changes the effect, and what follows from that for the groups. It is one change of the presentation.
    internal void Edit(Action change)
    {
        SequenceTimeNode sequence = SequenceNode() ?? throw Removed();
        _timing.ThrowIfNotCanonical();
        using var batch = ChangeBatch.Begin(_timing);
        var groups = new GroupBuilder(sequence);
        change();
        groups.Apply();
    }

    internal bool IsIn(SlideTiming timing)
    {
        return ReferenceEquals(_timing, timing) && SequenceNode() is not null;
    }

    internal static InvalidOperationException Removed()
    {
        return new InvalidOperationException("The effect was removed: no sequence has it.");
    }

    internal SequenceTimeNode? SequenceNode()
    {
        if (!ReferenceEquals(Node.FindTiming(), _timing))
        {
            return null;
        }

        for (ModelNode? parent = Node.Parent; parent is not null; parent = parent.Parent)
        {
            if (parent is SequenceTimeNode { Timing.NodeType: TimeNodeType.MainSequence or TimeNodeType.InteractiveSequence } sequence)
            {
                return sequence;
            }
        }

        return null;
    }

    private AnimationSequence? FindSequence()
    {
        return SequenceNode() switch
        {
            null => null,
            { Timing.NodeType: TimeNodeType.MainSequence } => new MainSequence(_timing),
            { } node => new InteractiveSequence(_timing, node),
        };
    }
}
