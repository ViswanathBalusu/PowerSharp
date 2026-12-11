// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Imaging.Codecs;
using PowerSharp.Imaging.Codecs.Ccitt;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging;

/// <summary>
/// The container-independent CCITT Group 3 and Group 4 codec: bare streams with the parameters of the PDF <c>CCITTFaxDecode</c> filter,
/// shared by the PDF import and by the TIFF decoder and encoder (spec 14 section 4.15.1, FR-IMG-345 to FR-IMG-352).
/// </summary>
/// <remarks>
/// <para>
/// <b>Decoding.</b> <see cref="Decode"/> reads the rows with
/// <see cref="CcittDecoder"/> into a <see cref="Bitonal"/> (1 = black; the caller applies <see cref="CcittFaxParameters.BlackIs1"/> with
/// <see cref="Bitonal.CopyRows"/>). It stops at <see cref="CcittFaxParameters.Rows"/> rows, at the end of the block or of the data, or
/// at the pixel limit.
/// </para>
/// <para>
/// <b>Damaged rows</b> (FR-IMG-349). A row with invalid codes, a wrong width or no EOL where one is required, and a row that the data
/// ends inside of, is replaced by the row before it (white for the first row) and counted in <see cref="Bitonal.DamagedRows"/>, and
/// PS1402 is reported, as long as no more than <see cref="CcittFaxParameters.DamagedRowsBeforeError"/> rows were damaged; the next
/// damaged row ends the decode with the rows so far (PS1402), or fails with <see cref="ImageDecodeException"/> when there are none.
/// Streams without EOLs cannot resynchronize after a damaged row, so the rows after it are lost. The uncompressed-mode extension of
/// T.6 is not decoded: the rows before it are returned and PS1404 is reported (<see cref="ImageDecodeException"/> when there are none).
/// A stream that ends before <see cref="CcittFaxParameters.Rows"/> rows were read returns the rows it has with PS1402.
/// </para>
/// <para>
/// <b>Limits</b> (FR-IMG-352). <see cref="CcittFaxParameters.Columns"/> must be from 1 to <see cref="ImageLimits.MaxDimension"/>
/// (<see cref="ArgumentOutOfRangeException"/> otherwise, whatever the limit action). At most <see cref="ImageLimits.MaxPixels"/> pixels are
/// decoded: when <see cref="CcittFaxParameters.Rows"/> times <see cref="CcittFaxParameters.Columns"/> is above it, the decode is refused
/// before any allocation when the action is <see cref="LimitAction.Fail"/> (PS1416, <see cref="ResourceLimitExceededException"/>), and
/// when <see cref="CcittFaxParameters.Rows"/> is 0 or the limit action is <see cref="LimitAction.Clamp"/> the rows beyond the limit are
/// dropped (PS1416) while the rows before it are returned. The result is allocated as the rows are decoded, in steps that double, so
/// a short stream never allocates the size that the parameters allow. Cancellation is looked at every 64 rows.
/// </para>
/// </remarks>
public static partial class CcittFax
{
    private const int InitialBytes = 16 * 1024;

    /// <summary>
    /// Decodes a bare CCITT stream under the limits and delivers the diagnostics (PS1402, PS1404, PS1416 and the limit diagnostics) of
    /// <paramref name="options"/>; only <see cref="DecodeOptions.Limits"/> and <see cref="DecodeOptions.Diagnostics"/> are used.
    /// </summary>
    /// <param name="data">The encoded bytes, as the <c>CCITTFaxDecode</c> filter or a TIFF strip holds them.</param>
    /// <param name="parameters">The parameters of the stream.</param>
    /// <param name="ct">The token that cancels the decode; it is looked at every 64 rows.</param>
    /// <param name="options">The limits and the diagnostics sink, or <see langword="null"/> for the default limits and no sink.</param>
    /// <returns>The decoded rows; at least one.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="parameters"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// <see cref="CcittFaxParameters.Columns"/> is not from 1 to the dimension limit, or <see cref="CcittFaxParameters.Rows"/> or
    /// <see cref="CcittFaxParameters.DamagedRowsBeforeError"/> is negative.
    /// </exception>
    /// <exception cref="ImageDecodeException">No row could be decoded (PS1402), or the first row uses the uncompressed-mode extension (PS1404).</exception>
    /// <exception cref="ResourceLimitExceededException">The image exceeds the pixel limit and its action is <see cref="LimitAction.Fail"/>.</exception>
    /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
    [SuppressMessage(
        "Design",
        "CA1068:CancellationToken parameters must come last",
        Justification = "Spec 14 section 3.5 fixes Decode(data, parameters, ct); the options come after it so that every call of the specified signature compiles.")]
    public static Bitonal Decode(ReadOnlySpan<byte> data, CcittFaxParameters parameters, CancellationToken ct = default, DecodeOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        using var request = DecodeRequest.Create(options, ct);
        return DecodeCore(data, parameters, request, ImageFormat.Unknown);
    }

