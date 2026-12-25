// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>Where <c>hierRoot</c> puts the root of a unit.</summary>
/// <param name="IsColumn">Whether the root is above or below its children, not beside them.</param>
/// <param name="IsReversed">Whether the root is below or to the right of them.</param>
/// <param name="Position">Its place across.</param>
internal readonly record struct HierarchyPlace(bool IsColumn, bool IsReversed, HierarchyPosition Position);

/// <summary>The place of a root across the direction in which its subtree grows.</summary>
internal enum HierarchyPosition
{
    /// <summary>At the left or the top edge of all descendants.</summary>
    Start,

    /// <summary>At the right or the bottom edge of all descendants.</summary>
    End,

    /// <summary>In the middle between the first and the last child.</summary>
    Children,

    /// <summary>In the middle of all descendants.</summary>
    Descendants,
}

/// <summary>The algorithm <c>hierRoot</c>: a root, its assistants and its children in this order, <c>sp</c> apart (FR-SMA-175, FR-SMA-234).</summary>
/// <remarks>Measured in PowerPoint 16.0 build 20625: assistants stand between the root and the children, wherever the definition has their layout node.</remarks>
internal static class HierarchyRootAlgorithm
{
    /// <summary>Gets what <c>hierAlign</c> says; the default is the top and the middle of the children.</summary>
    internal static HierarchyPlace GetPlace(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.HierarchyAlignment, DiagramHierarchyAlignment.TopCenterChild) switch
        {
            DiagramHierarchyAlignment.TopLeft => new(true, false, HierarchyPosition.Start),
            DiagramHierarchyAlignment.TopRight => new(true, false, HierarchyPosition.End),
            DiagramHierarchyAlignment.TopCenterDescendants => new(true, false, HierarchyPosition.Descendants),
            DiagramHierarchyAlignment.BottomLeft => new(true, true, HierarchyPosition.Start),
            DiagramHierarchyAlignment.BottomRight => new(true, true, HierarchyPosition.End),
            DiagramHierarchyAlignment.BottomCenterChild => new(true, true, HierarchyPosition.Children),
            DiagramHierarchyAlignment.BottomCenterDescendants => new(true, true, HierarchyPosition.Descendants),
            DiagramHierarchyAlignment.LeftTop => new(false, false, HierarchyPosition.Start),
            DiagramHierarchyAlignment.LeftBottom => new(false, false, HierarchyPosition.End),
            DiagramHierarchyAlignment.LeftCenterChild => new(false, false, HierarchyPosition.Children),
            DiagramHierarchyAlignment.LeftCenterDescendants => new(false, false, HierarchyPosition.Descendants),
            DiagramHierarchyAlignment.RightTop => new(false, true, HierarchyPosition.Start),
            DiagramHierarchyAlignment.RightBottom => new(false, true, HierarchyPosition.End),
            DiagramHierarchyAlignment.RightCenterChild => new(false, true, HierarchyPosition.Children),
            DiagramHierarchyAlignment.RightCenterDescendants => new(false, true, HierarchyPosition.Descendants),
            _ => new(true, false, HierarchyPosition.Children),
        };
    }

    /// <summary>Lays out a root with everything below it.</summary>
    internal static HierarchyBlock ArrangeUnit(HierarchyScale scale, LayoutItem item)
    {
        LayoutItem? rootItem = item.Children.FirstOrDefault(static child => child.Algorithm is not (AlgorithmType.HierarchyChild or AlgorithmType.Connector));
        if (rootItem is null)
        {
            rootItem = item;
        }

        HierarchyBlock root = rootItem == item ? HierarchyBlock.Of(new LayoutBlock(item, 0, 0, 0, 0)) : HierarchyChildAlgorithm.ArrangePart(scale, rootItem);
        HierarchyBlock? aides = null;
        HierarchyBlock? children = null;
        var others = new List<HierarchyBlock>();
        foreach (LayoutItem child in item.Children)
        {
            if (child == rootItem || child.Algorithm == AlgorithmType.Connector)
            {
                continue;
            }

            HierarchyBlock block = HierarchyChildAlgorithm.ArrangePart(scale, child);
            if (block.Units.Count == 0 && child.Algorithm == AlgorithmType.HierarchyChild)
            {
                continue;
            }

            if (child.Algorithm == AlgorithmType.HierarchyChild && aides is null && child.Children.Any(static unit => unit.Instance.Context.Type == PointType.Assistant))
            {
                aides = block;
            }
            else if (child.Algorithm == AlgorithmType.HierarchyChild && children is null)
            {
                children = block;
            }
            else
            {
                others.Add(block);
            }
        }

        HierarchyPlace place = GetPlace(item);
        double gap = scale.Get(item, ConstraintType.Spacing);
        BlockBounds box = root.Bounds;
        if (children is not null)
        {
            double at = FindPlace(scale, item, place, box, children);
            box = place.IsColumn ? HierarchyBlock.Move(box, at - box.Left, 0) : HierarchyBlock.Move(box, 0, at - box.Top);
        }

        var parts = new List<HierarchyUnit> { new(root, box.Left - root.Bounds.Left, box.Top - root.Bounds.Top) };
        BlockBounds bounds = box;
        if (aides is not null)
        {
            // The axis of the assistants is always at the middle of the root.
            Stack(aides, place.IsColumn ? ((box.Left + box.Right) / 2) - aides.Axis.X : ((box.Top + box.Bottom) / 2) - aides.Axis.Y);
        }

        if (children is not null)
        {
            Stack(children, 0);
        }

        // PowerPoint has no place for more children: they are around the corner of the root.
        foreach (HierarchyBlock other in others)
        {
            parts.Add(new HierarchyUnit(other, box.Left - ((other.Bounds.Left + other.Bounds.Right) / 2), box.Top - ((other.Bounds.Top + other.Bounds.Bottom) / 2)));
            bounds = HierarchyBlock.Union(bounds, parts[^1].Bounds);
        }

        return Join(scale, item, parts, bounds, box, root);

        void Stack(HierarchyBlock block, double across)
        {
            BlockBounds own = block.Bounds;
            double along = place.IsColumn
                ? (place.IsReversed ? bounds.Top - gap - own.Bottom : bounds.Bottom + gap - own.Top)
                : (place.IsReversed ? bounds.Left - gap - own.Right : bounds.Right + gap - own.Left);
            parts.Add(place.IsColumn ? new HierarchyUnit(block, across, along) : new HierarchyUnit(block, along, across));
            bounds = HierarchyBlock.Union(bounds, parts[^1].Bounds);
        }
    }

    // The left or the top edge of the root.
    private static double FindPlace(HierarchyScale scale, LayoutItem item, HierarchyPlace place, BlockBounds box, HierarchyBlock children)
    {
        double size = place.IsColumn ? box.Width : box.Height;
        (double start, double end) = place.IsColumn ? (children.Bounds.Left, children.Bounds.Right) : (children.Bounds.Top, children.Bounds.Bottom);
        double axis = place.IsColumn ? children.Axis.X : children.Axis.Y;
        double offset = scale.Pass.Solver.Get(item, ConstraintType.AlignmentOffset) * size;
        return place.Position switch
        {
            HierarchyPosition.Start => start - offset,
            HierarchyPosition.End => end - size + offset,
            HierarchyPosition.Descendants when !(place.IsColumn ? children.HasPairs.X : children.HasPairs.Y) => ((start + end) / 2) - (size / 2),
            _ => axis - (size / 2),
        };
    }

    private static HierarchyBlock Join(HierarchyScale scale, LayoutItem item, List<HierarchyUnit> parts, BlockBounds bounds, BlockBounds box, HierarchyBlock root)
    {
        HierarchyUnit rootUnit = parts[0];
        var rootBlock = new PlacedBlock(rootUnit.Block.ToBlock(), rootUnit.X, rootUnit.Y);
        HierarchyOutline outline = HierarchyOutline.Empty;
        var placed = new Dictionary<LayoutItem, PlacedBlock>();
        foreach (HierarchyUnit part in parts)
        {
            outline = outline.Join(part.Block.Outline, part.X, part.Y);
            if (part != rootUnit && !scale.Probe)
            {
                Connect(scale, part, rootBlock, new ConnectorTarget(box, root.RootItem));
            }

            placed.Add(part.Block.Item, new PlacedBlock(part.Block.ToBlock(), part.X, part.Y));
        }

        // In the order of the presentation tree, which is that of the drawing.
        List<PlacedBlock> children = [.. item.Children.Select(child => placed.GetValueOrDefault(child)).OfType<PlacedBlock>()];
        return new HierarchyBlock(item, children, bounds, outline) { Root = box, RootItem = root.RootItem };
    }

    // Every connector goes from the root to the subtree that follows it.
    private static void Connect(HierarchyScale scale, HierarchyUnit part, PlacedBlock root, ConnectorTarget rootTarget)
    {
        List<PlacedBlock> children = part.Block.Children;
        int next = 0;
        for (int i = 0; i < children.Count; i++)
        {
            LayoutItem connector = children[i].Block.Item;
            if (connector.Algorithm != AlgorithmType.Connector)
            {
                next++;
                continue;
            }

            if (next >= part.Block.Units.Count)
            {
                continue;
            }

            HierarchyUnit unit = part.Block.Units[next];
            PlacedBlock target = new PlacedBlock(unit.Block.ToBlock(), unit.X, unit.Y).Move(part.X, part.Y);
            ConnectorTarget from = ConnectorAlgorithm.Find(root, ConnectorAlgorithm.Name(connector, ParameterId.SourceNode)) ?? rootTarget;
            ConnectorTarget to = ConnectorAlgorithm.Find(target, ConnectorAlgorithm.Name(connector, ParameterId.DestinationNode))
                ?? new ConnectorTarget(HierarchyBlock.Move(unit.Root, part.X, part.Y), unit.Block.RootItem);

            // The block of the children is moved as a whole later.
            children[i] = ConnectorAlgorithm.Connect(scale.Pass, connector, from, to, scale.Scale).Move(-part.X, -part.Y);
        }
    }
}
