// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Graphics.Images.Effects;

/// <summary>
/// The ordered, immutable chain of image effects of an <see cref="ImageResource"/> (spec 03 section 4.6, FR-DLS-052). The chain keeps
/// the effects in document order, because the effects apply one after the other.
/// </summary>
/// <remarks>
/// A chain compares by the order and the value of its effects. Use <see cref="Empty"/> or <see langword="null"/> for an image without
/// effects; <see cref="ImageResource"/> stores <see cref="Empty"/> for both. A chain can be shared by any number of images and read from
/// any number of threads.
/// </remarks>
public sealed class ImageEffectChain : IReadOnlyList<ImageEffect>, IEquatable<ImageEffectChain>
{
    private readonly ImageEffect[] _effects;

    private ImageEffectChain(ImageEffect[] effects)
    {
        _effects = effects;
        int depth = 0;
        foreach (ImageEffect effect in effects)
        {
            if (effect is AlphaModulateEffect modulate)
            {
                depth = Math.Max(depth, 1 + modulate.Content.NestingDepth);
            }
        }

        NestingDepth = depth;
    }

    /// <summary>Gets the chain without effects.</summary>
    public static ImageEffectChain Empty { get; } = new ImageEffectChain([]);

    /// <summary>Gets the number of effects.</summary>
    public int Count => _effects.Length;

    /// <summary>Gets the depth to which <see cref="AlphaModulateEffect"/> records contain one another: 0 for a chain without one, otherwise 1 plus the largest depth of their nested chains.</summary>
    internal int NestingDepth { get; }

    /// <summary>Gets a value that tells whether the chain holds no effect.</summary>
    public bool IsEmpty => _effects.Length == 0;

    /// <summary>Gets the effect at a position; position 0 is the first effect that was given.</summary>
    /// <param name="index">The zero-based position.</param>
    /// <returns>The effect.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public ImageEffect this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)_effects.Length, nameof(index));
            return _effects[index];
        }
    }

    /// <summary>Creates a chain from effects; the chain keeps its own copy of the list.</summary>
    /// <param name="effects">The effects in order; an empty list gives <see cref="Empty"/>.</param>
    /// <returns>The chain.</returns>
    /// <exception cref="ArgumentException">An element of <paramref name="effects"/> is <see langword="null"/>.</exception>
    public static ImageEffectChain Create(params ReadOnlySpan<ImageEffect> effects)
    {
        if (effects.IsEmpty)
        {
            return Empty;
        }

        for (int i = 0; i < effects.Length; i++)
        {
            RequireNotNull(effects[i], i, nameof(effects));
        }

        return new ImageEffectChain(effects.ToArray());
    }

    /// <summary>Creates a chain from effects; the chain keeps its own copy of the list.</summary>
    /// <param name="effects">The effects in order; an empty sequence gives <see cref="Empty"/>.</param>
    /// <returns>The chain.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effects"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">An element of <paramref name="effects"/> is <see langword="null"/>.</exception>
    public static ImageEffectChain Create(IEnumerable<ImageEffect> effects)
    {
        ArgumentNullException.ThrowIfNull(effects);
        var list = new List<ImageEffect>(effects);
        for (int i = 0; i < list.Count; i++)
        {
            RequireNotNull(list[i], i, nameof(effects));
        }

        return list.Count == 0 ? Empty : new ImageEffectChain(list.ToArray());
    }

    /// <summary>Tells whether two chains hold the same effects in the same order.</summary>
    /// <param name="left">The first chain, or <see langword="null"/>.</param>
    /// <param name="right">The second chain, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when both are equal.</returns>
    public static bool operator ==(ImageEffectChain? left, ImageEffectChain? right)
    {
        return left is null ? right is null : left.Equals(right);
    }

    /// <summary>Tells whether two chains differ.</summary>
    /// <param name="left">The first chain, or <see langword="null"/>.</param>
    /// <param name="right">The second chain, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the chains are not equal.</returns>
    public static bool operator !=(ImageEffectChain? left, ImageEffectChain? right)
    {
        return !(left == right);
    }

    /// <summary>Creates a chain with one more effect after the effects of this chain.</summary>
    /// <param name="effect">The effect to add.</param>
    /// <returns>A new chain; this chain does not change.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="effect"/> is <see langword="null"/>.</exception>
    public ImageEffectChain Add(ImageEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        var effects = new ImageEffect[_effects.Length + 1];
        _effects.CopyTo(effects, 0);
        effects[^1] = effect;
        return new ImageEffectChain(effects);
    }

    /// <summary>Gets the effects in order as a read-only view.</summary>
    /// <returns>A span over the effects of the chain; it is empty for <see cref="Empty"/>.</returns>
    public ReadOnlySpan<ImageEffect> AsSpan()
    {
        return _effects;
    }

    /// <inheritdoc />
    public IEnumerator<ImageEffect> GetEnumerator()
    {
        return ((IEnumerable<ImageEffect>)_effects).GetEnumerator();
    }

    /// <inheritdoc />
    IEnumerator IEnumerable.GetEnumerator()
    {
        return GetEnumerator();
    }

    /// <inheritdoc />
    public bool Equals(ImageEffectChain? other)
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
        return obj is ImageEffectChain other && Equals(other);
    }

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(_effects.Length);
        foreach (ImageEffect effect in _effects)
        {
            hash.Add(effect);
        }

        return hash.ToHashCode();
    }

    /// <summary>Formats the chain with the invariant culture.</summary>
    /// <returns>For example <c>ImageEffectChain [GrayscaleEffect; BiLevelEffect threshold 0.5]</c>.</returns>
    public override string ToString()
    {
        var text = new StringBuilder("ImageEffectChain [");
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

    private static void RequireNotNull(ImageEffect? effect, int index, string paramName)
    {
        if (effect is null)
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The image effect at position {index} is null."), paramName);
        }
    }
}
