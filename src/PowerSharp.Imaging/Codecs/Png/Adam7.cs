// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Imaging.Codecs.Png;

/// <summary>
/// The geometry of one pass of the image data: where its pixels sit in the image and how many it has (W3C PNG Third Edition, section
/// 8.2; FR-IMG-215). A plain image has one pass that is the whole image; an Adam7 image has seven, some of which may be empty.
/// </summary>
/// <param name="StartX">The column of the first pixel of the pass.</param>
/// <param name="StartY">The row of the first row of the pass.</param>
/// <param name="StepX">The distance in columns between two pixels of the pass.</param>
/// <param name="StepY">The distance in rows between two rows of the pass.</param>
/// <param name="Width">The pixels of one row of the pass; 0 for an empty pass.</param>
/// <param name="Height">The rows of the pass; 0 for an empty pass.</param>
internal readonly record struct PngPass(int StartX, int StartY, int StepX, int StepY, int Width, int Height)
{
    /// <summary>Gets a value that tells whether the pass has no pixels, so that it has no data in the stream at all (PNG section 8.2).</summary>
    internal bool IsEmpty => Width == 0 || Height == 0;
}

/// <summary>
/// The pixels of one axis of a pass that land in the decoded image when the image is decoded at its size divided by a power of two
/// (<see cref="DecodeSize.ReductionShift"/>): pass pixel <c>First + i × Step</c> becomes image pixel <c>Target + i × TargetStep</c> for
/// <c>i</c> from 0 to <c>Count</c> minus 1. Without a reduction every pixel of the pass lands, at its place in the image.
/// </summary>
/// <param name="First">The first pixel of the pass that lands.</param>
/// <param name="Step">The distance in pass pixels between two pixels that land; 1 when <paramref name="Count"/> is below 2.</param>
/// <param name="Count">The number of pixels that land; 0 when none does.</param>
/// <param name="Target">The pixel of the decoded image that the first one becomes.</param>
/// <param name="TargetStep">The distance in decoded pixels between two pixels that land; 1 when <paramref name="Count"/> is below 2.</param>
internal readonly record struct PassSampling(int First, int Step, int Count, int Target, int TargetStep)
{
    /// <summary>Gets a value that tells whether the pixels are the whole pass, in order, from pixel 0 of the image.</summary>
    internal bool IsIdentity => First == 0 && Step == 1 && Target == 0 && TargetStep == 1;

    /// <summary>
    /// Works out which pixels of one axis of a pass land in an image that is decoded at its size divided by 2^<paramref name="shift"/>:
    /// the image pixel <c>start + p × step</c> lands when it is a multiple of 2^<paramref name="shift"/>, at that pixel divided by
    /// 2^<paramref name="shift"/>. This is the subsampling that <see cref="DecodeRequest.CheckSize"/> asks for (nearest pixel, top left).
    /// </summary>
    /// <param name="start">The first image pixel of the pass on this axis.</param>
    /// <param name="step">The distance in image pixels between two pixels of the pass: 1, 2, 4 or 8.</param>
    /// <param name="length">The pixels of the pass on this axis.</param>
    /// <param name="shift">The reduction: 0 for the full size.</param>
    /// <returns>The pixels that land.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="step"/> is not positive, or <paramref name="length"/> or <paramref name="shift"/> is negative.</exception>
    internal static PassSampling Create(int start, int step, int length, int shift)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(step);
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        ArgumentOutOfRangeException.ThrowIfNegative(shift);

        // From 2^32 on, the factor exceeds every coordinate of an image, so only pixel 0 lands; the shift is capped there.
        shift = Math.Min(shift, 32);
        long factor = 1L << shift;

        // The steps are powers of two and the start is below the step, so a pass pixel lands only when the start is a multiple of the
        // smaller of the step and the factor; the first such pixel is then pixel 0 and every factor ÷ step-th pixel after it lands.
        bool lands = step >= factor ? start % factor == 0 : start % step == 0;
        if (!lands || length == 0)
        {
            return new PassSampling(0, 1, 0, 0, 1);
        }

        long passStep = step >= factor ? 1 : factor / step;
        long count = ((length - 1) / passStep) + 1;
        int target = (int)((long)start >> shift);
        if (count < 2)
        {
            return new PassSampling(0, 1, 1, target, 1);
        }

        return new PassSampling(0, (int)passStep, (int)count, target, (int)((passStep * step) >> shift));
    }

    /// <summary>Tells whether a pixel of the pass lands, and where.</summary>
    /// <param name="passPixel">The pixel of the pass.</param>
    /// <param name="target">The pixel of the decoded image that it becomes, when it lands.</param>
    /// <returns><see langword="true"/> when the pixel lands.</returns>
    internal bool TryMap(int passPixel, out int target)
    {
        int offset = passPixel - First;
        if (Count == 0 || offset < 0 || offset % Step != 0 || offset / Step >= Count)
        {
            target = 0;
            return false;
        }

        target = Target + (offset / Step * TargetStep);
        return true;
    }
}

/// <summary>
/// The Adam7 interlace layout of PNG (W3C PNG Third Edition, section 8.2; FR-IMG-215): seven passes over the 8 × 8 pattern, each with
/// its first column and row and the distance between its columns and rows.
/// </summary>
internal static class Adam7
{
    /// <summary>The number of passes of an interlaced image.</summary>
    internal const int PassCount = 7;

    private static ReadOnlySpan<byte> StartX => [0, 4, 0, 2, 0, 1, 0];

    private static ReadOnlySpan<byte> StartY => [0, 0, 4, 0, 2, 0, 1];

    private static ReadOnlySpan<byte> StepX => [8, 8, 4, 4, 2, 2, 1];

    private static ReadOnlySpan<byte> StepY => [8, 8, 8, 4, 4, 2, 2];

    /// <summary>
    /// Gets the geometry of one pass of an image: for a plain image the whole image (start 0, step 1), for an Adam7 image the pass of
    /// section 8.2, whose width or height is 0 when the image is too small to have pixels in it.
    /// </summary>
    /// <param name="header">The header of the image.</param>
    /// <param name="pass">The pass, 0 to <see cref="PngHeader.PassCount"/> minus 1.</param>
    /// <returns>The pass.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="pass"/> is outside the passes of the image.</exception>
    internal static PngPass GetPass(PngHeader header, int pass)
    {
        (int width, int height) = header.GetPassSize(pass);
        return header.IsInterlaced
            ? new PngPass(StartX[pass], StartY[pass], StepX[pass], StepY[pass], width, height)
            : new PngPass(0, 0, 1, 1, width, height);
    }
}
