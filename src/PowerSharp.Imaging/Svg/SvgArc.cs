// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// The elliptical arcs of SVG paths and shapes (spec 14 section 6.9.5, FR-IMG-508): the endpoint arc of the path commands <c>A</c> and
/// <c>a</c> (SVG 1.1 appendix F.6) and the full ellipse of <c>circle</c> and <c>ellipse</c>, both as cubic Bézier segments of at most
/// 90° on a <see cref="PathBuilder"/>.
/// </summary>
/// <remarks>
/// The conversion itself is the one of <see cref="PathBuilder.ArcTo(Vector2, float, bool, bool, Vector2)"/> (FR-DLS-023): the
/// endpoint parameters become centre parameters per F.6.5, radii that are too small are scaled up by √Λ per F.6.6, zero radii give a
/// straight line and identical end points omit the arc (F.6.2), and the radial error of the cubics stays at or below 0.03% of the
/// radius. This class adds what is SVG's own: the rotation in degrees, and the refusal of values that the builder cannot take, so
/// that damaged path data ends the path instead of throwing.
/// </remarks>
internal static class SvgArc
{
    /// <summary>The largest magnitude of a coordinate or radius of path data and shapes, 10^18 user units; a larger value ends the path as an error.</summary>
    internal const double MaxCoordinate = 1e18;

    private const double RadiansPerDegree = Math.PI / 180.0;

    /// <summary>Adds the arc of an <c>A</c> or <c>a</c> command from the current point of the builder to an end point (F.6).</summary>
    /// <param name="builder">The builder, which has a current subpath.</param>
    /// <param name="radiusX">The x radius; the sign is ignored (F.6.6).</param>
    /// <param name="radiusY">The y radius; the sign is ignored.</param>
    /// <param name="rotationDegrees">The rotation of the ellipse's x axis in degrees, clockwise in the y-down user space.</param>
    /// <param name="largeArc">The large-arc flag.</param>
    /// <param name="sweep">The sweep flag: <see langword="true"/> for the direction of increasing angle (clockwise in y-down space).</param>
    /// <param name="end">The end point.</param>
    /// <returns><see langword="false"/> when a value or a computed point is not a finite number of the builder's range; the path ends before the arc, and the builder may hold part of it that is not used.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="builder"/> is <see langword="null"/>.</exception>
    internal static bool TryAppend(PathBuilder builder, double radiusX, double radiusY, double rotationDegrees, bool largeArc, bool sweep, Vector2 end)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!TryGetRadii(radiusX, radiusY, out Vector2 radii) || !double.IsFinite(rotationDegrees))
        {
            return false;
        }

        // The remainder keeps the angle small, so that a huge rotation does not lose its fraction when it becomes a float.
        float rotation = (float)((rotationDegrees % 360.0) * RadiansPerDegree);
        try
        {
            builder.ArcTo(radii, rotation, largeArc, sweep, end);
            return true;
        }
        catch (ArgumentException)
        {
            // A computed point overflowed the range of float: the arc is not representable, so the path ends before it.
            return false;
        }
    }

    /// <summary>Adds a closed ellipse as a subpath of four cubics of 90°, starting at the right end of the x axis and running clockwise (SVG 1.1 section 9.4, 9.3).</summary>
    /// <param name="builder">The builder.</param>
    /// <param name="centerX">The x coordinate of the centre.</param>
    /// <param name="centerY">The y coordinate of the centre.</param>
    /// <param name="radiusX">The x radius, positive.</param>
    /// <param name="radiusY">The y radius, positive.</param>
    /// <returns><see langword="false"/> when a value or a computed point is not a finite number of the builder's range; the caller drops the builder then, which may hold part of the ellipse.</returns>
    internal static bool TryAppendEllipse(PathBuilder builder, double centerX, double centerY, double radiusX, double radiusY)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (!TryGetRadii(radiusX, radiusY, out Vector2 radii)
            || !TryGetPoint(centerX, centerY, out Vector2 center)
            || !TryGetPoint(centerX + radiusX, centerY + radiusY, out _)
            || !TryGetPoint(centerX - radiusX, centerY - radiusY, out _))
        {
            return false;
        }

        try
        {
            builder.MoveTo(new Vector2(center.X + radii.X, center.Y));
            builder.ArcTo(center, radii, 0f, 0f, MathF.Tau);
            builder.Close();
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>Converts coordinates to a point of the builder's range.</summary>
    /// <param name="x">The x coordinate.</param>
    /// <param name="y">The y coordinate.</param>
    /// <param name="point">The point.</param>
    /// <returns><see langword="true"/> when both coordinates are numbers of at most <see cref="MaxCoordinate"/> in magnitude.</returns>
    internal static bool TryGetPoint(double x, double y, out Vector2 point)
    {
        // The comparison is false for NaN. The bound leaves float range for the arithmetic of arcs (radii scaled up, centres), so
        // that no computed point of a converted arc overflows.
        bool valid = Math.Abs(x) <= MaxCoordinate && Math.Abs(y) <= MaxCoordinate;
        point = valid ? new Vector2((float)x, (float)y) : default;
        return valid;
    }

    private static bool TryGetRadii(double radiusX, double radiusY, out Vector2 radii)
    {
        return TryGetPoint(Math.Abs(radiusX), Math.Abs(radiusY), out radii);
    }
}
