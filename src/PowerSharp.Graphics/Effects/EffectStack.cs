// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Graphics.Effects;

#pragma warning disable CA1711 // The name is the one of spec 03 section 4.5; the type is an ordered list of effects, not a System.Collections.Stack.
/// <summary>
/// The ordered, immutable list of image-space effects of a layer (spec 03 section 4.5, FR-DLS-043).
/// </summary>
/// <remarks>
/// <para>
/// The stack keeps the effects in the order they were given and compares by that order and the value of every effect, so
/// two stacks with the same effects in a different order are not equal. The order does not decide how the effects compose:
/// the composition order of spec 03 section 4.5 is fixed by effect kind (FR-DLS-041), whatever the order in the stack.
/// </para>
/// <para>
/// A stack may hold several effects of one kind; each effect is validated by its own constructor, so a stack needs only
/// non-null elements. Use <see cref="Empty"/> or <see langword="null"/> for a layer without effects; they are equivalent for
/// <see cref="Layers.LayerParams.IsPassThrough"/>. A stack is immutable and can be shared by any number of layers and read from any number of threads.
/// </para>
/// </remarks>
public sealed class EffectStack : IReadOnlyList<Effect>, IEquatable<EffectStack>
{
    private readonly Effect[] _effects;

    private EffectStack(Effect[] effects)
    {
        _effects = effects;
    }

    /// <summary>Gets the stack without effects.</summary>
    public static EffectStack Empty { get; } = new EffectStack([]);

    /// <summary>Gets the number of effects.</summary>
    public int Count => _effects.Length;

    /// <summary>Gets a value that tells whether the stack holds no effect.</summary>
    public bool IsEmpty => _effects.Length == 0;

    /// <summary>Gets the effect at a position; position 0 is the first effect that was given.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public Effect this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_effects.Length, nameof(index));
            return _effects[index];
        }
    }

    /// <summary>Creates a stack from effects; the stack keeps its own copy of the list.</summary>
    /// <param name="effects">The effects in order; an empty list gives <see cref="Empty"/>.</param>
    /// <returns>The stack.</returns>
    /// <exception cref="ArgumentException">An element of <paramref name="effects"/> is <see langword="null"/>.</exception>
    public static EffectStack Create(params ReadOnlySpan<Effect> effects)
    {
        if (effects.IsEmpty)
        {
            return Empty;
        }

        for (int i = 0; i < effects.Length; i++)
        {
            RequireNotNull(effects[i], i, nameof(effects));
        }

        return new EffectStack(effects.ToArray());
    }

    /// <summary>Creates a stack from effects; the stack keeps its own copy of the list.</summary>
    /// <param name="effects">The effects in order; an empty sequence gives <see cref="Empty"/>.</param>
    /// <returns>The stack.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effects"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An element of <paramref name="effects"/> is <see langword="null"/>.</exception>
    public static EffectStack Create(IEnumerable<Effect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        var list = new List<Effect>(effects);
        for (int i = 0; i < list.Count; i++)
        {
            RequireNotNull(list[i], i, nameof(effects));
        }

        return list.Count == 0 ? Empty : new EffectStack(list.ToArray());
    }

    /// <summary>Tells whether two stacks hold the same effects in the same order.</summary>
    /// <param name="left">The first stack, or <see langword="null"/>.</param>
    /// <param name="right">The second stack, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public static bool operator ==(EffectStack? left, EffectStack? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two stacks differ.</summary>
    /// <param name="left">The first stack, or <see langword="null"/>.</param>
    /// <param name="right">The second stack, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the stacks are not equal.</returns>
    public static bool operator !=(EffectStack? left, EffectStack? right)
    {
        return !(left == right);
    }

    /// <summary>Creates a stack with one more effect after the effects of this stack.</summary>
    /// <param name="effect">The effect to add.</param>
    /// <returns>A new stack; this stack does not change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
    public EffectStack Add(Effect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var effects = new Effect[_effects.Length + 1];
        _effects.CopyTo(effects, 0);
        effects[^1] = effect;
        return new EffectStack(effects);
    }

    /// <summary>Gets the effects in order as a read-only view.</summary>
    /// <returns>A span over the effects of the stack; it is empty for <see cref="Empty"/>.</returns>
    public ReadOnlySpan<Effect> AsSpan()
    {
        return _effects;
    }

    /// <inheritdoc />
    public IEnumerator<Effect> GetEnumerator()
    {
        return ((IEnumerable<Effect>)_effects).GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc />
    public bool Equals(EffectStack? other)
    {
        if (other is null)
        {
            return false;
        }

        return ReferenceEquals(this, other) || _effects.AsSpan().SequenceEqual(other._effects);
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is EffectStack other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_effects.Length);
        foreach (Effect effect in _effects)
        {
            hash.Add(effect);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the stack with the invariant culture.</summary>
    /// <returns>For example <c>EffectStack [GlowEffect color (1, 0, 0, 1), radius 4; SoftEdgeEffect radius 2]</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder("EffectStack [");
        for (int i = 0; i < _effects.Length; i++)
        {
            if (i > 0)
            {
                text.Append("; ");
            }

            text.Append(_effects[i].ToString());
        }

        return text.Append(']').ToString();
    }

    private static void RequireNotNull(Effect? effect, int index, string paramName)
    {
        if (effect is null)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The effect at position {index} is null."), paramName);
        }
    }
}
