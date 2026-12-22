// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using System.Threading;
using PowerSharp.Imaging.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Imaging;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Imaging.Codecs;

/// <summary>
/// What one decode runs under: the options, the limits, the reporter, the cancellation token and the budget that the pixels are
/// charged to. Decoders get it from <see cref="RasterImage.Decode(ReadOnlySpan{byte}, DecodeOptions?, CancellationToken)"/> and use it
/// for every check, allocation and failure (FR-IMG-191, FR-IMG-700, FR-DIA-112).
/// </summary>
/// <remarks>
/// The image that <see cref="CreateImage"/> returns outlives the request: disposing the request ends the reporter and stops the budget's
/// clock, and disposing the image still returns its buffer.
/// </remarks>
internal sealed class DecodeRequest : IDisposable
{
    private readonly ResourceBudget _budget;

    private DecodeRequest(DecodeOptions options, DiagnosticsReporter reporter, ResourceBudget budget, CancellationToken cancellationToken)
    {
        Options = options;
        Reporter = reporter;
        _budget = budget;
        CancellationToken = cancellationToken;
    }

    /// <summary>Gets the options of the decode.</summary>
    internal DecodeOptions Options { get; }

    /// <summary>Gets the limits of the decode: <see cref="DecodeOptions.Limits"/>.</summary>
    internal ImageLimits Limits => Options.Limits;

    /// <summary>Gets the reporter that delivers the diagnostics of the decode to <see cref="DecodeOptions.Diagnostics"/>.</summary>
    internal DiagnosticsReporter Reporter { get; }

    /// <summary>Gets the token of the caller; decoders check it at least every 64 rows or per scan, strip or tile (FR-IMG-191).</summary>
    internal CancellationToken CancellationToken { get; }

    /// <summary>Creates the request of one decode.</summary>
    /// <param name="options">The options; <see langword="null"/> for the defaults.</param>
    /// <param name="cancellationToken">The token of the caller.</param>
    /// <returns>The request; dispose it when the decode ends.</returns>
    internal static DecodeRequest Create(DecodeOptions? options, CancellationToken cancellationToken)
    {
        DecodeOptions effective = options ?? new DecodeOptions();
        var reporter = new DiagnosticsReporter(effective.Diagnostics ?? DiagnosticsSinks.Null);
        var budget = new ResourceBudget(effective.Limits.ToResourceLimits(), reporter, cancellationToken);
        return new DecodeRequest(effective, reporter, budget, cancellationToken);
    }

    /// <summary>
    /// Creates the checkpoint that a decode looks at the caller's token, the time budget and the abort flag with, once per
    /// <see cref="PartialDecodePolicy.CancellationRowInterval"/> ticks. <see cref="DecodeContext"/> owns one per image.
    /// </summary>
    /// <returns>The checkpoint; it belongs to one loop on one thread.</returns>
    internal CancellationCheckpoint CreateCheckpoint()
    {
        return _budget.CreateCheckpoint(PartialDecodePolicy.CancellationRowInterval);
    }

