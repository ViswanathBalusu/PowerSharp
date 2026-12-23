// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>Gives the nodes of a treemap or sunburst their formats (T17.19.04, FR-CHR-122): all of a branch at the top have its color, and a node can have a format of its own, which those below it take over.</summary>
internal static class BranchColors
{
    /// <summary>Makes the series in which each node is a point.</summary>
    /// <param name="series">The series of the model.</param>
    /// <param name="plotted">What is drawn of it, by row.</param>
    /// <param name="tree">The nodes.</param>
    /// <param name="getColor">Gets the format of a branch by its position in the data.</param>
    internal static PlottedSeries Apply(ChartSeries series, PlottedSeries plotted, ChartHierarchy tree, Func<int, ChartElementStyle> getColor)
    {
        ArgumentNullException.ThrowIfNull(series);
        ArgumentNullException.ThrowIfNull(plotted);
        ArgumentNullException.ThrowIfNull(tree);
        int branches = tree.Nodes.IsEmpty ? 0 : tree.Nodes.Max(static node => node.Branch) + 1;
        var rows = series.PointFormats.ToDictionary(static point => point.Index, static point => point.Format);
        var levels = series.HierarchyFormats.ToList().ToDictionary(static level => (level.PointIndex, level.Level), static level => level.Format);
        ImmutableSortedDictionary<int, PlottedPointFormat>.Builder own = ImmutableSortedDictionary.CreateBuilder<int, PlottedPointFormat>();
        double[] sizes = new double[tree.Nodes.Length];
        for (int i = 0; i < sizes.Length; i++)
        {
            ChartHierarchyNode node = tree.Nodes[i];
            sizes[i] = tree.GetSize(i);
            if (node.Level == 0 ? rows.TryGetValue(node.Row, out ChartElementFormat? format) : levels.TryGetValue((node.Row, node.Level), out format))
            {
                own.Add(i, new PlottedPointFormat(ChartAutomaticFormat.Declared(format), null));
            }
            else if (own.TryGetValue(node.Parent, out PlottedPointFormat? inherited))
            {
                // A parent comes before its children.
                own.Add(i, inherited);
            }
        }

        return plotted with
        {
            Values = sizes,
            States = ImmutableArray.Create(new ChartPointState[sizes.Length]),
            Palette = [.. Enumerable.Range(0, branches).Select(getColor)],
            PaletteIndexes = [.. tree.Nodes.Select(static node => node.Branch)],
            Points = own.ToImmutable(),
        };
    }
}
