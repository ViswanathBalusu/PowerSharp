// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Formats.Ppt.Geometry;

/// <summary>An arc of the binary format as the model draws it.</summary>
/// <param name="StartX">The x of the point where the arc starts.</param>
/// <param name="StartY">The y of the point where the arc starts.</param>
/// <param name="WidthRadius">The horizontal radius.</param>
/// <param name="HeightRadius">The vertical radius.</param>
/// <param name="StartAngle">The direction of the start point from the center, clockwise in 60,000ths of a degree.</param>
/// <param name="SwingAngle">The swing in 60,000ths of a degree; positive is clockwise.</param>
internal readonly record struct ModelArc(double StartX, double StartY, double WidthRadius, double HeightRadius, long StartAngle, long SwingAngle);

/// <summary>Converts the arcs of <c>MSOPATHESCAPE</c> to arcs of the model (spec 22 section 6.4, T22.10.03).</summary>
internal static class ArcConversion
{
    private const double FullTurn = 2 * Math.PI;
    private const double UnitsPerRadian = 10_800_000 / Math.PI;

    /// <summary>
    /// Converts an arc that is given by the box of its ellipse and two points: the arc runs from where the ray from the center through the first
    /// point meets the ellipse to where the ray through the second point meets it. Two rays in the same direction give the whole ellipse.
    /// </summary>
    /// <param name="box">The two corners of the box.</param>
    /// <param name="start">The point of the first ray.</param>
    /// <param name="end">The point of the second ray.</param>
    /// <param name="clockwise">The direction of the arc.</param>
    /// <returns>The arc.</returns>
    internal static ModelArc FromRays(
        (double Left, double Top, double Right, double Bottom) box,
        (double X, double Y) start,
        (double X, double Y) end,
        bool clockwise)
    {
        double centerX = (box.Left + box.Right) / 2;
        double centerY = (box.Top + box.Bottom) / 2;
        double radiusX = Math.Abs(box.Right - box.Left) / 2;
        double radiusY = Math.Abs(box.Bottom - box.Top) / 2;
        double from = DeterministicMath.Atan2(start.Y - centerY, start.X - centerX);
        double to = DeterministicMath.Atan2(end.Y - centerY, end.X - centerX);
        double swing = (((to - from) % FullTurn) + FullTurn) % FullTurn;
        if (!clockwise)
        {
            swing -= FullTurn;
        }
        else if (swing == 0)
        {
            swing = FullTurn;
        }

        (double x, double y) = PointInDirection(radiusX, radiusY, from);
        return new ModelArc(centerX + x, centerY + y, radiusX, radiusY, ToUnits(from), ToUnits(swing));
    }

    /// <summary>
    /// Converts an arc that is given by its center, its radii, a start angle and a swing. The angles belong to the circle that the radii stretch to
    /// the ellipse and count counterclockwise. PowerPoint reads the second value as a swing, although [MS-ODRAW] 2.4.31 calls it an ending angle.
    /// </summary>
    /// <param name="center">The center.</param>
    /// <param name="radii">The radii.</param>
    /// <param name="startFixed">The start angle in 16.16 degrees.</param>
    /// <param name="swingFixed">The swing in 16.16 degrees.</param>
    /// <returns>The arc.</returns>
    internal static ModelArc FromAngles((double X, double Y) center, (double X, double Y) radii, int startFixed, int swingFixed)
    {
        double radiusX = Math.Abs(radii.X);
        double radiusY = Math.Abs(radii.Y);
        double from = -startFixed / 65536d * Math.PI / 180;
        double turn = -swingFixed / 65536d * Math.PI / 180;
        double to = from + turn;
        double startAngle = ToDirection(from, radiusX, radiusY);
        double endAngle = ToDirection(to, radiusX, radiusY);
        (double sin, double cos) = DeterministicMath.SinCos(from);
        return new ModelArc(center.X + (radiusX * cos), center.Y + (radiusY * sin), radiusX, radiusY, ToUnits(startAngle), ToUnits(endAngle - startAngle));
    }

    // The direction, in the turn of the angle, of the point of the ellipse that belongs to an angle of the circle.
    private static double ToDirection(double angle, double radiusX, double radiusY)
    {
        if (radiusX == radiusY || radiusX == 0 || radiusY == 0)
        {
            return angle;
        }

        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double direction = DeterministicMath.Atan2(radiusY * sin, radiusX * cos);
        return direction + (Math.Round((angle - direction) / FullTurn) * FullTurn);
    }

    /// <summary>Gets the point of an ellipse around the origin that a direction meets.</summary>
    /// <param name="radiusX">The horizontal radius.</param>
    /// <param name="radiusY">The vertical radius.</param>
    /// <param name="angle">The direction in radians, clockwise from the right.</param>
    /// <returns>The point.</returns>
    internal static (double X, double Y) PointInDirection(double radiusX, double radiusY, double angle)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        double length = Math.Sqrt((radiusY * cos * radiusY * cos) + (radiusX * sin * radiusX * sin));
        return length == 0 ? (0, 0) : (radiusX * radiusY * cos / length, radiusX * radiusY * sin / length);
    }

    private static long ToUnits(double radians)
    {
        return (long)Math.Round(radians * UnitsPerRadian, MidpointRounding.AwayFromZero);
    }
}
