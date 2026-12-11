// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// The state of one image that a decoder is producing: the image, the rows that are decoded so far, the damage that the decoder met and
/// the rules for what to do with it (spec 14 section 4.10, FR-IMG-193, FR-IMG-701, FR-IMG-704). Where <see cref="DecodeRequest"/> is what
/// one <c>Decode</c> call runs under (options, limits, reporter, budget), the context is what one image needs while it is decoded; it
/// wraps the request and adds nothing that the request has.
/// </summary>
/// <remarks>
/// <para>
/// A decoder creates the context after <see cref="DecodeRequest.CheckSize"/>, writes rows through <see cref="GetRow"/>, tells the
/// context when rows are complete, calls <see cref="Damaged"/> when the data ends or is corrupt, and returns
/// <see cref="Finish"/>:
/// </para>
/// <code>
/// DecodeSize size = request.CheckSize(format, width, height, pixelFormat);
/// using var context = new DecodeContext(request, format, size, pixelFormat);
/// context.ExpectOutput(size.Bytes);
/// for (int y = 0; y &lt; context.Height; y++)
/// {
///     if (context.ReadOutput(inflater, context.GetRow(y)) &lt; rowBytes) { context.Damaged("The data ends early.", offset); break; }
///     context.CompleteRow();
/// }
/// return context.Finish();
/// </code>
/// <para>
/// <see cref="Finish"/> fills every row that was not completed (transparent, or mid-gray for JPEG; <see cref="PartialDecodePolicy"/>) and
/// reports PS1402 once; when no row was completed it throws <see cref="ImageDecodeException"/> instead, after reporting PS1402. Data
/// that is damaged after the last row was decoded still reports PS1402 once. Disposing the context before <see cref="Finish"/> (a decoder
/// that throws or is cancelled) disposes the image.
/// </para>
/// </remarks>
internal sealed class DecodeContext : IDisposable
{
    private readonly PartialFill _fill;
    private CancellationCheckpoint _checkpoint;
    private RasterImage? _image;
    private int _decodedRows;
    private string? _damageReason;
    private long? _damageOffset;
    private long _expectedOutput;
    private long _remainingOutput;

    /// <summary>Creates the cleared image of the decode and the context around it.</summary>
    /// <param name="request">The request of the decode.</param>
    /// <param name="format">The format of the image, for the location and the exception.</param>
    /// <param name="size">The size that <see cref="DecodeRequest.CheckSize"/> returned.</param>
    /// <param name="pixelFormat">The pixel format of the image.</param>
    /// <param name="fill">The fill of undecoded rows, or <see langword="null"/> for the one that <see cref="PartialDecodePolicy.FillFor"/> names for the format.</param>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The pixels do not fit in the memory budget.</exception>
    internal DecodeContext(DecodeRequest request, ImageFormat format, DecodeSize size, PixelFormat pixelFormat, PartialFill? fill = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        Request = request;
        Format = format;
        PixelFormat = pixelFormat;
        _fill = fill ?? PartialDecodePolicy.FillFor(format);
        _checkpoint = request.CreateCheckpoint();
        _image = request.CreateImage(size, pixelFormat);
        Width = size.Width;
        Height = size.Height;
    }

    /// <summary>Gets the request of the decode.</summary>
    internal DecodeRequest Request { get; }

    /// <summary>Gets the format of the image.</summary>
    internal ImageFormat Format { get; }

    /// <summary>Gets the pixel format of the image.</summary>
    internal PixelFormat PixelFormat { get; }

    /// <summary>Gets the width in pixels that the image is decoded at.</summary>
    internal int Width { get; }

    /// <summary>Gets the height in pixels that the image is decoded at.</summary>
    internal int Height { get; }

    /// <summary>Gets the number of rows from the top that are complete: rows 0 to <see cref="DecodedRows"/> minus 1.</summary>
    internal int DecodedRows => _decodedRows;

    /// <summary>Gets a value that tells whether the decoder reported damage with <see cref="Damaged"/>.</summary>
    internal bool IsDamaged => _damageReason is not null;

    /// <summary>Gets what the first <see cref="Damaged"/> call said was wrong, or <see langword="null"/> when no damage was reported.</summary>
    internal string? DamageReason => _damageReason;

    /// <summary>Gets the byte offset that the first <see cref="Damaged"/> call named, or <see langword="null"/>.</summary>
    internal long? DamageOffset => _damageOffset;

    /// <summary>Gets what the undecoded rows are filled with.</summary>
    internal PartialFill Fill => _fill;

    /// <summary>Gets the image that is being decoded.</summary>
    /// <exception cref="InvalidOperationException"><see cref="Finish"/> already handed the image over, or the context was disposed.</exception>
    internal RasterImage Image => _image ?? throw new InvalidOperationException("The image of the decode is no longer owned by the context.");

    /// <summary>Gets the pixels of one row to write.</summary>
    /// <param name="y">The row, from 0 to <see cref="Height"/> minus 1.</param>
    /// <returns>The row, without padding.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="y"/> is outside the image.</exception>
    internal Span<byte> GetRow(int y)
    {
        return Image.GetRowSpan(y);
    }

    /// <summary>
    /// Marks the next row as complete and looks at cancellation on every <see cref="PartialDecodePolicy.CancellationRowInterval"/>-th
    /// call (FR-IMG-191, FR-IMG-704). Rows must be completed in order.
    /// </summary>
    /// <exception cref="InvalidOperationException">Every row is complete already.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent (PS0512).</exception>
    internal void CompleteRow()
    {
        if (_decodedRows >= Height)
        {
            throw new InvalidOperationException("Every row of the image is complete already.");
        }

        _decodedRows++;
        _checkpoint.Tick();
    }

