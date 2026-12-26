// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using System.Runtime.Intrinsics;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Graphics.Paints;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Raster.Compositing;
using PowerSharp.Rendering.Raster.Images;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>Shades an <see cref="ImagePaint"/>: an image that is placed once or tiled over the painted area (spec 25 section 4.7, FR-RAS-138, T25.03.08).</summary>
/// <remarks>
/// <para>
/// The grid of tiles is the one of <c>TileMapping</c> (S03.04). A tile has the natural size of the cropped image, 72 points for as many pixels as its
/// resolution states, times the scale of the paint. The alignment places tile (0, 0) against the bounds of the painted area in tiling space.
/// </para>
/// <para>
/// A pixel centre is mapped to tiles in double precision and from there to texels of the materialized image, whatever its size is. Texels beyond the
/// edge of a tile wrap or are mirrored, so filtering continues over the seams; a single image is clamped and leaves the rest unpainted.
/// </para>
/// </remarks>
internal sealed class ImagePaintShader : ISpanShader
{
    private const double PointsPerInch = 72;
    private const double DefaultDpi = 96;

    private readonly ReadOnlyMemory<byte> _pixels;
    private readonly int _stride;
    private readonly Size2I _size;
    private readonly TexelAddressing _columns;
    private readonly TexelAddressing _rows;
    private readonly ImageInterpolation _interpolation;
    private readonly bool _repeats;
    private readonly bool _wide;

    // The inverse of the matrix from tiling space to the device, without the divisions.
    private readonly Matrix3x2 _toDevice;
    private readonly double _determinant;
    private readonly (double X, double Y) _origin;
    private readonly (double Width, double Height) _tile;

    private ImagePaintShader(
        (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) texels,
        ImageTileMode mode,
        ImageInterpolation interpolation,
        Matrix3x2 toDevice,
        (double X, double Y) origin,
        (double Width, double Height) tile,
        SimdKernelSet kernels)
    {
        (_pixels, _stride, int width, int height) = texels;
        _size = new Size2I(width, height);
        _columns = new TexelAddressing(0, width - 1, GetAddressing(mode, mode is ImageTileMode.FlipX or ImageTileMode.FlipXY));
        _rows = new TexelAddressing(0, height - 1, GetAddressing(mode, mode is ImageTileMode.FlipY or ImageTileMode.FlipXY));
        _interpolation = interpolation;
        _repeats = mode != ImageTileMode.None;
        _wide = kernels >= SimdKernelSet.Vector256 && interpolation == ImageInterpolation.Bilinear;
        _toDevice = toDevice;
        _determinant = ((double)toDevice.M11 * toDevice.M22) - ((double)toDevice.M12 * toDevice.M21);
        _origin = origin;
        _tile = tile;
    }

    /// <inheritdoc/>
    public bool IsOpaque => false;

    /// <summary>Creates the source of an image paint.</summary>
    /// <param name="context">The context of the render, whose page holds the image.</param>
    /// <param name="paint">The paint.</param>
    /// <param name="transform">The matrix from the space of the command to the device.</param>
    /// <param name="box">The bounds of the painted area in the space of the command.</param>
    /// <param name="source">Receives the source.</param>
    /// <returns><see langword="false"/> when nothing is drawn: the image is missing or cannot be decoded (reported), or its tiles have no size.</returns>
    internal static bool TryCreate(RenderContext context, ImagePaint paint, Matrix3x2 transform, RectangleF box, out SpanSource source)
    {
        source = default;
        if (context.Page is not { } page
            || !page.Resources.Images.TryGet(paint.Image, out object? resource)
            || resource is not ImageResource image
            || !PaintSpaceMapper.TryCreate(paint, transform, out PaintSpaceMapper mapper)
            || !Affine.TryInvert(paint.Transform, out Matrix3x2 toTiling))
        {
            return false;
        }

        (double Width, double Height) tile = GetTileSize(image, paint);
        RectangleF area = Affine.TransformBounds(box, toTiling);
        Matrix3x2 toDevice = mapper.PaintToDevice;
        var tileToDevice = new Matrix3x2(
            (float)(toDevice.M11 * tile.Width),
            (float)(toDevice.M12 * tile.Width),
            (float)(toDevice.M21 * tile.Height),
            (float)(toDevice.M22 * tile.Height),
            0,
            0);
        if (!area.IsFinite || !Affine.TryInvert(tileToDevice, out _))
        {
            return false;
        }

        Size2I target = ImageDrawer.TargetSize(context, tileToDevice, new RectangleF(0, 0, 1, 1), image);
        if ((context.Images ??= new ImageSource()).Get(context, image, paint.Image, target) is not { } materialized)
        {
            return false;
        }

        // A paint has no interpolation of its own; bilinear is the default (RR-RAS-007).
        ImageInterpolation interpolation = Samplers.Resolve(ImageInterpolation.Bilinear, context.InterpolationOverride);
        int alignment = (int)paint.Alignment;
        (double X, double Y) origin = (
            area.X + ((area.Width - tile.Width) * (alignment % 3) / 2),
            area.Y + ((area.Height - tile.Height) * (alignment / 3) / 2));
        source = SpanSource.FromShader(new ImagePaintShader(
            GetTexels(context, materialized, interpolation, tileToDevice),
            paint.TileMode,
            interpolation,
            toDevice,
            origin,
            tile,
            context.Simd.Kernels));
        return true;
    }

