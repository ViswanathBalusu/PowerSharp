// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>hierChild</c>: the subtrees of a hierarchy beside or below each other, or in pairs (FR-SMA-176, FR-SMA-234).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): subtrees that stand across the direction in which they grow move together until their
/// boxes are <c>sibSp</c> apart, those along it keep their whole rectangles apart; and a hierarchy that does not fit shrinks as a whole, distances included.
/// </remarks>
internal static class HierarchyChildAlgorithm
{
    // PowerPoint ends its search for a scale when no more than this part of the box is left.
    private const double EnoughSlack = 0.001;

    /// <summary>Lays out the outermost item of a hierarchy.</summary>
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        return pass.Flow(item, slot, (scale, probe) => Place(new HierarchyScale(pass, slot, scale, probe), item));
    }

    /// <summary>Lays out an item of a hierarchy: children, a unit, or anything else as a box.</summary>
    internal static HierarchyBlock ArrangePart(HierarchyScale scale, LayoutItem item)
    {
        return item.Depth > LayoutPass.MaxDepth || scale.Pass.Solver.IsExhausted ? HierarchyBlock.Of(new LayoutBlock(item, 0, 0, 0, 0))
            : item.Algorithm switch
            {
                AlgorithmType.HierarchyRoot => HierarchyRootAlgorithm.ArrangeUnit(scale, item),
                AlgorithmType.HierarchyChild => ArrangeChildren(scale, item),
                _ => HierarchyBlock.Of(scale.Arrange(item)),
            };
    }

    private static LayoutBlock Place(HierarchyScale scale, LayoutItem item)
    {
        HierarchyBlock block = ArrangePart(scale, item);
        LayoutSlot slot = scale.Slot;
        (double width, double height) = (block.Bounds.Width, block.Bounds.Height);
        double left = Alignment.Horizontal(item, slot.Width, width);
        double top = Alignment.Vertical(item, slot.Height, height);
        List<PlacedBlock> children = [.. block.Children.ConvertAll(child => child.Move(left - block.Bounds.Left, top - block.Bounds.Top))];
        return new LayoutBlock(item, left, top, width, height, children)
        {
            Fits = width <= slot.Width + LayoutPass.FitTolerance && height <= slot.Height + LayoutPass.FitTolerance,

            // The search compares parts of the box, not millimeters.
            Slack = Math.Min(Part(slot.Width, width), Part(slot.Height, height)) * (LayoutPass.EnoughSlack / EnoughSlack),
        };

        static double Part(double available, double size)
        {
            return available > 0 ? (available - size) / available : 0;
        }
    }

    private static HierarchyBlock ArrangeChildren(HierarchyScale scale, LayoutItem item)
    {
        var units = new List<HierarchyBlock>();
        foreach (LayoutItem child in item.Children)
        {
            if (child.Algorithm != AlgorithmType.Connector)
            {
                units.Add(ArrangePart(scale, child));
            }
        }

        FlowDirection direction = Reversal.OfLinear(item);
        FlowDirection? second = Reversal.OfSecondary(item) is { } found && found.IsRow != direction.IsRow ? found : null;
        (List<HierarchyUnit> placed, HierarchyOutline outline, (double X, double Y) axis) = second is { } lines
            ? PlacePairs(scale, item, units, direction, lines)
            : PlaceLine(scale, item, units, direction);

        // The connectors get their place from the root.
        var children = new List<PlacedBlock>(item.Children.Count);
        int next = 0;
        BlockBounds bounds = default;
        foreach (LayoutItem child in item.Children)
        {
            if (child.Algorithm == AlgorithmType.Connector)
            {
                children.Add(ConnectorAlgorithm.Nothing(child));
                continue;
            }

            HierarchyUnit unit = placed[next];
            bounds = next++ == 0 ? unit.Bounds : HierarchyBlock.Union(bounds, unit.Bounds);
            children.Add(new PlacedBlock(unit.Block.ToBlock(), unit.X, unit.Y));
        }

        return new HierarchyBlock(item, children, bounds, outline)
        {
            Units = placed,
            Root = placed.Count > 0 ? placed[0].Root : default,
            RootItem = placed.Count > 0 ? placed[0].Block.RootItem : item,
            Axis = axis,
            HasPairs = (second is not null && direction.IsRow, second is not null && !direction.IsRow),
        };
    }

    private static (List<HierarchyUnit> Units, HierarchyOutline Outline, (double X, double Y) Axis) PlaceLine(
        HierarchyScale scale, LayoutItem item, List<HierarchyBlock> units, FlowDirection direction)
    {
        double gap = scale.Get(item, ConstraintType.SiblingSpacing);
        DiagramChildAlignment alignment = item.Parameters.GetEnum(ParameterId.ChildAlignment, DiagramChildAlignment.Top);
        bool atEnd = alignment == (direction.IsRow ? DiagramChildAlignment.Bottom : DiagramChildAlignment.Right);
        var placed = new List<HierarchyUnit>(units.Count);
        HierarchyOutline outline = HierarchyOutline.Empty;
        BlockBounds all = default;
        foreach (HierarchyBlock unit in units)
        {
            // All subtrees touch one line across the flow, which is at 0.
            BlockBounds own = unit.Bounds;
            double across = direction.IsRow ? (atEnd ? -own.Bottom : -own.Top) : (atEnd ? -own.Right : -own.Left);
            double along = 0;
            if (placed.Count > 0)
            {
                double? near = GrowsAcross(unit.Item, direction.IsRow) ? outline.FindOffset(unit.Outline, direction.IsRow, direction.IsReversed, across, gap) : null;
                along = near ?? (direction.IsRow
                    ? (direction.IsReversed ? all.Left - own.Right - gap : all.Right - own.Left + gap)
                    : (direction.IsReversed ? all.Top - own.Bottom - gap : all.Bottom - own.Top + gap));
            }

            HierarchyUnit moved = direction.IsRow ? new HierarchyUnit(unit, along, across) : new HierarchyUnit(unit, across, along);
            all = placed.Count == 0 ? moved.Bounds : HierarchyBlock.Union(all, moved.Bounds);
            outline = outline.Join(unit.Outline, moved.X, moved.Y);
            placed.Add(moved);
        }

        return (placed, outline, MiddleOfRoots(placed));
    }

    // Two in a line, and the lines after each other: assistants, and children that hang on both sides.
    private static (List<HierarchyUnit> Units, HierarchyOutline Outline, (double X, double Y) Axis) PlacePairs(
        HierarchyScale scale, LayoutItem item, List<HierarchyBlock> units, FlowDirection direction, FlowDirection lines)
    {
        double between = scale.Get(item, ConstraintType.SecondarySiblingSpacing);
        double gap = scale.Get(item, ConstraintType.SiblingSpacing);
        DiagramChildAlignment alignment = item.Parameters.GetEnum(ParameterId.ChildAlignment, DiagramChildAlignment.Top);
        DiagramSecondaryChildAlignment secondary = item.Parameters.GetEnum(ParameterId.SecondaryChildAlignment, DiagramSecondaryChildAlignment.None);
        bool atRight = alignment == DiagramChildAlignment.Right;
        bool atBottom = secondary == DiagramSecondaryChildAlignment.Bottom || (secondary == DiagramSecondaryChildAlignment.None && alignment == DiagramChildAlignment.Bottom);
        bool atEndAlong = direction.IsRow ? atRight : atBottom;
        bool atEndAcross = direction.IsRow ? atBottom : atRight;

        double[] extents = [0, 0];
        double[] depths = new double[(units.Count + 1) / 2];
        for (int i = 0; i < units.Count; i++)
        {
            extents[i % 2] = Math.Max(extents[i % 2], Along(units[i].Bounds));
            depths[i / 2] = Math.Max(depths[i / 2], Across(units[i].Bounds));
        }

        var placed = new List<HierarchyUnit>(units.Count);
        HierarchyOutline outline = HierarchyOutline.Empty;
        double start = 0;
        for (int i = 0; i < units.Count; i++)
        {
            BlockBounds own = units[i].Bounds;
            int column = i % 2;
            double along = (column == 0 ? 0 : extents[0] + between) + (atEndAlong != direction.IsReversed ? extents[column] - Along(own) : 0);
            double across = start + (atEndAcross != lines.IsReversed ? depths[i / 2] - Across(own) : 0);
            along = direction.IsReversed ? -along - Along(own) : along;
            across = lines.IsReversed ? -across - Across(own) : across;
            HierarchyUnit moved = direction.IsRow ? new HierarchyUnit(units[i], along - own.Left, across - own.Top) : new HierarchyUnit(units[i], across - own.Left, along - own.Top);
            outline = outline.Join(units[i].Outline, moved.X, moved.Y);
            placed.Add(moved);
            start += column == 1 ? depths[i / 2] + gap : 0;
        }

        double middle = (extents[0] + (between / 2)) * (direction.IsReversed ? -1 : 1);
        (double x, double y) = MiddleOfRoots(placed);
        return (placed, outline, direction.IsRow ? (middle, y) : (x, middle));

        double Along(BlockBounds bounds)
        {
            return direction.IsRow ? bounds.Width : bounds.Height;
        }

        double Across(BlockBounds bounds)
        {
            return direction.IsRow ? bounds.Height : bounds.Width;
        }
    }

    // Whether a subtree grows across the flow: down in a row, to the side in a column. A box without children does neither.
    private static bool GrowsAcross(LayoutItem unit, bool isRow)
    {
        return unit.Algorithm != AlgorithmType.HierarchyRoot || HierarchyRootAlgorithm.GetPlace(unit).IsColumn == isRow;
    }

    private static (double X, double Y) MiddleOfRoots(List<HierarchyUnit> units)
    {
        if (units.Count == 0)
        {
            return (0, 0);
        }

        BlockBounds first = units[0].Root;
        BlockBounds last = units[^1].Root;
        return ((Math.Min(first.Left, last.Left) + Math.Max(first.Right, last.Right)) / 2, (Math.Min(first.Top, last.Top) + Math.Max(first.Bottom, last.Bottom)) / 2);
    }
}
