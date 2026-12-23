// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Generic;
using System.Runtime.CompilerServices;
using PowerSharp.Pictures;
using PowerSharp.Shapes;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.AgentInterface.Views;

/// <summary>
/// The Layout fields of a shape that <see cref="LayoutContributor"/> does not write (spec 09 section 12.1, FR-SHP-441): <c>paintOrder</c>, the position of the
/// shape in the paint order of its whole page, groups before their children; <c>geometry</c>, the preset token, <c>unknown</c> for one that is not known, or <c>custom</c>; <c>adjustments</c>, the
/// adjust values that differ from the preset's defaults; <c>connector</c> {<c>start</c>, <c>end</c>: {<c>ref</c>, <c>site</c>}, <c>routing</c>}; <c>locks</c>,
/// the names of the set lock flags.
/// </summary>
internal sealed class ShapeLayoutDescriber : DeckViewContributor<Shape>
{
    private static readonly DeckViewField s_paintOrder = new("paintOrder", DetailLevel.Layout);
    private static readonly DeckViewField s_geometry = new("geometry", DetailLevel.Layout);
    private static readonly DeckViewField s_adjustments = new("adjustments", DetailLevel.Layout);
    private static readonly DeckViewField s_connector = new("connector", DetailLevel.Layout);
    private static readonly DeckViewField s_locks = new("locks", DetailLevel.Layout);

    // The paint order of the pages of one describe run, made once per page.
    private static readonly ConditionalWeakTable<DeckViewNodeBuilder, Dictionary<SlideBase, Dictionary<Shape, int>>> s_orders = new();

    /// <inheritdoc/>
    public override IReadOnlyList<DeckViewField> Fields { get; } = [s_paintOrder, s_geometry, s_adjustments, s_connector, s_locks];

    /// <inheritdoc/>
    protected override void ContributeCore(Shape node, DeckViewNodeBuilder builder)
    {
        if (!builder.Includes(s_paintOrder))
        {
            return;
        }

        SlideBase? page = LayoutContributor.PageOf(node);
        if (page is not null && OrderOf(page, builder).TryGetValue(node, out int order))
        {
            _ = builder.Set(s_paintOrder, DeckViewValue.FromInteger(order));
        }

        switch (node)
        {
            case Connector connector:
                Geometry(connector.Geometry, builder);
                Ends(connector, page, builder);
                break;
            case AutoShape { Geometry: { } geometry }:
                Geometry(geometry, builder);
                break;
            case PictureFrame { DeclaredGeometry: PresetGeometry { Preset: not (PresetShape.Rectangle or PresetShape.Unknown) } preset }:
                Geometry(preset, builder);
                break;
            default:
                break;
        }

        ShapeLockFlags locks = node.Locks;
        if (locks != ShapeLockFlags.None)
        {
            List<DeckViewValue> set = [];
            foreach (ShapeLockFlags flag in System.Enum.GetValues<ShapeLockFlags>())
            {
                if (flag != ShapeLockFlags.None && (locks & flag) == flag)
                {
                    set.Add(DeckViewValue.FromToken(Token(flag)));
                }
            }

            _ = builder.Set(s_locks, DeckViewValue.FromArray(set));
        }
    }

    // The names of the lock attributes of DrawingML.
    private static string Token(ShapeLockFlags flag)
    {
        return flag switch
        {
            ShapeLockFlags.AspectRatio => "noChangeAspect",
            ShapeLockFlags.Rotate => "noRotation",
            ShapeLockFlags.EditText => "noTextEdit",
            _ => "no" + flag,
        };
    }

    private static Dictionary<Shape, int> OrderOf(SlideBase page, DeckViewNodeBuilder builder)
    {
        Dictionary<SlideBase, Dictionary<Shape, int>> pages = s_orders.GetValue(builder, static _ => new(ReferenceEqualityComparer.Instance));
        if (!pages.TryGetValue(page, out Dictionary<Shape, int>? orders))
        {
            orders = new Dictionary<Shape, int>(ReferenceEqualityComparer.Instance);
            foreach (Shape shape in page.Shapes.Descendants())
            {
                orders[shape] = orders.Count;
            }

            pages.Add(page, orders);
        }

        return orders;
    }

    private static void Geometry(ShapeGeometry geometry, DeckViewNodeBuilder builder)
    {
        if (geometry is not PresetGeometry preset)
        {
            _ = builder.Set(s_geometry, DeckViewValue.FromToken("custom"));
            return;
        }

        // The token of a preset that is not known is the file's own text, which a token must not carry (FR-SHP-305).
        _ = builder.Set(s_geometry, DeckViewValue.FromToken(preset.Preset == PresetShape.Unknown ? "unknown" : PresetShapeTokens.ToToken(preset.Preset)));
        List<KeyValuePair<string, DeckViewValue>> changed = [];
        foreach (AdjustmentInfo adjustment in preset.DescribeAdjustments())
        {
            if (adjustment.Value != adjustment.DefaultValue)
            {
                changed.Add(new(adjustment.Name, DeckViewValue.FromInteger(adjustment.Value)));
            }
        }

        if (changed.Count > 0)
        {
            _ = builder.Set(s_adjustments, DeckViewValue.FromObject(new DeckViewObject(changed)));
        }
    }

    private static void Ends(Connector connector, SlideBase? page, DeckViewNodeBuilder builder)
    {
        List<KeyValuePair<string, DeckViewValue>> members = [];
        End("start", connector.Start);
        End("end", connector.End);
        if (connector.Geometry is PresetGeometry preset)
        {
            string token = PresetShapeTokens.ToToken(preset.Preset);
            string routing = token.StartsWith("bent", System.StringComparison.Ordinal) ? "elbow"
                : token.StartsWith("curved", System.StringComparison.Ordinal) ? "curved" : "straight";
            members.Add(new("routing", DeckViewValue.FromToken(routing)));
        }

        _ = builder.Set(s_connector, DeckViewValue.FromObject(new DeckViewObject(members)));

        void End(string name, ConnectionEnd? end)
        {
            if (end is not { } connected || page is null)
            {
                return;
            }

            foreach (Shape shape in page.Shapes.Descendants())
            {
                if (shape.Id == connected.ShapeId && builder.TryGetRef(shape, out ElementRef? reference))
                {
                    members.Add(new(name, DeckViewValue.FromObject(new DeckViewObject(
                    [
                        new("ref", DeckViewValue.FromRef(reference)),
                        new("site", DeckViewValue.FromInteger(connected.SiteIndex)),
                    ]))));
                    return;
                }
            }
        }
    }
}
