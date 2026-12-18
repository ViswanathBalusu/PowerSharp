// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Raster.Islands;

/// <summary>
/// The pixel grid that raster islands lie on, and the cells of one island on it: the grid is anchored at the page origin and has one
/// cell per <c>72 ÷ Dpi</c> points, so two islands at the same resolution never cut a pixel differently and abutting islands meet
/// without a seam (spec 25 sections 4.11 and 6.1, FR-RAS-263).
/// </summary>
/// <remarks>
/// <para>
/// <b>Snapping.</b> A page-space rectangle becomes the cells that it touches: the left and top edge are snapped down to the grid line at
/// or before them and the right and bottom edge up to the grid line at or after them, so the island covers whole cells and contains the
/// rectangle. A grid line is a whole device pixel, <c>x × Dpi ÷ 72</c>; the product of two floats is exact in a double and the division
/// rounds once, so an edge that lies on a grid line (72 pt at 300 DPI is pixel 300) is a whole number and not its neighbour. This is the
/// arithmetic of <see cref="PowerSharp.Graphics.Backends.IslandBounds"/> and <see cref="PowerSharp.Graphics.Backends.IslandResolution"/>,
/// which size the island before it is rendered, and the native binding of the rasterizer must use it too.
/// </para>
/// <para>
/// <b>Device transform.</b> An island renders with the scale <c>k = Dpi ÷ 72</c> and a translation by the whole pixels of its left and top
/// cell (<see cref="DeviceTransform"/>), so a pixel of an island is the pixel of a page render at the same scale that lies at that cell,
/// and an island that is cut at a grid line has the same pixels as the corresponding columns of the island of the union.
/// </para>
/// <para>
/// <b>Placement.</b> <see cref="Placement"/> is the page-space rectangle of the cells. Its edges are the floats on the inner side of the
/// grid lines (the smallest float at or after a left or top line, the largest at or before a right or bottom line), so that snapping
/// the placement again gives the same cells and that the placements of islands that abut on a grid line do not overlap.
/// </para>
/// <para>
/// Cells that two islands share, when the bounds of the islands meet between two grid lines, hold the same bytes in both islands. A
/// shared edge on a grid line shares nothing: <see cref="Right"/> of the one island is <see cref="Left"/> of the next.
/// </para>
/// </remarks>
/// <param name="Left">The device pixel of the left edge of the first column, counted from the page origin; negative left of it.</param>
/// <param name="Top">The device pixel of the top edge of the first row, counted from the page origin.</param>
/// <param name="Right">The device pixel of the edge after the last column; greater than <paramref name="Left"/>.</param>
/// <param name="Bottom">The device pixel of the edge after the last row; greater than <paramref name="Top"/>.</param>
/// <param name="Dpi">The resolution in dots per inch of page space (pixels per 72 points), finite and greater than 0.</param>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public readonly record struct IslandGrid(long Left, long Top, long Right, long Bottom, float Dpi)
{
    /// <summary>
    /// The largest distance in pixels from the page origin that a grid line may have: the offsets of an island are exact as floats in the
    /// device transform, and its placement stays on the grid, up to 2^24 pixels.
    /// </summary>
    public const double MaxDeviceOffset = 16_777_216.0;

    /// <summary>Gets the number of columns of the island.</summary>
    public int Width => (int)(Right - Left);

    /// <summary>Gets the number of rows of the island.</summary>
    public int Height => (int)(Bottom - Top);

    /// <summary>Gets the number of pixels of the island, <see cref="Width"/> times <see cref="Height"/>.</summary>
    public long PixelCount => (Right - Left) * (Bottom - Top);

    /// <summary>Gets the pixel scale <c>k = Dpi ÷ 72</c> of the device transform, as the float that the renderer scales by.</summary>
    public float Scale => (float)(Dpi / 72.0);

    /// <summary>
    /// Gets the transform from page space to the pixels of the island: the scale <see cref="Scale"/> and a translation that puts the
    /// left and top edge of the first cell at device (0, 0).
    /// </summary>
    public Matrix3x2 DeviceTransform
    {
        get
        {
            float scale = Scale;
            return new Matrix3x2(scale, 0f, 0f, scale, -(float)Left, -(float)Top);
        }
    }

    /// <summary>Gets the page-space rectangle of the cells, with the edges on the inner side of the grid lines.</summary>
    public RectangleF Placement => RectangleF.FromEdges(
        InnerEdge(Left, Dpi, isLowerEdge: true),
        InnerEdge(Top, Dpi, isLowerEdge: true),
        InnerEdge(Right, Dpi, isLowerEdge: false),
        InnerEdge(Bottom, Dpi, isLowerEdge: false));

    /// <summary>Snaps a page-space rectangle outward to the grid of a resolution.</summary>
    /// <param name="bounds">The rectangle in points; finite and not empty.</param>
    /// <param name="dpi">The resolution in dots per inch; finite and greater than 0.</param>
    /// <returns>The cells that the rectangle touches: at least one column and one row.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bounds"/> is not finite or is empty, or <paramref name="dpi"/> is not finite and greater than 0.</exception>
    /// <exception cref="ArgumentException">An edge of the grid cells is further than <see cref="MaxDeviceOffset"/> pixels from the page origin, which an island cannot place exactly.</exception>
    public static IslandGrid Snap(RectangleF bounds, float dpi)
    {
        if (!bounds.IsFinite || bounds.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(bounds), bounds, "The bounds of an island must be finite and have a positive width and height.");
        }

        if (!(float.IsFinite(dpi) && dpi > 0f))
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi),
                dpi,
                string.Create(CultureInfo.InvariantCulture, $"The resolution must be a finite number of dots per inch greater than 0, not {dpi}."));
        }

        double left = Math.Floor(ToDevice(bounds.Left, dpi));
        double top = Math.Floor(ToDevice(bounds.Top, dpi));
        double right = Math.Ceiling(ToDevice(bounds.Right, dpi));
        double bottom = Math.Ceiling(ToDevice(bounds.Bottom, dpi));

        // Bounds that are smaller than the resolution of a double still cover a cell.
        if (right <= left)
        {
            right = left + 1.0;
        }

        if (bottom <= top)
        {
            bottom = top + 1.0;
        }

        if (Math.Abs(left) > MaxDeviceOffset || Math.Abs(top) > MaxDeviceOffset || Math.Abs(right) > MaxDeviceOffset || Math.Abs(bottom) > MaxDeviceOffset)
        {
            throw new ArgumentException(
                string.Create(
                    CultureInfo.InvariantCulture,
                    $"The bounds ({bounds.X}, {bounds.Y}, {bounds.Width}, {bounds.Height}) pt at {dpi} dpi reach further than {MaxDeviceOffset} pixels from the page origin, which an island cannot place exactly."),
                nameof(bounds));
        }

        return new IslandGrid((long)left, (long)top, (long)right, (long)bottom, dpi);
    }

    /// <summary>Converts a page-space coordinate to device pixels: <c>point × dpi ÷ 72</c>, with one rounding.</summary>
    /// <param name="point">The coordinate in points.</param>
    /// <param name="dpi">The resolution in dots per inch.</param>
    /// <returns>The position in device pixels; the product of two floats is exact in a double and the division rounds once.</returns>
    public static double ToDevice(float point, float dpi)
    {
        return (double)point * dpi / 72.0;
    }

    /// <summary>
    /// Finds the float for the grid line at a whole device pixel, on the inner side of an island: the smallest float whose device position is
    /// not below the line for a lower (left or top) edge, or the largest whose position is not above it for an upper (right or bottom) edge.
    /// </summary>
    /// <param name="devicePixel">The grid line, in whole device pixels.</param>
    /// <param name="dpi">The resolution in dots per inch; finite and greater than 0.</param>
    /// <param name="isLowerEdge"><see langword="true"/> for a left or top edge, <see langword="false"/> for a right or bottom edge.</param>
    /// <returns>
    /// The edge in points. The floor (lower edge) or ceiling (upper edge) of its <see cref="ToDevice"/> position is the grid line again, and
    /// every float that snaps to the island lies inside the rectangle of the edges.
    /// </returns>
    public static float InnerEdge(long devicePixel, float dpi, bool isLowerEdge)
    {
        double line = devicePixel;
        float edge = (float)(line * 72.0 / dpi);
        if (isLowerEdge)
        {
            while (ToDevice(edge, dpi) < line)
            {
                edge = MathF.BitIncrement(edge);
            }

            for (float below = MathF.BitDecrement(edge); ToDevice(below, dpi) >= line; below = MathF.BitDecrement(edge))
            {
                edge = below;
            }
        }
        else
        {
            while (ToDevice(edge, dpi) > line)
            {
                edge = MathF.BitDecrement(edge);
            }

            for (float above = MathF.BitIncrement(edge); ToDevice(above, dpi) <= line; above = MathF.BitIncrement(edge))
            {
                edge = above;
            }
        }

        return edge;
    }
}
