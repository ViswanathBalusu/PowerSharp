// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Lint.Color;

namespace PowerSharp.Rendering.Charts;

/// <summary>How far two colors are from each other.</summary>
/// <param name="Plain">The difference (CIEDE2000).</param>
/// <param name="Simulated">The smaller one of the differences with a color vision deficiency.</param>
/// <param name="Deficiency">The name of that deficiency.</param>
internal readonly record struct ChartColorDifference(double Plain, double Simulated, string Deficiency)
{
    internal bool IsTooSmall(double plain, double simulated)
    {
        return Plain < plain || Simulated < simulated;
    }
}

/// <summary>A color as it is and as it looks with each deficiency (PSL1705, spec 17 section 6.16).</summary>
internal sealed record ChartColorLook(LabColor Plain, LabColor Protanopia, LabColor Deuteranopia)
{
    /// <summary>The most series or points whose colors are compared.</summary>
    internal const int MaxItems = 50;

    internal static ChartColorLook Of(ColorF color)
    {
        return new ChartColorLook(LabColor.From(color), ColorVisionDeficiency.Protanopia.Simulate(color), ColorVisionDeficiency.Deuteranopia.Simulate(color));
    }

    internal ChartColorDifference CompareTo(ChartColorLook other)
    {
        double protanopia = Ciede2000.GetDifference(Protanopia, other.Protanopia);
        double deuteranopia = Ciede2000.GetDifference(Deuteranopia, other.Deuteranopia);
        return new ChartColorDifference(
            Ciede2000.GetDifference(Plain, other.Plain),
            Math.Min(protanopia, deuteranopia),
            protanopia <= deuteranopia ? ColorVisionDeficiency.Protanopia.Name : ColorVisionDeficiency.Deuteranopia.Name);
    }

    /// <summary>Gets the colors that tell the series of a chart apart, or the points of a series with a color each.</summary>
    internal static IEnumerable<(PlottedSeries Series, int? Point, ChartKeyColor Key)> GetKeys(ChartRenderInput input, ChartLayout layout)
    {
        if (ChartColors.FindVaried(input) is { } varied)
        {
            (PlottedGroup group, PlottedSeries series) = varied;
            return layout.Series[series.Position].Points.Where(static point => !point.NotPlotted)
                .Select(point => (series, (int?)point.PointIndex, Key: ChartColors.GetKey(group, series, point.PointIndex)))
                .Where(static item => item.Key is not null).Select(static item => (item.series, item.Item2, item.Key!.Value));
        }

        return input.Groups.Where(static group => group.Renderer is { IsAvailable: true } && group.Kind is not (ChartGroupKind.Surface or ChartGroupKind.Surface3D or ChartGroupKind.Stock))
            .SelectMany(static group => group.Series.Select(series => (Group: group, Series: series)))
            .Where(item => layout.Series[item.Series.Position].Points.Any(static point => !point.NotPlotted))
            .OrderBy(static item => item.Series.Position)
            .Select(static item => (item.Series, (int?)null, Key: ChartColors.GetKey(item.Group, item.Series)))
            .Where(static item => item.Key is not null).Select(static item => (item.Series, item.Item2, item.Key!.Value));
    }
}
