// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The <see cref="DetailLevel.Layout"/> fields of the core model (spec 38 section 5.1, FR-AIX-010), registered after the Content and area contributors.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item><description>
/// Shape: <c>bounds</c> {<c>x</c>, <c>y</c>, <c>cx</c>, <c>cy</c> in EMU and <c>xPct</c>, <c>yPct</c>, <c>cxPct</c>, <c>cyPct</c> in percent of the slide, two decimals},
/// the unrotated frame in slide coordinates, also for a shape inside a group; <c>rotation</c> in degrees and <c>flipH</c>, <c>flipV</c> (each written only when set);
/// <c>zOrder</c>, the position among the siblings in paint order, from 0; <c>placeholder</c> {<c>type</c>, <c>index</c>}. The group structure is the Content field
/// <c>children</c>.
/// </description></item>
/// <item><description>
/// Text body: <c>autofit</c> {<c>type</c>: <c>none</c>, <c>normal</c> or <c>shape</c>, <c>fontScale</c> and <c>lineSpacingReduction</c> in percent}, the effective
/// setting with the stored scale.
/// </description></item>
/// </list>
/// <para>Whether text overflows its box needs a layout provider; without one the field is left out and the view says <c>layout: "unavailable"</c> (FR-AIX-213).</para>
/// </remarks>
internal static class LayoutContributor
{
    /// <summary>Gets the contributors in registration order: shape, text body.</summary>
    internal static IDeckViewContributor[] All { get; } = [new ShapeLayoutContributor(), new TextBodyLayoutContributor()];

    /// <summary>Returns the page that holds a model node.</summary>
    /// <param name="node">The node.</param>
    /// <returns>The page, or <see langword="null"/> for a detached node.</returns>
    internal static SlideBase? PageOf(ModelNode node)
    {
        ModelNode? current = node;
        while (current is not null and not SlideBase)
        {
            current = current.Parent;
        }

        return current as SlideBase;
    }

    private static int ZOrderOf(Shape shape)
    {
        ShapeCollection? siblings = null;
        for (ModelNode? current = shape.Parent; current is not null && siblings is null; current = current.Parent)
        {
            siblings = current switch
            {
                GroupShape group => group.Shapes,
                SlideBase page => page.Shapes.Shapes,
                _ => null,
            };
        }

        int index = 0;
        if (siblings is not null)
        {
            foreach (Shape sibling in siblings)
            {
                if (ReferenceEquals(sibling, shape))
                {
                    return index;
                }

                index++;
            }
        }

        return -1;
    }

    private static DeckViewValue Percent(Length part, Length whole)
    {
        return DeckViewValue.FromNumber(whole.Emu == 0 ? 0 : Math.Round(part.Emu * 100.0 / whole.Emu, 2, MidpointRounding.ToEven));
    }

    private sealed class ShapeLayoutContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_bounds = new("bounds", DetailLevel.Layout);
        private static readonly DeckViewField s_rotation = new("rotation", DetailLevel.Layout);
        private static readonly DeckViewField s_flipH = new("flipH", DetailLevel.Layout);
        private static readonly DeckViewField s_flipV = new("flipV", DetailLevel.Layout);
        private static readonly DeckViewField s_zOrder = new("zOrder", DetailLevel.Layout);
        private static readonly DeckViewField s_placeholder = new("placeholder", DetailLevel.Layout);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_bounds, s_rotation, s_flipH, s_flipV, s_zOrder, s_placeholder];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (PageOf(node) is { } page)
            {
                SlideSize size = page.HomePresentation.SlideSize;
                Rect2D frame = node.GetSlideBounds(BoundsKind.Frame);
                _ = builder.Set(s_bounds, DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("x", DeckViewValue.FromInteger(frame.X.Emu)),
                    new("y", DeckViewValue.FromInteger(frame.Y.Emu)),
                    new("cx", DeckViewValue.FromInteger(frame.Width.Emu)),
                    new("cy", DeckViewValue.FromInteger(frame.Height.Emu)),
                    new("xPct", Percent(frame.X, size.Width)),
                    new("yPct", Percent(frame.Y, size.Height)),
                    new("cxPct", Percent(frame.Width, size.Width)),
                    new("cyPct", Percent(frame.Height, size.Height)),
                ])));
            }

            ShapeFrame effective = node.GetEffectiveFrame().Value;
            if (effective.Rotation.Units != 0)
            {
                _ = builder.Set(s_rotation, DeckViewValue.FromNumber(effective.Rotation.Degrees));
            }

            if (effective.FlipHorizontal)
            {
                _ = builder.Set(s_flipH, DeckViewValue.FromBoolean(true));
            }

            if (effective.FlipVertical)
            {
                _ = builder.Set(s_flipV, DeckViewValue.FromBoolean(true));
            }

            int order = ZOrderOf(node);
            if (order >= 0)
            {
                _ = builder.Set(s_zOrder, DeckViewValue.FromInteger(order));
            }

            if (node.Placeholder is { } placeholder)
            {
                _ = builder.Set(s_placeholder, DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("type", DeckViewValue.FromToken(placeholder.Type == PlaceholderType.Unknown ? "unknown" : placeholder.TypeToken)),
                    new("index", DeckViewValue.FromInteger(placeholder.EffectiveIndex)),
                ])));
            }
        }
    }

    private sealed class TextBodyLayoutContributor : DeckViewContributor<TextBody>
    {
        private static readonly DeckViewField s_autofit = new("autofit", DetailLevel.Layout);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_autofit];

        protected override void ContributeCore(TextBody node, DeckViewNodeBuilder builder)
        {
            Autofit autofit = node.GetEffective().Autofit;
            var members = new List<KeyValuePair<string, DeckViewValue>>(3)
            {
                new("type", DeckViewValue.FromToken(autofit switch
                {
                    Autofit.Normal => "normal",
                    Autofit.Shape => "shape",
                    _ => "none",
                })),
            };
            if (autofit is Autofit.Normal normal)
            {
                if (normal.FontScale is { } scale)
                {
                    members.Add(new("fontScale", DeckViewValue.FromNumber(scale.Percent)));
                }

                if (normal.LineSpacingReduction is { } reduction)
                {
                    members.Add(new("lineSpacingReduction", DeckViewValue.FromNumber(reduction.Percent)));
                }
            }

            _ = builder.Set(s_autofit, DeckViewValue.FromObject(new DeckViewObject(members)));
        }
    }
}
