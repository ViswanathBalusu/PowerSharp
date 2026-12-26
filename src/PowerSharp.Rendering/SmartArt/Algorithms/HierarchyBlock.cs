// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>What the items of one hierarchy share while it is laid out: everything has the same scale.</summary>
/// <param name="Pass">The layout.</param>
/// <param name="Slot">The box of the outermost item.</param>
/// <param name="Scale">The scale of all sizes and distances.</param>
/// <param name="Probe">Whether only the sizes matter.</param>
internal readonly record struct HierarchyScale(LayoutPass Pass, LayoutSlot Slot, double Scale, bool Probe)
{
    /// <summary>Gets a distance at the scale.</summary>
    internal double Get(LayoutItem item, PowerSharp.SmartArt.ConstraintType type)
    {
        return Pass.Solver.Get(item, type) * Scale;
    }

    /// <summary>Lays out an item that is no part of the hierarchy algorithms, such as the box of a node.</summary>
    internal LayoutBlock Arrange(LayoutItem item)
    {
        (double width, double height) = Pass.SizeOf(item, Slot, Scale, Scale, cuts: false);
        (width, height) = (Math.Max(0, width), Math.Max(0, height));
        return Probe && !item.FollowsText ? new LayoutBlock(item, 0, 0, width, height) : Pass.Arrange(item, new LayoutSlot(width, height, width, height, Probe));
    }
}

/// <summary>A part of a hierarchy after its layout, in coordinates of its own.</summary>
internal sealed class HierarchyBlock
{
    internal HierarchyBlock(LayoutItem item, List<PlacedBlock> children, BlockBounds bounds, HierarchyOutline outline)
    {
        Item = item;
        Children = children;
        Bounds = bounds;
        Outline = outline;
    }

    internal LayoutItem Item { get; }

    /// <summary>Gets the children. Connectors have no place until the root that they start from has one.</summary>
    internal List<PlacedBlock> Children { get; }

    /// <summary>Gets the rectangle around all boxes.</summary>
    internal BlockBounds Bounds { get; }

    internal HierarchyOutline Outline { get; }

    /// <summary>Gets the place of the root box of a unit, or of the item itself.</summary>
    internal BlockBounds Root { get; init; }

    /// <summary>Gets the item whose box is <see cref="Root"/>.</summary>
    internal LayoutItem RootItem { get; init; } = null!;

    /// <summary>Gets the units of a child block in the order of the presentation tree.</summary>
    internal IReadOnlyList<HierarchyUnit> Units { get; init; } = [];

    /// <summary>Gets the point above which a root is centered: the middle between the first and the last root, or that between two columns.</summary>
    internal (double X, double Y) Axis { get; init; }

    /// <summary>Gets which coordinates of <see cref="Axis"/> are the middle between two columns or rows.</summary>
    internal (bool X, bool Y) HasPairs { get; init; }

    /// <summary>Makes the block of an item that is no unit with children.</summary>
    internal static HierarchyBlock Of(LayoutBlock block)
    {
        var bounds = new BlockBounds(0, 0, Math.Max(block.Width, block.X + block.Width), Math.Max(block.Height, block.Y + block.Height));
        return new HierarchyBlock(block.Item, [new PlacedBlock(block, 0, 0)], bounds, HierarchyOutline.Of(bounds)) { Root = bounds, RootItem = block.Item };
    }

    /// <summary>Makes the block of the item for the layout.</summary>
    internal LayoutBlock ToBlock()
    {
        return Children.Count == 1 && Children[0].Block.Item == Item
            ? Children[0].Block
            : new LayoutBlock(Item, Bounds.Left, Bounds.Top, Bounds.Width, Bounds.Height, Children);
    }

    internal static BlockBounds Union(BlockBounds one, BlockBounds other)
    {
        return new BlockBounds(Math.Min(one.Left, other.Left), Math.Min(one.Top, other.Top), Math.Max(one.Right, other.Right), Math.Max(one.Bottom, other.Bottom));
    }

    internal static BlockBounds Move(BlockBounds bounds, double x, double y)
    {
        return new BlockBounds(bounds.Left + x, bounds.Top + y, bounds.Right + x, bounds.Bottom + y);
    }
}

/// <summary>A subtree in the block of the children of its parent.</summary>
/// <param name="Block">The subtree.</param>
/// <param name="X">How far it was moved.</param>
/// <param name="Y">How far it was moved.</param>
internal readonly record struct HierarchyUnit(HierarchyBlock Block, double X, double Y)
{
    internal BlockBounds Root => HierarchyBlock.Move(Block.Root, X, Y);

    internal BlockBounds Bounds => HierarchyBlock.Move(Block.Bounds, X, Y);
}

/// <summary>
/// How far the boxes of a subtree reach at every height and at every width. It lets a subtree stand under the edge of its neighbor, and takes less work than the
/// comparison of every box with every other one.
/// </summary>
internal sealed class HierarchyOutline
{
    private const double Tolerance = 1e-6;

