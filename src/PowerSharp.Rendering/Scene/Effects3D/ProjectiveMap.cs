// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Formatting;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Scene;

/// <summary>A projective map of a plane, a 3 by 3 matrix for row vectors: what a perspective camera makes of the front of a shape (FR-SCN-185).</summary>
/// <remarks>A point (x, y) becomes (x M11 + y M21 + M31, x M12 + y M22 + M32) divided by x M13 + y M23 + M33. A point whose divisor is not positive is behind the eye.</remarks>
internal readonly record struct ProjectiveMap(double M11, double M12, double M13, double M21, double M22, double M23, double M31, double M32, double M33)
{
    /// <summary>Makes the map of an affine matrix.</summary>
    internal static ProjectiveMap FromAffine(Matrix3x2 matrix)
    {
        return new ProjectiveMap(matrix.M11, matrix.M12, 0, matrix.M21, matrix.M22, 0, matrix.M31, matrix.M32, 1);
    }

    /// <summary>Gets the exact view of a camera of the front of a box, in the coordinates of the box, whose corner is the origin.</summary>
    /// <param name="camera">The camera.</param>
    /// <param name="size">The size of the box in points.</param>
    /// <param name="height">How far the front is raised towards the viewer in points.</param>
    /// <returns><see langword="null"/> when the box has no area or the camera sees its edge.</returns>
    internal static ProjectiveMap? OfCamera(CameraTransform camera, SizeF size, float height)
    {
        if (!(size.Width > 0 && size.Height > 0))
        {
            return null;
        }

        var middle = new Vector2(size.Width / 2, size.Height / 2);
        return FromCorners(size, See(-1, -1), See(1, -1), See(1, 1), See(-1, 1));

        Vector2 See(int x, int y)
        {
            return camera.Project(new Vector3(x * middle.X, y * middle.Y, height), size) + middle;
        }
    }

    /// <summary>Gets the map that brings the corners of a box to four points (P. Heckbert, "Fundamentals of Texture Mapping and Image Warping", 1989, section 2.2.3).</summary>
    /// <param name="size">The size of the box.</param>
    /// <param name="p0">The place of the corner at the origin.</param>
    /// <param name="p1">The place of the corner at (width, 0).</param>
    /// <param name="p2">The place of the corner at (width, height).</param>
    /// <param name="p3">The place of the corner at (0, height).</param>
    /// <returns><see langword="null"/> when three of the points are on a line.</returns>
    internal static ProjectiveMap? FromCorners(SizeF size, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        double dx1 = (double)p1.X - p2.X;
        double dy1 = (double)p1.Y - p2.Y;
        double dx2 = (double)p3.X - p2.X;
        double dy2 = (double)p3.Y - p2.Y;
        double sumX = (double)p0.X - p1.X + p2.X - p3.X;
        double sumY = (double)p0.Y - p1.Y + p2.Y - p3.Y;
        double divisor = (dx1 * dy2) - (dx2 * dy1);
        if (Math.Abs(divisor) < 1e-9)
        {
            return null;
        }

        double g = ((sumX * dy2) - (dx2 * sumY)) / divisor;
        double h = ((dx1 * sumY) - (sumX * dy1)) / divisor;
        return new ProjectiveMap(
            (p1.X - p0.X + (g * p1.X)) / size.Width,
            (p1.Y - p0.Y + (g * p1.Y)) / size.Width,
            g / size.Width,
            (p3.X - p0.X + (h * p3.X)) / size.Height,
            (p3.Y - p0.Y + (h * p3.Y)) / size.Height,
            h / size.Height,
            p0.X,
            p0.Y,
            1);
    }

    /// <summary>Gets the map that does this one first and another one after it.</summary>
    internal ProjectiveMap Then(in ProjectiveMap next)
    {
        return new ProjectiveMap(
            (M11 * next.M11) + (M12 * next.M21) + (M13 * next.M31),
            (M11 * next.M12) + (M12 * next.M22) + (M13 * next.M32),
            (M11 * next.M13) + (M12 * next.M23) + (M13 * next.M33),
            (M21 * next.M11) + (M22 * next.M21) + (M23 * next.M31),
            (M21 * next.M12) + (M22 * next.M22) + (M23 * next.M32),
            (M21 * next.M13) + (M22 * next.M23) + (M23 * next.M33),
            (M31 * next.M11) + (M32 * next.M21) + (M33 * next.M31),
            (M31 * next.M12) + (M32 * next.M22) + (M33 * next.M32),
            (M31 * next.M13) + (M32 * next.M23) + (M33 * next.M33));
    }

    /// <summary>Gets the map back, or <see langword="null"/> when there is none.</summary>
    internal ProjectiveMap? Invert()
    {
        double a = (M22 * M33) - (M23 * M32);
        double b = (M23 * M31) - (M21 * M33);
        double c = (M21 * M32) - (M22 * M31);
        double determinant = (M11 * a) + (M12 * b) + (M13 * c);
        if (!double.IsFinite(determinant) || Math.Abs(determinant) < 1e-12)
        {
            return null;
        }

        return new ProjectiveMap(
            a / determinant,
            ((M13 * M32) - (M12 * M33)) / determinant,
            ((M12 * M23) - (M13 * M22)) / determinant,
            b / determinant,
            ((M11 * M33) - (M13 * M31)) / determinant,
            ((M13 * M21) - (M11 * M23)) / determinant,
            c / determinant,
            ((M12 * M31) - (M11 * M32)) / determinant,
            ((M11 * M22) - (M12 * M21)) / determinant);
    }

    /// <summary>Gets where a point goes.</summary>
    /// <param name="x">Its place from the left.</param>
    /// <param name="y">Its place from the top.</param>
    /// <param name="mapped">The new place.</param>
    /// <returns><see langword="false"/> when the point is behind the eye or as good as beside it.</returns>
    internal bool TryMap(double x, double y, out (double X, double Y) mapped)
    {
        // The share of the distance of the middle of a shape that CameraTransform keeps between a point and the eye.
        const double Nearest = 0.01;
        double divisor = (x * M13) + (y * M23) + M33;
        mapped = (((x * M11) + (y * M21) + M31) / divisor, ((x * M12) + (y * M22) + M32) / divisor);
        return divisor > Nearest;
    }
}
