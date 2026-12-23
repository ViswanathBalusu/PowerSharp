// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Formatting;

/// <summary>
/// A fill of one declared color (<c>a:solidFill</c>, FR-FMT-002). The color is a <see cref="ColorSpec"/> with its ordered
/// transforms, never a resolved RGB value (IR-FMT-006). Two solid fills are equal when their color specs are equal.
/// </summary>
/// <remarks>Maps to <c>a:solidFill</c> (ECMA-376 Part 1, DrawingML and PresentationML).</remarks>
public sealed record SolidFill : Fill
{
    private readonly ColorSpec _color;

    /// <summary>Initializes a solid fill.</summary>
    /// <param name="color">The declared color with its ordered transforms.</param>
    /// <exception cref="ArgumentNullException"><paramref name="color"/> is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:solidFill</c> (ECMA-376 Part 1).</remarks>
    public SolidFill(ColorSpec color)
    {
        ArgumentNullException.ThrowIfNull(color);
        _color = color;
    }

    /// <summary>Gets the declared color.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    /// <remarks>Part of the mapping of <c>a:solidFill</c> (ECMA-376 Part 1).</remarks>
    public ColorSpec Color
    {
        get => _color;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _color = value;
        }
    }

    /// <summary>Deconstructs the fill into its color.</summary>
    /// <param name="color">The declared color.</param>
    /// <remarks>Part of the mapping of <c>a:solidFill</c> (ECMA-376 Part 1).</remarks>
    public void Deconstruct(out ColorSpec color)
    {
        color = _color;
    }
}
