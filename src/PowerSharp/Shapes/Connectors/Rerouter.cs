// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes;

/// <summary>Chooses the connection sites of a connector as PowerPoint does and routes it again (spec 09 section 6.9, FR-SHP-185, T09.11.06).</summary>
/// <remarks>
/// PowerPoint takes the two sites with the least distance in a straight line, for straight, bent and curved connectors alike and whatever the sites were before; the length of the bent route plays no part. The
/// first site in the order of the geometry wins a tie, for the start before the end.
/// </remarks>
internal static class Rerouter
{
    // Distances that differ by less than an EMU are equal: the sites of turned shapes are not exact.
    private const double Tolerance = 1.0;

    /// <summary>Reroutes a connector. One with two free ends stays as it is. The caller opens the change.</summary>
    public static void Reroute(Connector connector, ConnectorRouting? routing)
    {
        if (routing == ConnectorRouting.Smart)
        {
            _ = RerouteSmart(connector);
            return;
        }

        ResolvedEnd? start = ConnectionResolver.ResolveAttached(connector, isStart: true);
        ResolvedEnd? end = ConnectionResolver.ResolveAttached(connector, isStart: false);
        if (start is null && end is null)
        {
            return;
        }

        (ResolvedEnd from, ResolvedEnd to) = ConnectionResolver.Complete(connector, start, end);
        Shape? startShape = start is null ? null : ConnectionResolver.FindTarget(connector, connector.Start!.Value);
        Shape? endShape = end is null ? null : ConnectionResolver.FindTarget(connector, connector.End!.Value);
        ResolvedEnd[] starts = startShape is null ? [from] : ConnectionResolver.ResolveAll(startShape);
        ResolvedEnd[] ends = endShape is null ? [to] : ConnectionResolver.ResolveAll(endShape);
        (int i, int j) = FindNearest(starts, ends, startShape is not null && ReferenceEquals(startShape, endShape));

        // A free end points toward the site that was chosen for the other one.
        from = startShape is null ? ResolvedEnd.Free(from.X, from.Y, ends[j].X, ends[j].Y) : starts[i];
        to = endShape is null ? ResolvedEnd.Free(to.X, to.Y, from.X, from.Y) : ends[j];
        RoutedConnector routed = ConnectorRouter.Route(from, to, routing ?? ConnectorRouter.GetRouting(connector.CurrentGeometry) ?? ConnectorRouting.Straight, connector.CurrentGeometry);
        ConnectorRouter.Apply(connector, routed);
        connector.SetEndsAsRead(
            startShape is null ? connector.Start : new ConnectionEnd(startShape.Id, i),
            endShape is null ? connector.End : new ConnectionEnd(endShape.Id, j));
    }

    /// <summary>
    /// Chooses the sites as <see cref="Reroute"/> does and routes around the other shapes; <see langword="false"/> when there is no way around them and the connector has the elbow route of
    /// PowerPoint instead (FR-SHP-190).
    /// </summary>
    public static bool RerouteSmart(Connector connector)
    {
        Reroute(connector, ConnectorRouting.Elbow);
        return SmartRouter.TryRoute(connector);
    }

    /// <summary>Finds the pair of sites with the least distance.</summary>
    /// <param name="starts">The sites for the start; at least one.</param>
    /// <param name="ends">The sites for the end; at least one.</param>
    /// <param name="isSameShape">Whether both are the sites of one shape, which must not be joined to themselves.</param>
    public static (int Start, int End) FindNearest(ReadOnlySpan<ResolvedEnd> starts, ReadOnlySpan<ResolvedEnd> ends, bool isSameShape)
    {
        (int Start, int End) best = (0, 0);
        double least = double.PositiveInfinity;
        for (int i = 0; i < starts.Length; i++)
        {
            for (int j = 0; j < ends.Length; j++)
            {
                if (isSameShape && i == j)
                {
                    continue;
                }

                double x = ends[j].X - starts[i].X;
                double y = ends[j].Y - starts[i].Y;
                double distance = Math.Sqrt((x * x) + (y * y));
                if (distance < least - Tolerance)
                {
                    least = distance;
                    best = (i, j);
                }
            }
        }

        return best;
    }
}
