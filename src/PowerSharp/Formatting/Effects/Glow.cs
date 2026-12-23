// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// The glow effect of a shape (<c>a:glow</c>, FR-FMT-124, SR-FMT-064): a blurred halo of one color around the shape.
/// </summary>
/// <remarks>The color is a declared <see cref="ColorSpec"/> with its ordered transforms, never a resolved value (IR-FMT-006).</remarks>
/// <param name="Color">The declared color of the halo (the color child of <c>a:glow</c>).</param>
/// <param name="Radius">The radius of the halo (<c>rad</c>, <c>ST_PositiveCoordinate</c>, default 0).</param>
public sealed record Glow(ColorSpec Color, Length Radius = default)
{
    private readonly ColorSpec _color = EffectArgument.NotNull(Color, nameof(Color));

    /// <summary>Gets the declared color of the halo.</summary>
    /// <exception cref="System.ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:glow</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init => _color = EffectArgument.NotNull(value, nameof(value));
    }
}
