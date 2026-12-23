// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Charts;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Rendering.Charts;

/// <summary>The space of a 3D chart with axes, and where it is in the picture.</summary>
/// <param name="Box">The size of the box that the axes enclose.</param>
/// <param name="Projection">The view.</param>
/// <param name="Rows">The number of rows of series.</param>
internal sealed record ChartSpace(SceneBox Box, ChartProjection Projection, int Rows)
{
    /// <summary>Gets a value indicating whether the axis of the series marks their places, as that of a surface does, not the rooms between them.</summary>
    internal bool HasRowsAtEnds { get; init; }

    /// <summary>Gets a value indicating whether the floor is seen. From below there is neither a floor nor an axis on it.</summary>
    internal bool HasFloor => Projection.IsFacing(new ScenePoint(Box.Width / 2, 0, Box.Depth / 2), new ScenePoint(0, 1, 0)) || Projection.View.RotationX >= 0;

    /// <summary>Gets a value indicating whether the values run to the right.</summary>
    internal bool IsHorizontal { get; init; }

    /// <summary>Gets the thickness of the floor, the side wall and the back wall.</summary>
    internal (double Floor, double Side, double Back) Thickness { get; init; }

    /// <summary>Gets where the side wall is: at the left unless the chart is seen from there (RR-CHR-170).</summary>
    internal double SideX => Projection.View.GetTurn().Sin >= 0 ? 0 : Box.Width;

    /// <summary>Gets where the back wall is: behind the chart, also when that is seen from the back.</summary>
    internal double BackZ => Projection.View.IsRightAngle || Projection.View.GetTurn().Cos >= 0 ? Box.Depth : 0;

    /// <summary>Gets the lines on the walls and the floor, which the series hide.</summary>
    internal ImmutableArray<(Path Path, ChartElementStyle Style)> BackLines { get; init; } = [];

    /// <summary>Gets the lines of the axes before the series.</summary>
    internal ImmutableArray<(Path Path, ChartElementStyle Style)> FrontLines { get; init; } = [];

    /// <summary>Gets the ends of the line of each axis that has one.</summary>
    internal IReadOnlyDictionary<AxisRole, (ChartPlace Start, ChartPlace End)> AxisLines { get; init; } = new Dictionary<AxisRole, (ChartPlace, ChartPlace)>();

    /// <summary>Gets the length of an edge of the box in the picture.</summary>
    internal double GetLength(ScenePoint from, ScenePoint to)
    {
        (ChartPlace a, ChartPlace b) = (Projection.Project(from), Projection.Project(to));
        return Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)));
    }

    /// <summary>Gets a layout in which the plot area is the front of the box, with its corner at 0, for the geometry that flat charts have too.</summary>
    internal ChartFamilyContext Flatten(ChartFamilyContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context with { Layout = context.Layout with { PlotInner = new ChartRect(0, 0, Box.Width, Box.Height) } };
    }

    /// <summary>Gets the point of the space for one of the flat layout.</summary>
    internal ScenePoint Raise(double x, double y, double z)
    {
        return new ScenePoint(x, Box.Height - y, z);
    }
}
