// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

namespace PowerSharp.Charts;

/// <summary>How a user shape of a chart is anchored.</summary>
public enum ChartShapeAnchorKind
{
    /// <summary>Two corners as fractions of the chart space; the shape scales with the chart frame.</summary>
    RelativeSize,

    /// <summary>One corner as fractions and a fixed size; the shape keeps its size.</summary>
    AbsoluteSize,
}

/// <summary>Where a user shape sits in its chart (<c>cdr:relSizeAnchor</c> or <c>cdr:absSizeAnchor</c>).</summary>
/// <param name="Kind">The kind.</param>
/// <param name="FromX">The left edge as a fraction of the width of the chart space.</param>
/// <param name="FromY">The top edge as a fraction of the height of the chart space.</param>
/// <param name="ToX">The right edge of a relative anchor.</param>
/// <param name="ToY">The bottom edge of a relative anchor.</param>
/// <param name="Width">The width of an absolute anchor.</param>
/// <param name="Height">The height of an absolute anchor.</param>
public sealed record ChartShapeAnchor(ChartShapeAnchorKind Kind, double FromX, double FromY, double? ToX, double? ToY, Length? Width, Length? Height)
{
    /// <summary>Gives the relative anchor of a shape that stands where its own transform says.</summary>
    /// <param name="shape">The frame of the shape in chart-space coordinates. What lies outside of the chart is cut off, as an anchor cannot say it.</param>
    /// <param name="chart">The size of the chart frame.</param>
    /// <returns>The anchor.</returns>
    internal static ChartShapeAnchor FromFrame(ShapeFrame shape, Size2D chart)
    {
        return new ChartShapeAnchor(
            ChartShapeAnchorKind.RelativeSize,
            Fraction(shape.X, chart.Width),
            Fraction(shape.Y, chart.Height),
            Fraction(shape.X + shape.Width, chart.Width),
            Fraction(shape.Y + shape.Height, chart.Height),
            null,
            null);
    }

    /// <summary>Places the anchor in a chart (SR-CHM-111).</summary>
    /// <param name="chart">The size of the chart frame.</param>
    /// <returns>The box of the shape in chart-space coordinates, which start at the top-left corner of the frame.</returns>
    internal Rect2D GetBounds(Size2D chart)
    {
        Length left = Position(FromX, chart.Width);
        Length top = Position(FromY, chart.Height);
        return Kind == ChartShapeAnchorKind.AbsoluteSize
            ? new Rect2D(left, top, Width ?? Length.Zero, Height ?? Length.Zero)
            : Rect2D.FromEdges(left, top, Position(ToX ?? FromX, chart.Width), Position(ToY ?? FromY, chart.Height)).Normalize();
    }

    /// <summary>Checks the values that a caller gives.</summary>
    /// <param name="paramName">The name of the parameter.</param>
    /// <exception cref="ArgumentException">A value is missing, does not belong to the kind or is out of range.</exception>
    internal void Validate(string paramName)
    {
        bool isValid = Kind switch
        {
            ChartShapeAnchorKind.RelativeSize => ToX is { } x && ToY is { } y && IsFraction(x) && IsFraction(y) && Width is null && Height is null,
            ChartShapeAnchorKind.AbsoluteSize => ToX is null && ToY is null && Width is { Emu: >= 0, IsCoordinate: true } && Height is { Emu: >= 0, IsCoordinate: true },
            _ => false,
        };
        if (!isValid || !IsFraction(FromX) || !IsFraction(FromY))
        {
            throw new ArgumentException("A relative anchor has two corners and an absolute one has a corner and a size that is not negative; the corners are fractions from 0 to 1.", paramName);
        }
    }

    private static bool IsFraction(double value)
    {
        return value is >= 0 and <= 1;
    }

    private static double Fraction(Length position, Length size)
    {
        return size.Emu <= 0 ? 0 : Math.Clamp((double)position.Emu / size.Emu, 0, 1);
    }

    private static Length Position(double fraction, Length size)
    {
        return new Length((long)Math.Round(fraction * size.Emu, MidpointRounding.AwayFromZero));
    }
}
