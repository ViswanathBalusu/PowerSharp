// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface.Lint;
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
/// <item><description>Text body: see <see cref="TextLayoutViewBuilder"/>.</description></item>
/// </list>
/// <para>Whether text overflows its box needs a layout provider; without one the field is left out and the view says <c>layout: "unavailable"</c> (FR-AIX-213).</para>
/// </remarks>
internal static class LayoutContributor
{
    /// <summary>Gets the contributors in registration order: shape, text body.</summary>
    internal static IDeckViewContributor[] All { get; } = [new ShapeLayoutContributor(), new MeasuredLayoutContributor(), TextLayoutViewBuilder.Layout];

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

    // What only a layout engine knows (FR-AIX-213): without a provider the fields are left out.
    private sealed class MeasuredLayoutContributor : DeckViewContributor<Shape>
    {
        private static readonly DeckViewField s_text = new("textLayout", DetailLevel.Layout);
        private static readonly DeckViewField s_parts = new("elementBounds", DetailLevel.Layout);

        public override IReadOnlyList<DeckViewField> Fields { get; } = [s_text, s_parts];

        protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
        {
            if (builder.Options.Layout is not { } provider)
            {
                return;
            }

            if (builder.Includes(s_text) && provider.Measure(node, CancellationToken.None)?.Text is { } text)
            {
                double? smallest = text.Runs.Count == 0 ? null : text.Runs.Min(static run => run.FontSizePoints);
                List<KeyValuePair<string, DeckViewValue>> members =
                [
                    new("overflow", DeckViewValue.FromBoolean(text.OverflowPoints > 0.5)),
                    new("overflowPt", DeckViewValue.FromNumber(Math.Round(text.OverflowPoints, 1, MidpointRounding.ToEven))),
                    new("overflowLines", DeckViewValue.FromInteger(text.OverflowLines)),
                    new("lines", DeckViewValue.FromInteger(text.LineCount)),
                    new("fontScale", DeckViewValue.FromNumber(Math.Round(text.FontScaleApplied, 3, MidpointRounding.ToEven))),
                ];
                if (smallest is { } size)
                {
                    members.Add(new("fittedSizePt", DeckViewValue.FromNumber(size)));
                }

                _ = builder.Set(s_text, DeckViewValue.FromObject(new DeckViewObject(members)));
            }

            // The cells of a table are in "tableLayout".
            if (node is Tables.Table || !builder.Includes(s_parts))
            {
                return;
            }

            IReadOnlyList<ElementMeasurement> parts = provider.MeasureParts(node, CancellationToken.None);
            if (parts.Count > 0)
            {
                _ = builder.Set(s_parts, DeckViewValue.FromArray(parts.Select(static part => DeckViewValue.FromObject(new DeckViewObject(
                [
                    new("ref", DeckViewValue.FromToken(part.Ref.ToString())),
                    new("x", DeckViewValue.FromInteger(Emu(part.GeometryBounds.X))),
                    new("y", DeckViewValue.FromInteger(Emu(part.GeometryBounds.Y))),
                    new("cx", DeckViewValue.FromInteger(Emu(part.GeometryBounds.Width))),
                    new("cy", DeckViewValue.FromInteger(Emu(part.GeometryBounds.Height))),
                ])))));
            }
        }

        private static long Emu(float points)
        {
            return (long)Math.Round((double)points * Length.EmuPerPoint, MidpointRounding.ToEven);
        }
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
                List<KeyValuePair<string, DeckViewValue>> members =
                [
                    new("type", DeckViewValue.FromToken(placeholder.Type == PlaceholderType.Unknown ? "unknown" : placeholder.TypeToken)),
                    new("index", DeckViewValue.FromInteger(placeholder.EffectiveIndex)),
                ];
                DocumentModelViewBuilder.AddBinding(members, node, placeholder, builder);
                _ = builder.Set(s_placeholder, DeckViewValue.FromObject(new DeckViewObject(members)));
            }
        }
    }
}
