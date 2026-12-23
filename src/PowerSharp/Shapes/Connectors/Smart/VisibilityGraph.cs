// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections;
using System.Collections.Generic;

namespace PowerSharp.Shapes;

/// <summary>
/// The orthogonal visibility graph of spec 09 section 6.10, step 3: its nodes are the crossings of the x and y coordinates of obstacle edges, ports, corridor ends and slide edges, and its edges join
/// neighbouring crossings along free pieces. The search materializes the nodes as it reaches them and stops at <see cref="NodeLimit"/> (FR-SHP-307).
/// </summary>
internal sealed class VisibilityGraph
{
    /// <summary>The most graph nodes of one route.</summary>
    public const int NodeLimit = 50_000;

    // A grid beyond this many crossings is not built: its bit maps alone would not be worth the route.
    private const long GridLimit = 4_000_000;

    private readonly long[] _xs;
    private readonly long[] _ys;
    private readonly BitArray _blockedRight;
    private readonly BitArray _blockedDown;

    private VisibilityGraph(long[] xs, long[] ys)
    {
        _xs = xs;
        _ys = ys;
        _blockedRight = new BitArray(xs.Length * ys.Length);
        _blockedDown = new BitArray(xs.Length * ys.Length);
    }

    public IReadOnlyList<long> X => _xs;

    public IReadOnlyList<long> Y => _ys;

    /// <summary>Builds the graph; <see langword="null"/> when the map has more coordinates than a route may use.</summary>
    public static VisibilityGraph? Build(ObstacleMap map, long slideWidth, long slideHeight)
    {
        var xs = new SortedSet<long> { 0, slideWidth, map.Start.X, map.End.X };
        var ys = new SortedSet<long> { 0, slideHeight, map.Start.Y, map.End.Y };
        foreach (Obstacle obstacle in map.Obstacles)
        {
            _ = xs.Add(obstacle.Left);
            _ = xs.Add(obstacle.Right);
            _ = ys.Add(obstacle.Top);
            _ = ys.Add(obstacle.Bottom);
        }

        foreach (Corridor corridor in map.Corridors)
        {
            _ = xs.Add(corridor.ToX);
            _ = ys.Add(corridor.ToY);
        }

        if ((long)xs.Count * ys.Count > GridLimit)
        {
            return null;
        }

        var graph = new VisibilityGraph([.. xs], [.. ys]);
        foreach (Obstacle obstacle in map.Obstacles)
        {
            graph.Block(obstacle);
        }

        foreach (Corridor corridor in map.Corridors)
        {
            graph.Open(corridor);
        }

        return graph;
    }

    public int IndexOfX(long x)
    {
        return Array.BinarySearch(_xs, x);
    }

    public int IndexOfY(long y)
    {
        return Array.BinarySearch(_ys, y);
    }

    /// <summary>Gets the neighbour of a node in a direction, when the piece between them is free.</summary>
    public bool TryStep(int x, int y, RouteSide side, out int nextX, out int nextY)
    {
        nextX = x + (side == RouteSide.Right ? 1 : side == RouteSide.Left ? -1 : 0);
        nextY = y + (side == RouteSide.Bottom ? 1 : side == RouteSide.Top ? -1 : 0);
        if (nextX < 0 || nextY < 0 || nextX >= _xs.Length || nextY >= _ys.Length)
        {
            return false;
        }

        return side is RouteSide.Right or RouteSide.Left
            ? !_blockedRight[(y * _xs.Length) + Math.Min(x, nextX)]
            : !_blockedDown[(Math.Min(y, nextY) * _xs.Length) + x];
    }

    private void Block(in Obstacle obstacle)
    {
        int left = IndexOfX(obstacle.Left);
        int right = IndexOfX(obstacle.Right);
        int top = IndexOfY(obstacle.Top);
        int bottom = IndexOfY(obstacle.Bottom);
        for (int y = top + 1; y < bottom; y++)
        {
            for (int x = left; x < right; x++)
            {
                _blockedRight[(y * _xs.Length) + x] = true;
            }
        }

        for (int y = top; y < bottom; y++)
        {
            for (int x = left + 1; x < right; x++)
            {
                _blockedDown[(y * _xs.Length) + x] = true;
            }
        }
    }

    private void Open(in Corridor corridor)
    {
        if (corridor.FromY == corridor.ToY)
        {
            long low = Math.Min(corridor.FromX, corridor.ToX);
            long high = Math.Max(corridor.FromX, corridor.ToX);
            int row = IndexOfY(corridor.FromY);
            for (int x = 0; row >= 0 && x + 1 < _xs.Length; x++)
            {
                // The site itself need not be a coordinate, so a piece is open when it overlaps the corridor and ends within it.
                if (_xs[x + 1] > low && _xs[x] < high && _xs[x] >= low - ObstacleMap.Padding && _xs[x + 1] <= high + ObstacleMap.Padding)
                {
                    _blockedRight[(row * _xs.Length) + x] = false;
                }
            }
        }
        else
        {
            long low = Math.Min(corridor.FromY, corridor.ToY);
            long high = Math.Max(corridor.FromY, corridor.ToY);
            int column = IndexOfX(corridor.FromX);
            for (int y = 0; column >= 0 && y + 1 < _ys.Length; y++)
            {
                if (_ys[y + 1] > low && _ys[y] < high && _ys[y] >= low - ObstacleMap.Padding && _ys[y + 1] <= high + ObstacleMap.Padding)
                {
                    _blockedDown[(y * _xs.Length) + column] = false;
                }
            }
        }
    }
}
