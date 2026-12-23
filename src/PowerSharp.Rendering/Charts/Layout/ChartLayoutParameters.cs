// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;

namespace PowerSharp.Rendering.Charts;

#pragma warning disable PSR003 // Tuning values in points and shares, the units that chart layout computes in (spec 17 section 3.1).

/// <summary>
/// The distances and shares of chart layout (spec 17 section 6.1, IR-CHR-003). The defaults reproduce PowerPoint; only tests and calibration
/// change them. Lengths are points, and "em" means a multiple of the font size.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ChartLayoutParameters
{
    /// <summary>Gets the distance of the title and the legend from the edge of the chart.</summary>
    public double ChartAreaPadding { get; init; } = 6;

    /// <summary>Gets the distance that the title keeps from what is next to it.</summary>
    public double ElementGap { get; init; } = 6;

    /// <summary>Gets the distance that the legend keeps from the plot area.</summary>
    public double LegendGap { get; init; } = 6;

    /// <summary>Gets how much further inside the outer plot area is.</summary>
    public double PlotAreaPadding { get; init; } = 5;

    /// <summary>Gets the radius of rounded chart corners, which is the same for every size of the chart.</summary>
    public double RoundedCornerRadius { get; init; } = 9;

    /// <summary>Gets the widest title as a share of the width of the chart.</summary>
    public double TitleMaxWidthFraction { get; init; } = 0.8;

    /// <summary>Gets how much higher the box of a title is than its text.</summary>
    public double TitlePadding { get; init; } = 3;

    /// <summary>Gets how much longer the box of a title is than its text.</summary>
    public double TitleSidePadding { get; init; } = 6;

    /// <summary>Gets how much larger the font of an automatic title is than that of the chart.</summary>
    public double AutomaticTitleScale { get; init; } = 1.2;

    /// <summary>Gets the widest entry of a vertical legend as a share of the width of the chart.</summary>
    public double LegendMaxWidthFraction { get; init; } = 1.0 / 3.0;

    /// <summary>Gets the widest horizontal legend as a share of the width of the chart.</summary>
    public double LegendMaxRowWidthFraction { get; init; } = 0.9;

    /// <summary>Gets the highest horizontal legend as a share of the height of the chart.</summary>
    public double LegendMaxHeightFraction { get; init; } = 0.65;

    /// <summary>Gets the side of the square key of a legend entry in line heights.</summary>
    public double LegendKeyLineHeights { get; init; } = 0.45;

    /// <summary>Gets the length of the line key of a legend entry.</summary>
    public double LegendLineKeyLength { get; init; } = 20;

    /// <summary>Gets the width that a line key takes in its entry.</summary>
    public double LegendLineKeySlot { get; init; } = 24;

    /// <summary>Gets the distance between two rows of a legend.</summary>
    public double LegendRowGap { get; init; } = 6;

    /// <summary>Gets the distances beside and between the entries of a legend with one row, together, as a share of the width of all entries.</summary>
    public double LegendRowSpaceFraction { get; init; } = 0.2;

    /// <summary>Gets how much wider a vertical legend is than its widest entry.</summary>
    public double LegendSidePadding { get; init; } = 6;

    /// <summary>Gets the distance of the entries of a vertical legend from its left edge.</summary>
    public double LegendSideInset { get; init; } = 1.5;

    /// <summary>Gets the space above and below the rows of a horizontal legend.</summary>
    public double LegendEndPadding { get; init; }

    /// <summary>Gets the most passes that look for the inner plot area.</summary>
    public int MaxLayoutIterations { get; init; } = 4;

    /// <summary>Gets the distance below which an edge of the inner plot area counts as unchanged.</summary>
    public double ConvergenceTolerance { get; init; } = 0.25;

    /// <summary>Gets how far the bands of the axes reach beyond an automatic outer plot area, and beyond the chart at the right and below for a declared inner one.</summary>
    public double AxisBandOverhang { get; init; } = 6;

    /// <summary>Gets the least distance between the outer plot area and the area between the axes.</summary>
    public double PlotEdgeMargin { get; init; }

    /// <summary>Gets the part of the distance of the labels from their axis that does not grow with the font.</summary>
    public double AxisLabelGap { get; init; }

    /// <summary>Gets the constant part of an axis band next to its labels.</summary>
    public double AxisLabelPadding { get; init; } = 1.5;

    /// <summary>Gets the distance of the labels from a horizontal axis as a multiple of the ascent of their font.</summary>
    public double HorizontalAxisLabelGapAscents { get; init; } = 2.0 / 3.0;

    /// <summary>Gets the part of the distance of the labels from a vertical axis that grows with the ascent of their font.</summary>
    public double VerticalAxisLabelGapAscents { get; init; } = 5.0 / 6.0;

    /// <summary>Gets the part of the distance of the labels from a vertical axis that grows with the descent of their font.</summary>
    public double VerticalAxisLabelGapDescents { get; init; } = 0.5;

    /// <summary>Gets the part of the distance of category labels from their axis that the label offset of the file scales, in heights of their font.</summary>
    public double LabelOffsetGapLineHeights { get; init; } = 0.25;

    /// <summary>Gets the distance between two levels of category labels in addition to that of the labels from the axis.</summary>
    public double LabelLevelPadding { get; init; } = 0.75;

    /// <summary>Gets the largest share of the outer plot area that category labels take.</summary>
    public double MaxCategoryBandFraction { get; init; } = 0.5;

    /// <summary>Gets the length of a major tick mark as a multiple of the ascent of the font of the labels.</summary>
    public double MajorTickLengthAscents { get; init; } = 1.0 / 3.0;

    /// <summary>Gets the length of a minor tick mark as a multiple of the ascent of the font of the labels.</summary>
    public double MinorTickLengthAscents { get; init; } = 0.25;

    /// <summary>
    /// Gets the length at which category labels below the plot area are cut, as a share of the height of the outer plot area. More than 0 selects the way in which
    /// the extended kinds show labels that are too long for their categories: in two rows, then turned by 30, 60 and 90 degrees.
    /// </summary>
    public double CategoryLabelLengthFraction { get; init; }

    /// <summary>Gets the space at the left and at the right of a plot area that has a secondary value axis.</summary>
    public double SecondaryAxisInset { get; init; }

    /// <summary>Gets the longest label that stands in two rows, as a multiple of the distance of two categories.</summary>
    public double StaggeredLabelFraction { get; init; } = 1.35;

    /// <summary>Gets the distance of the two rows of labels in line heights.</summary>
    public double StaggeredRowLineHeights { get; init; } = 1.08;

    /// <summary>Gets the most space along the axis that a label turned by 30 or 60 degrees takes, as a multiple of the distance of two categories.</summary>
    public double TurnedLabelFraction { get; init; } = 1.54;

    /// <summary>Gets the distance of the title of an axis from the labels, in addition to the space around its text.</summary>
    public double AxisTitleGap { get; init; }

    /// <summary>Gets the distance between the label of the display unit and the title of the axis.</summary>
    public double DisplayUnitGap { get; init; } = 6;

    /// <summary>Gets the share of the width and of the height that an automatic plot area leaves free at each side for the labels around a pie or a ring.</summary>
    public double PieLabelRoomFraction { get; init; } = 1.0 / 16.0;

    /// <summary>Gets the length of the lines of radar labels as a share of the width of the chart.</summary>
    public double RadarLabelWidthFraction { get; init; } = 0.25;

    /// <summary>Gets the distance of the category labels from the corners of a radar chart as a share of its radius.</summary>
    public double RadarLabelGapFraction { get; init; } = 0.04;

    /// <summary>Gets how much wider the column of the names of a data table without keys is than the widest name.</summary>
    public double DataTableNamePadding { get; init; } = 4.5;

    /// <summary>Gets how much higher a row of the data table is than its text.</summary>
    public double DataTableRowPadding { get; init; } = 3.37;

    /// <summary>Gets the distance of the data table from the band of the axes at its left.</summary>
    public double DataTableLeftInset { get; init; } = 12;

    /// <summary>Gets the part of the distance of radar labels at the sides that grows with the font, in em.</summary>
    public double RadarSideGapEm { get; init; } = 0.573;

    /// <summary>Gets how far the labels at the sides of a radar chart reach beyond the outer plot area.</summary>
    public double RadarSideOverhang { get; init; } = 3;

    /// <summary>Gets the part of the distance of radar labels above and below that grows with the font, in em.</summary>
    public double RadarVerticalGapEm { get; init; } = 0.318;

    /// <summary>Gets how far the labels above and below a radar chart reach beyond the outer plot area.</summary>
    public double RadarVerticalOverhang { get; init; } = 5.26;

    /// <summary>Gets the distance of a data label from its point.</summary>
    public double DataLabelGap { get; init; } = 3;

    /// <summary>Gets the widest data label with a size of its text as a share of the width of the chart.</summary>
    public double DataLabelMaxWidthFraction { get; init; } = 0.2;

    /// <summary>Gets the distance of a data label from its point from which on it has a leader line.</summary>
    public double LeaderLineMinDistance { get; init; } = 5;

    /// <summary>Gets the distance of the label of a trendline from the end of the line and from the edges of the plot area.</summary>
    public double TrendlineLabelGap { get; init; } = 6;

    /// <summary>Gets the number of characters without a sign that a number in the label of a trendline has at most.</summary>
    public int TrendlineNumberLength { get; init; } = 6;
}