    /// <summary>Decodes the CCITT data of a container under the request of the container's decode (the TIFF decoder and the PDF import).</summary>
    /// <param name="data">The encoded bytes.</param>
    /// <param name="parameters">The parameters of the stream.</param>
    /// <param name="request">The request that the decode runs under; it is not disposed.</param>
    /// <param name="format">The format of the container, for the location and the exceptions; <see cref="ImageFormat.Unknown"/> for a bare stream.</param>
    /// <returns>The decoded rows; at least one.</returns>
    internal static Bitonal DecodeCore(ReadOnlySpan<byte> data, CcittFaxParameters parameters, DecodeRequest request, ImageFormat format)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentNullException.ThrowIfNull(request);
        ImageLimits limits = request.Limits;
        Validate(parameters, limits);

        int columns = parameters.Columns;
        int stride = (int)(((long)columns + 7) / 8);
        long maxPixels = limits.MaxPixels;
        long rowCap = Math.Min(Math.Min(maxPixels / columns, Array.MaxLength / stride), int.MaxValue);
        if (rowCap < 1)
        {
            // Not even one row fits.
            FailLimit(request, format, maxPixels, columns);
        }

        if (parameters.Rows > 0 && parameters.Rows > rowCap && limits.Action == LimitAction.Fail)
        {
            // The parameters state an image above the limit: refused before anything is allocated (FR-IMG-700).
            FailLimit(request, format, maxPixels, (long)parameters.Rows * columns);
        }

        long cap = parameters.Rows > 0 ? Math.Min(parameters.Rows, rowCap) : rowCap;
        var options = new CcittDecoderOptions(
            parameters.K,
            columns,
            parameters.Rows,
            parameters.EncodedByteAlign,
            parameters.EndOfLine,
            parameters.EndOfBlock,
            parameters.ByteAlignedRowsWithoutEol,
            parameters.LeastSignificantBitFirst);

        var decoder = new CcittDecoder(data, options);
        CancellationCheckpoint checkpoint = request.CreateCheckpoint();
        byte[] storage = [];
        byte[]? scratch = null;
        int rows = 0;
        int damaged = 0;
        bool ended = false;
        while (!ended)
        {
            checkpoint.Tick();
            bool room = rows < cap;
            Span<byte> target;
            if (room)
            {
                storage = EnsureRows(storage, rows + 1, stride, cap);
                target = storage.AsSpan(rows * stride, stride);
            }
            else
            {
                scratch ??= new byte[stride];
                target = scratch;
            }

            CcittRowStatus status = decoder.ReadRow(target);
            if (status == CcittRowStatus.EndOfData)
            {
                break;
            }

            if (!room)
            {
                // The data has more rows than the pixel limit allows.
                ReportLimit(request, format, maxPixels, ((long)rows + 1) * columns);
                break;
            }

            switch (status)
            {
                case CcittRowStatus.Row:
                    rows++;
                    break;

                case CcittRowStatus.Damaged:
                case CcittRowStatus.Truncated:
                    {
                        long at = (status == CcittRowStatus.Damaged ? decoder.DamageBitPosition : decoder.BitPosition) / 8;
                        if (damaged >= parameters.DamagedRowsBeforeError)
                        {
                            EndDamaged(request, format, rows, at);
                            ended = true;
                            break;
                        }

                        damaged++;
                        if (rows > 0)
                        {
                            storage.AsSpan((rows - 1) * stride, stride).CopyTo(target);
                        }
                        else
                        {
                            target.Clear();
                        }

                        rows++;
                        request.Reporter.Report(
                            DiagnosticDescriptors.ImageDataCorrupt,
                            Location(format, at),
                            deduplicationKey: "ccitt-damaged-row");
                        break;
                    }

                default:
                    // CcittRowStatus.UnsupportedExtension: the data cannot be followed past it.
                    EndUnsupported(request, format, rows, decoder.DamageBitPosition / 8);
                    ended = true;
                    break;
            }
        }

