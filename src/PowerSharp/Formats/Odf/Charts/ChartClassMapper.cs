// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Charts;

namespace PowerSharp.Formats.Odf.Charts;

/// <summary>What ODF says about the type of a chart or a series: its class and the properties that vary it.</summary>
/// <param name="Class">The class without the namespace prefix, for example <c>bar</c>.</param>
internal sealed record ChartClassTraits(string Class)
{
    /// <summary>Gets a value indicating whether the bars lie (<c>chart:vertical</c>, which is about the category axis).</summary>
    public bool IsVertical { get; init; }

    public bool IsStacked { get; init; }

    public bool IsPercentage { get; init; }

    public bool Is3D { get; init; }

    /// <summary>Gets a value indicating whether the series stand behind each other.</summary>
    public bool IsDeep { get; init; }

    /// <summary>Gets the <c>chart:solid-type</c> of the bars, or <see langword="null"/>.</summary>
    public string? Solid { get; init; }

    /// <summary>Gets a value indicating whether the points have symbols, or <see langword="null"/> when nothing says so.</summary>
    public bool? HasSymbols { get; init; }

    /// <summary>Gets a value indicating whether lines connect the points, or <see langword="null"/> when nothing says so.</summary>
    public bool? HasLines { get; init; }

    /// <summary>Gets the <c>chart:interpolation</c>, or <see langword="null"/>.</summary>
    public string? Interpolation { get; init; }

    public bool IsExploded { get; init; }
}

/// <summary>Maps chart classes to chart types and back (FR-ODP-271, spec 23 section 5.9). Stock charts depend on the number of their series and have a method of their own.</summary>
internal static class ChartClassMapper
{
    /// <summary>Gets the type of a chart or a series.</summary>
    /// <param name="traits">What ODF says.</param>
    /// <param name="isApproximated">Whether the type is only the nearest one.</param>
    /// <returns>The type, or <see langword="null"/> for a class that has none.</returns>
    public static ChartType? ToType(ChartClassTraits traits, out bool isApproximated)
    {
        ArgumentNullException.ThrowIfNull(traits);
        isApproximated = false;
        int stacking = traits.IsPercentage ? 2 : traits.IsStacked ? 1 : 0;
        switch (traits.Class)
        {
            case "bar":
                if (!traits.Is3D)
                {
                    return (traits.IsVertical ? ChartType.ClusteredBar : ChartType.ClusteredColumn) + stacking;
                }

                ChartType first = (traits.Solid, traits.IsVertical) switch
                {
                    ("cylinder", false) => ChartType.ClusteredCylinder,
                    ("cone", false) => ChartType.ClusteredCone,
                    ("pyramid", false) => ChartType.ClusteredPyramid,
                    (_, false) => ChartType.ClusteredColumn3D,
                    ("cylinder", true) => ChartType.ClusteredHorizontalCylinder,
                    ("cone", true) => ChartType.ClusteredHorizontalCone,
                    ("pyramid", true) => ChartType.ClusteredHorizontalPyramid,
                    _ => ChartType.ClusteredBar3D,
                };

                // Columns have a type for series behind each other; bars do not.
                bool isDeep = traits.IsDeep && stacking == 0;
                isApproximated = isDeep && traits.IsVertical;
                return first + (isDeep && !traits.IsVertical ? 3 : stacking);
            case "line":
                isApproximated = IsStep(traits.Interpolation) || (traits.Is3D && stacking > 0);
                return traits.Is3D ? ChartType.Line3D : (traits.HasSymbols == true ? ChartType.LineWithMarkers : ChartType.Line) + stacking;
            case "area":
                return (traits.Is3D ? ChartType.Area3D : ChartType.Area) + stacking;
            case "circle":
                return (traits.Is3D, traits.IsExploded) switch
                {
                    (true, true) => ChartType.ExplodedPie3D,
                    (true, false) => ChartType.Pie3D,
                    (false, true) => ChartType.ExplodedPie,
                    _ => ChartType.Pie,
                };
            case "ring":
                isApproximated = traits.Is3D;
                return traits.IsExploded ? ChartType.ExplodedDoughnut : ChartType.Doughnut;
            case "scatter":
                isApproximated = IsStep(traits.Interpolation);
                if (traits.HasLines != true)
                {
                    return ChartType.ScatterWithMarkers;
                }

                return (IsSmooth(traits.Interpolation), traits.HasSymbols != false) switch
                {
                    (true, true) => ChartType.ScatterWithSmoothLinesAndMarkers,
                    (true, false) => ChartType.ScatterWithSmoothLines,
                    (false, true) => ChartType.ScatterWithStraightLinesAndMarkers,
                    _ => ChartType.ScatterWithStraightLines,
                };
            case "bubble":
                return ChartType.Bubble;
            case "radar":
                isApproximated = stacking > 0;
                return traits.HasSymbols == false ? ChartType.Radar : ChartType.RadarWithMarkers;
            case "filled-radar":
                isApproximated = stacking > 0;
                return ChartType.FilledRadar;
            case "surface":
                return ChartType.Surface3D;
            case "gantt":
                isApproximated = true;
                return ChartType.StackedBar;
            default:
                return null;
        }
    }

