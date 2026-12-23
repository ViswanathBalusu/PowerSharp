// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>A wall or the floor of a 3D chart.</summary>
/// <param name="Style">The format.</param>
/// <param name="Thickness">The thickness in percent of the shorter of the width and the height of the chart.</param>
/// <param name="Pictures">Where a picture goes, or <see langword="null"/>.</param>
internal sealed record ChartWallInput(ChartElementStyle Style, double Thickness, PictureOptions? Pictures)
{
    /// <summary>Gets a wall that is not seen.</summary>
    internal static ChartWallInput None { get; } = new(ChartElementStyle.None, 0, null);
}

/// <summary>What a 3D chart declares about its space (<c>c:view3D</c>, <c>c:floor</c>, <c>c:sideWall</c>, <c>c:backWall</c>).</summary>
/// <param name="View">The view.</param>
/// <param name="HeightPercent">The height in percent of the length of the categories, or <see langword="null"/> for the shape of the plot area.</param>
/// <param name="DepthPercent">The depth in percent of what the series need.</param>
internal sealed record ChartSpaceInput(ChartView View, double? HeightPercent, double DepthPercent)
{
    internal ChartWallInput Floor { get; init; } = ChartWallInput.None;

    internal ChartWallInput SideWall { get; init; } = ChartWallInput.None;

    internal ChartWallInput BackWall { get; init; } = ChartWallInput.None;

    /// <summary>Takes the space of a chart.</summary>
    /// <param name="chart">The chart.</param>
    /// <param name="kind">The kind of its first group.</param>
    /// <returns>The space without walls, or <see langword="null"/> for a flat chart.</returns>
    internal static ChartSpaceInput? Take(Chart chart, ChartGroupKind kind)
    {
        System.ArgumentNullException.ThrowIfNull(chart);
        View3D view = chart.View3D;
        double depth = view.DepthPercent ?? 100;
        switch (kind)
        {
            case ChartGroupKind.Surface:
                return new ChartSpaceInput(ChartView.Above, view.HeightPercent, depth);
            case ChartGroupKind.Bar3D or ChartGroupKind.Line3D or ChartGroupKind.Area3D or ChartGroupKind.Surface3D or ChartGroupKind.Pie3D:
                // Measured: without the element, PowerPoint takes a view of its own. An element that says nothing of the axes keeps them at right angles.
                bool isPie = kind == ChartGroupKind.Pie3D;
                bool isDeclared = view is not { RotationX: null, RotationY: null, RightAngleAxes: null, Perspective: null };
                return new ChartSpaceInput(
                    ChartView.Create(view.RotationX ?? (isDeclared ? 0 : 15), view.RotationY ?? (isDeclared || isPie ? 0 : 20), view.Perspective ?? 30, !isPie && (view.RightAngleAxes ?? isDeclared)),
                    view.HeightPercent,
                    depth);
            default:
                return null;
        }
    }
}
