// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>snake</c>: children in rows or columns that wrap (FR-SMA-172).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: with <c>bkpt</c> <c>endCnv</c> children go on to the next line when the line is full, at the largest scale at which all
/// lines fit; <c>bal</c> puts the root of the number of children into each line, rounded up; <c>fixed</c> puts <c>bkPtFixedVal</c>. <c>sp</c> is the distance of
/// the lines, and children with <c>sp</c> or <c>conn</c> the distance in a line, where they do not end it.
/// </remarks>
internal static class SnakeAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        return pass.Flow(item, slot, (scale, probe) => Place(pass, item, slot, scale, probe));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, double scale, bool probe)
    {
        bool isRow = item.Parameters.GetEnum(ParameterId.FlowDirection, DiagramFlowDirection.Row) == DiagramFlowDirection.Row;
        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;
        int count = 0;
        var blocks = new LayoutBlock[item.Children.Count];
        for (int i = 0; i < blocks.Length; i++)
        {
            LayoutItem child = item.Children[i];
            (double width, double height) = pass.SizeOf(child, slot, scale, scale, cuts: false);
            blocks[i] = pass.ArrangeChild(child, width, height, slot, probe);
            count += SpaceAlgorithm.IsGap(child) ? 0 : 1;
        }

        List<Line> lines = Break(item, blocks, isRow, count, boxLength);
        double between = Math.Max(0, pass.Solver.Get(item, ConstraintType.Spacing)) * scale;
        double thickness = Math.Max(0, lines.Count - 1) * between;
        double length = 0;
        foreach (Line line in lines)
        {
            thickness += line.Thickness;
            length = Math.Max(length, line.Length);
        }

        List<PlacedBlock> placed = PlaceLines(item, blocks, lines, isRow, length, thickness, between);
        double left = Alignment.Horizontal(item, slot.Width, isRow ? length : thickness);
        double top = Alignment.Vertical(item, slot.Height, isRow ? thickness : length);
        for (int i = 0; i < placed.Count; i++)
        {
            placed[i] = placed[i].Move(left, top);
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false);
        return new LayoutBlock(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed)
        {
            Fits = length <= boxLength + LayoutPass.FitTolerance && thickness <= boxThickness + LayoutPass.FitTolerance,

            // Full lines do not end the search: with other breaks a larger scale can fit.
            Slack = boxThickness - thickness,
        };
    }

    private static List<Line> Break(LayoutItem item, LayoutBlock[] blocks, bool isRow, int count, double boxLength)
    {
        int perLine = item.Parameters.GetEnum(ParameterId.Breakpoint, DiagramBreakpoint.EndOfCanvas) switch
        {
            DiagramBreakpoint.Balanced => Math.Max(1, (int)Math.Ceiling(Math.Sqrt(count))),
            DiagramBreakpoint.Fixed => Math.Max(1, item.Parameters.GetInteger(ParameterId.BreakpointFixedValue, 2)),
            _ => 0,
        };
        var lines = new List<Line>();
        Line? line = null;
        double gap = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            double size = isRow ? blocks[i].Width : blocks[i].Height;
            if (SpaceAlgorithm.IsGap(blocks[i].Item))
            {
                gap += size;
                continue;
            }

            bool isFull = line is not null && (perLine > 0 ? line.Children.Count >= perLine : line.Length + gap + size > boxLength + LayoutPass.FitTolerance);
            if (line is null || isFull)
            {
                lines.Add(line = new Line());
                gap = 0;
            }

            line.Children.Add((i, line.Length + gap));
            line.Length += gap + size;
            line.Thickness = Math.Max(line.Thickness, isRow ? blocks[i].Height : blocks[i].Width);
            gap = 0;
        }

        return lines;
    }

    private static List<PlacedBlock> PlaceLines(LayoutItem item, LayoutBlock[] blocks, List<Line> lines, bool isRow, double length, double thickness, double between)
    {
        (bool fromRight, bool fromBottom) = Reversal.OfSnake(item);
        bool alternates = item.Parameters.GetEnum(ParameterId.ContinueDirection, DiagramContinueDirection.SameDirection) == DiagramContinueDirection.ReverseDirection;
        bool centersLast = item.Parameters.GetEnum(ParameterId.Offset, DiagramOffset.Offset) == DiagramOffset.Center;
        var placed = new PlacedBlock?[blocks.Length];
        double start = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            Line line = lines[i];
            double indent = centersLast && i > 0 && i == lines.Count - 1 ? (length - line.Length) / 2 : 0;
            foreach ((int index, double offset) in line.Children)
            {
                LayoutBlock block = blocks[index];
                double along = indent + offset;
                if (alternates && i % 2 == 1)
                {
                    along = length - along - (isRow ? block.Width : block.Height);
                }

                double across = start + Alignment.Across(item, isRow, line.Thickness, isRow ? block.Height : block.Width);
                (double x, double y) = isRow ? (along, across) : (across, along);
                x = fromRight ? (isRow ? length : thickness) - x - block.Width : x;
                y = fromBottom ? (isRow ? thickness : length) - y - block.Height : y;
                placed[index] = new PlacedBlock(block, x - block.X, y - block.Y);
            }

            start += line.Thickness + between;
        }

        var result = new List<PlacedBlock>(blocks.Length);
        for (int i = 0; i < blocks.Length; i++)
        {
            // Space shows only through the distance of its neighbors.
            result.Add(placed[i] ?? new PlacedBlock(new LayoutBlock(blocks[i].Item, 0, 0, 0, isRow ? blocks[i].Height : blocks[i].Width), 0, 0));
        }

        return result;
    }

    private sealed class Line
    {
        internal List<(int Index, double Offset)> Children { get; } = [];

        internal double Length { get; set; }

        internal double Thickness { get; set; }
    }
}
