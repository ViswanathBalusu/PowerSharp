// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>
/// Turns an elbow route into one of the presets <c>curvedConnector2</c> to <c>curvedConnector5</c> (FR-SHP-191, T09.11.05). PowerPoint gives them the frames and adjust values of the bent ones.
/// </summary>
internal static class CurvedConnectorGeometry
{
    private static readonly PresetShape[] s_curved = [PresetShape.CurvedConnector2, PresetShape.CurvedConnector3, PresetShape.CurvedConnector4, PresetShape.CurvedConnector5];

    /// <summary>Gets the curved connector of a route.</summary>
    public static RoutedConnector Create(in ElbowRoute route)
    {
        return BentConnectorGeometry.Create(route, s_curved);
    }
}
