// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The rectangle, in the space of a centerline, outside which the dashes of a long path are left out before they are outlined (FR-RAS-381, T25.15.05). A dash whose
/// bounds do not meet it cannot change a pixel, because the rectangle has been grown by the reach of the stroke.
/// </summary>
/// <param name="Left">The left edge.</param>
/// <param name="Top">The top edge.</param>
/// <param name="Right">The right edge.</param>
/// <param name="Bottom">The bottom edge.</param>
internal readonly record struct DashClip(double Left, double Top, double Right, double Bottom)
{
    // Points are kept as floats, so that a dash may lie this part of its coordinates beside its place; more than ten times the rounding of a float.
    private const double Rounding = 1e-6;

    /// <summary>Gets the bounds in user space of a box in device space.</summary>
    /// <param name="box">The box in device space.</param>
    /// <param name="transform">The transform from user space to device space.</param>
    /// <param name="clip">The bounds, when the result is <see langword="true"/>.</param>
    /// <returns><see langword="false"/> when the transform has no finite inverse.</returns>
    internal static bool TryFromDevice(DashClip box, in Matrix3x2 transform, out DashClip clip)
    {
        clip = default;
        double determinant = ((double)transform.M11 * transform.M22) - ((double)transform.M12 * transform.M21);
        if (determinant == 0.0 || !double.IsFinite(determinant))
        {
            return false;
        }

        double left = double.PositiveInfinity;
        double top = double.PositiveInfinity;
        double right = double.NegativeInfinity;
        double bottom = double.NegativeInfinity;
        for (int corner = 0; corner < 4; corner++)
        {
            double x = ((corner & 1) == 0 ? box.Left : box.Right) - transform.M31;
            double y = ((corner & 2) == 0 ? box.Top : box.Bottom) - transform.M32;
            double userX = ((x * transform.M22) - (y * transform.M21)) / determinant;
            double userY = ((y * transform.M11) - (x * transform.M12)) / determinant;
            left = Math.Min(left, userX);
            top = Math.Min(top, userY);
            right = Math.Max(right, userX);
            bottom = Math.Max(bottom, userY);
        }

        clip = new DashClip(left, top, right, bottom);
        return double.IsFinite(left) && double.IsFinite(top) && double.IsFinite(right) && double.IsFinite(bottom);
    }

    /// <summary>Grows the rectangle on every side by a distance and by the rounding of its coordinates.</summary>
    /// <param name="distance">The distance.</param>
    /// <returns>The larger rectangle.</returns>
    internal DashClip Grow(double distance)
    {
        double largest = Math.Max(Math.Max(Math.Abs(Left), Math.Abs(Right)), Math.Max(Math.Abs(Top), Math.Abs(Bottom)));
        double by = distance + ((largest + distance) * Rounding);
        return new DashClip(Left - by, Top - by, Right + by, Bottom + by);
    }

    /// <summary>Tells whether the bounds of points lie outside the rectangle; never for points that are not numbers.</summary>
    /// <param name="points">The points.</param>
    /// <returns><see langword="true"/> when the bounds do not meet the rectangle.</returns>
    internal bool IsOutside(ReadOnlySpan<Vector2> points)
    {
        bool left = true;
        bool right = true;
        bool above = true;
        bool below = true;
        foreach (Vector2 point in points)
        {
            left &= point.X < Left;
            right &= point.X > Right;
            above &= point.Y < Top;
            below &= point.Y > Bottom;
        }

        return left || right || above || below;
    }
}
