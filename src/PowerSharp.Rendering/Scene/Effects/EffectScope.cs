// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Effects;
using PowerSharp.Graphics.Layers;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Themes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Opens the one layer that carries the effects of an owner: a shape, a picture, a group, a table or the background of a page (FR-SCN-180,
/// FR-SCN-184). The caller closes it after the content.
/// </summary>
/// <remarks>
/// What belongs to the layer, as PowerPoint draws it: fill, text and line of a shape; image, fill and line of a picture; all children of a group with
/// their own effects; the cell fills and borders of a table, but not the text of its cells; the fill of a background.
/// </remarks>
/// <param name="Page">The page.</param>
/// <param name="Placement">Where the content lies on the page.</param>
/// <param name="Boundary">The outline of the content in the space of its box, which bounds the gradient of an overlay that follows the shape.</param>
/// <param name="Ref">The canonical ref of the owner.</param>
internal readonly record struct EffectScope(PageBuildState Page, EffectPlacement Placement, Func<Path> Boundary, string Ref)
{
    /// <summary>Gets the box of the reflection when it is not that of <see cref="Placement"/>.</summary>
    internal EffectPlacement? ReflectionPlacement { get; init; }

    /// <summary>Gets the effects that a group shows: PowerPoint ignores the inner shadow, the fill overlay and the preset shadow of a group.</summary>
    internal static EffectProperties OfGroup(EffectProperties effects)
    {
        return effects is EffectList list ? list with { InnerShadow = null, FillOverlay = null, PresetShadow = null } : effects;
    }

    /// <summary>Gets the effects without the fill overlay, which <see cref="FillOverlayEmitter"/> draws.</summary>
    internal static EffectProperties WithoutOverlay(EffectProperties effects)
    {
        return effects is EffectList { FillOverlay: not null } list ? list with { FillOverlay = null } : effects;
    }

    /// <summary>Opens the layer of an element, whose box holds the content.</summary>
    /// <param name="element">The element.</param>
    /// <param name="effects">Its effects.</param>
    /// <param name="outset">How far the content reaches beyond the box: half of the line.</param>
    /// <param name="staysInside">Whether nothing else leaves the box; its bounds are then the hint of the layer.</param>
    internal static bool Open(ElementContext element, EffectProperties effects, float outset = 0, bool staysInside = false)
    {
        var scope = new EffectScope(element.Page, new EffectPlacement(element.Transform, element.Size, outset), () => element.Outline.Boundary, element.Ref);
        return scope.Open(effects, staysInside);
    }

    /// <summary>Opens the layer.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="hasBounds">
    /// Whether the placement bounds the content, as effects are scaled around it and backends size the layer with it. Other layers have no hint and
    /// are measured by the backend.
    /// </param>
    /// <returns><see langword="false"/> when no effect is visible and nothing was opened.</returns>
    internal bool Open(EffectProperties effects, bool hasBounds)
    {
        if (effects is not EffectList list)
        {
            // The graph of effects is a task of milestone M4 (FR-SCN-183).
            Page.ReportOnce(DiagnosticDescriptors.EffectDagApproximated, Ref, Ref);
            return false;
        }

        if (list.IsEmpty)
        {
            return false;
        }

        EffectStack stack = EffectStackMapper.Map(list, Page.Colors.Theme, Placement, AddPaint, ReflectionPlacement);
        if (stack.IsEmpty)
        {
            return false;
        }

        Page.Builder.PushLayer(new LayerParams(1, isolated: true, effects: stack, bounds: hasBounds ? Placement.GetBounds() : null));
        return true;
    }

    /// <summary>The paint of an overlay is measured on the page, as the layer is.</summary>
    private PaintId? AddPaint(Fill fill)
    {
        EffectiveTheme colors = Page.Colors.Theme;
        Paint? paint = fill switch
        {
            SolidFill solid => SolidPaintMapper.Map(solid.Color, colors),
            GradientFill gradient => MapGradient(gradient, colors),
            PatternFill pattern => PatternPaintMapper.Map(pattern, Page, colors, Matrix3x2.Identity, role: PaintRole.Effect),
            _ => null,
        };
        return paint is null ? null : Page.Builder.AddPaint(paint);
    }

    private Paint? MapGradient(GradientFill gradient, EffectiveTheme colors)
    {
        if (GradientStopMapper.Map(gradient, colors) is not { } stops)
        {
            return null;
        }

        if (stops.IsSolid)
        {
            return new SolidPaint(stops[0].Color);
        }

        EffectScope scope = this;
        var rotation = new FillRotation(Placement.Size, Placement.Transform, Matrix3x2.Identity);
        return gradient.Shading is PathShading shading
            ? PathGradientMapper.Map(gradient, shading, stops, rotation with { Outline = scope.Boundary() }, ShapeGradientForm.Outline, scope.Page.Builder.AddPath)
            : LinearGradientMapper.Map(gradient, stops, rotation);
    }
}