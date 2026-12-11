// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The reference evaluator of <see cref="ImagePaint"/> (spec 03 section 4.3 and section 6.4, FR-DLS-033, FR-DLS-036): the color of
/// the paint at a point, from the pixels that an <see cref="IImageMaterializer"/> returns for the image.
/// </summary>
/// <remarks>
/// <para>
/// The evaluator is built for one paint, one image and one painted area, because the pixels are materialized once, in the
/// constructor, and released by <see cref="Dispose"/>. <see cref="Evaluate(PointF)"/> maps the point of the command into tiling space
/// with the inverse of <see cref="ImagePaint.Transform"/> (a transform that cannot be inverted draws nothing, FR-DLS-037, as does a
/// point with a NaN or infinite coordinate), finds the tile with <see cref="TileMapping"/>, and samples the pixels at the position
/// within the tile with <see cref="ImageSampler"/>: nearest or bilinear, with wrap or mirror addressing across a tile seam. A point
/// outside the only tile of <see cref="ImageTileMode.None"/> gives transparent black.
/// </para>
/// <para>
/// What the paint does not say is given by the caller. The <em>fill box</em> is the bounds of the painted area in tiling space, which
/// the alignment refers to (see <see cref="TileMapping"/>); for a shape it is the bounds of the shape, and for a page background the page,
/// each mapped into tiling space. The <em>natural size</em> of the image, which <see cref="ImagePaint.ScaleX"/> and
/// <see cref="ImagePaint.ScaleY"/> scale, is <see cref="GetNaturalSize"/>. The filter is a parameter because the paint does not store
/// one (it is the interpolation of the command that draws with the paint); <see cref="ImageInterpolation.Bicubic"/> and
/// <see cref="ImageInterpolation.HighQuality"/> belong to the raster backend and are rejected.
/// </para>
/// <para>
/// The result has straight alpha and gamma-encoded sRGB components, like <see cref="ColorF"/> everywhere in the display list. The pixels
/// of the materialized image are read as they are: the materializer's size, which may differ from the requested one, does not change the
/// result, because positions are fractions of the tile. Evaluation after <see cref="Dispose"/> throws <see cref="ObjectDisposedException"/>.
/// Evaluation is safe to call from several threads.
/// </para>
/// </remarks>
internal sealed class ImagePaintEvaluator : IDisposable
{
    // A crop that adds a lot of padding or a huge vector image must not ask a materializer for an absurd size on its own account;
    // a caller who wants more passes the size.
    private const int MaximumMaterializedExtent = 32768;

    private const double DefaultDpi = 96.0;
    private const double PointsPerInch = 72.0;

    private readonly ImagePaint _paint;
    private readonly TileMapping _mapping;
    private readonly ImageInterpolation _interpolation;
    private readonly MaterializedImage _pixels;

