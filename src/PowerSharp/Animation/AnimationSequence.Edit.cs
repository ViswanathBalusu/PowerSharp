// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Shapes;

namespace PowerSharp.Animation;

// Removing and moving effects (T20.11.04, FR-ANI-147 to FR-ANI-149).
public abstract partial class AnimationSequence
{
    /// <summary>Removes an effect. The others keep their triggers.</summary>
    /// <param name="effect">The effect.</param>
    /// <exception cref="ArgumentException">Another sequence has the effect, or none.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void RemoveEffect(AnimationEffect effect)
    {
        ThrowIfForeign(effect);
        Remove([effect]);
    }

    /// <summary>Removes every effect that animates a shape or a part of it.</summary>
    /// <param name="target">The shape.</param>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void RemoveEffects(Shape target)
    {
        Remove(GetEffects(target));
    }

    /// <summary>Removes every effect.</summary>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void Clear()
    {
        Remove(Effects);
    }

    /// <summary>Moves an effect. Every effect keeps its trigger.</summary>
    /// <param name="effect">The effect.</param>
    /// <param name="newIndex">Its new place in <see cref="Effects"/>.</param>
    /// <exception cref="ArgumentException">Another sequence has the effect, or none.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The place is not in the sequence.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void MoveEffect(AnimationEffect effect, int newIndex)
    {
        ThrowIfForeign(effect);
        effect.MoveTo(this, newIndex);
    }

    private void Remove(IReadOnlyList<AnimationEffect> effects)
    {
        Timing.ThrowIfNotCanonical();
        if (effects.Count == 0)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(Timing);
        EffectNodes.Remove(Timing, Node!, [.. effects.Select(static effect => effect.Node)]);
    }

    private void ThrowIfForeign(AnimationEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        if (!effect.IsIn(Timing) || !ReferenceEquals(effect.SequenceNode(), Node))
        {
            throw new ArgumentException("The sequence does not have the effect.", nameof(effect));
        }
    }
}

// Moving an effect to any sequence of the slide (T20.11.04, FR-ANI-149).
public sealed partial class AnimationEffect
{
    /// <summary>Moves the effect to a place of its sequence or of another one of the slide. Every effect keeps its trigger.</summary>
    /// <param name="sequence">The sequence.</param>
    /// <param name="index">The place in <see cref="AnimationSequence.Effects"/> that the effect has afterwards.</param>
    /// <exception cref="ArgumentException">The sequence belongs to another slide.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The place is not in the sequence.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.FeatureNotSupportedException">The structure of the timing is not canonical.</exception>
    public void MoveTo(AnimationSequence sequence, int index)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        SequenceTimeNode source = SequenceNode() ?? throw Removed();
        if (!ReferenceEquals(sequence.Timing, _timing))
        {
            throw new ArgumentException("The sequence belongs to another slide.", nameof(sequence));
        }

        bool isSame = ReferenceEquals(sequence.Node, source);
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, sequence.Effects.Count - (isSame ? 1 : 0));
        _timing.ThrowIfNotCanonical();
        var groups = new GroupBuilder(source);
        int old = groups.IndexOf(Node);
        if (isSame && old == index)
        {
            return;
        }

        using var batch = ChangeBatch.Begin(_timing);
        GroupBuilder.Entry entry = groups.Entries[old];
        groups.Entries.RemoveAt(old);
        if (isSame)
        {
            groups.Entries.Insert(index, entry);
            groups.Apply();
            return;
        }

        groups.Apply();
        var others = new GroupBuilder(sequence.GetOrAddNode());
        others.Entries.Insert(index, entry);
        others.Apply();
    }
}
