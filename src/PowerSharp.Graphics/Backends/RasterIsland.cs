// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// The result of rasterizing a raster island: premultiplied sRGB RGBA8 pixels with transparency and the page-space rectangle that they
/// cover, aligned to the pixel grid of the island's resolution (spec 03 section 5.1, FR-DLS-074).
/// </summary>
/// <remarks>
/// <para>
/// The pixel grid is anchored at the page origin and has a pitch of <c>72 / Dpi</c> points: the four edges of <see cref="Placement"/>,
/// multiplied by <c>Dpi / 72</c>, are whole numbers (up to float rounding), and the image has one pixel per grid cell. A backend draws
/// the pixels as an image at <see cref="Placement"/>; islands that abut in page space then meet without a seam. The constructor checks
/// the left and top edge and the size; the right and bottom edge follow from them.
/// </para>
/// <para>
/// An island owns its <see cref="MaterializedImage"/> and returns the pixel buffer to its pool when it is disposed. After disposal
/// <see cref="Image"/> still returns the (disposed) image, whose pixels are no longer readable.
/// </para>
/// </remarks>
public sealed class RasterIsland : IDisposable
{
    // The placement rectangle is stored as floats, so it is on the grid only up to the rounding of the float arithmetic; this is the
    // distance in device pixels that the constructor accepts, far below anything that is visible.
    private const double GridTolerance = 1.0 / 16.0;

    /// <summary>Wraps rendered pixels and their placement; the island takes over the image.</summary>
    /// <param name="image">The pixels: premultiplied sRGB RGBA8, row by row from the top. The island owns it once this constructor returns; when the constructor throws it still belongs to the caller.</param>
    /// <param name="placement">The page-space rectangle in points that the pixels cover, aligned to the pixel grid of <paramref name="dpi"/>.</param>
    /// <param name="dpi">The resolution of the pixels in dots per inch of page space.</param>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="dpi"/> is not finite and greater than 0, <paramref name="placement"/> is not finite or is empty, the placement
    /// is not as large as the image at the resolution, or its edges are not on the pixel grid anchored at the page origin.
    /// </exception>
    /// <exception cref="ObjectDisposedException"><paramref name="image"/> was disposed.</exception>
    public RasterIsland(MaterializedImage image, RectangleF placement, float dpi)
    {
        ArgumentNullException.ThrowIfNull(image);
        ObjectDisposedException.ThrowIf(image.IsDisposed, image);
        if (!(float.IsFinite(dpi) && dpi > 0f))
        {
            throw new ArgumentOutOfRangeException(
                nameof(dpi),
                dpi,
                string.Create(CultureInfo.InvariantCulture, $"The resolution must be a finite number of dots per inch greater than 0, not {dpi}."));
        }

        if (!placement.IsFinite || placement.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(placement), placement, "The placement of an island must be finite and have a positive width and height.");
        }

        double scale = dpi / 72.0;
        CheckGrid(placement.Left * scale, nameof(placement), "left edge");
        CheckGrid(placement.Top * scale, nameof(placement), "top edge");
        CheckSize(placement.Width * scale, image.Size.Width, nameof(placement), "width");
        CheckSize(placement.Height * scale, image.Size.Height, nameof(placement), "height");

        Image = image;
        Placement = placement;
        Dpi = dpi;
    }

    /// <summary>Gets the pixels: premultiplied sRGB RGBA8, row by row from the top.</summary>
    public MaterializedImage Image { get; }

    /// <summary>Gets the page-space rectangle in points that the pixels cover, aligned to the pixel grid of <see cref="Dpi"/>.</summary>
    public RectangleF Placement { get; }

    /// <summary>Gets the resolution of the pixels in dots per inch of page space (pixels per 72 points).</summary>
    public float Dpi { get; }

    /// <summary>Gets the size of the island in pixels.</summary>
    public Size2I PixelSize => Image.Size;

    /// <summary>Gets a value that tells whether the island was disposed.</summary>
    public bool IsDisposed => Image.IsDisposed;

    /// <summary>Releases the pixels; the buffer goes back to its pool. Later calls do nothing.</summary>
    public void Dispose()
    {
        Image.Dispose();
    }

    /// <summary>Formats the pixel size, the placement and the resolution with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>RasterIsland 1250 x 625 px at 300 dpi, placement (0, 0, 300, 150) pt</c>.</returns>
    public override string ToString()
    {
        return string.Create(
            CultureInfo.InvariantCulture,
            $"RasterIsland {Image.Size} px at {Dpi} dpi, placement ({Placement.X}, {Placement.Y}, {Placement.Width}, {Placement.Height}) pt{(IsDisposed ? ", disposed" : string.Empty)}");
    }

    private static void CheckGrid(double devicePosition, string paramName, string edge)
    {
        double distance = Math.Abs(devicePosition - Math.Round(devicePosition));
        if (distance > GridTolerance)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                string.Create(CultureInfo.InvariantCulture, $"The {edge} of the placement is at device pixel {devicePosition}, which is not on the pixel grid anchored at the page origin."));
        }
    }

    private static void CheckSize(double deviceExtent, int pixels, string paramName, string dimension)
    {
        if (Math.Abs(deviceExtent - pixels) > GridTolerance)
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                string.Create(CultureInfo.InvariantCulture, $"The {dimension} of the placement covers {deviceExtent} device pixels, but the image has {pixels}."));
        }
    }
}
