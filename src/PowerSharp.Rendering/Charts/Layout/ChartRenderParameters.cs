// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Rendering.Charts.Axes;

namespace PowerSharp.Rendering.Charts;

#pragma warning disable PSR003 // Tuning values in points and shares, the units that chart layout computes in (spec 17 section 3.1).

/// <summary>The proportions of the shapes of chart kinds (spec 17 section 6.1, IR-CHR-003). Only tests and calibration change them.</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ChartGeometryParameters
{
    /// <summary>Gets the length of the cap of an error bar in points.</summary>
    public double ErrorBarCapLength { get; init; } = 4.5;

    /// <summary>Gets the tension of smoothed lines.</summary>
    public double SmoothingTension { get; init; } = 1.0 / 6.0;

    /// <summary>Gets what the largest bubble of an endless scale is longer than the shorter side of the outer plot area, in points.</summary>
    public double BubbleMargin { get; init; } = 12;

    /// <summary>Gets the offset of the scale of bubbles: with the scale s, of which 1 is 100 percent, the largest bubble has the share s / (s + offset) of the shorter side of the outer plot area and <see cref="BubbleMargin"/>.</summary>
    public double BubbleScaleOffset { get; init; } = 10.0 / 3.0;

    /// <summary>Gets the number of sides that a cylinder is drawn with.</summary>
    public int CylinderSegments { get; init; } = 48;

    /// <summary>Gets the thickness of a 3D pie as a share of its diameter.</summary>
    public double Pie3DThicknessFraction { get; init; } = 0.12;

    /// <summary>Gets the thickness of the ribbon of a 3D line as a share of the length of the axis of categories.</summary>
    public double RibbonThicknessFraction { get; init; } = 0.003;

    /// <summary>Gets the radius of the hole of a sunburst in rings.</summary>
    public double SunburstHoleRings { get; init; } = 1;

    /// <summary>Gets the distance of the text of a treemap banner from its edges in points.</summary>
    public double TreemapBannerPadding { get; init; } = 3.6;

    /// <summary>Gets the light that all sides of a 3D shape get.</summary>
    public double AmbientLight { get; init; } = 0.4;

    /// <summary>Gets the light that a side of a 3D shape gets when it faces the light.</summary>
    public double DiffuseLight { get; init; } = 0.7476;
}

/// <summary>
/// The tuning parameters of chart rendering (spec 17 section 3.3, IR-CHR-003). They are not needed to draw charts: tests and calibration tools vary
/// them.
/// </summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public sealed record ChartRenderParameters
{
    /// <summary>Gets the parameters that reproduce PowerPoint.</summary>
    public static ChartRenderParameters Default { get; } = new();

    /// <summary>Gets the parameters of the layout.</summary>
    public ChartLayoutParameters Layout { get; init; } = new();

    /// <summary>Gets the parameters of the layout of the extended kinds, for example treemap and waterfall, which PowerPoint lays out with other distances.</summary>
    public ChartLayoutParameters ExtendedLayout { get; init; } = new()
    {
        ElementGap = 3.1,
        TitleMaxWidthFraction = 0.9,
        LegendGap = 4.7,
        LegendSideInset = 4.9,
        LegendSidePadding = 9.8,
        LegendEndPadding = 3.2,
        LegendRowGap = 4.75,
        LegendKeyLineHeights = 0.53,
        LegendRowSpaceFraction = 0.087,
        CategoryLabelLengthFraction = 0.375,
        SecondaryAxisInset = 6.5,
        AxisTitleGap = 6.4,
        DataLabelGap = -1.8,
        TitlePadding = 1.7,
        PlotAreaPadding = -0.2,
        PlotEdgeMargin = 0.75,
        AxisBandOverhang = 0,
        AxisLabelGap = 6.45,
        AxisLabelPadding = -0.6,
        HorizontalAxisLabelGapAscents = 0.079,
        VerticalAxisLabelGapAscents = 0,
        VerticalAxisLabelGapDescents = 0,
        LabelOffsetGapLineHeights = 0,
    };

    /// <summary>Gets the parameters of the shapes of chart kinds.</summary>
    public ChartGeometryParameters Geometry { get; init; } = new();

    /// <summary>Gets the parameters of the scaling of axes.</summary>
    internal AxisScalingParameters AxisScaling { get; init; } = AxisScalingParameters.Default;

    /// <summary>Gets the parameters with the layout that belongs to the kind of a chart.</summary>
    internal ChartRenderParameters For(ChartRenderInput input)
    {
        return input.IsExtended ? this with { Layout = ExtendedLayout } : this;
    }
}
