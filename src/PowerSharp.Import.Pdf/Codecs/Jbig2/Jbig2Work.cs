// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;

namespace PowerSharp.Import.Pdf.Codecs.Jbig2;

/// <summary>
/// The work that one JBIG2 stream may cause (spec 31 TR-IMP-010). A few bytes can ask for a dictionary of four thousand million symbols, or draw the same
/// symbol over and over, so everything that a stream makes the decoder do is paid for before it is done: a bitmap with its pixels, a symbol, an instance or
/// a cell of a halftone grid with a fixed price that covers its memory.
/// </summary>
/// <remarks>
/// JBIG2 has no lower resolutions to decode, so an image above <see cref="PdfImportLimits.MaxImagePixels"/> is decoded in full and reduced afterwards. Its
/// pixels are single bits: a bitmap of <see cref="Oversize"/> times the limit needs less memory than the limit allows for colors. The budget covers the largest
/// page with one region of its size and its dictionaries, and small limits still leave room for the dictionaries of a small image.
/// </remarks>
internal sealed class Jbig2Work(LimitGuard guard, PdfImportLimits limits)
{
    /// <summary>The price of a symbol, a pattern or a segment: about the memory of a small bitmap, in pixels.</summary>
    public const int ObjectPrice = 512;

    /// <summary>The price of one drawn instance, besides the pixels that it covers.</summary>
    public const int InstancePrice = 32;

    /// <summary>How many times more pixels than <see cref="PdfImportLimits.MaxImagePixels"/> a bitmap may have.</summary>
    public const int Oversize = 4;

    // The sides of a bitmap, also of one without pixels: a decoder keeps up to five rows with a byte for each pixel. The first number is the largest side
    // of a small limit, the second the part of the pixels that a side may have.
    private const int SmallSide = 1 << 16;
    private const int SideShare = 16;

    private const int Layers = 10;
    private const long Allowance = 1 << 20;

    private long _left = Math.Min(limits.MaxImagePixels, long.MaxValue / (2 * Layers)) * Layers + Allowance;

    /// <summary>Gets the most pixels that a bitmap may have.</summary>
    public long MaxPixels { get; } = Math.Min(limits.MaxImagePixels, int.MaxValue) * Oversize;

    /// <summary>Gets the most rows or columns that a bitmap may have.</summary>
    public long MaxSide { get; } = Math.Max(SmallSide, Math.Min(limits.MaxImagePixels, int.MaxValue) / SideShare);

    /// <summary>Gets a value that tells whether something was refused, which is reported as PS3119.</summary>
    public bool IsExceeded { get; private set; }

    /// <summary>Gets the guard of the import, for cancellation.</summary>
    public LimitGuard Guard { get; } = guard;

    /// <summary>Pays for work that is about to be done.</summary>
    /// <param name="price">The price in pixels.</param>
    /// <returns><see langword="false"/> when the budget does not cover it; nothing may be done then.</returns>
    public bool Pay(long price)
    {
        Guard.Tick();
        if (price > _left)
        {
            IsExceeded = true;
            return false;
        }

        _left -= price;
        return true;
    }

    /// <summary>Records that something was refused because of its size.</summary>
    public void Refuse()
    {
        IsExceeded = true;
    }

    /// <summary>Makes a bitmap.</summary>
    /// <param name="width">The number of pixels in a row; zero or more.</param>
    /// <param name="height">The number of rows; zero or more.</param>
    /// <returns>The bitmap, or <see langword="null"/> when the size is negative or above the limits.</returns>
    public Jbig2Bitmap? Create(long width, long height)
    {
        if (width < 0 || height < 0)
        {
            return null;
        }

        if (width > MaxSide || height > MaxSide || width * height > MaxPixels)
        {
            IsExceeded = true;
            return null;
        }

        // The rows and columns have a price of their own, because a bitmap that is only high or only wide has no pixels to pay for.
        return Pay((width * height) + width + height) ? new Jbig2Bitmap((int)width, (int)height) : null;
    }
}
