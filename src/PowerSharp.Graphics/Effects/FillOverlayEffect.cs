// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Resources;

namespace PowerSharp.Graphics.Effects;

/// <summary>
/// A paint blended over the content within the content's alpha (spec 03 section 4.5, FR-DLS-043).
/// </summary>
/// <remarks>The paint is a resource of the display list; the effect holds its ID, which is a position in the paint table and is checked only for not being negative.</remarks>
public sealed record FillOverlayEffect : Effect
{
    /// <summary>Creates a fill overlay and validates every value.</summary>
    /// <param name="paint">The paint that is blended over the content; its index is not negative.</param>
    /// <param name="blend">The blend mode of the paint against the content.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="paint"/> has a negative index, or <paramref name="blend"/> is not defined.</exception>
    public FillOverlayEffect(PaintId paint, BlendMode blend = BlendMode.Normal)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(paint.Index, nameof(paint));
        EffectChecks.RequireDefined(blend, nameof(blend));
        Paint = paint;
        Blend = blend;
    }

    /// <summary>Gets the paint that is blended over the content.</summary>
    public PaintId Paint { get; }

    /// <summary>Gets the blend mode of the paint against the content.</summary>
    public BlendMode Blend { get; }

    /// <inheritdoc/>
    public override EffectKind Kind => EffectKind.FillOverlay;

    /// <summary>Formats the effect with the invariant culture.</summary>
    /// <returns>For example <c>FillOverlayEffect paint 3, Multiply</c>.</returns>
    public override string ToString()
    {
        return string.Create(CultureInfo.InvariantCulture, $"FillOverlayEffect paint {Paint.Index}, {Blend}");
    }
}
