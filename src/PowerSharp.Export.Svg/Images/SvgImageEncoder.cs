// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Threading;
using PowerSharp.Graphics.Geometry;
using PowerSharp.Graphics.Images;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Export.Svg.Images;

/// <summary>An encoded picture.</summary>
/// <param name="Bytes">The file.</param>
/// <param name="IsJpeg">Whether it is a JPEG file; otherwise it is a PNG file.</param>
internal readonly record struct SvgEncodedImage(ReadOnlyMemory<byte> Bytes, bool IsJpeg)
{
    /// <summary>Gets the media type.</summary>
    public string MediaType => IsJpeg ? "image/jpeg" : "image/png";
}

/// <summary>
/// Encodes pictures (spec 29 FR-SVG-053, FR-SVG-057): JPEG and PNG sources that need no change are copied; everything else is decoded to sRGB, cropped, given its effects, scaled down to the
/// sufficient resolution and written as PNG, or as JPEG when the source is an opaque JPEG.
/// </summary>
internal sealed class SvgImageEncoder
{
    // FR-PDF-149: an image is scaled down when its resolution is more than this factor above the sufficient one.
    private const double Excess = 1.1;

    private static readonly PassThroughFormats s_copied = PassThroughFormats.Jpeg | PassThroughFormats.Png;

    private readonly IImageMaterializer _materializer;
    private readonly Func<BlobId, ReadOnlyMemory<byte>?> _source;
    private readonly float? _sufficientResolution;
    private readonly int _jpegQuality;

    /// <summary>Creates an encoder.</summary>
    /// <param name="materializer">Decodes, crops and applies effects.</param>
    /// <param name="source">Gives the encoded bytes of a picture, or <see langword="null"/>.</param>
    /// <param name="sufficientResolution">The resolution at the placed size, or <see langword="null"/> to keep the pixels.</param>
    /// <param name="jpegQuality">The quality of JPEG files that are written.</param>
    public SvgImageEncoder(IImageMaterializer materializer, Func<BlobId, ReadOnlyMemory<byte>?> source, float? sufficientResolution, int jpegQuality)
    {
        ArgumentNullException.ThrowIfNull(materializer);
        ArgumentNullException.ThrowIfNull(source);
        _materializer = materializer;
        _source = source;
        _sufficientResolution = sufficientResolution;
        _jpegQuality = jpegQuality;
    }

