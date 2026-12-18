// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Formatting;

/// <summary>
/// The fill overlay effect of a shape (<c>a:fillOverlay</c>, FR-FMT-128, SR-FMT-063): a fill painted over the shape's fill box with
/// a blend mode. The image-effect twin inside <c>a:blip</c> is a separate record.
/// </summary>
/// <param name="Fill">The overlay fill (the fill child of <c>a:fillOverlay</c>): any of the six fill kinds.</param>
/// <param name="Blend">How the overlay combines with what is below (<c>blend</c>, required in the schema).</param>
public sealed record FillOverlay(Fill Fill, BlendMode Blend)
{
    private readonly Fill _fill = EffectArgument.NotNull(Fill, nameof(Fill));

    /// <summary>Gets the overlay fill.</summary>
    /// <exception cref="System.ArgumentNullException">The value assigned in a <see langword="with"/> expression is <see langword="null"/>.</exception>
    public Fill Fill
    {
        get => _fill;
        init => _fill = EffectArgument.NotNull(value, nameof(value));
    }
}

/// <summary>The five blend modes of <c>ST_BlendMode</c> used by the fill overlay (FR-FMT-128, SR-FMT-063).</summary>
public enum BlendMode
{
    /// <summary>The overlay covers what is below (<c>over</c>).</summary>
    Over,

    /// <summary>The overlay multiplies what is below (<c>mult</c>).</summary>
    Multiply,

    /// <summary>The overlay is screened with what is below (<c>screen</c>).</summary>
    Screen,

    /// <summary>The darker of overlay and below is kept (<c>darken</c>).</summary>
    Darken,

    /// <summary>The lighter of overlay and below is kept (<c>lighten</c>).</summary>
    Lighten,
}
