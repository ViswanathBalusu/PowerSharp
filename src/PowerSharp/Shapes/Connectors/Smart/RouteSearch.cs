// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Shapes;

/// <summary>A* over a <see cref="VisibilityGraph"/> (spec 09 section 6.10, steps 4 and 5): the cost is the Manhattan length plus a penalty per bend, and equal costs are ordered by bends, x and y.</summary>
internal static class RouteSearch
{
    /// <summary>The cost of one change of direction: 24 pt.</summary>
    public const long BendPenalty = 304_800;

    /// <summary>
    /// The corner points from the site of the start to the site of the end, without points in the middle of a straight line; <see langword="null"/> when there is no route, the node limit is reached or
    /// the search is cancelled.
    /// </summary>
    public static List<(long X, long Y)>? Find(VisibilityGraph graph, in RoutePort start, in RoutePort end, CancellationToken cancellationToken = default)
    {
        int width = graph.X.Count;
        int startX = graph.IndexOfX(start.X);
        int startY = graph.IndexOfY(start.Y);
        int goalX = graph.IndexOfX(end.X);
        int goalY = graph.IndexOfY(end.Y);
        var entry = (RouteSide)(((int)end.Side + 2) & 3);

        // A state is a node with the direction it was entered in; -1 is the goal with its last turn paid.
        var costs = new Dictionary<int, (long Cost, int Bends, int From)>();
        var nodes = new HashSet<int>();
        var open = new PriorityQueue<int, (long Total, int Bends, int X, int Y, int Side)>();
        int first = State((startY * width) + startX, start.Side);
        costs[first] = (0, 0, -2);
        _ = nodes.Add((startY * width) + startX);
        open.Enqueue(first, (Rest(start.X, start.Y, end), 0, startX, startY, (int)start.Side));
        var closed = new HashSet<int>();
        int pops = 0;
        while (open.TryDequeue(out int state, out _))
        {
            if ((pops++ & 255) == 0 && cancellationToken.IsCancellationRequested)
            {
                return null;
            }

            if (state == -1)
            {
                return Trace(graph, costs, start, end);
            }

            if (!closed.Add(state))
            {
                continue;
            }

            (long cost, int bends, _) = costs[state];
            int node = state >> 2;
            var side = (RouteSide)(state & 3);
            int x = node % width;
            int y = node / width;
            if (x == goalX && y == goalY && side != end.Side)
            {
                int turn = side == entry ? 0 : 1;
                Offer(-1, cost + (turn * BendPenalty), bends + turn, state, cost + (turn * BendPenalty), x, y, 0);
            }

            for (int i = 0; i < 4; i++)
            {
                var direction = (RouteSide)i;
                if (direction == (RouteSide)(((int)side + 2) & 3) || !graph.TryStep(x, y, direction, out int nextX, out int nextY))
                {
                    continue;
                }

                int next = (nextY * width) + nextX;
                if (nodes.Add(next) && nodes.Count > VisibilityGraph.NodeLimit)
                {
                    return null;
                }

                int turned = direction == side ? 0 : 1;
                long length = cost + Math.Abs(graph.X[nextX] - graph.X[x]) + Math.Abs(graph.Y[nextY] - graph.Y[y]) + (turned * BendPenalty);
                Offer(State(next, direction), length, bends + turned, state, length + Rest(graph.X[nextX], graph.Y[nextY], end), nextX, nextY, i);
            }
        }

        return null;

        void Offer(int state, long cost, int bends, int from, long total, int x, int y, int side)
        {
            if (!costs.TryGetValue(state, out (long Cost, int Bends, int From) known) || cost < known.Cost || (cost == known.Cost && bends < known.Bends))
            {
                costs[state] = (cost, bends, from);
                open.Enqueue(state, (total, bends, x, y, side));
            }
        }
    }

    /// <summary>Removes repeated points and points in the middle of a straight line.</summary>
    public static List<(long X, long Y)> Simplify(IReadOnlyList<(long X, long Y)> points)
    {
        var result = new List<(long X, long Y)>(points.Count);
        foreach ((long X, long Y) point in points)
        {
            if (result.Count > 0 && result[^1] == point)
            {
                continue;
            }

            if (result.Count > 1 && ((result[^2].X == result[^1].X && result[^1].X == point.X) || (result[^2].Y == result[^1].Y && result[^1].Y == point.Y)))
            {
                result[^1] = point;
                continue;
            }

            result.Add(point);
        }

        return result;
    }

    private static int State(int node, RouteSide side)
    {
        return (node << 2) | (int)side;
    }

    private static long Rest(long x, long y, in RoutePort end)
    {
        return Math.Abs(end.X - x) + Math.Abs(end.Y - y);
    }

    private static List<(long X, long Y)> Trace(VisibilityGraph graph, Dictionary<int, (long Cost, int Bends, int From)> costs, in RoutePort start, in RoutePort end)
    {
        var points = new List<(long X, long Y)> { (end.SiteX, end.SiteY) };
        int width = graph.X.Count;
        for (int state = costs[-1].From; state != -2; state = costs[state].From)
        {
            int node = state >> 2;
            points.Add((graph.X[node % width], graph.Y[node / width]));
        }

        points.Add((start.SiteX, start.SiteY));
        points.Reverse();
        return Simplify(points);
    }
}
