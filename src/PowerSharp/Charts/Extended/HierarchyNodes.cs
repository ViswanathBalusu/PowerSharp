// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Charts;

/// <summary>
/// The nodes of a treemap or sunburst and their numbers, which <c>cx:dataPt@idx</c> and the labels of points use (SR-CHM-106): all nodes of the tree in the order of the rows, a parent before what is below it. A blank cell of a
/// parent, and one with the text of the row before, belong to the node of that row; a parent that comes back after another one is a new node. A leaf without a name has no number. This is measured in PowerPoint 16.0 build 20625.
/// </summary>
internal sealed class HierarchyNodes
{
    private const int None = -1;

    // By level and row: the row at which the node begins, or None. Null when the categories have no texts; the number of a point is its index then.
    private readonly int[][]? _starts;
    private readonly Dictionary<(int Row, int Level), int> _numbers = [];
    private readonly List<(int Row, int Level)> _nodes = [];

    /// <summary>Numbers the nodes of the categories.</summary>
    /// <param name="content">The categories.</param>
    public HierarchyNodes(ChartValueContent content)
    {
        ArgumentNullException.ThrowIfNull(content);
        if (content.Levels.IsDefaultOrEmpty)
        {
            return;
        }

        int levels = content.Levels.Length;
        int rows = 0;
        foreach (string?[] texts in content.Levels)
        {
            rows = Math.Max(rows, texts.Length);
        }

        _starts = new int[levels][];
        for (int level = 0; level < levels; level++)
        {
            _starts[level] = new int[rows];
        }

        string?[] names = new string?[levels];
        for (int row = 0; row < rows; row++)
        {
            bool isNew = row == 0;
            for (int level = levels - 1; level > 0; level--)
            {
                string? text = content.GetText(row, level);
                if (!isNew && (string.IsNullOrEmpty(text) || text == names[level]))
                {
                    _starts[level][row] = _starts[level][row - 1];
                    continue;
                }

                isNew = true;
                names[level] = text;
                Begin(row, level, text);
            }

            Begin(row, 0, content.GetText(row, 0));
        }
    }

    /// <summary>Gets the number of a node.</summary>
    /// <param name="row">The index of a point below the node, or of the point itself.</param>
    /// <param name="level">The level; 0 is the one of the points.</param>
    /// <returns>The number, or <see langword="null"/> when there is no such node.</returns>
    public int? GetNumber(int row, int level)
    {
        return _starts is null ? level == 0 ? row : null : GetStart(row, level) is { } start ? _numbers[(start, level)] : null;
    }

    /// <summary>Gets the first point of a node.</summary>
    /// <param name="row">The index of a point below the node.</param>
    /// <param name="level">The level.</param>
    /// <returns>The index, or <see langword="null"/> when there is no such node.</returns>
    public int? GetStart(int row, int level)
    {
        return _starts is not null && (uint)level < (uint)_starts.Length && (uint)row < (uint)_starts[level].Length && _starts[level][row] is var start and not None ? start : null;
    }

    /// <summary>Gets the node with a number.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The index of its first point and its level, or <see langword="null"/> when there is no such node.</returns>
    public (int Row, int Level)? Find(int number)
    {
        return _starts is null ? (number, 0) : (uint)number < (uint)_nodes.Count ? _nodes[number] : null;
    }

    private void Begin(int row, int level, string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            _starts![level][row] = None;
            return;
        }

        _starts![level][row] = row;
        _numbers.Add((row, level), _nodes.Count);
        _nodes.Add((row, level));
    }
}