    /// <summary>
    /// Marks the rows from the top up to <paramref name="rowCount"/> as complete and looks at cancellation, for decoders that finish
    /// several rows at once (a strip, a tile row or an interlace pass that completes the image).
    /// </summary>
    /// <param name="rowCount">The number of complete rows from the top; not less than <see cref="DecodedRows"/> and at most <see cref="Height"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rowCount"/> is below <see cref="DecodedRows"/> or above <see cref="Height"/>.</exception>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    internal void CompleteRows(int rowCount)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rowCount, _decodedRows);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(rowCount, Height);
        _decodedRows = rowCount;
        _checkpoint.Check();
    }

    /// <summary>
    /// Looks at the caller's token, the time budget and the abort flag now, for decoders whose unit of work is a scan, strip or tile
    /// (FR-IMG-191).
    /// </summary>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    /// <exception cref="ResourceLimitExceededException">The time budget is spent (PS0512).</exception>
    internal void CheckCancellation()
    {
        _checkpoint.Check();
    }

    /// <summary>
    /// Records that the data is truncated or corrupt. Nothing is reported yet: <see cref="Finish"/> reports PS1402 once per image, or
    /// throws when no row is complete. Only the first call counts. The decoder then stops, or goes on with what it can still decode.
    /// </summary>
    /// <param name="reason">What is wrong, in one sentence; text of the file must be sanitized.</param>
    /// <param name="offset">The byte offset where the problem was detected, or <see langword="null"/>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="reason"/> is <see langword="null"/>.</exception>
    internal void Damaged(string reason, long? offset = null)
    {
        ArgumentNullException.ThrowIfNull(reason);
        if (_damageReason is not null)
        {
            return;
        }

        _damageReason = reason;
        _damageOffset = offset;
    }

    /// <summary>
    /// Sets the size that the image header implies for the decompressed data, which <see cref="ReadOutput"/> never exceeds (FR-IMG-701).
    /// </summary>
    /// <param name="bytes">The decompressed bytes that the header implies, for example the rows of all passes of an interlaced image.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="bytes"/> is negative.</exception>
    internal void ExpectOutput(long bytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(bytes);
        _expectedOutput = bytes;
        _remainingOutput = bytes;
    }

    /// <summary>Gets the bytes of the expected output that <see cref="ReadOutput"/> has not delivered yet.</summary>
    internal long RemainingOutput => _remainingOutput;

    /// <summary>Gets a value that tells whether <see cref="ReadOutput"/> delivered everything that <see cref="ExpectOutput"/> named.</summary>
    internal bool OutputComplete => _expectedOutput > 0 && _remainingOutput == 0;

    /// <summary>
    /// Reads decompressed bytes into <paramref name="destination"/> and stops at the size that <see cref="ExpectOutput"/> named: more
    /// data in the decompressor is never asked for and so never produced, which bounds the output of a compressed bomb (FR-IMG-701).
    /// </summary>
    /// <param name="decompressor">The stream that yields the decompressed bytes (zlib, LZW, PackBits, CCITT, RLE or Huffman).</param>
    /// <param name="destination">The buffer to fill.</param>
    /// <returns>
    /// The bytes written: the length of <paramref name="destination"/> unless the expected output is nearly used up or the decompressor
    /// ends first. A short count tells the decoder that the data is short; it calls <see cref="Damaged"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">The caller cancelled the decode.</exception>
    internal int ReadOutput(Stream decompressor, Span<byte> destination)
    {
        return PartialDecodePolicy.ReadBounded(decompressor, destination, ref _remainingOutput);
    }

    /// <summary>
    /// Ends the decode and hands the image to the caller. Rows that are not complete are filled (<see cref="Fill"/>), and PS1402 is
    /// reported once when the decoder reported damage or left rows undecoded.
    /// </summary>
    /// <returns>The image; the caller disposes it.</returns>
    /// <exception cref="ImageDecodeException">No row is complete; PS1402 was reported first (FR-IMG-193).</exception>
    /// <exception cref="InvalidOperationException">The image was handed over already.</exception>
    internal RasterImage Finish()
    {
        RasterImage image = Image;
        bool incomplete = _decodedRows < Height;
        if (!incomplete && _damageReason is null)
        {
            _image = null;
            return image;
        }

        string reason = _damageReason ?? string.Create(
            CultureInfo.InvariantCulture,
            $"The data ends after row {_decodedRows} of {Height}.");

        if (_decodedRows == 0)
        {
            _image = null;
            image.Dispose();
            Request.Fail(Format, reason, _damageOffset);
        }

        for (int y = _decodedRows; y < Height; y++)
        {
            PartialDecodePolicy.FillRow(image.GetRowSpan(y), PixelFormat, _fill);
        }

        Request.Reporter.Report(
            DiagnosticDescriptors.ImageDataCorrupt,
            new DiagnosticLocation(PartName: Format.ToString(), ByteOffset: _damageOffset),
            deduplicationKey: Format.ToString());
        _image = null;
        return image;
    }

    /// <summary>Disposes the image unless <see cref="Finish"/> handed it over.</summary>
    public void Dispose()
    {
        _image?.Dispose();
        _image = null;
    }
}
