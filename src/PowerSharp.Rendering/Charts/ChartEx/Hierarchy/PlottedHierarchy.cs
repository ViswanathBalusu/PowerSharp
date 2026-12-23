// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;

namespace PowerSharp.Rendering.Charts;

/// <summary>A tile of a treemap.</summary>
/// <param name="Node">The node.</param>
/// <param name="Bounds">The place.</param>
internal readonly record struct TreemapTile(int Node, ChartRect Bounds);

/// <summary>What is drawn of a treemap or sunburst.</summary>
/// <param name="Slices">The ring segments of a sunburst.</param>
/// <param name="Tiles">The leaves of a treemap.</param>
/// <param name="Banners">The strips with the names of the branches of a treemap.</param>
/// <param name="Labels">The labels.</param>
/// <param name="LabelNodes">The node of each label.</param>
internal sealed record PlottedHierarchy(ImmutableArray<PieSlice> Slices, ImmutableArray<TreemapTile> Tiles, ImmutableArray<TreemapTile> Banners, ImmutableArray<ChartPlacedText> Labels, ImmutableArray<int> LabelNodes)
{
    /// <summary>Gets the labels of a series by node.</summary>
    internal static Dictionary<int, DataLabelInput> GetInputs(PlottedSeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        var inputs = new Dictionary<int, DataLabelInput>();
        foreach (DataLabelInput label in series.Labels?.Labels ?? [])
        {
            inputs.Add(label.Point, label);
        }

        return inputs;
    }

    /// <summary>Draws the labels.</summary>
    internal void DrawLabels(ChartScene scene)
    {
        ArgumentNullException.ThrowIfNull(scene);
        foreach (ChartPlacedText label in Labels)
        {
            scene.CancellationToken.ThrowIfCancellationRequested();
            scene.Draw(label);
        }
    }
}
