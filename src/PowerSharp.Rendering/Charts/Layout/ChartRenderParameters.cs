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

    /// <summary>Gets what the shorter side of the chart is longer than the largest bubble of an endless scale, in points.</summary>
    public double BubbleMargin { get; init; } = 10;

    /// <summary>Gets the offset of the scale of bubbles: with the scale s, of which 1 is 100 percent, the largest bubble has the share s / (s + offset) of the shorter side of the chart less <see cref="BubbleMargin"/>.</summary>
    public double BubbleScaleOffset { get; init; } = 10.0 / 3.0;

    /// <summary>Gets how high a contour chart is taken to be for its light, as a share of the height of the plot area.</summary>
    public double SurfaceHeightFraction { get; init; } = 0.63;

    /// <summary>Gets the number of sides that a cylinder is drawn with.</summary>
    public int CylinderSegments { get; init; } = 48;

    /// <summary>Gets the thickness of a 3D pie as a share of its diameter.</summary>
    public double Pie3DThicknessFraction { get; init; } = 0.1;

    /// <summary>Gets the radius of the hole of a sunburst as a share of its radius.</summary>
    public double SunburstHoleFraction { get; init; }

    /// <summary>Gets the distance of the text of a treemap banner from its edges in points.</summary>
    public double TreemapBannerPadding { get; init; } = 2;

    /// <summary>Gets the light that all sides of a 3D shape get.</summary>
    public double AmbientLight { get; init; } = 0.55;

    /// <summary>Gets the light that a side of a 3D shape gets when it faces the light.</summary>
    public double DiffuseLight { get; init; } = 0.45;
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

    /// <summary>Gets the parameters of the shapes of chart kinds.</summary>
    public ChartGeometryParameters Geometry { get; init; } = new();

    /// <summary>Gets the parameters of the scaling of axes.</summary>
    internal AxisScalingParameters AxisScaling { get; init; } = AxisScalingParameters.Default;
}
