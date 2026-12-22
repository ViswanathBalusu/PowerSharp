// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Rendering.SmartArt.Constraints;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>The algorithm <c>pyra</c>: levels on top of each other that get wider toward the base (FR-SMA-174).</summary>
/// <remarks>
/// The levels are measured in PowerPoint 16.0 build 20625: the pyramid is as wide as its box without the part of the accents (<c>pyraAcctRatio</c>, 0.33 by
/// default), also when there are none; levels with a height of their own make it smaller in the same proportion; <c>linDir</c> <c>fromT</c> turns it upside down.
/// The places of the accents follow the names of the parameters: PowerPoint did not take a definition of ours that names its accents.
/// </remarks>
internal static class PyramidAlgorithm
{
    internal static LayoutBlock Arrange(LayoutPass pass, LayoutItem item, LayoutSlot slot)
    {
        LayoutItem[] levels = [.. item.Children.Where(static child => !SpaceAlgorithm.IsGap(child))];
        return pass.Flow(item, slot, (_, probe) => Place(pass, item, slot, levels, probe));
    }

    private static LayoutBlock Place(LayoutPass pass, LayoutItem item, LayoutSlot slot, LayoutItem[] levels, bool probe)
    {
        double[] heights = new double[levels.Length];
        for (int i = 0; i < heights.Length; i++)
        {
            heights[i] = Math.Max(0, pass.Solver.Get(levels[i], ConstraintType.Height));
        }

        double sum = heights.Sum();
        double shrink = sum > slot.Height ? slot.Height / sum : 1;
        double height = sum * shrink;
        double ratio = Math.Clamp(pass.Solver.Get(item, ConstraintType.PyramidAccentRatio), 0, 1);
        double whole = slot.Height > 0 ? slot.Width * height / slot.Height : 0;
        double width = whole * (1 - ratio);

        // The point is at the top unless the levels run down from it.
        bool pointsDown = item.Parameters.GetEnum(ParameterId.LinearDirection, DiagramLinearDirection.FromBottom) == DiagramLinearDirection.FromTop;
        bool firstAtTop = item.Parameters.GetEnum(ParameterId.TextDirection, DiagramTextDirection.FromTop) == DiagramTextDirection.FromTop;
        var accents = Accents.Of(item);
        bool hasAccents = accents.IsUsed && ratio > 0;
        double pyramidLeft = hasAccents && accents.IsBefore ? whole - width : 0;
        double left = Alignment.Horizontal(item, slot.Width, hasAccents ? whole : width);
        double top = Alignment.Vertical(item, slot.Height, height);
        var placed = new PlacedBlock[levels.Length];
        double from = 0;
        for (int i = 0; i < levels.Length; i++)
        {
            int index = firstAtTop ? i : levels.Length - 1 - i;
            double size = heights[index] * shrink;
            double near = height > 0 ? from / height : 0;
            double far = height > 0 ? (from + size) / height : 0;
            double levelWidth = width * (pointsDown ? 1 - near : far);
            double inset = width * (far - near) / 2;
            double x = pyramidLeft + ((width - levelWidth) / 2);
            double shorter = Math.Min(levelWidth, size);
            var level = new Level(levelWidth, size, shorter > 0 ? inset / shorter : 0, pointsDown);
            placed[index] = new PlacedBlock(ArrangeLevel(pass, levels[index], slot, level, probe, hasAccents ? accents : null, x, whole, inset), left + (hasAccents ? 0 : x), top + from)
            {
                Rotation = pointsDown && !hasAccents && levels[index].Algorithm == AlgorithmType.Text ? 180 : 0,
            };
            from += size;
        }

        return new LayoutBlock(item, left, top, hasAccents ? whole : width, height, placed);
    }

