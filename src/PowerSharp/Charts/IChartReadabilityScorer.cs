// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.ComponentModel;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Charts;

/// <summary>Says how readable a chart would be when drawn. The rendering library implements it (FR-CHM-395).</summary>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public interface IChartReadabilityScorer
{
    /// <summary>Scores a candidate.</summary>
    /// <param name="candidate">The chart that is proposed: its type and, where the shape came from data, its data.</param>
    /// <param name="bounds">The size it would be drawn at.</param>
    /// <returns>From 0 to 1; higher is more readable.</returns>
    double Score(ChartSpec candidate, Size2D bounds);
}
