// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paths;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the fill overlay and the inner shadow of shapes and pictures (FR-SCN-181, <c>a:fillOverlay</c>, <c>a:innerShdw</c>).</summary>
/// <remarks>
/// Measured in PowerPoint: the overlay is a second fill, laid out as the first one, that is blended with it alone. The line and the text are above it
/// and keep their colors. It fills the whole geometry, transparent parts of the first fill too; without a first fill there is none.
/// An inner shadow is that of the fill too: the line above it keeps its color, and a shape without a fill has none.
/// </remarks>
internal static class FillOverlayEmitter
{
    /// <summary>Gets the effects without those that are drawn with the fill.</summary>
    internal static EffectList WithoutOwn(Shape shape, EffectList effects)
    {
        return IsDrawnWithFill(shape) ? effects with { FillOverlay = null, InnerShadow = null } : effects;
    }

    /// <summary>Tells whether the overlay and the inner shadow of a shape are drawn with its fill and are not effects of its layer.</summary>
    private static bool IsDrawnWithFill(Shape shape)
    {
        return shape is AutoShape or Connector or PictureFrame;
    }

    /// <summary>Draws a fill and, when the element has one, the overlay above it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="drawFill">Draws the fill.</param>
    /// <param name="drawOverlay">Draws the fill of the overlay in the same geometry.</param>
    internal static void Draw(ElementContext element, Action drawFill, Action<Fill> drawOverlay)
    {
        EffectList effects = IsDrawnWithFill(element.Shape) ? EffectDagMapper.ToList(element.Format.Effects.Value) : EffectList.Empty;
        if (effects.FillOverlay is not { Fill: not (NoFill or GroupFill) } overlay)
        {
            DrawShaded(element, effects.InnerShadow, drawFill);
            return;
        }

        DisplayListBuilder builder = element.Builder;
        using BuilderScope both = builder.Layer(new LayerParams(1, isolated: true));
        DrawShaded(element, effects.InnerShadow, drawFill);
        using BuilderScope blended = builder.Layer(new LayerParams(1, EffectStackMapper.MapOverlay(overlay.Blend), isolated: true));
        drawOverlay(overlay.Fill);
    }

    /// <summary>Draws a fill with its inner shadow.</summary>
    private static void DrawShaded(ElementContext element, InnerShadow? shadow, Action drawFill)
    {
        using var layer = EmissionScope.Open(element.Builder);
        if (shadow is not null)
        {
            Path outline = PathTransform.Transform(element.Outline.Whole, element.Transform);
            var placement = new EffectPlacement(element.Transform, element.Size, 0) { PageContent = outline.IsEmpty ? null : outline.Bounds };
            _ = new EffectScope(element.Page, placement, () => element.Outline.Boundary, element.Ref).Open(new EffectList(InnerShadow: shadow), hasBounds: true);
        }

        drawFill();
    }
}
