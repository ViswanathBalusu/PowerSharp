// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Applies what a user changed by hand, the <c>cust*</c> attributes of a presentation point (FR-SMA-183).</summary>
/// <remarks>
/// Measured in PowerPoint 16.0 build 20625 (docs/smartart/engine-notes.md): sizes change before the algorithm places the children, so the neighbors move away. Then
/// the item moves by <c>custLinFact*</c> plus <c>custLinFactNeighbor*</c>, both parts of its size without <c>custScale*</c>, but not out of the frame.
/// </remarks>
internal static class CustomPlacementApplier
{
    /// <summary>Changes the size of an item before its placement.</summary>
    /// <param name="item">The item.</param>
    /// <param name="width">The width from the constraints.</param>
    /// <param name="height">The height from the constraints.</param>
    /// <param name="scaleX">The scale of the container for widths.</param>
    /// <param name="scaleY">The scale of the container for heights.</param>
    internal static (double Width, double Height) Resize(LayoutItem item, double width, double height, double scaleX, double scaleY)
    {
        if (item.Custom is not { } custom)
        {
            return (width, height);
        }

        width = custom.SizeX is { } sizeX ? LayoutUnits.FromEmu(sizeX) * scaleX : width;
        height = custom.SizeY is { } sizeY ? LayoutUnits.FromEmu(sizeY) * scaleY : height;
        return (Math.Max(0, width * Factor(custom.ScaleX)), Math.Max(0, height * Factor(custom.ScaleY)));
    }

    /// <summary>Gets how far an item moves from the place that the algorithm gave it.</summary>
    /// <param name="placed">The item.</param>
    /// <param name="left">The left edge of its content in the frame.</param>
    /// <param name="top">The top edge of its content.</param>
    /// <param name="frameWidth">The width of the frame.</param>
    /// <param name="frameHeight">The height of the frame.</param>
    internal static (double X, double Y) GetShift(PlacedBlock placed, double left, double top, double frameWidth, double frameHeight)
    {
        LayoutBlock block = placed.Block;
        if (block.Item.Custom is not { } custom)
        {
            return default;
        }

        // On a circle the distance from the neighbors has no effect.
        bool hasNeighbors = block.Item.Parent?.Algorithm != AlgorithmType.Cycle;
        double x = (Offset(custom.LinearFactorX, hasNeighbors ? custom.NeighborFactorX : null) * Unscaled(block.Width, custom.ScaleX)) + placed.RadialShift.X;
        double y = (Offset(custom.LinearFactorY, hasNeighbors ? custom.NeighborFactorY : null) * Unscaled(block.Height, custom.ScaleY)) + placed.RadialShift.Y;
        return (x == 0 ? 0 : KeepInside(left, x, frameWidth - block.Width), y == 0 ? 0 : KeepInside(top, y, frameHeight - block.Height));

        static double KeepInside(double place, double shift, double last)
        {
            return Math.Clamp(place + shift, 0, Math.Max(0, last)) - place;
        }

        static double Offset(int? own, int? neighbor)
        {
            return LayoutUnits.FromCustomFactor(own ?? 0) + LayoutUnits.FromCustomFactor(neighbor ?? 0);
        }

        static double Unscaled(double size, int? scale)
        {
            return Factor(scale) > 0 ? size / Factor(scale) : size;
        }
    }

    private static double Factor(int? scale)
    {
        return scale is { } value ? Math.Max(0, LayoutUnits.FromCustomFactor(value)) : 1;
    }
}
