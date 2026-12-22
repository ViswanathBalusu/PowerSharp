// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt.Algorithms;

/// <summary>Places a block in the space of its container by the alignment parameters, whose default is the center.</summary>
internal static class Alignment
{
    /// <summary>Whether the content keeps its distance from the left edge.</summary>
    internal static bool KeepsHorizontal(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.HorizontalAlignment, DiagramHorizontalAlignment.Center) == DiagramHorizontalAlignment.None;
    }

    /// <summary>Whether the content keeps its distance from the top edge.</summary>
    internal static bool KeepsVertical(LayoutItem item)
    {
        return item.Parameters.GetEnum(ParameterId.VerticalAlignment, DiagramVerticalAlignment.Middle) == DiagramVerticalAlignment.None;
    }

    /// <summary>Gets the left edge of the content by <c>horzAlign</c>.</summary>
    /// <param name="item">The container.</param>
    /// <param name="available">The width of the box.</param>
    /// <param name="size">The width of the content.</param>
    /// <param name="keep">The result for <c>none</c>.</param>
    internal static double Horizontal(LayoutItem item, double available, double size, double keep = 0)
    {
        return item.Parameters.GetEnum(ParameterId.HorizontalAlignment, DiagramHorizontalAlignment.Center) switch
        {
            DiagramHorizontalAlignment.Left => 0,
            DiagramHorizontalAlignment.Right => available - size,
            DiagramHorizontalAlignment.None => keep,
            _ => (available - size) / 2,
        };
    }

    /// <summary>Gets the top edge of the content by <c>vertAlign</c>.</summary>
    internal static double Vertical(LayoutItem item, double available, double size, double keep = 0)
    {
        return item.Parameters.GetEnum(ParameterId.VerticalAlignment, DiagramVerticalAlignment.Middle) switch
        {
            DiagramVerticalAlignment.Top => 0,
            DiagramVerticalAlignment.Bottom => available - size,
            DiagramVerticalAlignment.None => keep,
            _ => (available - size) / 2,
        };
    }

    /// <summary>Gets the place of a child across the flow of a row (<c>nodeVertAlign</c>) or a column (<c>nodeHorzAlign</c>).</summary>
    internal static double Across(LayoutItem item, bool isRow, double available, double size)
    {
        int position = isRow
            ? (int)item.Parameters.GetEnum(ParameterId.NodeVerticalAlignment, DiagramNodeVerticalAlignment.Middle)
            : (int)item.Parameters.GetEnum(ParameterId.NodeHorizontalAlignment, DiagramNodeHorizontalAlignment.Center);

        // Both enumerations have the start, the middle and the end in this order.
        return position switch { 0 => 0, 2 => available - size, _ => (available - size) / 2 };
    }
}