    /// <summary>Gets the type of a stock chart.</summary>
    /// <param name="prices">The number of series with prices.</param>
    /// <param name="hasVolume">Whether a series of bars is before them.</param>
    /// <returns>The type, or <see langword="null"/> for a number of series that no type has.</returns>
    public static ChartType? ToStockType(int prices, bool hasVolume)
    {
        return (prices, hasVolume) switch
        {
            (3, false) => ChartType.HighLowClose,
            (4, false) => ChartType.OpenHighLowClose,
            (3, true) => ChartType.VolumeHighLowClose,
            (4, true) => ChartType.VolumeOpenHighLowClose,
            _ => null,
        };
    }

    /// <summary>Tells whether an interpolation draws curves.</summary>
    /// <param name="interpolation">The value, or <see langword="null"/>.</param>
    /// <returns>The answer.</returns>
    public static bool IsSmooth(string? interpolation)
    {
        return interpolation is "cubic-spline" or "b-spline";
    }

    /// <summary>Gets what ODF says for a group of the model.</summary>
    /// <param name="group">The group.</param>
    /// <param name="isApproximated">Whether the class says less than the group.</param>
    /// <returns>The class with its properties, or <see langword="null"/> for a group that ODF has no class for.</returns>
    public static ChartClassTraits? FromGroup(ChartGroup group, out bool isApproximated)
    {
        ArgumentNullException.ThrowIfNull(group);
        isApproximated = false;
        switch (group)
        {
            case BarChartGroup bar:
                return new ChartClassTraits("bar")
                {
                    IsVertical = bar.Direction == BarDirection.Bar,
                    IsStacked = bar.Grouping == BarGrouping.Stacked,
                    IsPercentage = bar.Grouping == BarGrouping.PercentStacked,
                    Is3D = bar.Is3D,
                    IsDeep = bar.Grouping == BarGrouping.Standard,
                    Solid = bar.Is3D ? NameOf(bar.Shape) : null,
                };
            case LineChartGroup line:
                return Stack(new ChartClassTraits("line") { Is3D = line.Is3D, IsDeep = line.Is3D }, line.Grouping);
            case AreaChartGroup area:
                return Stack(new ChartClassTraits("area") { Is3D = area.Is3D, IsDeep = area.Is3D && area.Grouping == LineGrouping.Standard }, area.Grouping);
            case PieChartGroup pie:
                return new ChartClassTraits("circle") { Is3D = pie.Is3D };
            case OfPieChartGroup:
                // The second plot of a pie of pie has no form.
                isApproximated = true;
                return new ChartClassTraits("circle");
            case DoughnutChartGroup:
                return new ChartClassTraits("ring");
            case ScatterChartGroup:
                return new ChartClassTraits("scatter");
            case BubbleChartGroup:
                return new ChartClassTraits("bubble");
            case RadarChartGroup radar:
                return new ChartClassTraits(radar.Style == RadarStyle.Filled ? "filled-radar" : "radar");
            case StockChartGroup:
                return new ChartClassTraits("stock");
            case SurfaceChartGroup surface:
                isApproximated = !surface.Is3D || surface.Wireframe;
                return new ChartClassTraits("surface") { Is3D = true, IsDeep = true };
            default:
                return null;
        }
    }

    /// <summary>Gets the solid type of a shape of bars.</summary>
    /// <param name="shape">The shape.</param>
    /// <returns>The value of <c>chart:solid-type</c>.</returns>
    public static string NameOf(BarShape shape)
    {
        return shape switch
        {
            BarShape.Cylinder => "cylinder",
            BarShape.Cone or BarShape.ConeToMax => "cone",
            BarShape.Pyramid or BarShape.PyramidToMax => "pyramid",
            _ => "cuboid",
        };
    }

    /// <summary>Gets the shape of bars of a solid type.</summary>
    /// <param name="solid">The value of <c>chart:solid-type</c>, or <see langword="null"/>.</param>
    /// <returns>The shape.</returns>
    public static BarShape ShapeOf(string? solid)
    {
        return solid switch
        {
            "cylinder" => BarShape.Cylinder,
            "cone" => BarShape.Cone,
            "pyramid" => BarShape.Pyramid,
            _ => BarShape.Box,
        };
    }

    private static ChartClassTraits Stack(ChartClassTraits traits, LineGrouping grouping)
    {
        return traits with { IsStacked = grouping == LineGrouping.Stacked, IsPercentage = grouping == LineGrouping.PercentStacked };
    }

    private static bool IsStep(string? interpolation)
    {
        return interpolation?.StartsWith("step-", StringComparison.Ordinal) == true;
    }
}
