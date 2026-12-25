// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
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
using CoreDiagnostics = PowerSharp.Diagnostics.DiagnosticDescriptors;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Opens the layers that carry the effects of an owner: a shape, a picture, a group, a table or the background of a page (FR-SCN-180,
/// FR-SCN-184). The caller closes them after the content. <see cref="EffectLayerPlanner"/> tells how many there are.
/// </summary>
/// <remarks>
/// What belongs to the layers, as PowerPoint draws it: fill, text and line of a shape, the text only to the outer ones; image, fill and line of a picture; all children of a group with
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

    /// <summary>
    /// Gets what measures the content when the placement does not bound it: the area that the layer has to hold and, inside it, the area that is
    /// drawn. It is asked for only when an effect depends on it.
    /// </summary>
    internal Func<(RectangleF Bounds, RectangleF Drawn)>? Measure { get; init; }

    /// <summary>Gets the effects that a group shows: PowerPoint ignores the inner shadow, the fill overlay and the preset shadow of a group.</summary>
    internal static EffectList OfGroup(EffectProperties effects)
    {
        return EffectDagMapper.ToList(effects) with { InnerShadow = null, FillOverlay = null, PresetShadow = null };
    }

    /// <summary>Opens the layers of an element, whose box holds the content.</summary>
    /// <param name="element">The element.</param>
    /// <param name="effects">Its effects.</param>
    /// <param name="outset">How far the content reaches beyond the box: half of the line.</param>
    /// <param name="staysInside">Whether nothing else leaves the box; its bounds are then the hint of the layer.</param>
    internal static bool Open(ElementContext element, EffectProperties effects, float outset = 0, bool staysInside = false)
    {
        var scope = new EffectScope(element.Page, new EffectPlacement(element.Transform, element.Size, outset), () => element.Outline.Boundary, element.Ref);
        return scope.Open(effects, staysInside);
    }

    /// <summary>Opens the layers.</summary>
    /// <param name="effects">The effects.</param>
    /// <param name="hasBounds">
    /// Whether the placement bounds the content, as effects are scaled around it and backends size the layer with it. Other layers have no hint and
    /// are measured by the backend.
    /// </param>
    /// <returns><see langword="false"/> when no effect is visible and nothing was opened.</returns>
    internal bool Open(EffectProperties effects, bool hasBounds)
    {
        EffectList list = ToList(Page, effects, Ref);
        if (list.IsEmpty)
        {
            return false;
        }

        List<LayerParams?> layers = GetLayers(EffectLayerPlanner.Plan(list), hasBounds);
        bool isOpened = false;
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            if (layers[i] is { } layer)
            {
                Page.Builder.PushLayer(layer);
                isOpened = true;
            }
        }

        return isOpened;
    }

    /// <summary>Gets the effects as a list and reports a graph that a list does not draw exactly (FR-FMT-130), and one of which the list is only a part (FR-SCN-183).</summary>
    internal static EffectList ToList(PageBuildState page, EffectProperties effects, string elementRef)
    {
        LinearizedEffects linear = EffectDagMapper.Linearize(effects);
        if (!linear.IsExact)
        {
            page.ReportOnce(CoreDiagnostics.EffectDAGRenderedApproximately, elementRef, elementRef);
        }

        if (!linear.IsLinear)
        {
            page.ReportOnce(DiagnosticDescriptors.EffectDagApproximated, elementRef, elementRef);
        }

        return linear.Effects;
    }

    /// <summary>Gets the layers from the inside to the outside, with <see langword="null"/> for one without a visible effect.</summary>
    /// <param name="plan">The effects by layer.</param>
    /// <param name="hasBounds">Whether the placement bounds the content.</param>
    internal List<LayerParams?> GetLayers(EffectLayers plan, bool hasBounds)
    {
        RectangleF bounds = Placement.GetBounds();
        RectangleF drawn = (ReflectionPlacement ?? Placement).GetBox();
        EffectPlacement placement = Placement;
        EffectPlacement? reflection = ReflectionPlacement;
        bool isMeasured = hasBounds;
        if (!hasBounds && Measure is { } measure && (EffectLayerPlanner.IsAnchored(plan.Inner) || plan.Outer.Any(EffectLayerPlanner.IsAnchored)))
        {
            (bounds, drawn) = measure();
            isMeasured = true;
            placement = placement with { PageContent = bounds, FadeArea = drawn };
        }

        EffectStack stack = EffectStackMapper.Map(plan.Inner, Page.Colors.Theme, placement, AddPaint, reflection);
        var layers = new List<LayerParams?> { Create(stack, plan.Inner) };
        foreach (EffectList effects in plan.Outer)
        {
            // The layer around another one holds the effects of that one too, and still is anchored to the box.
            bounds = EffectBounds.Compute(bounds, stack);
            drawn = EffectBounds.Compute(drawn, stack);
            if (isMeasured)
            {
                placement = placement with { PageContent = bounds, FadeArea = drawn };
                reflection = reflection is { } own ? own with { PageContent = bounds, FadeArea = drawn } : null;
            }

            stack = EffectStackMapper.Map(effects, Page.Colors.Theme, placement, AddPaint, reflection);
            layers.Add(Create(stack, effects));
        }

        return layers;

        LayerParams? Create(EffectStack stack, EffectList effects)
        {
            bool isHinted = hasBounds || (isMeasured && EffectLayerPlanner.IsAnchored(effects));
            return stack.IsEmpty ? null : new LayerParams(1, isolated: true, effects: stack, bounds: isHinted ? bounds : null);
        }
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
