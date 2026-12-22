// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Shapes.Geometry;
using PowerSharp.SmartArt;

namespace PowerSharp.Rendering.SmartArt;

/// <summary>Gets the geometry of an output shape from <c>dgm:shape</c> (FR-SMA-181).</summary>
internal static class OutputGeometry
{
    private const double AdjustUnits = 100_000;

    /// <summary>Gets the geometry, or <see langword="null"/> for an item without a shape.</summary>
    /// <param name="item">The item.</param>
    /// <param name="adjustments">The adjustments that the layout decided, instead of those of the definition.</param>
    internal static PresetGeometry? Get(LayoutItem item, IReadOnlyList<double>? adjustments = null)
    {
        if (item.Instance.Shape is not { Type: not "none" } shape)
        {
            return null;
        }

        if (shape.Type == "conn")
        {
            // A connector gets its geometry from its route; another item with this type has none.
            return PresetGeometry.Create(PresetShape.Rectangle);
        }

        PresetGeometry geometry = PresetShapeTokens.TryParse(shape.Type, out PresetShape preset) ? PresetGeometry.Create(preset) : PresetGeometry.Create(PresetShape.Rectangle);
        if (adjustments is not null)
        {
            return Adjust(geometry, adjustments);
        }

        IReadOnlyList<AdjustmentInfo> known = shape.Adjustments.Count > 0 ? geometry.DescribeAdjustments() : [];
        foreach (ShapeAdjustment adjustment in shape.Adjustments)
        {
            if (adjustment.Index >= 1 && adjustment.Index <= known.Count)
            {
                geometry = geometry.WithAdjustment(known[adjustment.Index - 1].Name, ToUnits(adjustment.Value));
            }
        }

        return geometry;
    }

    /// <summary>Whether the type of the shape is a known preset.</summary>
    internal static bool IsKnown(ShapeElement shape)
    {
        return shape.Type is "none" or "conn" || PresetShapeTokens.TryParse(shape.Type, out _);
    }

    /// <summary>Sets the first adjustments, which are fractions.</summary>
    internal static PresetGeometry Adjust(PresetGeometry geometry, IReadOnlyList<double> values)
    {
        IReadOnlyList<AdjustmentInfo> known = geometry.DescribeAdjustments();
        for (int i = 0; i < values.Count && i < known.Count; i++)
        {
            geometry = geometry.WithAdjustment(known[i].Name, ToUnits(values[i]));
        }

        return geometry;
    }

    private static long ToUnits(double value)
    {
        return (long)Math.Round(Math.Clamp(double.IsFinite(value) ? value : 0, -10_000, 10_000) * AdjustUnits, MidpointRounding.AwayFromZero);
    }
}