    private readonly List<Part> _rows;
    private readonly List<Part> _columns;

    private HierarchyOutline(List<Part> rows, List<Part> columns)
    {
        _rows = rows;
        _columns = columns;
    }

    internal static HierarchyOutline Empty { get; } = new([], []);

    /// <summary>Makes an outline without boxes for <see cref="Add(HierarchyOutline, double, double)"/>.</summary>
    internal static HierarchyOutline Create()
    {
        return new HierarchyOutline([], []);
    }

    internal static HierarchyOutline Of(BlockBounds box)
    {
        return box.Width <= 0 || box.Height <= 0
            ? Empty
            : new HierarchyOutline([new Part(box.Top, box.Bottom, box.Left, box.Right)], [new Part(box.Left, box.Right, box.Top, box.Bottom)]);
    }

    /// <summary>Joins a moved outline into this one, which only its owner may do. It takes memory for the parts that the other one touches, not for all, so that a line of many subtrees takes memory in proportion to them (NFR-SMA-007).</summary>
    internal void Add(HierarchyOutline other, double x, double y)
    {
        Add(_rows, other._rows, y, x);
        Add(_columns, other._columns, x, y);
    }

    /// <summary>Gets how far another outline has to move so that it begins after this one: to the right or down, or to the left or up when it is reversed.</summary>
    /// <param name="next">The other outline.</param>
    /// <param name="isRow">Whether it moves to the side.</param>
    /// <param name="isReversed">Whether it moves to the left or up.</param>
    /// <param name="shift">How far it is already moved across.</param>
    /// <param name="gap">The distance between boxes that overlap across.</param>
    /// <returns>The distance, or <see langword="null"/> when no boxes stand side by side.</returns>
    internal double? FindOffset(HierarchyOutline next, bool isRow, bool isReversed, double shift, double gap)
    {
        List<Part> one = isRow ? _rows : _columns;
        List<Part> other = isRow ? next._rows : next._columns;
        double? offset = null;
        for (int i = 0, j = 0; i < one.Count && j < other.Count;)
        {
            Part first = one[i];
            Part second = other[j];
            if (Math.Min(first.To, second.To + shift) - Math.Max(first.From, second.From + shift) > Tolerance)
            {
                double needed = isReversed ? first.Least - second.Most - gap : first.Most - second.Least + gap;
                offset = offset is not { } known ? needed : isReversed ? Math.Min(known, needed) : Math.Max(known, needed);
            }

            if (first.To < second.To + shift)
            {
                i++;
            }
            else
            {
                j++;
            }
        }

        return offset;
    }

    private static void Add(List<Part> all, List<Part> other, double shift, double move)
    {
        if (other.Count == 0)
        {
            return;
        }

        // The parts are in order and do not overlap. Those that only touch count too, because equal ones become one part.
        (double begin, double end) = (other[0].From + shift, other[^1].To + shift);
        int first = all.FindIndex(part => part.To >= begin);
        first = first < 0 ? all.Count : first;
        int count = 0;
        while (first + count < all.Count && all[first + count].From <= end)
        {
            count++;
        }

        List<Part> joined = Join(all.GetRange(first, count), other, shift, move);
        all.RemoveRange(first, count);
        all.InsertRange(first, joined);
    }

    private static List<Part> Join(List<Part> one, List<Part> other, double shift, double move)
    {
        Part[] moved = [.. other.Select(part => new Part(part.From + shift, part.To + shift, part.Least + move, part.Most + move))];
        double[] edges = [.. one.Concat(moved).SelectMany(static part => new[] { part.From, part.To }).Order()];
        var joined = new List<Part>();
        (int i, int j) = (0, 0);
        for (int k = 1; k < edges.Length; k++)
        {
            (double from, double to) = (edges[k - 1], edges[k]);
            if (to - from <= 0)
            {
                continue;
            }

            double middle = (from + to) / 2;
            while (i < one.Count && one[i].To < middle)
            {
                i++;
            }

            while (j < moved.Length && moved[j].To < middle)
            {
                j++;
            }

            bool hasOne = i < one.Count && one[i].From <= middle;
            bool hasOther = j < moved.Length && moved[j].From <= middle;
            if (!hasOne && !hasOther)
            {
                continue;
            }

            double least = Math.Min(hasOne ? one[i].Least : double.PositiveInfinity, hasOther ? moved[j].Least : double.PositiveInfinity);
            double most = Math.Max(hasOne ? one[i].Most : double.NegativeInfinity, hasOther ? moved[j].Most : double.NegativeInfinity);
            if (joined.Count > 0 && joined[^1] is var last && last.To == from && last.Least == least && last.Most == most)
            {
                joined[^1] = last with { To = to };
            }
            else
            {
                joined.Add(new Part(from, to, least, most));
            }
        }

        return joined;
    }

    // Between two places across, the first and the last place that a box covers.
    private readonly record struct Part(double From, double To, double Least, double Most);
}