    /// <summary>Materializes the image of a paint and prepares the evaluation.</summary>
    /// <param name="paint">The paint.</param>
    /// <param name="image">The resource that <see cref="ImagePaint.Image"/> of <paramref name="paint"/> refers to.</param>
    /// <param name="materializer">The source of the pixels.</param>
    /// <param name="fillBox">The bounds of the painted area in tiling space; finite, with a size that is not negative.</param>
    /// <param name="interpolation"><see cref="ImageInterpolation.Bilinear"/> (the default of the specification) or <see cref="ImageInterpolation.Nearest"/>.</param>
    /// <param name="materializedSize">
    /// The size that is requested from the materializer, or <see langword="null"/> for <see cref="GetMaterializedSize"/>. It only
    /// chooses the resolution of the pixels that are sampled.
    /// </param>
    /// <param name="cancellationToken">A token that cancels the materialization.</param>
    /// <exception cref="ArgumentNullException"><paramref name="paint"/>, <paramref name="image"/> or <paramref name="materializer"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <paramref name="fillBox"/> is not finite or has a negative size, <paramref name="interpolation"/> is not nearest or bilinear,
    /// <paramref name="materializedSize"/> is empty, or the natural size of the image is not finite and greater than zero.
    /// </exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    internal ImagePaintEvaluator(
        ImagePaint paint,
        ImageResource image,
        IImageMaterializer materializer,
        RectangleF fillBox,
        ImageInterpolation interpolation = ImageInterpolation.Bilinear,
        Size2I? materializedSize = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(paint);
        ArgumentNullException.ThrowIfNull(image);
        ArgumentNullException.ThrowIfNull(materializer);
        ImageSampler.RequireSupported(interpolation, nameof(interpolation));
        Size2I size = materializedSize ?? GetMaterializedSize(image);
        if (size.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(materializedSize), size, "The size that is requested from the materializer must be greater than zero in both directions.");
        }

        _paint = paint;
        _interpolation = interpolation;
        _mapping = new TileMapping(paint.TileMode, paint.Alignment, fillBox, GetNaturalSize(image), paint.ScaleX, paint.ScaleY);
        _pixels = materializer.Materialize(image, size, cancellationToken);
    }

    /// <summary>Gets the grid of tiles of the paint in the painted area.</summary>
    internal TileMapping Mapping => _mapping;

    /// <summary>Gets the natural size of an image in tiling units (points): its size at its own resolution, after the crop.</summary>
    /// <param name="image">The image resource.</param>
    /// <returns>
    /// For a raster image the pixel size times the size of the crop times 72 over the resolution in dots per inch of each axis, where a
    /// resolution that the source does not state (0) counts as 96 (spec 10 section 6.9); for a vector image the intrinsic size in points
    /// times the size of the crop.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    internal static SizeF GetNaturalSize(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.VectorSize is { } vector)
        {
            return new SizeF((float)((double)vector.Width * image.Crop.Width), (float)((double)vector.Height * image.Crop.Height));
        }

        double dpiX = image.DpiX > 0f ? image.DpiX : DefaultDpi;
        double dpiY = image.DpiY > 0f ? image.DpiY : DefaultDpi;
        double width = image.PixelSize.Width * (double)image.Crop.Width * PointsPerInch / dpiX;
        double height = image.PixelSize.Height * (double)image.Crop.Height * PointsPerInch / dpiY;
        return new SizeF((float)width, (float)height);
    }

    /// <summary>Gets the size in pixels that the evaluator asks a materializer for: the cropped image at one pixel per source pixel.</summary>
    /// <param name="image">The image resource.</param>
    /// <returns>
    /// The pixel size times the size of the crop for a raster image, and the intrinsic size in points times the size of the crop (one pixel
    /// per point) for a vector image, rounded to whole pixels and limited to at least 1 and at most 32,768 in each direction.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    internal static Size2I GetMaterializedSize(ImageResource image)
    {
        ArgumentNullException.ThrowIfNull(image);
        double width;
        double height;
        if (image.VectorSize is { } vector)
        {
            width = (double)vector.Width * image.Crop.Width;
            height = (double)vector.Height * image.Crop.Height;
        }
        else
        {
            width = image.PixelSize.Width * (double)image.Crop.Width;
            height = image.PixelSize.Height * (double)image.Crop.Height;
        }

        return new Size2I(ToExtent(width), ToExtent(height));
    }

    /// <summary>Gets the color of the paint at a point, with straight alpha.</summary>
    /// <param name="point">The point in the space of the command that uses the paint.</param>
    /// <returns>The straight-alpha color; transparent black where the paint draws nothing.</returns>
    /// <exception cref="ObjectDisposedException">The evaluator was disposed.</exception>
    internal ColorF Evaluate(PointF point)
    {
        if (!PaintEvaluator.TryToPaintSpace(_paint.Transform, point, out double x, out double y))
        {
            return default;
        }

        if (!_mapping.TryLocate(x, y, out double latticeX, out double latticeY))
        {
            return default;
        }

        return ImageSampler.Sample(_pixels, latticeX, latticeY, _mapping.XAddressing, _mapping.YAddressing, _interpolation);
    }

    /// <summary>Gets the premultiplied color of the paint at a point.</summary>
    /// <param name="point">The point, as for <see cref="Evaluate(PointF)"/>.</param>
    /// <returns>The color of <see cref="Evaluate(PointF)"/> with its components multiplied by its alpha.</returns>
    /// <exception cref="ObjectDisposedException">The evaluator was disposed.</exception>
    internal PremultipliedColorF EvaluatePremultiplied(PointF point)
    {
        return Evaluate(point).Premultiply();
    }

    /// <summary>Returns the pixels to their pool.</summary>
    public void Dispose()
    {
        _pixels.Dispose();
    }

    private static int ToExtent(double value)
    {
        double rounded = Math.Round(value, MidpointRounding.AwayFromZero);
        if (!(rounded >= 1.0))
        {
            return 1;
        }

        return rounded >= MaximumMaterializedExtent ? MaximumMaterializedExtent : (int)rounded;
    }
}
