// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Turns the corner points of a route into the geometry and place of a connector (spec 09 section 6.10, step 6).</summary>
internal static class RouteEmitter
{
    /// <summary>
    /// A route of one to four bends becomes <c>bentConnector2</c> to <c>bentConnector5</c>; a straight one becomes <c>bentConnector3</c>, so that it stays an elbow connector; a longer one becomes one
    /// open path of a custom geometry. <paramref name="startSide"/> is the direction of the first segment.
    /// </summary>
    public static (ShapeGeometry Geometry, ShapePose Pose) Emit(IReadOnlyList<(long X, long Y)> points, RouteSide startSide)
    {
        if (points.Count <= 6)
        {
            (double X, double Y)[] corners = [.. points.Select(static point => ((double)point.X, (double)point.Y))];
            if (corners.Length == 2)
            {
                (double x, double y) = ((corners[0].X + corners[1].X) / 2.0, (corners[0].Y + corners[1].Y) / 2.0);
                corners = [corners[0], (x, y), (x, y), corners[1]];
            }

            RoutedConnector bent = BentConnectorGeometry.Create(new ElbowRoute(startSide, corners));
            return (bent.Geometry, bent.Pose);
        }

        long left = points.Min(static point => point.X);
        long top = points.Min(static point => point.Y);
        long width = Math.Max(points.Max(static point => point.X) - left, (long)BentConnectorGeometry.MinimumExtent);
        long height = Math.Max(points.Max(static point => point.Y) - top, (long)BentConnectorGeometry.MinimumExtent);
        var commands = new PathCommand[points.Count];
        for (int i = 0; i < commands.Length; i++)
        {
            var point = new GeometryPoint(GeometryValue.Of(points[i].X - left), GeometryValue.Of(points[i].Y - top));
            commands[i] = i == 0 ? new MoveToCommand(point) : new LineToCommand(point);
        }

        var geometry = new CustomGeometry([], [], [], [], null, [new GeometryPath(width, height, PathFillMode.None, stroke: true, extrusionOk: false, commands)]);
        return (geometry, new ShapePose(left + (width / 2.0), top + (height / 2.0), width, height, Angle.Zero, false, false));
    }
}
