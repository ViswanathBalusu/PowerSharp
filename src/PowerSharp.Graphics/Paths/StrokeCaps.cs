// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;

namespace PowerSharp.Graphics.Paths;

/// <summary>
/// The caps of the stroker (FR-DLS-026, FR-DLS-022): the end of an open polyline, and the dot drawn for a zero-length subpath.
/// </summary>
/// <remarks>
/// Every cap winds the same way as the segment rectangles of the outline (see <see cref="StrokeJoins"/>), so the stroke stays
/// non-zero-fillable where a cap overlaps other parts of it.
/// </remarks>
internal static class StrokeCaps
{
    /// <summary>
    /// Adds a cap at the end of one side of an open polyline. The outline has reached end + n·(w/2), with n = (−dy, dx) the left
    /// normal of the walking direction; the cap leads to end − n·(w/2), where the walk along the other side starts.
    /// </summary>
    /// <param name="sink">Receives the points.</param>
    /// <param name="cap">The cap.</param>
    /// <param name="end">The end point.</param>
    /// <param name="dx">The x component of the unit direction of the last segment, pointing out of the polyline.</param>
    /// <param name="dy">The y component of the unit direction of the last segment, pointing out of the polyline.</param>
    /// <param name="geometry">The stroke parameters.</param>
    internal static void Cap(OutlineSink sink, StrokeCap cap, Vector2 end, double dx, double dy, in StrokeGeometry geometry)
    {
        double h = geometry.HalfWidth;
        double ex = end.X;
        double ey = end.Y;
        double nx = -dy;
        double ny = dx;
        switch (cap)
        {
            case StrokeCap.Square:
                sink.Add(ex + ((nx + dx) * h), ey + ((ny + dy) * h));
                sink.Add(ex + ((dx - nx) * h), ey + ((dy - ny) * h));
                break;
            case StrokeCap.Round:
                StrokeJoins.Arc(sink, ex, ey, h, nx, ny, dx, dy, geometry.ArcTolerance);
                StrokeJoins.Arc(sink, ex, ey, h, dx, dy, -nx, -ny, geometry.ArcTolerance);
                break;
            default:
                // Flat: the outline goes straight across to the other side.
                break;
        }
    }

    /// <summary>
    /// Adds the contour drawn for a zero-length subpath: a disk of radius w/2 for round caps, an axis-aligned square of side w
    /// for square caps, and nothing for flat caps. The caller closes the contour.
    /// </summary>
    /// <param name="sink">Receives the points.</param>
    /// <param name="cap">The cap.</param>
    /// <param name="point">The point of the subpath.</param>
    /// <param name="geometry">The stroke parameters.</param>
    internal static void Dot(OutlineSink sink, StrokeCap cap, Vector2 point, in StrokeGeometry geometry)
    {
        double h = geometry.HalfWidth;
        double px = point.X;
        double py = point.Y;
        switch (cap)
        {
            case StrokeCap.Square:
                sink.Add(px + h, py + h);
                sink.Add(px + h, py - h);
                sink.Add(px - h, py - h);
                sink.Add(px - h, py + h);
                break;
            case StrokeCap.Round:
                double tolerance = geometry.ArcTolerance;
                sink.Add(px + h, py);
                StrokeJoins.Arc(sink, px, py, h, 1.0, 0.0, 0.0, -1.0, tolerance);
                StrokeJoins.Arc(sink, px, py, h, 0.0, -1.0, -1.0, 0.0, tolerance);
                StrokeJoins.Arc(sink, px, py, h, -1.0, 0.0, 0.0, 1.0, tolerance);
                StrokeJoins.Arc(sink, px, py, h, 0.0, 1.0, 1.0, 0.0, tolerance);
                break;
            default:
                // Flat: nothing is drawn.
                break;
        }
    }
}
