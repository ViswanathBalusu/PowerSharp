// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Images;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Graphics.Paints.Evaluation;

/// <summary>
/// The sampling rule of the reference evaluator for the pixels of a <see cref="MaterializedImage"/> (spec 03 section 6.4,
/// FR-DLS-033, FR-DLS-036): nearest and bilinear filtering of one tile, with the neighbours across a tile edge chosen by a
/// <see cref="TileAddressing"/> rule.
/// </summary>
/// <remarks>
/// <para>
/// A position is given in tiles, from the top-left corner of the tile: (0, 0) is that corner and (1, 1) the opposite one, so a
/// position <c>l</c> along an axis of an image with <c>n</c> pixels is at <c>l × n</c> in pixel units. The image is a grid of pixel
/// squares as everywhere in the display list: pixel <c>i</c> covers <c>[i, i + 1)</c> and its color belongs to its center, <c>i + 1/2</c>.
/// </para>
/// <para>
/// <see cref="ImageInterpolation.Nearest"/> returns the pixel that holds the position (the left and top edge belong to the pixel). With
/// <see cref="ImageInterpolation.Bilinear"/> the position is moved by half a pixel to the grid of pixel centers, <c>q = l × n - 1/2</c>;
/// the four pixels around it are <c>floor(q)</c> and <c>floor(q) + 1</c> on each axis with the fractions of <c>q</c> as weights, so the
/// color at a pixel center is the pixel itself and the value changes linearly between two centers. The four pixels are blended in
/// premultiplied form (the form the pixels are stored in), first along x and then along y, in double precision. The result is converted
/// to straight alpha and rounded to float once; a color component that rounding of the 8-bit pixels pushes above 1 is clamped.
/// </para>
/// <para>
/// A neighbour that lies beyond the edge of the tile is chosen by the addressing rule of that axis. <see cref="TileAddressing.Clamp"/>
/// takes the edge pixel, which keeps the image unblurred toward the transparent surroundings of a single image: where the image ends is
/// the business of coverage. <see cref="TileAddressing.Wrap"/> takes the pixel on the opposite edge of the same image, as the next tile
/// shows the image unchanged. <see cref="TileAddressing.Mirror"/> takes the pixel on the same edge, because the neighbouring tile shows the
/// image mirrored, so a filtered flip is continuous across the seam; which tiles are mirrored follows the parity of the tile index, which
/// is the floor of the position and is therefore part of the position (it is not wrapped into [0, 1)).
/// </para>
/// </remarks>
internal static class ImageSampler
{
    private const double MaximumLatticeMagnitude = 9007199254740992.0;

    /// <summary>Gets the color of an image at a position, in straight alpha.</summary>
    /// <param name="image">The pixels.</param>
    /// <param name="latticeX">The horizontal position in tiles from the left edge of tile 0; its floor is the column of the tile for <see cref="TileAddressing.Wrap"/> and <see cref="TileAddressing.Mirror"/>, and for <see cref="TileAddressing.Clamp"/> the position is used as given.</param>
    /// <param name="latticeY">The vertical position in tiles from the top edge of tile 0.</param>
    /// <param name="xAddressing">How the horizontal neighbours beyond a tile edge are chosen.</param>
    /// <param name="yAddressing">How the vertical neighbours beyond a tile edge are chosen.</param>
    /// <param name="interpolation"><see cref="ImageInterpolation.Nearest"/> or <see cref="ImageInterpolation.Bilinear"/>.</param>
    /// <returns>The straight-alpha color; transparent black where the pixels are fully transparent or the position is NaN or infinite.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interpolation"/> is not nearest or bilinear.</exception>
    /// <exception cref="ObjectDisposedException"><paramref name="image"/> was disposed.</exception>
    internal static ColorF Sample(
        MaterializedImage image,
        double latticeX,
        double latticeY,
        TileAddressing xAddressing,
        TileAddressing yAddressing,
        ImageInterpolation interpolation)
    {
        ArgumentNullException.ThrowIfNull(image);
        RequireSupported(interpolation, nameof(interpolation));
        if (!(Math.Abs(latticeX) < MaximumLatticeMagnitude && Math.Abs(latticeY) < MaximumLatticeMagnitude))
        {
            return default;
        }

        bool bilinear = interpolation == ImageInterpolation.Bilinear;
        Axis horizontal = Locate(latticeX, image.Size.Width, xAddressing, bilinear);
        Axis vertical = Locate(latticeY, image.Size.Height, yAddressing, bilinear);
        ReadOnlySpan<byte> pixels = image.Pixels;
        int stride = image.Stride;

        // Premultiplied components in [0, 1]; the blend is first along x on both rows, then along y.
        ReadPixel(pixels, stride, horizontal.First, vertical.First, out double r00, out double g00, out double b00, out double a00);
        if (!bilinear)
        {
            return Straighten(r00, g00, b00, a00);
        }

        ReadPixel(pixels, stride, horizontal.Second, vertical.First, out double r10, out double g10, out double b10, out double a10);
        ReadPixel(pixels, stride, horizontal.First, vertical.Second, out double r01, out double g01, out double b01, out double a01);
        ReadPixel(pixels, stride, horizontal.Second, vertical.Second, out double r11, out double g11, out double b11, out double a11);
        double wx = horizontal.Weight;
        double wy = vertical.Weight;
        double r = Lerp(Lerp(r00, r10, wx), Lerp(r01, r11, wx), wy);
        double g = Lerp(Lerp(g00, g10, wx), Lerp(g01, g11, wx), wy);
        double b = Lerp(Lerp(b00, b10, wx), Lerp(b01, b11, wx), wy);
        double a = Lerp(Lerp(a00, a10, wx), Lerp(a01, a11, wx), wy);
        return Straighten(r, g, b, a);
    }

