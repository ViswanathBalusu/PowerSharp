// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts.Axes;

/// <summary>The title and the label of the display unit of one axis, after layout.</summary>
internal sealed record AxisTitleBlocks(ChartAxisInput Axis, ChartTextBlock? Title, ChartTextBlock? Unit);

/// <summary>
/// Places the titles of axes and the labels of their display units (T17.08.05, FR-CHR-061, FR-CHR-063): the unit is beside the tick labels at the right or
/// upper end of the axis, and the title behind it in the middle.
/// </summary>
internal static class AxisTitleLayout
{
    internal static AxisTitleBlocks Measure(ChartAxisInput axis, ChartRect chart, ChartTextMeasurer text, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(axis);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(parameters);
        return new AxisTitleBlocks(axis, MeasureText(axis.Title), MeasureText(axis.UnitLabel));

        // The text of a vertical axis reads from below unless the file says otherwise. That of the series is upright.
        ChartTextBlock? MeasureText(ChartTitleInput? input)
        {
            if (input is null)
            {
                return null;
            }

            double rotation = input.Text.RotationDegrees == 0 && !input.Text.HasRotation && !axis.IsHorizontal && axis.Role != AxisRole.Series ? -90 : input.Text.RotationDegrees;
            double length = Math.Abs(rotation % 180) == 90 ? chart.Height : chart.Width;
            return text.Measure(input.Text, parameters.TitleMaxWidthFraction * length, rotation);
        }
    }

    /// <summary>Gets the space that the texts need beside the tick labels. A title that lies over the plot area needs none.</summary>
    internal static double GetDepth(AxisTitleBlocks blocks, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(parameters);
        double unit = GetSize(blocks.Unit, blocks.Axis, parameters).Across;
        double title = blocks.Axis.Title is { IsOverlay: false } ? GetSize(blocks.Title, blocks.Axis, parameters).Across : 0;
        return unit + title + (title > 0 ? parameters.AxisTitleGap + (unit > 0 ? parameters.DisplayUnitGap : 0) : 0);
    }

    /// <summary>Gets the automatic box of the title.</summary>
    /// <param name="blocks">The texts.</param>
    /// <param name="side">The side of the plot area.</param>
    /// <param name="inner">The inner plot area.</param>
    /// <param name="band">The space of the tick labels at the side.</param>
    /// <param name="parameters">The parameters.</param>
    internal static ChartRect PlaceTitle(AxisTitleBlocks blocks, AxisPosition side, ChartRect inner, double band, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(parameters);
        double unit = GetSize(blocks.Unit, blocks.Axis, parameters).Across;
        (double along, double across) = GetSize(blocks.Title, blocks.Axis, parameters);
        double middle = blocks.Axis.IsHorizontal ? inner.CenterX : inner.CenterY;
        return GetBox(side, inner, band + parameters.AxisTitleGap + unit + (unit > 0 ? parameters.DisplayUnitGap : 0), middle - (along / 2), along, across);
    }

    /// <summary>Gets the automatic box of the label of the display unit.</summary>
    /// <param name="blocks">The texts.</param>
    /// <param name="side">The side of the plot area.</param>
    /// <param name="inner">The inner plot area.</param>
    /// <param name="band">The space of the tick labels at the side.</param>
    /// <param name="parameters">The parameters.</param>
    internal static ChartRect PlaceUnit(AxisTitleBlocks blocks, AxisPosition side, ChartRect inner, double band, ChartLayoutParameters parameters)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(parameters);
        (double along, double across) = GetSize(blocks.Unit, blocks.Axis, parameters);
        return GetBox(side, inner, band, blocks.Axis.IsHorizontal ? inner.Right - along : inner.Y, along, across);
    }

    private static ChartRect GetBox(AxisPosition side, ChartRect inner, double distance, double start, double along, double across)
    {
        return side switch
        {
            AxisPosition.Left => new ChartRect(inner.X - distance - across, start, across, along),
            AxisPosition.Right => new ChartRect(inner.Right + distance, start, across, along),
            AxisPosition.Top => new ChartRect(start, inner.Y - distance - across, along, across),
            _ => new ChartRect(start, inner.Bottom + distance, along, across),
        };
    }

    private static (double Along, double Across) GetSize(ChartTextBlock? block, ChartAxisInput axis, ChartLayoutParameters parameters)
    {
        if (block is null)
        {
            return default;
        }

        (double width, double height) = block.GetBox(parameters.TitleSidePadding, parameters.TitlePadding);
        return axis.IsHorizontal ? (width, height) : (height, width);
    }
}
