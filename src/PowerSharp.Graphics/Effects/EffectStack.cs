// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Graphics.Effects;

#pragma warning disable CA1711 // The name is the one of spec 03 section 4.5; the type is an ordered list of effects, not a System.Collections.Stack.
/// <summary>
/// The ordered, immutable list of image-space effects of a layer (spec 03 section 4.5, FR-DLS-043).
/// </summary>
/// <remarks>
/// This is the minimal form that <see cref="Layers.LayerParams.Effects"/> needs; the effect primitives and the validated list
/// are added by T03.05.02, which replaces the internal constructor with the real factory. Until then no non-empty stack is
/// available to callers outside this assembly.
/// </remarks>
public sealed class EffectStack : IEquatable<EffectStack>
{
    private EffectStack(int count)
    {
        Count = count;
    }

    /// <summary>Gets the stack without effects.</summary>
    public static EffectStack Empty { get; } = new EffectStack(0);

    /// <summary>Gets the number of effects.</summary>
    public int Count { get; }

    /// <summary>Gets a value that tells whether the stack holds no effect.</summary>
    public bool IsEmpty => Count == 0;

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

    /// <inheritdoc />
    public bool Equals(EffectStack? other)
    {
        return other is not null && Count == other.Count;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj)
    {
        return obj is EffectStack other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        return Count;
    }

    // Placeholder factory for the tests of this assembly until the effect primitives of T03.05.02 exist.
    internal static EffectStack CreatePlaceholder(int count)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(count);
        return count == 0 ? Empty : new EffectStack(count);
    }
}
