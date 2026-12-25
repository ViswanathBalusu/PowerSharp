// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging.Diagnostics;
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
/// Nothing is cached; wrap the materializer in a <see cref="MaterializationCache"/>. It is safe for concurrent use. Blur is applied only when
/// <see cref="ImageMaterializerOptions.BlurPixelsPerPoint"/> is given, and fill overlay only when <see cref="ImageMaterializerOptions.OverlayPaint"/>
/// is: both depend on the page, whose raster backend applies its own fill overlays. Animated images give their first frame, or the one of
/// <see cref="ImageMaterializerOptions.AnimationTime"/>.
/// </para>
/// </remarks>
public sealed partial class ImageMaterializer : IImageMaterializer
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
    /// <exception cref="ImageDecodeException">The image cannot be decoded and <see cref="ImageMaterializerOptions.PlaceholderForUndecodable"/> is off.</exception>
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
        RasterImage decoded;
        try
        {
            decoded = DecodeFrame(image, targetPixelSize, cancellationToken);
        }
        // An image whose bytes are not there cannot be decoded either.
        catch (Exception exception) when (exception is ImageDecodeException or KeyNotFoundException && _options.PlaceholderForUndecodable)
        {
            ReportUndecodable(image);
            return MissingImagePlaceholder.Create(targetPixelSize, _budget);
        }

        RasterImage kept = Crop(decoded, image.Crop);
        cancellationToken.ThrowIfCancellationRequested();
        var context = new EffectContext(_options.ColorChangeTolerance, _options.BlurPixelsPerPoint, _options.OverlayPaint, _options.Limits);
        using RasterImage cropped = ImageEffectKernels.Apply(image.Effects, kept, context, cancellationToken);
        Size2I size = SizeBucket.Get(new Size2I(cropped.Width, cropped.Height), targetPixelSize);
        using RasterImage premultiplied = PixelConverter.Convert(cropped, PixelFormat.Rgba32Premultiplied);
        if (size.Width == cropped.Width && size.Height == cropped.Height)
        {
            return Copy(premultiplied);
        }

        cancellationToken.ThrowIfCancellationRequested();
        using RasterImage resampled = Resampler.Resample(premultiplied, size.Width, size.Height);
        return Copy(resampled);
    }

    private void ReportUndecodable(ImageResource image)
    {
        var reporter = new DiagnosticsReporter(_options.Diagnostics ?? DiagnosticsSinks.Null);
        reporter.Report(
            DiagnosticDescriptors.ImageUndecodable,
            new DiagnosticLocation(PartName: image.Format.ToString()),
            deduplicationKey: image.Source.ToShortString());
    }

    // The first frame, or the one that shows at the animation time.
    private RasterImage DecodeFrame(ImageResource image, Size2I target, CancellationToken cancellationToken)
    {
        RasterImage first = Decode(image, target, 0, cancellationToken);
        if (_options.AnimationTime is not { } time)
        {
            return first;
        }

        int index = FrameAt(first.Metadata, time);
        if (index == 0)
        {
            return first;
        }

        first.Dispose();
        return Decode(image, target, index, cancellationToken);
    }

    // A frame without a delay shows for 100 ms, as browsers show it; after the last repetition the last frame stays.
    internal static int FrameAt(ImageMetadata metadata, TimeSpan time)
    {
        IReadOnlyList<TimeSpan> delays = metadata.FrameDelays;
        if (delays.Count < 2 || time <= TimeSpan.Zero)
        {
            return 0;
        }

        long period = 0;
        foreach (TimeSpan delay in delays)
        {
            period += Math.Max(delay.Ticks, 0) == 0 ? TimeSpan.TicksPerMillisecond * 100 : delay.Ticks;
        }

        if (metadata.LoopCount > 0 && time.Ticks / period >= metadata.LoopCount)
        {
            return delays.Count - 1;
        }

        long left = time.Ticks % period;
        for (int i = 0; i < delays.Count; i++)
        {
            left -= delays[i].Ticks > 0 ? delays[i].Ticks : TimeSpan.TicksPerMillisecond * 100;
            if (left < 0)
            {
                return i;
            }
        }

        return delays.Count - 1;
    }
    private RasterImage Decode(ImageResource image, Size2I target, int frame, CancellationToken cancellationToken)
    {
        // The hint is the size of the whole image when its cropped part has the target size. Effects work on all pixels of the file (FR-FMT-168).
        Size2I? hint = image.Effects.IsEmpty ? new Size2I(Scale(target.Width, image.Crop.Width), Scale(target.Height, image.Crop.Height)) : null;
        DecodeOptions options = _decoding with { TargetSize = hint, FrameIndex = frame };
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
