// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;

namespace PowerSharp.Graphics.Effects;

/// <summary>The role of one pass of an <see cref="EffectCompositionPlan"/> (spec 03 section 4.5, FR-DLS-041).</summary>
public enum EffectPassStage
{
    /// <summary>The effect changes the content before anything is composited: soft edge, blur, inner shadow and fill overlay. Filters run in plan order, each on the result of the previous one.</summary>
    ContentFilter = 0,

    /// <summary>The effect produces an output layer composited below the filtered content: reflection, outer shadow and glow. Output layers are drawn in plan order, bottom to top.</summary>
    OutputLayer = 1,

    /// <summary>The content itself, after the content filters, drawn on top of the output layers. It has no effect.</summary>
    Content = 2,
}

/// <summary>One pass of an <see cref="EffectCompositionPlan"/>: an effect together with the role it plays, or the content itself.</summary>
public sealed record EffectPass
{
    internal EffectPass(EffectPassStage stage, Effect? effect)
    {
        Stage = stage;
        Effect = effect;
    }

    /// <summary>Gets the role of the pass.</summary>
    public EffectPassStage Stage { get; }

    /// <summary>Gets the effect of the pass, or <see langword="null"/> for the <see cref="EffectPassStage.Content"/> pass.</summary>
    public Effect? Effect { get; }

    /// <summary>Gets a value that tells whether the pass draws the content itself.</summary>
    public bool IsContent => Stage == EffectPassStage.Content;
}

/// <summary>
/// The fixed order in which the effects of an <see cref="EffectStack"/> are applied to the content of a layer (spec 03 section 4.5,
/// FR-DLS-041): a list of passes that does not depend on the order of the effects in the stack.
/// </summary>
/// <remarks>
/// <para>
/// The plan starts with the content filters in the order soft edge, blur, inner shadow, fill overlay: each takes the content as the
/// previous one left it. It continues with the output layers bottom to top in the order reflection, outer shadow, glow, and ends
/// with the content, which is always present, so a plan for an empty stack has exactly one pass. Effects that the stack does not hold
/// are omitted.
/// </para>
/// <para>
/// The order is the data table <c>s_order</c> in this type, the only place to change when the calibration renders of chapter 10
/// (RR-FMT-032) require another order; nothing else in the library assumes the order of the passes. When a stack holds several effects
/// of one kind, all of them get a pass at the slot of their kind and keep the relative order they have in the stack.
/// </para>
/// <para>A plan is immutable and compares by value; it can be shared and read from any number of threads.</para>
/// </remarks>
public sealed class EffectCompositionPlan : IReadOnlyList<EffectPass>, IEquatable<EffectCompositionPlan>
{
    // The composition order of spec 03 section 4.5, one row per slot; a null kind is the content. This is the one table to change
    // when chapter 10 refines the order.
    private static readonly (EffectKind? Kind, EffectPassStage Stage)[] s_order =
    [
        (EffectKind.SoftEdge, EffectPassStage.ContentFilter),
        (EffectKind.Blur, EffectPassStage.ContentFilter),
        (EffectKind.InnerShadow, EffectPassStage.ContentFilter),
        (EffectKind.FillOverlay, EffectPassStage.ContentFilter),
        (EffectKind.Reflection, EffectPassStage.OutputLayer),
        (EffectKind.OuterShadow, EffectPassStage.OutputLayer),
        (EffectKind.Glow, EffectPassStage.OutputLayer),
        (null, EffectPassStage.Content),
    ];

    private readonly EffectPass[] _passes;

    private EffectCompositionPlan(EffectPass[] passes)
    {
        _passes = passes;
    }

    /// <summary>Gets the number of passes, including the content pass.</summary>
    public int Count => _passes.Length;

    /// <summary>Gets a value that tells whether the plan has only the content pass.</summary>
    public bool IsContentOnly => _passes.Length == 1;

    /// <summary>Gets a pass; pass 0 is the first to run.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <returns>The pass.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public EffectPass this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_passes.Length, nameof(index));
            return _passes[index];
        }
    }

    /// <summary>Tells whether two plans have the same passes in the same order.</summary>
    /// <param name="left">The first plan, or <see langword="null"/>.</param>
    /// <param name="right">The second plan, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public static bool operator ==(EffectCompositionPlan? left, EffectCompositionPlan? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two plans differ.</summary>
    /// <param name="left">The first plan, or <see langword="null"/>.</param>
    /// <param name="right">The second plan, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the plans are not equal.</returns>
    public static bool operator !=(EffectCompositionPlan? left, EffectCompositionPlan? right)
    {
        return !(left == right);
    }

    /// <summary>Creates the plan for a stack of effects.</summary>
    /// <param name="stack">The effects in any order, or <see langword="null"/> for none.</param>
    /// <returns>The passes in composition order; the content pass is always the last one.</returns>
    public static EffectCompositionPlan Create(EffectStack? stack)
    {
        ReadOnlySpan<Effect> effects = stack is null ? ReadOnlySpan<Effect>.Empty : stack.AsSpan();
        var passes = new List<EffectPass>(effects.Length + 1);
        foreach ((EffectKind? kind, EffectPassStage stage) in s_order)
        {
            if (kind is null)
            {
                passes.Add(new EffectPass(stage, null));
                continue;
            }

            foreach (Effect effect in effects)
            {
                if (effect.Kind == kind)
                {
                    passes.Add(new EffectPass(stage, effect));
                }
            }
        }

        return new EffectCompositionPlan(passes.ToArray());
    }

    /// <summary>Gets the passes in order as a read-only view.</summary>
    /// <returns>A span over the passes; it holds at least the content pass.</returns>
    public ReadOnlySpan<EffectPass> AsSpan()
    {
        return _passes;
    }

    /// <inheritdoc />
    public IEnumerator<EffectPass> GetEnumerator()
    {
        return ((IEnumerable<EffectPass>)_passes).GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc />
    public bool Equals(EffectCompositionPlan? other)
    {
        if (other is null)
        {
            return false;
        }

        return ReferenceEquals(this, other) || _passes.AsSpan().SequenceEqual(other._passes);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is EffectCompositionPlan other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_passes.Length);
        foreach (EffectPass pass in _passes)
        {
            hash.Add(pass);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the plan with the invariant culture.</summary>
    /// <returns>For example <c>EffectCompositionPlan [SoftEdgeEffect radius 2; GlowEffect color (1, 0, 0, 1), radius 4; content]</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder("EffectCompositionPlan [");
        for (int i = 0; i < _passes.Length; i++)
        {
            if (i > 0)
            {
                text.Append("; ");
            }

            text.Append(_passes[i].Effect?.ToString() ?? "content");
        }

        return text.Append(']').ToString();
    }
}