    /// <inheritdoc/>
    public void Shade(int x, int y, Span<byte> destination)
    {
        var grid = new TexelGrid(_pixels.Span, _stride, _columns, _rows);
        int i = _wide ? ShadeVector256(in grid, x, y, destination) : 0;
        for (; i < destination.Length / 4; i++)
        {
            Span<byte> pixel = destination.Slice(i * 4, 4);
            double dx = x + i + 0.5 - _toDevice.M31;
            double dy = y + 0.5 - _toDevice.M32;
            double column = ((((dx * _toDevice.M22) - (dy * _toDevice.M21)) / _determinant) - _origin.X) / _tile.Width;
            double row = ((((dy * _toDevice.M11) - (dx * _toDevice.M12)) / _determinant) - _origin.Y) / _tile.Height;
            if (!double.IsFinite(column) || !double.IsFinite(row) || (!_repeats && !(column >= 0 && column < 1 && row >= 0 && row < 1)))
            {
                pixel.Clear();
                continue;
            }

            if (_repeats)
            {
                // Two tiles are the period of every mode. Texel numbers stay small this way however far the tile is.
                column -= 2 * Math.Floor(column / 2);
                row -= 2 * Math.Floor(row / 2);
            }

            Samplers.Sample(_interpolation, in grid, column * _size.Width, row * _size.Height, pixel);
        }
    }

    // Shades the whole vectors of a segment and returns the number of pixels done, with the operations of the loop above in the same order.
    private int ShadeVector256(in TexelGrid grid, int x, int y, Span<byte> destination)
    {
        double dy = y + 0.5 - _toDevice.M32;
        var columnRow = Vector256.Create(dy * _toDevice.M21);
        var rowRow = Vector256.Create(dy * _toDevice.M11);
        var columnStep = Vector256.Create((double)_toDevice.M22);
        var rowStep = Vector256.Create((double)_toDevice.M12);
        var determinant = Vector256.Create(_determinant);
        var one = Vector256.Create(1.0);
        var two = Vector256.Create(2.0);
        Vector256<double> zero = Vector256<double>.Zero;
        var infinity = Vector256.Create(double.PositiveInfinity);
        int i = 0;
        for (; i <= (destination.Length / 4) - SamplerKernels.Lanes; i += SamplerKernels.Lanes)
        {
            Vector256<double> dx = (Vector256.Create((double)(x + i)) + Vector256.Create(0.0, 1.0, 2.0, 3.0)) + Vector256.Create(0.5) - Vector256.Create((double)_toDevice.M31);
            Vector256<double> column = ((((dx * columnStep) - columnRow) / determinant) - Vector256.Create(_origin.X)) / Vector256.Create(_tile.Width);
            Vector256<double> row = (((rowRow - (dx * rowStep)) / determinant) - Vector256.Create(_origin.Y)) / Vector256.Create(_tile.Height);
            Vector256<double> visible = Vector256.LessThan(Vector256.Abs(column), infinity) & Vector256.LessThan(Vector256.Abs(row), infinity);
            if (_repeats)
            {
                column -= two * Vector256.Floor(column / two);
                row -= two * Vector256.Floor(row / two);
            }
            else
            {
                visible &= Vector256.GreaterThanOrEqual(column, zero) & Vector256.LessThan(column, one) & Vector256.GreaterThanOrEqual(row, zero) & Vector256.LessThan(row, one);
            }

            SamplerKernels.BilinearVector256(
                in grid, column * Vector256.Create((double)_size.Width), row * Vector256.Create((double)_size.Height), visible.AsUInt64(), destination[(i * 4)..]);
        }

        return i;
    }

    /// <summary>Gets the size of a tile in tiling space: the natural size of the cropped image times the scale.</summary>
    private static (double Width, double Height) GetTileSize(ImageResource image, ImagePaint paint)
    {
        double width = image.VectorSize?.Width ?? image.PixelSize.Width;
        double height = image.VectorSize?.Height ?? image.PixelSize.Height;
        width *= image.Crop.Width;
        height *= image.Crop.Height;
        if (image.VectorSize is null)
        {
            width = width * PointsPerInch / (image.DpiX > 0 ? image.DpiX : DefaultDpi);
            height = height * PointsPerInch / (image.DpiY > 0 ? image.DpiY : DefaultDpi);
        }

        // The size is rounded to single precision before the scale, as in the reference evaluator.
        return ((double)(float)width * paint.ScaleX, (double)(float)height * paint.ScaleY);
    }

    /// <summary>Gets the pixels, for a high quality tile that is shrunk to less than half the mip level that fits (FR-RAS-173).</summary>
    private static (ReadOnlyMemory<byte> Pixels, int Stride, int Width, int Height) GetTexels(
        RenderContext context,
        PageImage image,
        ImageInterpolation interpolation,
        Matrix3x2 tileToDevice)
    {
        MaterializedImage pixels = image.Pixels;
        if (interpolation == ImageInterpolation.HighQuality)
        {
            double across = Math.Sqrt(((double)tileToDevice.M11 * tileToDevice.M11) + ((double)tileToDevice.M12 * tileToDevice.M12));
            double down = Math.Sqrt(((double)tileToDevice.M21 * tileToDevice.M21) + ((double)tileToDevice.M22 * tileToDevice.M22));
            int level = MipPyramid.LevelFor(Math.Min(across / pixels.Size.Width, down / pixels.Size.Height));
            if (level > 0)
            {
                return image.Pyramid(context, 0, 0, pixels.Size.Width, pixels.Size.Height).Level(ref level);
            }
        }

        return (pixels.Memory, pixels.Stride, pixels.Size.Width, pixels.Size.Height);
    }

    private static TexelAddressMode GetAddressing(ImageTileMode mode, bool isMirrored)
    {
        return mode == ImageTileMode.None ? TexelAddressMode.Clamp : isMirrored ? TexelAddressMode.Mirror : TexelAddressMode.Wrap;
    }
}
