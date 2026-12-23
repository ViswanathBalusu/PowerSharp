// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Layers;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Rendering.Scene;

/// <summary>Opens the layer of the effects of a shape, picture or group around everything that the element draws (FR-SCN-180, FR-SCN-184).</summary>
internal sealed class EffectLayerEmitter : IElementWrapper
{
    /// <summary>What glyphs and joins can reach beyond the measured area, in points.</summary>
    private const float Margin = 18;

    public void Open(ElementContext element)
    {
        if (element.Shape is Table)
        {
            // The text of cells is outside of the layer, so the part that draws the table opens the scope.
            return;
        }

        EffectProperties effects = element.Format.Effects.Value;
        if (element.Shape is GroupShape)
        {
            _ = EffectScope.ToList(element.Page, effects, element.Ref);
            _ = GetScope(element, () => GetGroupArea(element)).Open(EffectScope.OfGroup(effects), hasBounds: false);
            return;
        }

        EffectList list = FillOverlayEmitter.WithoutOwn(element.Shape, EffectScope.ToList(element.Page, effects, element.Ref));
        if (list.IsEmpty)
        {
            return;
        }

        if (!HasText(element))
        {
            _ = GetScope(element, () => GetArea(element)).Open(list, StaysInside(element));
            return;
        }

        List<LayerParams?> layers = GetLayers(element, list);
        for (int i = layers.Count - 1; i > 0; i--)
        {
            Push(element, layers[i]);
        }
    }

    /// <inheritdoc/>
    public void OpenShape(ElementContext element)
    {
        // Without text there is no other layer than those around everything.
        if (element.Shape is AutoShape && HasText(element) && !IsTextOnly(element))
        {
            EffectList list = FillOverlayEmitter.WithoutOwn(element.Shape, EffectDagMapper.ToList(element.Format.Effects.Value));
            if (!list.IsEmpty)
            {
                Push(element, GetLayers(element, list)[0]);
            }
        }
    }

    private static void Push(ElementContext element, LayerParams? layer)
    {
        if (layer is { } visible)
        {
            element.Builder.PushLayer(visible);
        }
    }

    /// <summary>
    /// Gets the layers of a shape with text, the first of them around its fill and line. Measured: a shape without both shows the outer shadow, unless
    /// it is scaled, and the reflection of its text, and no other effect.
    /// </summary>
    private static List<LayerParams?> GetLayers(ElementContext element, EffectList list)
    {
        if (IsTextOnly(element))
        {
            list = new EffectList(OuterShadow: list.OuterShadow is { } shadow && !EffectLayerPlanner.IsAnchored(shadow) ? shadow : null, Reflection: list.Reflection);
        }

        return GetScope(element, () => GetArea(element)).GetLayers(EffectLayerPlanner.Plan(list, hasText: true), hasBounds: false);
    }

    private static bool IsTextOnly(ElementContext element)
    {
        return element.Format.Fill.Value is NoFill && !element.Format.Line.IsVisible && !SlideImageEmitter.IsSlideImage(element);
    }

    private static bool HasText(ElementContext element)
    {
        return element.Shape is AutoShape && element.TextBody is { } body && PlaceholderFilter.HasContent(body);
    }

    private static EffectScope GetScope(ElementContext element, Func<(RectangleF Bounds, RectangleF Drawn)> measure)
    {
        var placement = new EffectPlacement(element.Transform, element.Size, GetOutset(element));
        return new EffectScope(element.Page, placement, () => element.Outline.Boundary, element.Ref) { Measure = measure };
    }

    /// <summary>Gets the area of the children, whose own effects belong to it.</summary>
    private static (RectangleF Bounds, RectangleF Drawn) GetGroupArea(ElementContext element)
    {
        RectangleF drawn = VisualBounds.GetGroupContent(element);
        return (drawn.Inflate(Margin, Margin), drawn);
    }

    /// <summary>Gets the area of the shape with its line, its arrowheads and its text.</summary>
    private static (RectangleF Bounds, RectangleF Drawn) GetArea(ElementContext element)
    {
        RectangleF drawn = VisualBounds.GetContent(element);
        if (HasText(element) && TextBodyEmitter.GetBounds(element) is { } text)
        {
            drawn = VisualBounds.Unite(drawn, text);
        }

        return (drawn.Inflate(Margin, Margin), drawn);
    }

    /// <summary>
    /// Tells whether the content is the outline alone. Text and arrowheads can leave their shape and contributors draw what they want.
    /// </summary>
    private static bool StaysInside(ElementContext element)
    {
        return element.Shape is AutoShape or Connector or PictureFrame
            && !HasArrowhead(element.Line)
            && !(ThreeDEmitter.GetContourReach(element) > 0)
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
        return element.Shape is PictureFrame && !ThreeDEmitter.HasBevel(element) ? width : line.Alignment == PenAlignment.Inset ? 0 : width / 2;
    }
}