        long end = decoder.BitPosition / 8;
        if (rows == 0)
        {
            request.Fail(format, "The CCITT data holds no row.", end);
        }

        if (!ended && parameters.Rows > 0 && rows < parameters.Rows && rows < cap)
        {
            // The data ends before the rows that the parameters name.
            request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location(format, end), deduplicationKey: "ccitt-short-data");
        }

        int used = rows * stride;
        if (storage.Length != used)
        {
            byte[] exact = new byte[used];
            storage.AsSpan(0, used).CopyTo(exact);
            storage = exact;
        }

        return new Bitonal(columns, rows, storage, damaged);
    }

    private static void Validate(CcittFaxParameters parameters, ImageLimits limits)
    {
        if (parameters.Columns < 1 || parameters.Columns > limits.MaxDimension)
        {
            throw new ArgumentOutOfRangeException(
                nameof(parameters),
                parameters.Columns,
                string.Create(CultureInfo.InvariantCulture, $"Columns must be from 1 to {limits.MaxDimension}."));
        }

        ArgumentOutOfRangeException.ThrowIfNegative(parameters.Rows, "parameters.Rows");
        ArgumentOutOfRangeException.ThrowIfNegative(parameters.DamagedRowsBeforeError, "parameters.DamagedRowsBeforeError");
    }

    // Grows the buffer to hold at least the rows that are needed: the first step is small, then it doubles, and it never goes beyond the cap.
    private static byte[] EnsureRows(byte[] storage, int needed, int stride, long cap)
    {
        long have = storage.Length / stride;
        if (needed <= have)
        {
            return storage;
        }

        long initial = Math.Max(1, InitialBytes / stride);
        long rows = Math.Min(cap, Math.Max(Math.Max(initial, have * 2), needed));
        byte[] grown = new byte[rows * stride];
        storage.AsSpan().CopyTo(grown);
        return grown;
    }

    private static DiagnosticLocation Location(ImageFormat format, long byteOffset)
    {
        return format == ImageFormat.Unknown
            ? new DiagnosticLocation(ByteOffset: byteOffset)
            : new DiagnosticLocation(PartName: format.ToString(), ByteOffset: byteOffset);
    }

    // One damaged row more than DamagedRowsBeforeError allows: the decode ends with the rows so far, or fails when there are none.
    private static void EndDamaged(DecodeRequest request, ImageFormat format, int rows, long offset)
    {
        if (rows == 0)
        {
            request.Fail(format, "The CCITT data is damaged in the first row.", offset);
        }

        request.Reporter.Report(DiagnosticDescriptors.ImageDataCorrupt, Location(format, offset), deduplicationKey: "ccitt-damaged");
    }

    // The uncompressed-mode extension of T.6 section 2.2.4 is not decoded.
    private static void EndUnsupported(DecodeRequest request, ImageFormat format, int rows, long offset)
    {
        if (rows == 0)
        {
            request.FailUnsupported(format, "The CCITT data uses the uncompressed-mode extension, which is not decoded.", offset);
        }

        request.Reporter.Report(DiagnosticDescriptors.ImageFeatureUnsupported, Location(format, offset), deduplicationKey: "ccitt-extension");
    }

    // The rows beyond MaxPixels are dropped (the action Clamp) or the decode is refused (the action Fail).
    private static void ReportLimit(DecodeRequest request, ImageFormat format, long maxPixels, long observed)
    {
        if (request.Limits.Action == LimitAction.Fail)
        {
            FailLimit(request, format, maxPixels, observed);
        }

        request.Reporter.Report(
            DiagnosticDescriptors.ImageLimitReached,
            new DiagnosticLocation(PartName: format == ImageFormat.Unknown ? null : format.ToString()),
            deduplicationKey: "ccitt-pixel-limit");
    }

    [DoesNotReturn]
    private static void FailLimit(DecodeRequest request, ImageFormat format, long maxPixels, long observed)
    {
        var location = new DiagnosticLocation(PartName: format == ImageFormat.Unknown ? null : format.ToString());
        request.Reporter.Report(DiagnosticDescriptors.ImageLimitReached, location);
        request.Reporter.ThrowLimitExceeded(LimitIds.MaxImagePixels, maxPixels, observed, location);
    }
}
