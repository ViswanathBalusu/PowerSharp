// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp.Primitives.Imaging;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The decoder of one image format (spec 14 section 4.10, FR-IMG-190, FR-IMG-191). Decoders are stateless: they keep nothing between
/// calls and run concurrently on different images (NFR-IMG-012).
/// </summary>
/// <remarks>
/// <para>
/// <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions?, System.Threading.CancellationToken)"/> chooses the decoder by the
/// format that <see cref="ImageSniffer.DetectFormat"/> reads from the bytes, never by a file name or content type (FR-IMG-197).
/// </para>
/// <para>
/// A decoder reads the size from the header and passes it to <see cref="DecodeRequest.CheckSize"/> before it creates the image, so
/// that the limits apply before any pixel is allocated (FR-IMG-700). It creates the image with
/// <see cref="DecodeRequest.CreateImage"/>, checks <see cref="DecodeRequest.CancellationToken"/> at least every 64 rows or per scan,
/// strip or tile (FR-IMG-191), and reports failures with <see cref="DecodeRequest.Fail"/> and
/// <see cref="DecodeRequest.FailUnsupported"/>.
/// </para>
/// </remarks>
internal interface IImageDecoder
{
    /// <summary>Gets the format that the decoder reads.</summary>
    ImageFormat Format { get; }

    /// <summary>Decodes an image held in memory.</summary>
    /// <param name="data">The whole encoded image.</param>
    /// <param name="request">The options, limits, reporter and cancellation of the decode.</param>
    /// <returns>The image; the caller disposes it.</returns>
    /// <exception cref="ImageDecodeException">The data cannot be decoded at all.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    RasterImage Decode(ReadOnlySpan<byte> data, DecodeRequest request);

    /// <summary>Decodes an image from a stream that is positioned at its first byte.</summary>
    /// <param name="data">The stream; the decoder reads it forward only and does not close it.</param>
    /// <param name="request">The options, limits, reporter and cancellation of the decode.</param>
    /// <returns>The image; the caller disposes it.</returns>
    /// <exception cref="ImageDecodeException">The data cannot be decoded at all.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    RasterImage Decode(Stream data, DecodeRequest request);
}