    /// <summary>Encodes a picture.</summary>
    /// <param name="image">The picture; no vector image.</param>
    /// <param name="use">Its largest placed size; no size keeps the pixels.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>The file, or <see langword="null"/> when the picture cannot be decoded.</returns>
    public SvgEncodedImage? Encode(ImageResource image, SvgImageUse use, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        Size2I cropped = CroppedSize(image);
        Size2I size = TargetSize(image, cropped, use, _sufficientResolution);
        if (size == cropped && image.IsPassThroughEligibleFor(s_copied) && _source(image.Source) is { } source)
        {
            bool jpeg = image.Format == Graphics.Images.ImageFormat.Jpeg;
            if (jpeg ? SvgSourceImages.IsPlainJpeg(source.Span) : SvgSourceImages.IsPlainPng(source.Span))
            {
                return new SvgEncodedImage(source, jpeg);
            }
        }

        try
        {
            using MaterializedImage pixels = _materializer.Materialize(image, size, ct);
            using RasterImage straight = ToStraight(pixels, size == cropped ? pixels.Size : Smaller(size, pixels.Size));
            bool jpeg = image.Format == Graphics.Images.ImageFormat.Jpeg && IsOpaque(straight);
            return new SvgEncodedImage(Encode(straight, jpeg ? new JpegEncoderOptions(_jpegQuality) : new PngEncoderOptions(), ct), jpeg);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or DiagnosticAbortedException or OutOfMemoryException))
        {
            // The caller draws the placeholder that every backend draws for it.
            return null;
        }
    }

    /// <summary>Gets the pixels that <see cref="Encode(ImageResource, SvgImageUse, CancellationToken)"/> encodes, for formats that hold pixels and not files (spec 29 FR-SVG-126).</summary>
    /// <param name="image">The picture; no vector image.</param>
    /// <param name="use">Its largest placed size; no size keeps the pixels.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <returns>Pixels that are not multiplied by their alpha, which the caller disposes, or <see langword="null"/> when the picture cannot be decoded.</returns>
    public RasterImage? Decode(ImageResource image, SvgImageUse use, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(image);
        Size2I cropped = CroppedSize(image);
        Size2I size = TargetSize(image, cropped, use, _sufficientResolution);
        try
        {
            using MaterializedImage pixels = _materializer.Materialize(image, size, ct);
            return ToStraight(pixels, size == cropped ? pixels.Size : Smaller(size, pixels.Size));
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or DiagnosticAbortedException or OutOfMemoryException))
        {
            return null;
        }
    }

    /// <summary>Encodes rendered pixels as PNG.</summary>
    /// <param name="pixels">Premultiplied pixels.</param>
    /// <param name="ct">Cancels the work.</param>
    /// <param name="budget">The budget that the pixels are charged to, or <see langword="null"/> for one of their own.</param>
    /// <returns>The file, or <see langword="null"/> when every pixel is transparent.</returns>
    /// <exception cref="ResourceLimitExceededException">The pixels do not fit into the memory of the budget.</exception>
    public static SvgEncodedImage? EncodePixels(MaterializedImage pixels, CancellationToken ct, ResourceBudget? budget = null)
    {
        ArgumentNullException.ThrowIfNull(pixels);
        using RasterImage straight = ToStraight(pixels, pixels.Size, budget);
        return IsEmpty(straight) ? null : new SvgEncodedImage(Encode(straight, new PngEncoderOptions(), ct), IsJpeg: false);
    }

    /// <summary>Gets the pixel size that an image needs at its largest placed size (FR-PDF-149); never more than it has.</summary>
    /// <param name="image">The image.</param>
    /// <param name="cropped">The size of its cropped part.</param>
    /// <param name="use">The placed size in points.</param>
    /// <param name="resolution">The sufficient resolution in dots per inch, or <see langword="null"/>.</param>
    /// <returns>The size, which keeps the ratio of the sides: the side with the lower resolution gets the sufficient one.</returns>
    public static Size2I TargetSize(ImageResource image, Size2I cropped, SvgImageUse use, float? resolution)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (resolution is not { } dpi || !(use.Width > 0d) || !(use.Height > 0d))
        {
            return cropped;
        }

        double width = (double)image.PixelSize.Width * image.Crop.Width;
        double height = (double)image.PixelSize.Height * image.Crop.Height;
        double across = width * 72d / use.Width / dpi;
        double down = height * 72d / use.Height / dpi;
        double factor = Math.Min(across, down);
        if (Math.Max(across, down) <= Excess || factor <= 1d)
        {
            return cropped;
        }

        return Smaller(new Size2I(Math.Max(1, (int)Math.Ceiling((width / factor) - 1e-3)), Math.Max(1, (int)Math.Ceiling((height / factor) - 1e-3))), cropped);
    }

    // The pixels that the materializer gives for a crop: rounded outward, as it does.
    private static Size2I CroppedSize(ImageResource image)
    {
        return new Size2I(Side(image.Crop.X, image.Crop.Width, image.PixelSize.Width), Side(image.Crop.Y, image.Crop.Height, image.PixelSize.Height));

        static int Side(double start, double length, int size)
        {
            double from = Math.Floor((start * size) + 1e-3);
            return (int)Math.Clamp(Math.Ceiling(((start + length) * size) - 1e-3) - from, 1d, int.MaxValue / 2);
        }
    }

    private static Size2I Smaller(Size2I a, Size2I b)
    {
        return new Size2I(Math.Min(a.Width, b.Width), Math.Min(a.Height, b.Height));
    }

    private static RasterImage ToStraight(MaterializedImage pixels, Size2I size, ResourceBudget? budget = null)
    {
        ReadOnlySpan<byte> source = pixels.Pixels;
        if (size == pixels.Size)
        {
            // Without a copy in between: a picture may be as large as the limits allow.
            var straight = RasterImage.Create(size.Width, size.Height, PixelFormat.Rgba32, dpiX: 0, dpiY: 0, budget);
            for (int y = 0; y < size.Height; y++)
            {
                PixelConverter.ConvertRow(source.Slice(y * pixels.Stride, 4 * size.Width), PixelFormat.Rgba32Premultiplied, straight.GetRowSpan(y), PixelFormat.Rgba32, size.Width);
            }

            return straight;
        }

        using var premultiplied = RasterImage.Create(pixels.Size.Width, pixels.Size.Height, PixelFormat.Rgba32Premultiplied);
        for (int y = 0; y < pixels.Size.Height; y++)
        {
            source.Slice(y * pixels.Stride, 4 * pixels.Size.Width).CopyTo(premultiplied.GetRowSpan(y));
        }

        using RasterImage resized = Resampler.Resample(premultiplied, size.Width, size.Height);
        return PixelConverter.Convert(resized, PixelFormat.Rgba32);
    }

    private static bool IsOpaque(RasterImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 3; x < 4 * image.Width; x += 4)
            {
                if (row[x] != byte.MaxValue)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool IsEmpty(RasterImage image)
    {
        for (int y = 0; y < image.Height; y++)
        {
            ReadOnlySpan<byte> row = image.GetRowSpan(y);
            for (int x = 3; x < 4 * image.Width; x += 4)
            {
                if (row[x] != 0)
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static ReadOnlyMemory<byte> Encode(RasterImage image, EncoderOptions options, CancellationToken ct)
    {
        using var output = new MemoryStream();
        image.Encode(output, options, ct);
        return output.ToArray();
    }
}
