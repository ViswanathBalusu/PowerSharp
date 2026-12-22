// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Imaging.Codecs;

/// <summary>What the BMP, GIF, TIFF and icon codecs share.</summary>
internal static class CodecSupport
{
    internal const double InchesPerMetre = 0.0254;

    private const int InitialBufferBytes = 64 * 1024;

    /// <summary>
    /// Reads a whole stream into a buffer of the shared pool, bounded by <c>MaxInputBytes</c>. The caller returns the buffer to
    /// <see cref="ArrayPool{T}.Shared"/>.
    /// </summary>
    internal static byte[] ReadAll(Stream data, DecodeRequest request, ImageFormat format, out int length)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(request);
        var location = new DiagnosticLocation(PartName: format.ToString());
        long limit = Math.Min(request.Limits.ToResourceLimits().MaxInputBytes, Array.MaxLength);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(InitialBufferBytes);
        length = 0;
        try
        {
            using var limited = new LimitedReadStream(data, limit, LimitIds.MaxInputBytes, request.Reporter, location, leaveOpen: true);
            while (true)
            {
                request.CancellationToken.ThrowIfCancellationRequested();
                if (length == buffer.Length)
                {
                    if (length >= Array.MaxLength)
                    {
                        break;
                    }

                    byte[] larger = ArrayPool<byte>.Shared.Rent((int)Math.Min((long)length * 2, Array.MaxLength));
                    buffer.AsSpan(0, length).CopyTo(larger);
                    ArrayPool<byte>.Shared.Return(buffer);
                    buffer = larger;
                }

                int read = limited.Read(buffer, length, buffer.Length - length);
                if (read == 0)
                {
                    break;
                }

                length += read;
            }

            return buffer;
        }
        catch
        {
            ArrayPool<byte>.Shared.Return(buffer);
            throw;
        }
    }

    /// <summary>Converts a decoded image to the preferred format when it can be done, and reports PS1404 when it cannot. Takes ownership of the image.</summary>
    internal static RasterImage ApplyPreferredFormat(RasterImage image, DecodeRequest request, ImageFormat format)
    {
        if (request.Options.PreferredFormat is not { } preferred || preferred == image.PixelFormat)
        {
            return image;
        }

        if (!PixelConverter.CanConvert(image.PixelFormat, preferred))
        {
            request.Reporter.Report(
                DiagnosticDescriptors.ImageFeatureUnsupported,
                new DiagnosticLocation(PartName: format.ToString()),
                deduplicationKey: "preferred");
            return image;
        }

        try
        {
            var size = new DecodeSize(image.Width, image.Height, 0, 0);
            RasterImage converted = request.CreateImage(size, preferred);
            for (int y = 0; y < image.Height; y++)
            {
                request.CancellationToken.ThrowIfCancellationRequested();
                PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, converted.GetRowSpan(y), preferred, image.Width);
            }

            converted.SetDpi(image.DpiX, image.DpiY);
            converted.SetProfile(image.Profile);
            converted.SetMetadata(image.Metadata);
            return converted;
        }
        finally
        {
            image.Dispose();
        }
    }

    /// <summary>Reports PS1415 when a frame beyond the last one is asked for; returns the frame to decode.</summary>
    internal static int SelectFrame(DecodeRequest request, ImageFormat format, int frameCount)
    {
        int requested = Math.Max(request.Options.FrameIndex, 0);
        if (requested < frameCount)
        {
            return requested;
        }

        request.Reporter.Report(DiagnosticDescriptors.PictureValueClamped, new DiagnosticLocation(PartName: format.ToString()), deduplicationKey: "frame");
        return frameCount - 1;
    }

    /// <summary>Refuses a pixel format that carries no colours of its own (an image holds no palette) with PS1404.</summary>
    internal static void RequireEncodable(RasterImage image, string format)
    {
        ArgumentNullException.ThrowIfNull(image);
        if (image.PixelFormat is PixelFormat.Indexed1 or PixelFormat.Indexed2 or PixelFormat.Indexed4 or PixelFormat.Indexed8)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
            new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                descriptor,
                new UnsupportedFormatException(descriptor.Code, "The " + format + " encoder cannot write the pixel format " + image.PixelFormat + "."));
        }
    }

    /// <summary>Checks a resolution option of an encoder.</summary>
    internal static double? CheckDpi(double? value, string paramName)
    {
        if (value is { } dpi && !(double.IsFinite(dpi) && dpi >= 1.0 && dpi <= 100_000.0))
        {
            throw new ArgumentOutOfRangeException(paramName, value, "The resolution must be from 1 to 100,000 dots per inch.");
        }

        return value;
    }

    /// <summary>
    /// The resolution an encoder writes: the one of the options, else the one of the image unless both of its values are the default
    /// of 96 (then <see langword="false"/>, as the PNG encoder does).
    /// </summary>
    internal static bool TryGetDpi(RasterImage image, double? option, out double x, out double y)
    {
        x = option ?? image.DpiX;
        y = option ?? image.DpiY;
        return option is not null || x != 96.0 || y != 96.0;
    }

    /// <summary>Tells whether some pixel of an image is not opaque.</summary>
    internal static bool HasTransparency(RasterImage image, CancellationToken cancellationToken)
    {
        if (image.PixelFormat is not (PixelFormat.GrayAlpha16 or PixelFormat.Rgba32 or PixelFormat.Rgba64
            or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied))
        {
            return false;
        }

        byte[] row = ArrayPool<byte>.Shared.Rent(checked(image.Width * 4));
        try
        {
            for (int y = 0; y < image.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PixelConverter.ConvertRow(image.GetRowSpan(y), image.PixelFormat, row, PixelFormat.Rgba32, image.Width);
                for (int i = 3; i < image.Width * 4; i += 4)
                {
                    if (row[i] != 255)
                    {
                        return true;
                    }
                }
            }

            return false;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }

    /// <summary>
    /// Reduces an image to a palette: the colours of the image themselves in the order they appear when there are at most
    /// <paramref name="maxColors"/>, which is lossless, and otherwise the quantizer (FR-IMG-590..593).
    /// </summary>
    /// <param name="source">The image.</param>
    /// <param name="maxColors">From 2 to 256.</param>
    /// <param name="alphaThreshold">Pixels below it become the one transparent entry and the others are opaque; <see langword="null"/> drops alpha.</param>
    /// <param name="quantizer">The quantizer of an image with more colours.</param>
    /// <param name="dither">The dither of an image with more colours.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    internal static IndexedImage Palettize(
        RasterImage source,
        int maxColors,
        byte? alphaThreshold,
        QuantizerKind quantizer,
        DitherKind dither,
        CancellationToken cancellationToken)
    {
        if (alphaThreshold is null && source.PixelFormat is PixelFormat.GrayAlpha16 or PixelFormat.Rgba32 or PixelFormat.Rgba64
            or PixelFormat.Rgba32Premultiplied or PixelFormat.Bgra32Premultiplied)
        {
            using RasterImage opaque = PixelConverter.Convert(source, PixelFormat.Rgb24);
            return Palettize(opaque, maxColors, null, quantizer, dither, cancellationToken);
        }

        IndexedImage? exact = TryExactPalette(source, maxColors, alphaThreshold, cancellationToken);
        if (exact is not null)
        {
            return exact;
        }

        var options = new QuantizeOptions
        {
            Quantizer = quantizer,
            MaxColors = maxColors,
            Dither = dither,
            AlphaThreshold = alphaThreshold,
        };
        return ImageProcessor.Quantize(source, options, cancellationToken);
    }

    private static IndexedImage? TryExactPalette(RasterImage source, int maxColors, byte? alphaThreshold, CancellationToken cancellationToken)
    {
        var colours = new Dictionary<uint, int>();
        var palette = new List<byte>();
        byte[] row = ArrayPool<byte>.Shared.Rent(checked(source.Width * 4));
        var indices = RasterImage.Create(source.Width, source.Height, PixelFormat.Indexed8);
        bool complete = false;
        try
        {
            for (int y = 0; y < source.Height; y++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                PixelConverter.ConvertRow(source.GetRowSpan(y), source.PixelFormat, row, PixelFormat.Rgba32, source.Width);
                Span<byte> output = indices.GetRowSpan(y);
                for (int x = 0; x < source.Width; x++)
                {
                    uint colour = BinaryPrimitives.ReadUInt32BigEndian(row.AsSpan(x * 4));
                    if (alphaThreshold is { } threshold)
                    {
                        colour = (byte)colour < threshold ? 0u : colour | 255u;
                    }
                    else
                    {
                        colour |= 255u;
                    }

                    if (!colours.TryGetValue(colour, out int index))
                    {
                        if (colours.Count == maxColors)
                        {
                            return null;
                        }

                        index = colours.Count;
                        colours.Add(colour, index);
                        palette.Add((byte)(colour >> 24));
                        palette.Add((byte)(colour >> 16));
                        palette.Add((byte)(colour >> 8));
                        palette.Add((byte)colour);
                    }

                    output[x] = (byte)index;
                }
            }

            indices.SetDpi(source.DpiX, source.DpiY);
            complete = true;
            return new IndexedImage(indices, [.. palette]);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
            if (!complete)
            {
                indices.Dispose();
            }
        }
    }
}
