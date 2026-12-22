// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>Straight connectors (spec 09 section 6.9, FR-SHP-183, T09.11.02): a frame without rotation whose flips put the start of the line at the start and its end at the end.</summary>
internal static class StraightRouter
{
    /// <summary>Gets the geometry and the frame of a straight connector.</summary>
    /// <param name="start">The start.</param>
    /// <param name="end">The end.</param>
    /// <param name="preset"><see cref="PresetShape.StraightConnector1"/> or <see cref="PresetShape.Line"/>.</param>
    public static RoutedConnector Create(in ResolvedEnd start, in ResolvedEnd end, PresetShape preset = PresetShape.StraightConnector1)
    {
        double x1 = BentConnectorGeometry.Round(start.X);
        double y1 = BentConnectorGeometry.Round(start.Y);
        double x2 = BentConnectorGeometry.Round(end.X);
        double y2 = BentConnectorGeometry.Round(end.Y);
        return new RoutedConnector(
            PresetGeometry.Create(preset),
            new ShapePose((x1 + x2) / 2.0, (y1 + y2) / 2.0, Math.Abs(x2 - x1), Math.Abs(y2 - y1), Angle.Zero, x2 < x1, y2 < y1));
    }
}
