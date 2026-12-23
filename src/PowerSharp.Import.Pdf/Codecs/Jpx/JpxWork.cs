// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Codecs.Jpx;

/// <summary>
/// The work that one JPEG 2000 image may cause (spec 31 TR-IMP-010) besides decoding its samples, which the pixel limit bounds: a header of a few bytes can
/// ask for thousands of millions of tiles, precincts, layers and code-blocks, so each of them is paid for before it is made or visited.
/// </summary>
/// <remarks>The budget follows from <see cref="PdfImportLimits.MaxImagePixels"/>: four components in the smallest code-blocks and many layers fit.</remarks>
internal sealed class JpxWork(LimitGuard guard, PdfImportLimits limits)
{
    /// <summary>The price of a code-block, a sub-band or a tile-part: about its memory in units of four bytes.</summary>
    public const int ObjectPrice = 32;

    private const int PerPixel = 16;
    private const int PerSample = 8;
    private const long Allowance = 1 << 24;

    private long _left = (Math.Min(limits.MaxImagePixels, long.MaxValue / (2 * PerPixel)) * PerPixel) + Allowance;

    /// <summary>Gets the most pixels that the image may have.</summary>
    public long MaxPixels { get; } = limits.MaxImagePixels;

    /// <summary>Gets a value that tells whether something was refused or reduced, which is reported as PS3119.</summary>
    public bool IsExceeded { get; private set; }

    /// <summary>Gets the guard of the import, for cancellation.</summary>
    public LimitGuard Guard { get; } = guard;

    /// <summary>Lowers the budget to what an image needs, so that a small one cannot use that of the largest.</summary>
    /// <param name="samples">The number of samples of the image at the full resolution.</param>
    public void Restrict(long samples)
    {
        _left = Math.Min(_left, (Math.Min(samples, long.MaxValue / (2 * PerSample)) * PerSample) + Allowance);
    }

    /// <summary>Records that the image is too large.</summary>
    public void Refuse()
    {
        IsExceeded = true;
    }

    /// <summary>Pays for work that is about to be done.</summary>
    /// <param name="price">The price.</param>
    /// <returns><see langword="false"/> when the budget does not cover it; the work may not be done then.</returns>
    public bool Pay(long price)
    {
        if (price > _left)
        {
            IsExceeded = true;
            return false;
        }

        _left -= price;
        return true;
    }
}
