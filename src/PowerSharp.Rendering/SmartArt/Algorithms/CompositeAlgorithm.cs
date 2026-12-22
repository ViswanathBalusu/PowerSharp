// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>composite</c>: every child has its place from its own constraints (FR-SMA-170).</summary>
/// <remarks>
/// As in PowerPoint 16.0 build 20625, the rectangle around the children is aligned in the box, wherever the constraints put it, and each direction is scaled
/// alone when it is larger than the box. <c>horzAlign</c> and <c>vertAlign</c> with the value <c>none</c> keep the coordinates.
/// </remarks>
internal static class CompositeAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        (double boxWidth, double boxHeight) = FrameFitter.FitAspect(slot.Width, slot.Height, item.Parameters.GetDouble(ParameterId.AspectRatio, 0));
        double left = (slot.Width - boxWidth) / 2;
        double top = (slot.Height - boxHeight) / 2;
        LayoutSlot box = slot with { Width = boxWidth, Height = boxHeight };
        LayoutBlock block = pass.Flow(item, box, (scale, probe) => Place(pass, item, box, scale, probe));
        return left == 0 && top == 0 ? block : new LayoutBlock(item, block.X + left, block.Y + top, block.Width, block.Height, Move(block.Children, left, top)) { Fits = block.Fits, IsScaled = block.IsScaled };
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot box, double scale, bool probe)
    {
        var placed = new List<PlacedBlock>(item.Children.Count);
        foreach (LayoutItem child in item.Children)
        {
            (double x, double width) = Solve(
                pass, child, box.Width, ConstraintType.Left, ConstraintType.Right, ConstraintType.CenterX, ConstraintType.Width,
                ConstraintType.LeftOffset, ConstraintType.CenterXOffset, ConstraintType.WidthOffset);
            (double y, double height) = Solve(
                pass, child, box.Height, ConstraintType.Top, ConstraintType.Bottom, ConstraintType.CenterY, ConstraintType.Height,
                ConstraintType.TopOffset, ConstraintType.CenterYOffset, ConstraintType.HeightOffset);
            if (child.Algorithm == AlgorithmType.Connector)
            {
                // It takes room as if it were a shape there, until it goes to its neighbors.
                placed.Add(new PlacedBlock(new LayoutBlock(child, 0, 0, width, height), x, y));
                continue;
            }

            (double customWidth, double customHeight) = CustomPlacementApplier.Resize(child, width, height, 1, 1);
            x -= (customWidth - width) / 2;
            y -= (customHeight - height) / 2;
            placed.Add(new PlacedBlock(pass.ArrangeChild(child, customWidth, customHeight, box, probe), x, y));
        }

        var bounds = BlockBounds.Of(placed);
        bool fits = bounds.Width <= box.Width + LayoutPass.FitTolerance && bounds.Height <= box.Height + LayoutPass.FitTolerance;
        double scaleX = bounds.Width > box.Width ? box.Width / bounds.Width : 1;
        double scaleY = bounds.Height > box.Height ? box.Height / bounds.Height : 1;

        // Without an alignment the coordinates count from the corner of the box, and what is still outside after the scaling is cut off.
        double keepX = Alignment.KeepsHorizontal(item) ? Math.Max(0, bounds.Left) * scaleX : 0;
        double keepY = Alignment.KeepsVertical(item) ? Math.Max(0, bounds.Top) * scaleY : 0;
        if (!fits && scale < 1)
        {
            for (int i = 0; i < placed.Count; i++)
            {
                PlacedBlock old = placed[i];
                double x = (old.ContentLeft - bounds.Left) * scaleX;
                double y = (old.ContentTop - bounds.Top) * scaleY;
                double width = Math.Max(0, Math.Min(old.Block.Width * scaleX, box.Width - keepX - x));
                double height = Math.Max(0, Math.Min(old.Block.Height * scaleY, box.Height - keepY - y));
                LayoutBlock block = pass.Arrange(old.Block.Item, new LayoutSlot(width, height, width, height, probe));
                block.GrewHigher = old.Block.GrewHigher;
                block.GrewWider = old.Block.GrewWider;
                placed[i] = new PlacedBlock(block, x, y).Move(-block.X, -block.Y);
            }

            bounds = BlockBounds.Of(placed);
            fits = true;
        }

        double moveX = Alignment.Horizontal(item, box.Width, bounds.Width, keepX) - bounds.Left;
        double moveY = Alignment.Vertical(item, box.Height, bounds.Height, keepY) - bounds.Top;
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(moveX, moveY);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false);
        return new LayoutBlock(item, bounds.Left + moveX, bounds.Top + moveY, bounds.Width, bounds.Height, placed) { Fits = fits, Slack = 0 };
    }

    // The start and the size of a child in one direction. A start and a size win over an end; a center gives the size only together with an edge.
    private static (double Start, double Size) Solve(
        LayoutPass pass, LayoutItem child, double available, ConstraintType startType, ConstraintType endType, ConstraintType centerType, ConstraintType sizeType,
        ConstraintType startOffset, ConstraintType centerOffset, ConstraintType sizeOffset)
    {
        double? start = Find(startType);
        double? end = Find(endType);
        double? center = Find(centerType);
        double size = Find(sizeType)
            ?? (start is { } from && end is { } to ? to - from
                : center is { } middle && (start ?? end) is { } edge ? 2 * Math.Abs(middle - edge)
                : center is not null ? 0
                : end ?? (available - Math.Max(0, start ?? 0)));
        size = Math.Max(0, size + pass.Solver.Get(child, sizeOffset));
        double place = start
            ?? (end is { } right ? right - size
                : center is { } middleOfChild ? middleOfChild + pass.Solver.Get(child, centerOffset) - (size / 2)
                : 0);
        return (place + pass.Solver.Get(child, startOffset), size);

        double? Find(ConstraintType type)
        {
            return pass.Solver.IsSet(child, type) ? pass.Solver.Get(child, type) : null;
        }
    }

    private static List<PlacedBlock> Move(IReadOnlyList<PlacedBlock> blocks, double x, double y)
    {
        var moved = new List<PlacedBlock>(blocks.Count);
        foreach (PlacedBlock block in blocks)
        {
            moved.Add(block.Move(x, y));
        }

        return moved;
    }
}
