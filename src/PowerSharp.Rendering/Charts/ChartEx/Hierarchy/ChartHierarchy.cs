// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Threading;
using PowerSharp.Charts;

namespace PowerSharp.Rendering.Charts;

/// <summary>A node of the tree of a treemap or sunburst.</summary>
/// <param name="Parent">The index of the parent, or -1 for a node at the top.</param>
/// <param name="Row">The first point of the node.</param>
/// <param name="Level">The level of the categories; 0 is the one of the points.</param>
/// <param name="Depth">The ring of the node, from 1.</param>
/// <param name="Branch">The position of its top node among those of the data, which gives the color.</param>
/// <param name="Name">The text, or <see langword="null"/> without one.</param>
internal readonly record struct ChartHierarchyNode(int Parent, int Row, int Level, int Depth, int Branch, string? Name);

/// <summary>
/// The tree of a treemap or sunburst with the size of each node (T17.19.01, FR-CHR-124). A point belongs to the lowest node that its row names. As in PowerPoint, the size of a point without a name of its own counts only when
/// nothing is below the node that it belongs to; that node is a leaf in its own ring then.
/// </summary>
internal sealed class ChartHierarchy
{
    internal const int MaxHierarchyNodes = 100_000;
    internal const int MaxHierarchyDepth = 64;

    private const int CancellationInterval = 4096;

    private readonly double[] _sizes;
    private readonly int[] _order;
    private readonly int[] _first;

    private ChartHierarchy(ImmutableArray<ChartHierarchyNode> nodes, double[] sizes, int skipped, bool isLimited, int cutRows)
    {
        Nodes = nodes;
        SkippedCount = skipped;
        IsLimited = isLimited;
        CutRows = cutRows;
        _sizes = sizes;

        // The children of a node are a range of _order, those of the top at the end; first by parent, then the largest first, then as they are in the data.
        int[] order = new int[nodes.Length];
        for (int i = 0; i < order.Length; i++)
        {
            order[i] = i;
        }

        Array.Sort(order, (a, b) =>
        {
            int result = ((uint)nodes[a].Parent).CompareTo((uint)nodes[b].Parent);
            result = result != 0 ? result : sizes[b].CompareTo(sizes[a]);
            return result != 0 ? result : a.CompareTo(b);
        });
        _order = order;
        _first = new int[nodes.Length + 2];
        foreach (ChartHierarchyNode node in nodes)
        {
            _first[(node.Parent < 0 ? nodes.Length : node.Parent) + 1]++;
        }

        for (int i = 1; i < _first.Length; i++)
        {
            _first[i] += _first[i - 1];
        }

        foreach (ChartHierarchyNode node in nodes)
        {
            Depth = Math.Max(Depth, node.Depth);
        }
    }

    /// <summary>Gets the nodes in the order of the rows, a parent before what is below it.</summary>
    internal ImmutableArray<ChartHierarchyNode> Nodes { get; }

    /// <summary>Gets the number of levels.</summary>
    internal int Depth { get; }

    /// <summary>Gets the number of sizes that are 0, negative or not finite (PS1710).</summary>
    internal int SkippedCount { get; }

    /// <summary>Gets a value indicating whether nodes or levels were left out (PS1707).</summary>
    internal bool IsLimited { get; }

    /// <summary>Gets the number of points that have no node of their own because there are too many.</summary>
    internal int CutRows { get; }

    /// <summary>Builds the tree.</summary>
    /// <param name="categories">The categories.</param>
    /// <param name="sizes">The sizes of the points; NaN is a blank.</param>
    /// <param name="maxNodes">The most nodes.</param>
    /// <param name="maxDepth">The most levels.</param>
    /// <param name="ct">Cancels the build.</param>
    internal static ChartHierarchy Build(ChartValueContent categories, ReadOnlySpan<double> sizes, int maxNodes = MaxHierarchyNodes, int maxDepth = MaxHierarchyDepth, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(categories);
        var tree = new HierarchyNodes(categories);
        int levels = Math.Max(1, categories.LevelCount);

        // Deeper levels are part of the last one that is kept.
        int lowest = Math.Max(0, levels - maxDepth);
        bool isLimited = lowest > 0;
        int cutRows = 0;
        ImmutableArray<ChartHierarchyNode>.Builder nodes = ImmutableArray.CreateBuilder<ChartHierarchyNode>();
        var known = new Dictionary<(int Row, int Level), int>();
        var own = new List<double>();
        int branches = 0;
        int skipped = 0;
        for (int row = 0; row < sizes.Length; row++)
        {
            if (row % CancellationInterval == 0)
            {
                ct.ThrowIfCancellationRequested();
            }

            int parent = -1;
            for (int level = levels - 1; level >= lowest; level--)
            {
                // A point of a chart without names is a node without a name.
                int? start = tree.GetStart(row, level) ?? (level == lowest && parent < 0 ? row : null);
                if (start is not { } first)
                {
                    continue;
                }

                if (!known.TryGetValue((first, level), out int node))
                {
                    if (nodes.Count >= maxNodes)
                    {
                        isLimited = true;
                        cutRows++;
                        parent = -1;
                        break;
                    }

                    node = nodes.Count;
                    known.Add((first, level), node);
                    string? name = categories.LevelCount > 0 ? categories.GetText(first, level) : null;
                    nodes.Add(parent < 0
                        ? new ChartHierarchyNode(-1, first, level, 1, branches++, name)
                        : new ChartHierarchyNode(parent, first, level, nodes[parent].Depth + 1, nodes[parent].Branch, name));
                    own.Add(0);
                }

                parent = node;
            }

            double size = sizes[row];
            if (double.IsFinite(size) && size > 0)
            {
                if (parent >= 0)
                {
                    own[parent] += size;
                }
            }
            else if (!double.IsNaN(size))
            {
                skipped++;
            }
        }

        return new ChartHierarchy(nodes.ToImmutable(), AddUp(nodes, own), skipped, isLimited, cutRows);
    }

    /// <summary>Gets the size of a node with what is below it.</summary>
    internal double GetSize(int node)
    {
        return _sizes[node];
    }

    /// <summary>Gets the children of a node that have a size, the largest first.</summary>
    /// <param name="node">The node, or -1 for the nodes at the top.</param>
    internal ReadOnlySpan<int> GetChildren(int node)
    {
        int index = node < 0 ? Nodes.Length : node;
        ReadOnlySpan<int> children = _order.AsSpan(_first[index], _first[index + 1] - _first[index]);
        int count = children.Length;
        while (count > 0 && !(_sizes[children[count - 1]] > 0))
        {
            count--;
        }

        return children[..count];
    }

    private static double[] AddUp(ImmutableArray<ChartHierarchyNode>.Builder nodes, List<double> own)
    {
        double[] sizes = [.. own];
        bool[] isParent = new bool[sizes.Length];
        foreach (ChartHierarchyNode node in nodes)
        {
            if (node.Parent >= 0)
            {
                isParent[node.Parent] = true;
            }
        }

        for (int i = 0; i < sizes.Length; i++)
        {
            sizes[i] = isParent[i] ? 0 : sizes[i];
        }

        // Children come after their parents.
        for (int i = sizes.Length - 1; i >= 0; i--)
        {
            if (nodes[i].Parent is >= 0 and var parent)
            {
                sizes[parent] = Math.Min(double.MaxValue, sizes[parent] + sizes[i]);
            }
        }

        return sizes;
    }
}
