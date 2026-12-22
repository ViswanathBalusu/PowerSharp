// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>How the ends of an arc are joined.</summary>
internal enum ArcClosing
{
    None,
    Chord,
    Pie,
}

/// <summary>The curved shapes of GDI (FR-IMG-398), in logical space.</summary>
internal static class GdiArcs
{
    internal static Path Rectangle(GdiBox box)
    {
        return new PathBuilder().MoveTo(new Vector2(box.Left, box.Top)).LineTo(new Vector2(box.Right, box.Top))
            .LineTo(new Vector2(box.Right, box.Bottom)).LineTo(new Vector2(box.Left, box.Bottom)).Close().ToPath();
    }

    internal static Path Ellipse(GdiBox box)
    {
        var builder = new PathBuilder();
        Vector2 radii = Radii(box);
        _ = builder.MoveTo(new Vector2(box.Center.X + radii.X, box.Center.Y)).ArcTo(box.Center, radii, 0f, 0f, MathF.Tau).Close();
        return builder.ToPath();
    }

    /// <summary>Creates a rectangle whose corners are quarters of an ellipse of the given width and height.</summary>
    internal static Path RoundRectangle(GdiBox box, Vector2 corner)
    {
        float left = Math.Min(box.Left, box.Right);
        float right = Math.Max(box.Left, box.Right);
        float top = Math.Min(box.Top, box.Bottom);
        float bottom = Math.Max(box.Top, box.Bottom);
        var radii = new Vector2(Math.Min(Math.Abs(corner.X), right - left) / 2f, Math.Min(Math.Abs(corner.Y), bottom - top) / 2f);
        if (radii.X == 0 || radii.Y == 0)
        {
            return Rectangle(box);
        }

        const float Quarter = MathF.PI / 2f;
        return new PathBuilder().MoveTo(new Vector2(left, top + radii.Y))
            .ArcTo(new Vector2(left + radii.X, top + radii.Y), radii, 0f, 2f * Quarter, Quarter)
            .ArcTo(new Vector2(right - radii.X, top + radii.Y), radii, 0f, 3f * Quarter, Quarter)
            .ArcTo(new Vector2(right - radii.X, bottom - radii.Y), radii, 0f, 0f, Quarter)
            .ArcTo(new Vector2(left + radii.X, bottom - radii.Y), radii, 0f, Quarter, Quarter)
            .Close().ToPath();
    }

    /// <summary>
    /// Creates the arc of an ellipse from one radial to another. The direction changes in logical space when the transform mirrors and the
    /// direction is the one that the device shows (RR-IMG-008).
    /// </summary>
    internal static Path? Arc(GdiBox box, Vector2 start, Vector2 end, bool clockwise, bool mirrored, ArcClosing closing, out Vector2 last)
    {
        Vector2 center = box.Center;
        Vector2 radii = Radii(box);
        last = center;
        if (!(radii.X > 0 && radii.Y > 0))
        {
            return null;
        }

        (float from, float sweep) = Angles(center, radii, start, end, clockwise != mirrored);
        last = PointAt(center, radii, from + sweep);
        var builder = new PathBuilder();
        if (closing == ArcClosing.Pie)
        {
            _ = builder.MoveTo(center);
        }
        else
        {
            _ = builder.MoveTo(PointAt(center, radii, from));
        }

        _ = builder.ArcTo(center, radii, 0f, from, sweep);
        if (closing != ArcClosing.None)
        {
            _ = builder.Close();
        }

        return builder.ToPath();
    }

    internal static Vector2 PointAt(Vector2 center, Vector2 radii, float angle)
    {
        (double sin, double cos) = DeterministicMath.SinCos(angle);
        return new Vector2((float)(center.X + (radii.X * cos)), (float)(center.Y + (radii.Y * sin)));
    }

    // The parameter of the point where a radial cuts the ellipse is that of the radial after the ellipse is scaled to a circle.
    private static (float From, float Sweep) Angles(Vector2 center, Vector2 radii, Vector2 start, Vector2 end, bool increasing)
    {
        Vector2 a = (start - center) / radii;
        Vector2 b = (end - center) / radii;
        double from = DeterministicMath.Atan2(a.Y, a.X);
        double sweep = DeterministicMath.Atan2(b.Y, b.X) - from;
        if (increasing)
        {
            while (sweep <= 0)
            {
                sweep += Math.Tau;
            }
        }
        else
        {
            while (sweep >= 0)
            {
                sweep -= Math.Tau;
            }
        }

        return ((float)from, (float)sweep);
    }

    private static Vector2 Radii(GdiBox box)
    {
        return new Vector2(Math.Abs(box.Width) / 2f, Math.Abs(box.Height) / 2f);
    }
}
