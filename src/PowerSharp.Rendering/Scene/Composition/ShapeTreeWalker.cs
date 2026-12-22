// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Layers;
using PowerSharp.Rendering.Diagnostics;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>Draws the shapes of a tree in document order, which is their z-order (FR-SCN-047, FR-SCN-048, FR-SCN-051).</summary>
/// <remarks>
/// The model holds the selected choice of an <c>mc:AlternateContent</c> block in place of the block, so a fallback is never met here. A group
/// is a marker around its children; it has no fill or line of its own.
/// </remarks>
internal sealed class ShapeTreeWalker
{
    private readonly SceneComponents _components;
    private readonly ElementEmitter _emitter;

    internal ShapeTreeWalker(SceneComponents components)
    {
        _components = components;
        _emitter = new ElementEmitter(components);
    }

    /// <summary>Draws the shapes of a tree.</summary>
    /// <param name="shapes">The shapes, backmost first.</param>
    /// <param name="page">The state of the page.</param>
    /// <param name="skipPlaceholders">Whether placeholders are left out, as for the layout and master of a slide (FR-SCN-042).</param>
    internal void Walk(IEnumerable<Shape> shapes, PageBuildState page, bool skipPlaceholders)
    {
        _ = WalkLevel(shapes, page, skipPlaceholders, depth: 0);

        // The last shape can have spent the budget.
        _ = page.Budget.IsCommandBudgetSpent();
    }

    /// <summary>Tells whether a group is composited as one: only effects and a black-and-white mode that changes its children need that.</summary>
    internal static bool NeedsLayer(GroupShape group, RenderOptions options)
    {
        // An opacity override (SceneOverrides) is a further reason; it comes with the overrides.
        return HasEffects(group)
            || (options.ColorMode != OutputColorMode.Color
                && group.BlackWhiteMode is not (null or BlackWhiteMode.Automatic or BlackWhiteMode.Unknown));
    }

    // False means that the page is full.
    private bool WalkLevel(IEnumerable<Shape> shapes, PageBuildState page, bool skipPlaceholders, int depth)
    {
        foreach (Shape shape in shapes)
        {
            page.CancellationToken.ThrowIfCancellationRequested();
            if ((skipPlaceholders && shape.Placeholder is not null) || _components.Filter?.IsDrawn(shape, page) == false)
            {
                continue;
            }

            if (!page.Budget.TryTakeShape())
            {
                return false;
            }

            if (shape is not GroupShape group)
            {
                _emitter.Emit(shape, page);
            }
            else if (page.Budget.AllowsGroupDepth(depth + 1) && !WalkGroup(group, page, skipPlaceholders, depth + 1))
            {
                return false;
            }
        }

        return true;
    }

    private bool WalkGroup(GroupShape group, PageBuildState page, bool skipPlaceholders, int depth)
    {
        var element = new ElementContext(page, group);
        try
        {
            using var scope = EmissionScope.OpenElement(page.Builder, element.Ref);
            _components.Structure?.Open(element);
            page.Elements.AddGroup(element);
            OpenLayer(element, group);
            _components.Links?.Emit(element);
            ReportZeroChildExtent(element, group);
            Matrix3x2 transform = _components.Transforms.GetGroupTransform(group);
            if (!transform.IsIdentity)
            {
                page.Builder.PushTransform(transform);
            }

            return WalkLevel(group.Shapes, page, skipPlaceholders, depth);
        }
        catch (Exception exception) when (page.IsDrawingFailure(exception))
        {
            page.ReportOnce(DiagnosticDescriptors.ElementEmissionFailed, element.Ref, element.Ref);
            return true;
        }
    }

    // The children keep their size on an axis without extent (section 6.2). The model reports it only to the diagnostics of edits.
    private static void ReportZeroChildExtent(ElementContext element, GroupShape group)
    {
        if (group.Shapes.Count > 0 && group.DeclaredGroupTransform is { } transform
            && (transform.ChildExtent is not { } extent || extent.Width.Emu == 0 || extent.Height.Emu == 0))
        {
            element.Page.ReportOnce(PowerSharp.Diagnostics.DiagnosticDescriptors.ZeroChildExtentInGroupTransform, element.Ref, element.Ref);
        }
    }

    private void OpenLayer(ElementContext element, GroupShape group)
    {
        if (!NeedsLayer(group, element.Page.Options))
        {
            return;
        }

        using ColorModeFilter.ColorModeScope colors = ColorModeFilter.OpenShape(element);
        DisplayListBuilder builder = element.Builder;
        int depth = builder.ScopeDepth;
        _components.Effects?.Open(element);
        if (builder.ScopeDepth == depth)
        {
            builder.PushLayer(LayerParams.Default);
        }
    }

    private static bool HasEffects(GroupShape group)
    {
        EffectProperties? effects = group.FormatOrNull?.Effects;
        return effects is not null && EffectScope.OfGroup(effects) is not EffectList { IsEmpty: true };
    }
}
