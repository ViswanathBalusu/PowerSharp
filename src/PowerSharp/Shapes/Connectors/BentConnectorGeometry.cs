// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Primitives;
using PowerSharp.Shapes.Geometry;

namespace PowerSharp.Shapes;

/// <summary>The geometry of a routed connector and its place on the slide.</summary>
internal readonly record struct RoutedConnector(PresetGeometry Geometry, ShapePose Pose);

/// <summary>
/// Turns an elbow route into one of the presets <c>bentConnector2</c> to <c>bentConnector5</c> with its frame and adjust values (spec 09 section 6.9, FR-SHP-187, T09.11.04).
/// </summary>
/// <remarks>
/// The frame spans the two ends. A route that starts horizontally has the rotation 0, one that starts vertically a quarter turn; the flips put the start of the preset at the start of the route. PowerPoint
/// writes half and three-quarter turns as well, which show the same picture as these two with both flips changed. An adjust value is a whole 100,000th of the extent, so a corner is within a 200,000th of the
/// extent of its place.
/// </remarks>
internal static class BentConnectorGeometry
{
    /// <summary>The least extent of the frame on an axis (FR-SHP-187): with none an adjust value could not place a corner. The ends are then up to half of it off.</summary>
    public const double MinimumExtent = 12_700.0;

    private static readonly PresetShape[] s_bent = [PresetShape.BentConnector2, PresetShape.BentConnector3, PresetShape.BentConnector4, PresetShape.BentConnector5];

    /// <summary>Gets the bent connector of a route.</summary>
    public static RoutedConnector Create(in ElbowRoute route)
    {
        return Create(route, s_bent);
    }

    /// <summary>Gets the connector of a route.</summary>
    /// <param name="route">The route.</param>
    /// <param name="presets">The presets for routes of one, two, three and four corners.</param>
    public static RoutedConnector Create(in ElbowRoute route, ReadOnlySpan<PresetShape> presets)
    {
        (double X, double Y)[] points = route.Points;
        double startX = Round(points[0].X);
        double startY = Round(points[0].Y);
        double spanX = Round(points[^1].X) - startX;
        double spanY = Round(points[^1].Y) - startY;
        double centerX = startX + (spanX / 2.0);
        double centerY = startY + (spanY / 2.0);
        bool isTurned = route.StartSide is RouteSide.Bottom or RouteSide.Top;

        // The span in the space of the frame, whose x axis is the axis of the first segment.
        double along = isTurned ? spanY : spanX;
        double across = isTurned ? -spanX : spanY;
        double width = Math.Max(Math.Abs(along), MinimumExtent);
        double height = Math.Max(Math.Abs(across), MinimumExtent);
        bool flipHorizontal = along < 0.0;
        bool flipVertical = across < 0.0;

        // The corners alternate: the first and third give an x and the second a y; the last one follows from the end.
        int count = points.Length - 3;
        var adjustments = new List<GeometryGuide>(count);
        for (int i = 1; i <= count; i++)
        {
            double x = isTurned ? points[i].Y - centerY : points[i].X - centerX;
            double y = isTurned ? centerX - points[i].X : points[i].Y - centerY;
            double ratio = i % 2 == 1
                ? ((flipHorizontal ? -x : x) + (width / 2.0)) / width
                : ((flipVertical ? -y : y) + (height / 2.0)) / height;
            adjustments.Add(new GeometryGuide(
                i == 1 ? "adj1" : i == 2 ? "adj2" : "adj3",
                new GuideFormula(GuideOperator.Value, GeometryValue.Of((long)Round(ratio * 100_000.0)))));
        }

        return new RoutedConnector(
            new PresetGeometry(presets[count], adjustments),
            new ShapePose(centerX, centerY, width, height, isTurned ? Angle.Quarter : Angle.Zero, flipHorizontal, flipVertical));
    }

    /// <summary>Rounds to a whole number, ties away from zero.</summary>
    internal static double Round(double value)
    {
        return Math.Round(value, MidpointRounding.AwayFromZero);
    }
}
