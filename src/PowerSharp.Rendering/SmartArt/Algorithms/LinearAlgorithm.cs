// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>lin</c>: children in a row or a column (FR-SMA-171).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625: only children with the algorithm <c>sp</c> or <c>conn</c> make space, <c>sp</c>, <c>sibSp</c> and <c>chAlign</c> have
/// no effect, and a flow that is too long shrinks along its direction (<c>fallback</c> <c>1D</c>, the default) or in both (<c>2D</c>).
/// </remarks>
internal static class LinearAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot, DiagramLinearDirection defaultDirection = DiagramLinearDirection.FromLeft)
    {
        FlowDirection direction = Reversal.OfLinear(item, defaultDirection);
        bool isUniform = item.Parameters.GetEnum(ParameterId.Fallback, DiagramFallbackDimension.OneDimensional) == DiagramFallbackDimension.TwoDimensional;

        // The lengths of children that their text made longer: a smaller scale shrinks these and does not let them grow again.
        double[] grown = new double[item.Children.Count];
        return pass.Flow(item, slot, (scale, probe) => Place(pass, item, slot, direction, isUniform, scale, probe, grown));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, FlowDirection direction, bool isUniform, double scale, bool probe, double[] grown)
    {
        bool isRow = direction.IsRow;
        double scaleX = isRow || isUniform ? scale : 1;
        double scaleY = !isRow || isUniform ? scale : 1;
        var blocks = new LayoutBlock[item.Children.Count];
        double length = 0;
        double thickness = 0;
        for (int i = 0; i < blocks.Length; i++)
        {
            LayoutItem child = item.Children[i];
            (double width, double height) = pass.SizeOf(child, slot, scaleX, scaleY, cuts: !isUniform);
            LayoutBlock block;
            if (scale < 1 && grown[i] > 0)
            {
                (width, height) = isRow ? (grown[i] * scale, height) : (width, grown[i] * scale);
                block = pass.Arrange(child, isRow ? new LayoutSlot(width, height, width, slot.Height, probe) : new LayoutSlot(width, height, slot.Width, height, probe));
            }
            else
            {
                block = pass.ArrangeChild(child, width, height, slot, probe);
            }

            if (scale == 1)
            {
                grown[i] = isRow ? (block.GrewWider ? block.Width : 0) : (block.GrewHigher ? block.Height : 0);
            }

            blocks[i] = block;
            length += isRow ? block.Width : block.Height;
            if (!SpaceAlgorithm.IsGap(child))
            {
                thickness = Math.Max(thickness, isRow ? block.Height : block.Width);
            }
        }

        double boxLength = isRow ? slot.Width : slot.Height;
        double boxThickness = isRow ? slot.Height : slot.Width;

        // Shrinking the length alone cannot make the row thinner.
        bool fits = length <= boxLength + LayoutPass.FitTolerance && (thickness <= boxThickness + LayoutPass.FitTolerance || (scale < 1 && !isUniform));
        double left = isRow ? Alignment.Horizontal(item, slot.Width, length) : Alignment.Horizontal(item, slot.Width, thickness);
        double top = isRow ? Alignment.Vertical(item, slot.Height, thickness) : Alignment.Vertical(item, slot.Height, length);
        var placed = new List<PlacedBlock>(blocks.Length);
        double position = direction.IsReversed ? (isRow ? left : top) + length : isRow ? left : top;
        foreach (LayoutBlock block in blocks)
        {
            double size = isRow ? block.Width : block.Height;
            position -= direction.IsReversed ? size : 0;
            double across = Alignment.Across(item, isRow, thickness, isRow ? block.Height : block.Width) + (isRow ? top : left);
            placed.Add(isRow ? new PlacedBlock(block, position - block.X, across - block.Y) : new PlacedBlock(block, across - block.X, position - block.Y));
            position += direction.IsReversed ? 0 : size;
        }

        ConnectorAlgorithm.Connect(pass, item, placed, isRing: false);
        return new LayoutBlock(item, left, top, isRow ? length : thickness, isRow ? thickness : length, placed) { Fits = fits, Slack = boxLength - length };
    }
}
