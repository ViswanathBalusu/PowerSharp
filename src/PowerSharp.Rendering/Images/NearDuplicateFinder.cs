// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Pictures;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Rendering.Images;

/// <summary>Finds images that look alike although their bytes differ, such as copies in another size or quality (spec 14 FR-IMG-053).</summary>
public static class NearDuplicateFinder
{
    /// <summary>The number of bits in which the hashes of near duplicates differ at most, when the caller gives none.</summary>
    public const int DefaultMaxDistance = 6;

    private const int VectorSide = 256;
    private const int ColorSide = 8;

    /// <summary>
    /// Gets the 64-bit difference hash of an image (spec 14 section 6.11.4). Images that look alike have hashes that differ in few bits; an image of one colour has the hash 0.
    /// </summary>
    /// <param name="image">The image; a vector image is drawn.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The hash.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="image"/> is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharpException">The image cannot be decoded.</exception>
    public static ulong GetPerceptualHash(this PresentationImage image, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        using RasterImage pixels = ImagePixels.Read(image, static aspect => ImagePixels.WithLongSide(aspect, VectorSide), cancellationToken);
        return ImageProcessor.ComputeDifferenceHash(pixels, cancellationToken);
    }

    /// <summary>
    /// Groups the raster images whose hashes differ in at most <paramref name="maxDistance"/> bits from that of the first image of the group. The hash compares brightness only, so
    /// look at the images of a group before one takes the place of another. Vector images, whose raster fallback would always look like them, and images that cannot be decoded are left out.
    /// </summary>
    /// <param name="images">The images of a presentation.</param>
    /// <param name="maxDistance">The number of bits, 0 to 64; 6 by default.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The groups of two or more images, both in the order of the collection.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="images"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDistance"/> is outside 0 to 64.</exception>
    public static IReadOnlyList<IReadOnlyList<PresentationImage>> FindNearDuplicates(
        this ImageCollection images,
        int maxDistance = DefaultMaxDistance,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        ArgumentOutOfRangeException.ThrowIfNegative(maxDistance);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(maxDistance, 64);
        var groups = new List<(ulong Hash, List<PresentationImage> Images)>();
        foreach (PresentationImage image in images)
        {
            if (TryGetLook(image, cancellationToken) is not { } look)
            {
                continue;
            }

            int index = groups.FindIndex(group => BitOperations.PopCount(group.Hash ^ look.Hash) <= maxDistance);
            if (index < 0)
            {
                groups.Add((look.Hash, [image]));
            }
            else
            {
                groups[index].Images.Add(image);
            }
        }

        var result = new List<IReadOnlyList<PresentationImage>>();
        foreach ((_, List<PresentationImage> members) in groups)
        {
            if (members.Count > 1)
            {
                result.Add(members);
            }
        }

        return result;
    }

    /// <summary>Measures how a raster image looks.</summary>
    /// <param name="image">The image.</param>
    /// <param name="cancellationToken">Cancels the work.</param>
    /// <returns>The look, or <see langword="null"/> for a vector image and one that cannot be decoded.</returns>
    internal static ImageLook? TryGetLook(PresentationImage image, CancellationToken cancellationToken)
    {
        if (image.ByteLength == 0 || image.Format is ImageFormat.Svg or ImageFormat.Emf or ImageFormat.Wmf)
        {
            return null;
        }

        try
        {
            using RasterImage pixels = ImagePixels.Read(image, static _ => new PixelSize(1, 1), cancellationToken);
            using RasterImage small = Resampler.Resample(pixels, ColorSide, ColorSide, ResampleFilter.Box);
            using RasterImage colors = PixelConverter.Convert(small, PixelFormat.Rgba32);
            byte[] values = new byte[ColorSide * ColorSide * 4];
            for (int y = 0; y < ColorSide; y++)
            {
                colors.GetRowSpan(y)[..(ColorSide * 4)].CopyTo(values.AsSpan(y * ColorSide * 4));
            }

            return new ImageLook(ImageProcessor.ComputeDifferenceHash(pixels, cancellationToken), (double)pixels.Width / pixels.Height, values);
        }
        catch (PowerSharpException)
        {
            return null;
        }
    }
}

/// <summary>What <see cref="NearDuplicateFinder"/> and the lint rule compare.</summary>
/// <param name="Hash">The difference hash.</param>
/// <param name="Aspect">The width divided by the height.</param>
/// <param name="Colors">The mean colours and alphas of 8 by 8 fields, as RGBA bytes.</param>
internal sealed record ImageLook(ulong Hash, double Aspect, byte[] Colors)
{
    // A copy that was scaled or compressed again keeps its shape to a pixel or so, and its mean colours to a few steps.
    private const double AspectTolerance = 0.03;
    private const int MeanTolerance = 6;
    private const int FieldTolerance = 32;

    /// <summary>Tells whether one image can take the place of the other: the hashes are near, and so are the shape and the colours, of which the hash says nothing.</summary>
    /// <param name="other">The look of the other image.</param>
    /// <param name="maxDistance">The number of bits in which the hashes may differ.</param>
    /// <returns><see langword="true"/> when both look the same.</returns>
    internal bool IsCopyOf(ImageLook other, int maxDistance)
    {
        if (BitOperations.PopCount(Hash ^ other.Hash) > maxDistance || Math.Abs((Aspect / other.Aspect) - 1) > AspectTolerance)
        {
            return false;
        }

        int sum = 0;
        for (int i = 0; i < Colors.Length; i++)
        {
            int difference = Math.Abs(Colors[i] - other.Colors[i]);
            if (difference > FieldTolerance)
            {
                return false;
            }

            sum += difference;
        }

        return sum <= MeanTolerance * Colors.Length;
    }
}
