// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Imaging;

public static partial class ImageProcessor
{
    private const int HashColumns = 9;
    private const int HashRows = 8;

    /// <summary>
    /// Computes the difference hash of an image (spec 14 section 6.11.4): the image is reduced to 9 × 8 gray pixels, and bit <c>y × 8 + x</c> says whether a pixel is darker than the
    /// one to its right. Copies in another size, format or quality have hashes that differ in few bits (<see cref="System.Numerics.BitOperations.PopCount(ulong)"/> of their
    /// exclusive or). Transparent pixels count as white.
    /// </summary>
    /// <param name="image">The image, without a palette.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The hash. An image without differences from left to right, such as one of a single colour, has the hash 0.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    public static ulong ComputeDifferenceHash(RasterImage image, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        using RasterImage small = ToGray(image, HashColumns, HashRows, ResampleFilter.Box, cancellationToken);
        ulong hash = 0;
        for (int y = 0; y < HashRows; y++)
        {
            ReadOnlySpan<byte> row = small.GetRowSpan(y);
            for (int x = 0; x < HashRows; x++)
            {
                if (row[x + 1] > row[x])
                {
                    hash |= 1UL << ((y * HashRows) + x);
                }
            }
        }

        return hash;
    }

    // The image at another size as gray on white.
    private static RasterImage ToGray(RasterImage image, int width, int height, ResampleFilter filter, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage resized = Resampler.Resample(image, width, height, filter);
        cancellationToken.ThrowIfCancellationRequested();
        return AlphaFlatten.Flatten(resized, PixelFormat.Gray8, new Rgba32(255, 255, 255, 255));
    }
}
