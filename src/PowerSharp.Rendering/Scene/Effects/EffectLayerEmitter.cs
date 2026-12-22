// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formatting;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>Opens the layer of the effects of a shape, picture or group around everything that the element draws (FR-SCN-180, FR-SCN-184).</summary>
internal sealed class EffectLayerEmitter : IElementWrapper
{
    public void Open(ElementContext element)
    {
        if (element.Shape is Table)
        {
            // The text of cells is outside of the layer, so the part that draws the table opens the scope.
            return;
        }

        EffectProperties effects = element.Format.Effects.Value;
        _ = element.Shape is GroupShape
            ? EffectScope.Open(element, EffectScope.OfGroup(effects))
            : EffectScope.Open(element, FillOverlayEmitter.IsDrawnWithFill(element.Shape) ? EffectScope.WithoutOverlay(effects) : effects, GetOutset(element), StaysInside(element));
    }

    /// <summary>
    /// Tells whether the content is the outline alone. Text and arrowheads can leave their shape and contributors draw what they want.
    /// </summary>
    private static bool StaysInside(ElementContext element)
    {
        return element.Shape is AutoShape or Connector or PictureFrame
            && (element.TextBody is not { } body || !PlaceholderFilter.HasContent(body))
            && !HasArrowhead(element.Line)
            && StaysInside(element.Outline);
    }

    private static bool HasArrowhead(LineProperties line)
    {
        return (line.Head ?? LineDefaults.End).Type != LineEndType.None || (line.Tail ?? LineDefaults.End).Type != LineEndType.None;
    }

    /// <summary>Tells whether no path leaves the box; callouts, for example, do.</summary>
    private static bool StaysInside(ShapeOutline outline)
    {
        const float Tolerance = 0.01f;
        foreach (ShapePath path in outline.Paths)
        {
            RectangleF bounds = path.Path.IsEmpty ? default : path.Path.Bounds;
            if (bounds.X < -Tolerance
                || bounds.Y < -Tolerance
                || bounds.X + bounds.Width > outline.Size.Width + Tolerance
                || bounds.Y + bounds.Height > outline.Size.Height + Tolerance)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Gets how far the line reaches beyond the box: half of its width, for a picture all of it.</summary>
    private static float GetOutset(ElementContext element)
    {
        LineProperties line = element.Line;
        if (!element.Format.Line.IsVisible || line.Width is not { } declared)
        {
            return 0;
        }

        float width = Math.Max(declared.ToPagePoints(), 0);
        return element.Shape is PictureFrame ? width : line.Alignment == PenAlignment.Inset ? 0 : width / 2;
    }
}
