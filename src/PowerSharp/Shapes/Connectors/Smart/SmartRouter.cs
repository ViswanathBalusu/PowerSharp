// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Threading;
using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Routes a connector around the other shapes of its tree (FR-SHP-189).</summary>
internal static class SmartRouter
{
    /// <summary>
    /// Routes the connector between its sites and free ends as they are; <see langword="false"/> when there is no route around the obstacles, and the connector is then left as it is (FR-SHP-190).
    /// </summary>
    public static bool TryRoute(Connector connector, CancellationToken cancellationToken = default)
    {
        if (connector.Tree is null || connector.Presentation is not { } presentation)
        {
            return false;
        }

        (ResolvedEnd start, ResolvedEnd end) = ConnectionResolver.Resolve(connector);
        var map = ObstacleMap.Create(connector, start, end);
        var graph = VisibilityGraph.Build(map, presentation.SlideSize.Width.Emu, presentation.SlideSize.Height.Emu);
        if (graph is null || RouteSearch.Find(graph, map.Start, map.End, cancellationToken) is not { Count: > 1 } points)
        {
            return false;
        }

        (ShapeGeometry geometry, ShapePose pose) = RouteEmitter.Emit(points, map.Start.Side);
        ShapeFrame frame = pose.ToFrameIn(connector.ParentGroup, EffectiveFrameResolver.Default.Uncached);
        connector.DeclaredGeometry = geometry;
        connector.DeclareFrame(frame);
        return true;
    }

    /// <summary>Gets whether the geometry is an open line of horizontal and vertical pieces, as smart routing writes a route that no preset holds.</summary>
    public static bool IsOrthogonalPath(ShapeGeometry geometry)
    {
        if (geometry is not CustomGeometry { Paths: [{ Fill: PathFillMode.None } path] } || path.Commands.Count < 2 || path.Commands[0] is not MoveToCommand first)
        {
            return false;
        }

        GeometryPoint last = first.Point;
        for (int i = 1; i < path.Commands.Count; i++)
        {
            if (path.Commands[i] is not LineToCommand line || (!line.Point.X.Equals(last.X) && !line.Point.Y.Equals(last.Y)))
            {
                return false;
            }

            last = line.Point;
        }

        return true;
    }
}
