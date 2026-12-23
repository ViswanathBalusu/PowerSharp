// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Effective;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Routes a connector between two ends and gives it the geometry and the frame of the route (spec 09 section 6.9, S09.11).</summary>
internal static class ConnectorRouter
{
    /// <summary>Gets the kind of route that a geometry shows, or <see langword="null"/> when it is no preset of a connector.</summary>
    public static ConnectorRouting? GetRouting(ShapeGeometry geometry)
    {
        return (geometry as PresetGeometry)?.Preset switch
        {
            PresetShape.Line or PresetShape.StraightConnector1 => ConnectorRouting.Straight,
            PresetShape.BentConnector2 or PresetShape.BentConnector3 or PresetShape.BentConnector4 or PresetShape.BentConnector5 => ConnectorRouting.Elbow,
            PresetShape.CurvedConnector2 or PresetShape.CurvedConnector3 or PresetShape.CurvedConnector4 or PresetShape.CurvedConnector5 => ConnectorRouting.Curved,
            _ => SmartRouter.IsOrthogonalPath(geometry) ? ConnectorRouting.Elbow : null,
        };
    }

    /// <summary>Computes a route.</summary>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    /// <param name="routing">The kind of route.</param>
    /// <param name="current">The geometry that the connector has, so that a <c>line</c> stays one, or <see langword="null"/>.</param>
    public static RoutedConnector Route(in ResolvedEnd start, in ResolvedEnd end, ConnectorRouting routing, ShapeGeometry? current = null)
    {
        return routing switch
        {
            ConnectorRouting.Elbow or ConnectorRouting.Smart => BentConnectorGeometry.Create(ElbowTopology.Route(start, end)),
            ConnectorRouting.Curved => CurvedConnectorGeometry.Create(ElbowTopology.Route(start, end)),
            _ => StraightRouter.Create(start, end, current is PresetGeometry { Preset: PresetShape.Line } ? PresetShape.Line : PresetShape.StraightConnector1),
        };
    }

    /// <summary>Gives a connector the geometry and the frame of a route. The caller opens the change.</summary>
    /// <param name="connector">The connector.</param>
    /// <param name="routed">The route.</param>
    /// <param name="keepBends">Whether adjust values are kept when the connector has the preset of the route already.</param>
    /// <exception cref="System.ArgumentOutOfRangeException">The frame is outside the coordinates of the format. Nothing changes.</exception>
    public static void Apply(Connector connector, in RoutedConnector routed, bool keepBends = false)
    {
        ShapeFrame frame = routed.Pose.ToFrameIn(connector.ParentGroup, EffectiveFrameResolver.Default.Uncached);
        if (!keepBends || connector.CurrentGeometry is not PresetGeometry current || current.Preset != routed.Geometry.Preset)
        {
            connector.DeclaredGeometry = routed.Geometry;
        }

        connector.DeclareFrame(frame);
    }
}