    /// <summary>Tells whether the sampler supports a filter.</summary>
    /// <param name="interpolation">The filter.</param>
    /// <returns><see langword="true"/> for <see cref="ImageInterpolation.Nearest"/> and <see cref="ImageInterpolation.Bilinear"/>.</returns>
    internal static bool IsSupported(ImageInterpolation interpolation)
    {
        return interpolation is ImageInterpolation.Nearest or ImageInterpolation.Bilinear;
    }

    /// <summary>Throws when the sampler does not support a filter.</summary>
    /// <param name="interpolation">The filter.</param>
    /// <param name="paramName">The name of the argument for the exception.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="interpolation"/> is not nearest or bilinear.</exception>
    internal static void RequireSupported(ImageInterpolation interpolation, string paramName)
    {
        if (!IsSupported(interpolation))
        {
            throw new ArgumentOutOfRangeException(
                paramName,
                interpolation,
                "The reference evaluator samples with Nearest or Bilinear; bicubic filters are the business of the raster backend.");
        }
    }

    // The pixels that one axis reads, as indexes into the image row or column, and the weight of the second one.
    private static Axis Locate(double lattice, int size, TileAddressing addressing, bool bilinear)
    {
        // The tile and the position within it. With clamping there is one tile and the position keeps its value, beyond the
        // image included, because the clamp below applies to the pixel index.
        long tile = 0L;
        double position = lattice;
        if (addressing != TileAddressing.Clamp)
        {
            double column = Math.Floor(lattice);
            tile = (long)column;
            position = lattice - column;
        }

        double pixels = position * size;
        if (!bilinear)
        {
            // The product of a fraction just below 1 and the size can round up to the size; that pixel is the last one.
            int nearest = Resolve(Math.Min(Math.Floor(pixels), size - 1.0), 0, size, tile, addressing);
            return new Axis(nearest, nearest, 0.0);
        }

        double q = pixels - 0.5;
        double lower = Math.Floor(q);
        int first = Resolve(lower, 0, size, tile, addressing);
        int second = Resolve(lower, 1, size, tile, addressing);
        return new Axis(first, second, q - lower);
    }

    // Turns the pixel index floor(q) + step of tile `tile` into an index in [0, size). A pixel before the first or after the last
    // belongs to the neighbouring tile, which is mirrored when the parity of its index says so.
    private static int Resolve(double lower, int step, int size, long tile, TileAddressing addressing)
    {
        double index = lower + step;
        if (addressing == TileAddressing.Clamp)
        {
            if (index <= 0.0)
            {
                return 0;
            }

            return index >= size - 1 ? size - 1 : (int)index;
        }

        // The position within the tile is in [0, size), so the index is -1 .. size.
        long neighbourTile = tile;
        if (index < 0.0)
        {
            index += size;
            neighbourTile--;
        }
        else if (index >= size)
        {
            index -= size;
            neighbourTile++;
        }

        int inTile = (int)index;
        if (inTile >= size)
        {
            inTile = size - 1;
        }

        return addressing == TileAddressing.Mirror && (neighbourTile & 1L) != 0L ? size - 1 - inTile : inTile;
    }

    private static void ReadPixel(ReadOnlySpan<byte> pixels, int stride, int column, int row, out double r, out double g, out double b, out double a)
    {
        int offset = (row * stride) + (column * 4);
        r = pixels[offset] / 255.0;
        g = pixels[offset + 1] / 255.0;
        b = pixels[offset + 2] / 255.0;
        a = pixels[offset + 3] / 255.0;
    }

    private static double Lerp(double from, double to, double t)
    {
        return (from * (1.0 - t)) + (to * t);
    }

    // Premultiplied to straight alpha; the color of a pixel that is not visible is lost, as in Unpremultiply.
    private static ColorF Straighten(double r, double g, double b, double a)
    {
        if (!(a > 0.0))
        {
            return default;
        }

        return new ColorF(
            (float)Math.Clamp(r / a, 0.0, 1.0),
            (float)Math.Clamp(g / a, 0.0, 1.0),
            (float)Math.Clamp(b / a, 0.0, 1.0),
            (float)Math.Clamp(a, 0.0, 1.0));
    }

    private readonly record struct Axis(int First, int Second, double Weight);
}
