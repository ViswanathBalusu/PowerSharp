// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Pictures;
using PowerSharp.Primitives;

namespace PowerSharp.Formatting;

/// <summary>
/// The preserved Office image layer of a blip (<c>a14:imgProps</c>, FR-FMT-054): the original image (<c>a14:imgLayer@r:embed</c>) and the
/// ordered picture corrections and artistic effects. It is exposed read-only and is only ever kept, removed or replaced as a whole
/// (spec 10 section 3 invariant 5). T10.03.06 adds the verbatim payload and the concrete <see cref="ImageLayerEffect"/> records.
/// </summary>
public sealed record ImageLayerInfo
{
    private readonly IReadOnlyList<ImageLayerEffect> _effects;

    /// <summary>Initializes an image layer.</summary>
    /// <param name="original">The original image the corrections apply to, or <see langword="null"/> when the file names none.</param>
    /// <param name="effects">The corrections and artistic effects in document order, or <see langword="null"/> for none. The list is copied.</param>
    /// <exception cref="ArgumentException"><paramref name="effects"/> has a <see langword="null"/> element.</exception>
    public ImageLayerInfo(ImageReference? original, IReadOnlyList<ImageLayerEffect>? effects = null)
    {
        Original = original;
        _effects = ValueLists.Copy(effects, nameof(effects));
    }

    /// <summary>Gets the original image of <c>a14:imgLayer@r:embed</c>, or <see langword="null"/>.</summary>
    public ImageReference? Original { get; init; }

    /// <summary>Gets the corrections and artistic effects in document order; empty when there are none.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The value assigned has a <see langword="null"/> element.</exception>
    public IReadOnlyList<ImageLayerEffect> Effects
    {
        get => _effects;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _effects = ValueLists.Copy(value, nameof(value));
        }
    }

    /// <summary>Tells whether another image layer has the same original image and the same effects in the same order.</summary>
    /// <param name="other">The layer to compare with.</param>
    /// <returns><see langword="true"/> when the layers are equal.</returns>
    public bool Equals(ImageLayerInfo? other)
    {
        return other is not null && Original.Equals(other.Original) && ValueLists.SequenceEqual(_effects, other._effects);
    }

    /// <summary>Gets a hash code over the members that <see cref="Equals(ImageLayerInfo)"/> compares.</summary>
    /// <returns>The hash code.</returns>
    public override int GetHashCode()
    {
        return HashCode.Combine(Original, ValueLists.GetHashCode(_effects));
    }

    private bool PrintMembers(System.Text.StringBuilder builder)
    {
        builder.Append("Original = ").Append(Original?.ToString() ?? "null").Append(", Effects = ").Append(_effects.Count);
        return true;
    }
}

/// <summary>
/// One picture correction or artistic effect of an <see cref="ImageLayerInfo"/> (<c>a14:imgEffect</c> and its children). The concrete
/// records (artistic effect, brightness and contrast, saturation, color temperature, sharpen and soften, background removal) derive from this
/// closed base in T10.03.06.
/// </summary>
[ModelHierarchy]
public abstract record ImageLayerEffect
{
    private protected ImageLayerEffect()
    {
    }
}
