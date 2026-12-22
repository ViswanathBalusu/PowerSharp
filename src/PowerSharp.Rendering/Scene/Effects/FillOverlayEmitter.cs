// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Pictures;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the fill overlay of shapes and pictures (FR-SCN-181, <c>a:fillOverlay</c>).</summary>
/// <remarks>
/// Measured in PowerPoint: the overlay is a second fill, laid out as the first one, that is blended with it alone. The line and the text are above it
/// and keep their colors. It fills the whole geometry, transparent parts of the first fill too; without a first fill there is none.
/// </remarks>
internal static class FillOverlayEmitter
{
    /// <summary>Tells whether the overlay of a shape is drawn with its fill and is not an effect of its layer.</summary>
    internal static bool IsDrawnWithFill(Shape shape)
    {
        return shape is AutoShape or Connector or PictureFrame;
    }

    /// <summary>Draws a fill and, when the element has one, the overlay above it.</summary>
    /// <param name="element">The element.</param>
    /// <param name="drawFill">Draws the fill.</param>
    /// <param name="drawOverlay">Draws the fill of the overlay in the same geometry.</param>
    internal static void Draw(ElementContext element, Action drawFill, Action<Fill> drawOverlay)
    {
        if (!IsDrawnWithFill(element.Shape) || element.Format.Effects.Value is not EffectList { FillOverlay: { Fill: not (NoFill or GroupFill) } overlay })
        {
            drawFill();
            return;
        }

        DisplayListBuilder builder = element.Builder;
        using BuilderScope both = builder.Layer(new LayerParams(1, isolated: true));
        drawFill();
        using BuilderScope blended = builder.Layer(new LayerParams(1, EffectStackMapper.MapOverlay(overlay.Blend), isolated: true));
        drawOverlay(overlay.Fill);
    }
}