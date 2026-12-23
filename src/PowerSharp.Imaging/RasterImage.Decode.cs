// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.IO;
using System.Threading;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Imaging.Processing;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging;

// Decoding and encoding through the static codec table (spec 14 section 4.10, FR-IMG-190, FR-IMG-197).
public sealed partial class RasterImage
{
    // The bytes that decide the format: binary signatures need 64, SVG and the PICT variants up to 64 KiB (FR-IMG-170).
    private const int SniffBytes = 64 * 1024;

#pragma warning disable RS0026 // Both overloads are new and differ in the type of the first argument; the options are optional by spec 14 section 3.5.
    /// <summary>
    /// Decodes an image held in memory. The decoder is chosen by the format that <see cref="ImageSniffer.DetectFormat"/> reads from the
    /// bytes, never by a file name or content type (FR-IMG-197).
    /// </summary>
    /// <param name="data">The whole encoded image.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the decode.</param>
    /// <returns>The image; dispose it to return its buffer.</returns>
    /// <exception cref="ImageDecodeException">
    /// The bytes match no signature, the format has no decoder in <see cref="ImageCodecs"/>, or no row can be decoded; PS1404 or PS1402
    /// was reported first (FR-IMG-193).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The image exceeds a limit of <see cref="DecodeOptions.Limits"/> whose action is <see cref="Primitives.Limits.LimitAction.Fail"/>,
    /// or its pixels exceed the memory budget (FR-IMG-700).
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static RasterImage Decode(ReadOnlySpan<byte> data, DecodeOptions? options = null, CancellationToken ct = default)
    {
        return Decode(data, options, ImageCodecTable.Default, ct);
    }

    /// <summary>
    /// Decodes an image from a stream. The decoder is chosen by the format that <see cref="ImageSniffer.DetectFormat"/> reads from the
    /// first bytes, never by a file name or content type (FR-IMG-197). A stream that can seek is read from its current position and
    /// rewound to it for the decoder; one that cannot seek is read once, with its first bytes replayed to the decoder. The stream stays
    /// open.
    /// </summary>
    /// <param name="data">The stream, positioned at the first byte of the image.</param>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="ct">The token that cancels the decode.</param>
    /// <returns>The image; dispose it to return its buffer.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="data"/> cannot be read.</exception>
    /// <exception cref="ImageDecodeException">
    /// The bytes match no signature, the format has no decoder in <see cref="ImageCodecs"/>, or no row can be decoded; PS1404 or PS1402
    /// was reported first (FR-IMG-193).
    /// </exception>
    /// <exception cref="ResourceLimitExceededException">
    /// The image exceeds a limit of <see cref="DecodeOptions.Limits"/> whose action is <see cref="Primitives.Limits.LimitAction.Fail"/>,
    /// or its pixels exceed the memory budget (FR-IMG-700).
    /// </exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public static RasterImage Decode(Stream data, DecodeOptions? options = null, CancellationToken ct = default)
    {
        return Decode(data, options, ImageCodecTable.Default, ct);
    }
#pragma warning restore RS0026

    /// <summary>
    /// Encodes the image with the encoder of the format that <paramref name="options"/> names (FR-IMG-196). The stream need not seek and
    /// stays open.
    /// </summary>
    /// <param name="output">The stream to write to.</param>
    /// <param name="options">The options of the output format.</param>
    /// <param name="ct">The token that cancels the encode.</param>
    /// <exception cref="ArgumentNullException"><paramref name="output"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="output"/> cannot be written.</exception>
    /// <exception cref="ObjectDisposedException">The image was disposed.</exception>
    /// <exception cref="UnsupportedFormatException">The format has no encoder in <see cref="ImageCodecs"/>; PS1404 was reported first.</exception>
    /// <exception cref="OperationCanceledException"><paramref name="ct"/> was cancelled.</exception>
    public void Encode(Stream output, EncoderOptions options, CancellationToken ct = default)
    {
        Encode(output, options, ImageCodecTable.Default, ct);
    }

    // FR-IMG-194: the orientation of the file is applied only when the options ask for it.
    private static RasterImage Upright(RasterImage image, DecodeOptions? options)
    {
        if (options?.ApplyOrientation != true || image.Metadata.Orientation is ExifOrientation.Unspecified or ExifOrientation.Normal)
        {
            return image;
        }

        using (image)
        {
            return ImageGeometry.Orient(image, image.Metadata.Orientation);
        }
    }
    // The overloads with an explicit table are for tests and for callers that bring their own codecs.
    internal static RasterImage Decode(ReadOnlySpan<byte> data, DecodeOptions? options, ImageCodecTable table, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var request = DecodeRequest.Create(options, ct);
        ImageFormat format = ImageSniffer.DetectFormat(data);
        IImageDecoder decoder = RequireDecoder(table, format, request);
        return Upright(decoder.Decode(data, request), options);
    }

    internal static RasterImage Decode(Stream data, DecodeOptions? options, ImageCodecTable table, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(data);
        if (!data.CanRead)
        {
            throw new ArgumentException("The stream cannot be read.", nameof(data));
        }

        ct.ThrowIfCancellationRequested();
        using var request = DecodeRequest.Create(options, ct);
        byte[] head = ArrayPool<byte>.Shared.Rent(SniffBytes);
        try
        {
            bool seekable = data.CanSeek;
            long origin = seekable ? data.Position : 0;
            int count = ReadHead(data, head);
            ImageFormat format = ImageSniffer.DetectFormat(head.AsSpan(0, count));
            IImageDecoder decoder = RequireDecoder(table, format, request);
            if (seekable)
            {
                data.Position = origin;
                return Upright(decoder.Decode(data, request), options);
            }

            using var replay = new ReplayStream(head, count, data);
            return Upright(decoder.Decode(replay, request), options);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(head);
        }
    }

    internal void Encode(Stream output, EncoderOptions options, ImageCodecTable table, CancellationToken ct)
    {
        ObjectDisposedException.ThrowIf(IsDisposed, this);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(options);
        if (!output.CanWrite)
        {
            throw new ArgumentException("The stream cannot be written.", nameof(output));
        }

        ct.ThrowIfCancellationRequested();
        IImageEncoder? encoder = table.GetEncoder(options.Format);
        if (encoder is null)
        {
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
            new DiagnosticsReporter(DiagnosticsSinks.Null).ReportAndThrow(
                descriptor,
                new UnsupportedFormatException(descriptor.Code, "No encoder exists for the " + options.Format + " format."));
        }

        encoder.Encode(this, output, options, ct);
    }

    private static IImageDecoder RequireDecoder(ImageCodecTable table, ImageFormat format, DecodeRequest request)
    {
        ArgumentNullException.ThrowIfNull(table);
        IImageDecoder? decoder = table.GetDecoder(format);
        if (decoder is null)
        {
            request.FailUnsupported(
                format,
                format == ImageFormat.Unknown
                    ? "The bytes match no supported image signature."
                    : "The format has no decoder.");
        }

        return decoder;
    }

    // Reads up to SniffBytes bytes, fewer at the end of the stream.
    private static int ReadHead(Stream data, byte[] head)
    {
        int count = 0;
        while (count < SniffBytes)
        {
            int read = data.Read(head, count, SniffBytes - count);
            if (read == 0)
            {
                break;
            }

            count += read;
        }

        return count;
    }
}
