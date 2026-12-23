// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Themes;
using EffectBounds = PowerSharp.Graphics.Effects.EffectBounds;

namespace PowerSharp.Rendering.Scene;

/// <summary>Divides the effects of an owner into nested layers, as PowerPoint composes them (T10.10.05, spec 10 section 6.12).</summary>
/// <remarks>
/// Measured: soft edge, blur and glow work on the fill and the line of a shape and not on its text. The glow is a part of what casts the outer
/// shadow, and both are parts of what is reflected. One layer computes every effect from the same content, so an effect that needs the result of
/// another one gets a layer around it.
/// </remarks>
internal static class EffectLayerPlanner
{
    /// <summary>Divides the effects.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="hasText">Whether the owner has text, which only the outer effects reach.</param>
    internal static EffectLayers Plan(EffectList effects, bool hasText = false)
    {
        EffectList inner = effects with { OuterShadow = null, PresetShadow = null, Reflection = null };
        var shadow = new EffectList(OuterShadow: effects.OuterShadow, PresetShadow: effects.PresetShadow);
        var outer = new List<EffectList>(2);
        if (!shadow.IsEmpty)
        {
            if (hasText || inner.Glow is not null)
            {
                outer.Add(shadow);
            }
            else
            {
                inner = inner with { OuterShadow = shadow.OuterShadow, PresetShadow = shadow.PresetShadow };
            }
        }

        if (effects.Reflection is { } reflection)
        {
            if (hasText || !shadow.IsEmpty || inner.Glow is not null)
            {
                outer.Add(new EffectList(Reflection: reflection));
            }
            else
            {
                inner = inner with { Reflection = reflection };
            }
        }

        return new EffectLayers(inner, outer);
    }

    /// <summary>Tells whether the result depends on the area of the content: when a copy is scaled, skewed or mirrored.</summary>
    internal static bool IsAnchored(EffectList list)
    {
        return list.Reflection is not null || list.PresetShadow is not null || (list.OuterShadow is { } shadow && IsAnchored(shadow));
    }

    /// <summary>Tells whether a shadow is scaled or skewed.</summary>
    internal static bool IsAnchored(OuterShadow shadow)
    {
        return !(shadow.ScaleX == Ratio.One && shadow.ScaleY == Ratio.One && shadow.SkewX == default && shadow.SkewY == default);
    }

    /// <summary>Gets the bounds of a content together with its effects.</summary>
    /// <param name="content">The bounds of the content on the page.</param>
    /// <param name="effects">The effects.</param>
    /// <param name="colors">The theme that resolves the colors.</param>
    /// <param name="placement">Where the owner lies.</param>
    internal static RectangleF GetBounds(RectangleF content, EffectList effects, EffectiveTheme colors, in EffectPlacement placement)
    {
        EffectLayers layers = Plan(effects);
        RectangleF bounds = EffectBounds.Compute(content, EffectStackMapper.Map(layers.Inner, colors, placement, static _ => null));
        foreach (EffectList layer in layers.Outer)
        {
            EffectPlacement around = placement with { PageContent = bounds, FadeArea = bounds };
            bounds = EffectBounds.Compute(bounds, EffectStackMapper.Map(layer, colors, around, static _ => null));
        }

        return bounds;
    }
}

/// <summary>The effects of an owner by layer.</summary>
/// <param name="Inner">The effects of the innermost layer: that of the fill and the line when the owner has text, otherwise of everything.</param>
/// <param name="Outer">The effects of the layers around it, from the inside to the outside.</param>
internal readonly record struct EffectLayers(EffectList Inner, IReadOnlyList<EffectList> Outer);