    private static LayoutBlock ArrangeLevel(LayoutPass pass, LayoutItem child, LayoutSlot slot, Level level, bool probe, Accents? accents, double x, double whole, double inset)
    {
        if (accents is null && child.Algorithm == AlgorithmType.Text)
        {
            return ArrangeShape(pass, child, level, probe);
        }

        double boxWidth = accents is null ? level.Width : whole;
        double shift = accents is null ? 0 : x;
        var blocks = new List<PlacedBlock>();
        foreach (LayoutItem part in child.Children)
        {
            // The step follows the slope at the middle of the level; a stack starts at the base of the pyramid.
            bool isBackground = accents is not null && part.Name == accents.Background;
            if (accents is not null && (isBackground || part.Name == accents.Text))
            {
                double pyramid = accents.IsBefore ? shift + (inset / 2) : shift + level.Width - (inset / 2);
                double edge = accents.IsStacked && !isBackground ? accents.IsBefore ? whole * pass.Solver.Get(child.Parent!, ConstraintType.PyramidAccentRatio) : whole * (1 - pass.Solver.Get(child.Parent!, ConstraintType.PyramidAccentRatio)) : pyramid;
                double start = accents.IsBefore ? 0 : Math.Min(edge, whole);
                double width = accents.IsBefore ? Math.Max(0, edge) : whole - start;
                blocks.Add(new PlacedBlock(pass.ArrangeChild(part, width, level.Height, slot with { Width = width, Height = level.Height }, probe), start, 0));
            }
            else if (accents is null || part.Name == accents.Level || string.IsNullOrEmpty(accents.Level))
            {
                blocks.Add(new PlacedBlock(ArrangeShape(pass, part, level, probe), shift, 0) { Rotation = level.PointsDown && part.Algorithm == AlgorithmType.Text ? 180 : 0 });
            }
            else
            {
                blocks.Add(new PlacedBlock(pass.ArrangeChild(part, level.Width, level.Height, slot with { Width = level.Width, Height = level.Height }, probe), shift, 0));
            }
        }

        return new LayoutBlock(child, 0, 0, boxWidth, level.Height, blocks);
    }

    // The shape of a level: a trapezoid gets the slope of the pyramid.
    private static LayoutBlock ArrangeShape(LayoutPass pass, LayoutItem item, Level level, bool probe)
    {
        LayoutBlock block = pass.Arrange(item, new LayoutSlot(level.Width, level.Height, level.Width, level.Height, probe));
        return item.Instance.Shape?.Type == "trapezoid"
            ? new LayoutBlock(item, 0, 0, block.Width, block.Height, block.Children)
            {
                OverflowPt = block.OverflowPt,
                PrimaryPt = block.PrimaryPt,
                SecondaryPt = block.SecondaryPt,
                Adjustments = [level.Slope],
            }
            : block;
    }

    private readonly record struct Level(double Width, double Height, double Slope, bool PointsDown);

    private sealed record Accents(string? Level, string? Background, string? Text, bool IsBefore, bool IsStacked, bool IsUsed)
    {
        internal static Accents Of(LayoutItem item)
        {
            string? level = Name(ParameterId.PyramidLevelNode);
            string? background = Name(ParameterId.PyramidAccentBackgroundNode);
            string? text = Name(ParameterId.PyramidAccentTextNode);
            return new Accents(
                level,
                background,
                text,
                item.Parameters.GetEnum(ParameterId.PyramidAccentPosition, DiagramPyramidAccentPosition.Before) == DiagramPyramidAccentPosition.Before,
                item.Parameters.GetEnum(ParameterId.PyramidAccentTextMargin, DiagramPyramidAccentTextMargin.Step) == DiagramPyramidAccentTextMargin.Stack,
                item.Children.Any(child => child.Children.Any(part => IsNamed(part, background) || IsNamed(part, text))));

            string? Name(ParameterId id)
            {
                return item.Parameters.TryGetValue(id, out string? name) ? name : null;
            }

            static bool IsNamed(LayoutItem part, string? name)
            {
                return !string.IsNullOrEmpty(name) && string.Equals(part.Name, name, StringComparison.Ordinal);
            }
        }
    }
}
