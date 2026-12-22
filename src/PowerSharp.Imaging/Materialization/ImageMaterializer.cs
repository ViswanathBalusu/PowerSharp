// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging;

/// <summary>
/// Turns the images of a display list into pixels: decodes them, crops them, applies their effects and scales them down to about the size that is
/// drawn (spec 14 section 6.13, FR-IMG-630).
/// </summary>
/// <remarks>
/// <para>
/// The result is the cropped image divided by the largest power of two that leaves it at least as large as the target in both directions
/// (FR-IMG-632). A crop is rounded outward to whole pixels; what it takes beyond the image is transparent.
/// </para>
/// <para>
/// Nothing is cached; wrap the materializer in a <see cref="MaterializationCache"/>. It is safe for concurrent use. Blur and fill overlay are not
/// applied: a fill overlay needs the paints of the page, which the raster backend has.
/// </para>
/// </remarks>
public sealed class ImageMaterializer : IImageMaterializer
{
    // A crop fraction that lands on a pixel edge up to its rounding to single precision does not take in the next pixel.
    private const double EdgeTolerance = 1e-3;

    private readonly ImageMaterializerOptions _options;
    private readonly DecodeOptions _decoding;
    private readonly ResourceBudget _budget;

    /// <summary>Initializes a materializer.</summary>
    /// <param name="options">The settings.</param>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> or its <see cref="ImageMaterializerOptions.Blobs"/> or <see cref="ImageMaterializerOptions.Limits"/> is <see langword="null"/>.</exception>
    public ImageMaterializer(ImageMaterializerOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(options.Blobs);
        ArgumentNullException.ThrowIfNull(options.Limits);
        _options = options;
        _decoding = new DecodeOptions
        {
            ApplyOrientation = options.ApplyOrientation,
            PreferredFormat = PixelFormat.Rgba32,
            Limits = options.Limits,
            Diagnostics = options.Diagnostics,
        };
        _budget = options.Budget
            ?? new ResourceBudget(ResourceLimits.Server with { MaxDuration = null }, new DiagnosticsReporter(DiagnosticsSinks.Null), CancellationToken.None);
    }

    /// <inheritdoc/>
    /// <exception cref="ImageDecodeException">The image cannot be decoded.</exception>
    /// <exception cref="NotSupportedException"><paramref name="image"/> is a vector image; backends draw its sub-list.</exception>
    /// <exception cref="ResourceLimitExceededException">The image exceeds a limit.</exception>
    public MaterializedImage Materialize(ImageResource image, Size2I targetPixelSize, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (targetPixelSize.IsEmpty)
        {
            throw new ArgumentOutOfRangeException(nameof(targetPixelSize), targetPixelSize, "The target size must be greater than zero in both directions.");
        }

        if (image.IsVector)
        {
            throw new NotSupportedException("A vector image is drawn from its sub-list and has no pixels.");
        }

        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage cropped = Crop(Decode(image, targetPixelSize, cancellationToken), image.Crop);
        cancellationToken.ThrowIfCancellationRequested();
        ImageEffectKernels.Apply(image.Effects, cropped, cancellationToken);
        Size2I size = GetSize(new Size2I(cropped.Width, cropped.Height), targetPixelSize);
        using RasterImage premultiplied = PixelConverter.Convert(cropped, PixelFormat.Rgba32Premultiplied);
        if (size.Width == cropped.Width && size.Height == cropped.Height)
        {
            return Copy(premultiplied);
        }

        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage resampled = Resampler.Resample(premultiplied, size.Width, size.Height);
        return Copy(resampled);
    }

    /// <summary>Gets the size of the result: that of the cropped image divided by the largest power of two that keeps both directions at the target.</summary>
    internal static Size2I GetSize(Size2I cropped, Size2I target)
    {
        int shift = 0;
        while (shift < 30 && cropped.Width >= (long)target.Width << (shift + 1) && cropped.Height >= (long)target.Height << (shift + 1))
        {
            shift++;
        }

        long half = (1L << shift) - 1;
        return new Size2I((int)((cropped.Width + half) >> shift), (int)((cropped.Height + half) >> shift));
    }

    private RasterImage Decode(ImageResource image, Size2I target, CancellationToken cancellationToken)
    {
        // The hint is the size of the whole image when its cropped part has the target size.
        var hint = new Size2I(Scale(target.Width, image.Crop.Width), Scale(target.Height, image.Crop.Height));
        DecodeOptions options = _decoding with { TargetSize = hint };
        IBlobSource source = _options.Blobs.Get(image.Source);
        RasterImage decoded;
        if (source.TryGetMemory(out ReadOnlyMemory<byte> memory))
        {
            decoded = RasterImage.Decode(memory.Span, options, cancellationToken);
        }
        else
        {
            using Stream stream = source.OpenRead();
            decoded = RasterImage.Decode(stream, options, cancellationToken);
        }

        if (decoded.PixelFormat == PixelFormat.Rgba32)
        {
            return decoded;
        }

        using (decoded)
        {
            return PixelConverter.Convert(decoded, PixelFormat.Rgba32);
        }
    }

    private static int Scale(int target, float fraction)
    {
        double size = Math.Ceiling(target / (double)fraction);
        return size >= 1 ? (int)Math.Min(size, int.MaxValue) : 1;
    }

    /// <summary>Cuts an image; it is disposed unless it is the result.</summary>
    private static RasterImage Crop(RasterImage image, RectangleF crop)
    {
        (int left, int right) = GetRange(crop.X, crop.Width, image.Width);
        (int top, int bottom) = GetRange(crop.Y, crop.Height, image.Height);
        if (left == 0 && top == 0 && right == image.Width && bottom == image.Height)
        {
            return image;
        }

        using (image)
        {
            var result = RasterImage.Create(right - left, bottom - top, PixelFormat.Rgba32);
            int first = Math.Max(left, 0);
            int length = Math.Min(right, image.Width) - first;
            for (int y = Math.Max(top, 0); length > 0 && y < Math.Min(bottom, image.Height); y++)
            {
                image.GetRowSpan(y).Slice(first * 4, length * 4).CopyTo(result.GetRowSpan(y - top)[((first - left) * 4)..]);
            }

            return result;
        }
    }

    private static (int First, int End) GetRange(float start, float length, int size)
    {
        double first = Math.Floor(((double)start * size) + EdgeTolerance);
        double end = Math.Ceiling((((double)start + length) * size) - EdgeTolerance);

        // The limit of a direction of a raster image is checked when the result is created; this only keeps the numbers whole.
        int from = (int)Math.Clamp(first, int.MinValue / 4, int.MaxValue / 4);
        return (from, (int)Math.Clamp(end, from + 1.0, int.MaxValue / 2));
    }

    private MaterializedImage Copy(RasterImage image)
    {
        int stride = image.Width * 4;
        RentedBuffer<byte> buffer = _budget.Buffers.Rent<byte>(checked(stride * image.Height));
        for (int y = 0; y < image.Height; y++)
        {
            image.GetRowSpan(y).CopyTo(buffer.Span[(y * stride)..]);
        }

        return new MaterializedImage(buffer, new Size2I(image.Width, image.Height), stride);
    }
}