    /// <summary>
    /// Checks the size that a header states against <c>MaxImagePixels</c> and <c>MaxImageDimension</c> and the memory budget, with
    /// overflow-safe 64-bit arithmetic and before any pixel is allocated (FR-IMG-700).
    /// </summary>
    /// <remarks>
    /// An image within the limits is decoded at its own size. An image above a limit whose action is <see cref="LimitAction.Clamp"/>
    /// is decoded at the largest power-of-two reduction that fits (PS0510 is reported; RR-DIA-001); the result says which one, and the
    /// decoder reduces while it decodes (DCT scaling, subsampling, area averaging). When the action is <see cref="LimitAction.Fail"/>,
    /// PS1416 is reported and a <see cref="ResourceLimitExceededException"/> names the limit (PS0511).
    /// </remarks>
    /// <param name="format">The format of the image, for the location of the diagnostics.</param>
    /// <param name="width">The width in pixels that the header states; at least 1.</param>
    /// <param name="height">The height in pixels that the header states; at least 1.</param>
    /// <param name="output">The pixel format that the decoder produces; its bytes per pixel size the buffer.</param>
    /// <returns>The size to decode at, which is the stated size or a reduction of it.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="width"/> or <paramref name="height"/> is below 1, or <paramref name="output"/> is not defined.</exception>
    /// <exception cref="ResourceLimitExceededException">A limit is exceeded and its action is <see cref="LimitAction.Fail"/>, or the pixel bytes exceed <c>MemoryBudgetBytes</c>.</exception>
    internal DecodeSize CheckSize(ImageFormat format, long width, long height, PixelFormat output)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 1L);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 1L);
        int bytesPerPixel = output.GetBytesPerPixel();
        var location = new DiagnosticLocation(PartName: format.ToString());

        long pixels = SaturatingMultiply(width, height);
        LimitDecision byDimension = Enforce(LimitIds.MaxImageDimension, Math.Max(width, height), location);
        LimitDecision byPixels = Enforce(LimitIds.MaxImagePixels, pixels, location);

        int shift = 0;
        long reducedWidth = width;
        long reducedHeight = height;
        if (byDimension == LimitDecision.Clamp || byPixels == LimitDecision.Clamp)
        {
            long maxDimension = _budget.Limits.MaxImageDimension;
            long maxPixels = _budget.Limits.MaxImagePixels;
            do
            {
                shift++;
                reducedWidth = CeilingShift(width, shift);
                reducedHeight = CeilingShift(height, shift);
            }
            while (shift < 63 && (Math.Max(reducedWidth, reducedHeight) > maxDimension || SaturatingMultiply(reducedWidth, reducedHeight) > maxPixels));
        }

        long bytes = SaturatingMultiply(SaturatingMultiply(reducedWidth, reducedHeight), bytesPerPixel);
        _budget.Check(LimitIds.MemoryBudgetBytes, bytes, location);
        return new DecodeSize((int)reducedWidth, (int)reducedHeight, shift, bytes);
    }

    /// <summary>
    /// Refuses a decode whose buffers do not fit in <c>MemoryBudgetBytes</c> together, before any of them is allocated. A decoder that
    /// keeps the image at its stated size next to the result calls it, as <see cref="CheckSize"/> counts the result alone.
    /// </summary>
    /// <param name="format">The format of the image.</param>
    /// <param name="bytes">The bytes of all the buffers.</param>
    /// <exception cref="ResourceLimitExceededException">The bytes are more than the budget.</exception>
    internal void CheckMemory(ImageFormat format, long bytes)
    {
        _budget.Check(LimitIds.MemoryBudgetBytes, bytes, new DiagnosticLocation(PartName: format.ToString()));
    }

    /// <summary>
    /// Creates the cleared image of a decode, charged to the budget of the request (FR-IMG-195).
    /// </summary>
    /// <param name="size">The size that <see cref="CheckSize"/> returned.</param>
    /// <param name="format">The pixel format.</param>
    /// <returns>The image.</returns>
    /// <exception cref="ResourceLimitExceededException">The pixels do not fit in the memory budget.</exception>
    internal RasterImage CreateImage(DecodeSize size, PixelFormat format)
    {
        return RasterImage.Create(size.Width, size.Height, format, _budget);
    }

    /// <summary>
    /// Rents a working buffer of the decode (coefficients, rows) from the buffer pool of its budget, charged to <c>MemoryBudgetBytes</c>
    /// before the array is taken from the pool (FR-IMG-700, FR-DIA-163). The contents are undefined.
    /// </summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="length">The number of elements; zero or more.</param>
    /// <returns>The buffer; dispose it to return it.</returns>
    /// <exception cref="ResourceLimitExceededException">The buffer does not fit in the memory budget with the buffers rented already (PS0511).</exception>
    internal RentedBuffer<T> RentBuffer<T>(int length)
    {
        return _budget.Buffers.Rent<T>(length);
    }

    /// <summary>Reports PS1402 and throws an <see cref="ImageDecodeException"/> for data that cannot be decoded at all (FR-IMG-193).</summary>
    /// <param name="format">The format of the image.</param>
    /// <param name="reason">What is wrong, in one sentence; text of the file must be sanitized.</param>
    /// <param name="offset">The byte offset where the problem was detected, or <see langword="null"/>.</param>
    /// <exception cref="ImageDecodeException">Always.</exception>
    [DoesNotReturn]
    internal void Fail(ImageFormat format, string reason, long? offset = null)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageDataCorrupt;
        Reporter.ReportAndThrow(
            descriptor,
            new ImageDecodeException(descriptor.Code, format, reason, offset),
            offset is { } at ? new DiagnosticLocation(ByteOffset: at) : null);
    }

    /// <summary>Reports PS1404 and throws an <see cref="ImageDecodeException"/> for a format or feature that no decoder handles.</summary>
    /// <param name="format">The format of the image; <see cref="ImageFormat.Unknown"/> when no signature matched.</param>
    /// <param name="reason">What is not supported, in one sentence.</param>
    /// <param name="offset">The byte offset where the feature was found, or <see langword="null"/>.</param>
    /// <exception cref="ImageDecodeException">Always.</exception>
    [DoesNotReturn]
    internal void FailUnsupported(ImageFormat format, string reason, long? offset = null)
    {
        DiagnosticDescriptor descriptor = DiagnosticDescriptors.ImageFeatureUnsupported;
        Reporter.ReportAndThrow(
            descriptor,
            new ImageDecodeException(descriptor.Code, format, reason, offset),
            offset is { } at ? new DiagnosticLocation(ByteOffset: at) : null);
    }

    /// <summary>Ends the reporter's operation and stops the clock of the budget. Images that the request created stay valid.</summary>
    public void Dispose()
    {
        Reporter.Complete();
        _budget.Dispose();
    }

    private LimitDecision Enforce(LimitId id, long observed, DiagnosticLocation location)
    {
        if (observed > _budget.Limits.Get(id) && _budget.Limits.GetAction(id) == LimitAction.Fail)
        {
            // PS1416 names the refusal for the image; the budget then reports PS0511 and throws.
            Reporter.Report(DiagnosticDescriptors.ImageLimitReached, location);
        }

        return _budget.Check(id, observed, location);
    }

    private static long CeilingShift(long value, int shift)
    {
        long quotient = value >> shift;
        long mask = long.MaxValue >> (63 - shift);
        return (value & mask) != 0 ? quotient + 1 : quotient;
    }

    private static long SaturatingMultiply(long left, long right)
    {
        return left > long.MaxValue / right ? long.MaxValue : left * right;
    }
}

/// <summary>
/// The size to decode an image at, as <see cref="DecodeRequest.CheckSize"/> decided it.
/// </summary>
/// <param name="Width">The width in pixels to decode at; at most <c>MaxImageDimension</c>.</param>
/// <param name="Height">The height in pixels to decode at; at most <c>MaxImageDimension</c>.</param>
/// <param name="ReductionShift">The power of two that the stated size is divided by, rounding up: 0 when the image is within the limits.</param>
/// <param name="Bytes">The pixel bytes at this size: width × height × bytes per pixel, saturated at <see cref="long.MaxValue"/>.</param>
internal readonly record struct DecodeSize(int Width, int Height, int ReductionShift, long Bytes)
{
    /// <summary>Gets a value that tells whether the image is decoded at a reduced size because it exceeded a limit.</summary>
    internal bool IsReduced => ReductionShift > 0;
}
