// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

#pragma warning disable PSR003 // The position and size of a layout are fractions of the chart, not Length values.

namespace PowerSharp.Charts;

/// <summary>Which area a layout of the plot area is for (<c>c:layoutTarget</c>).</summary>
public enum LayoutTarget
{
    /// <summary>The plot area with its tick labels.</summary>
    Outer = 0,

    /// <summary>The rectangle of the axes. Only the plot area can have it.</summary>
    Inner = 1,
}

/// <summary>What a number of a layout stands for (<c>c:xMode</c> and the others).</summary>
public enum LayoutMode
{
    /// <summary>For a position the distance from the edge of the chart; for a size the right or bottom edge. A fraction of the chart.</summary>
    Edge = 0,

    /// <summary>For a position the distance from the automatic position; for a size the size itself. A fraction of the chart.</summary>
    Factor = 1,
}

/// <summary>
/// The position and size that the user gave a chart element (<c>c:manualLayout</c>, ECMA-376 Part 1 §21.2.2.95; spec 16 section 3.9), as fractions of the chart. An element without one is placed automatically.
/// </summary>
/// <param name="Target">Which area it is for. <see cref="LayoutTarget.Inner"/> is only allowed for the plot area.</param>
/// <param name="XMode">What <paramref name="X"/> stands for.</param>
/// <param name="YMode">What <paramref name="Y"/> stands for.</param>
/// <param name="WidthMode">What <paramref name="Width"/> stands for.</param>
/// <param name="HeightMode">What <paramref name="Height"/> stands for.</param>
/// <param name="X">The horizontal position, or <see langword="null"/> when it is automatic.</param>
/// <param name="Y">The vertical position, or <see langword="null"/> when it is automatic.</param>
/// <param name="Width">The width, or <see langword="null"/> when it is automatic.</param>
/// <param name="Height">The height, or <see langword="null"/> when it is automatic.</param>
public sealed record ManualLayout(
    LayoutTarget Target = LayoutTarget.Outer,
    LayoutMode XMode = LayoutMode.Factor,
    LayoutMode YMode = LayoutMode.Factor,
    LayoutMode WidthMode = LayoutMode.Factor,
    LayoutMode HeightMode = LayoutMode.Factor,
    double? X = null,
    double? Y = null,
    double? Width = null,
    double? Height = null)
{
    /// <summary>Refuses a layout that an element cannot have.</summary>
    /// <param name="value">The layout.</param>
    /// <param name="isPlotArea">Whether the element is the plot area.</param>
    internal static void Validate(ManualLayout? value, bool isPlotArea = false)
    {
        if (value is null)
        {
            return;
        }

        if (value.Target == LayoutTarget.Inner && !isPlotArea)
        {
            throw new ArgumentException("Only the plot area can have a layout with the target Inner.", nameof(value));
        }

        if (!Enum.IsDefined(value.Target) || !IsMode(value.XMode) || !IsMode(value.YMode) || !IsMode(value.WidthMode) || !IsMode(value.HeightMode)
            || !IsFinite(value.X) || !IsFinite(value.Y) || !IsFinite(value.Width) || !IsFinite(value.Height))
        {
            throw new ArgumentException("The target and the modes of a layout must be members of their enumerations, and its numbers must be finite.", nameof(value));
        }

        static bool IsMode(LayoutMode mode)
        {
            return Enum.IsDefined(mode);
        }

        static bool IsFinite(double? number)
        {
            return number is not { } given || double.IsFinite(given);
        }
    }
}
