// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Threading;
using PowerSharp.Imaging;
using PowerSharp.Imaging.Processing.Quantization;

namespace PowerSharp.Export.Web;

/// <summary>Reduces the frames of a GIF file to palettes (T30.23.03, FR-WEB-304, FR-WEB-306). A frame with no more colors than a palette holds keeps them, and equal frames give equal indices.</summary>
/// <param name="palette">Whether the frames share a palette.</param>
/// <param name="dither">The dithering.</param>
internal sealed class GifQuantizer(GifPalette palette, GifDither dither)
{
    /// <summary>The most colors of a palette. The last entry is for unchanged pixels, also in a file that writes whole frames, so that the two look the same.</summary>
    public const int MaxColors = 255;

    // Every pixel of a frame is opaque.
    private const byte Opaque = 0;

    private readonly DitherKind _dither = dither == GifDither.FloydSteinberg ? DitherKind.FloydSteinberg : DitherKind.None;
    private WuQuantizer.SharedPalette? _colors = palette == GifPalette.Global ? new WuQuantizer.SharedPalette(MaxColors, Opaque) : null;
    private PaletteLookup? _shared;

    /// <summary>Adds the colors of a frame to the shared palette.</summary>
    public void Collect(RasterImage frame, CancellationToken ct)
    {
        _colors!.Add(frame, ct);
    }

    /// <summary>Chooses the shared palette from the frames that were collected, which are all.</summary>
    /// <returns>The colors, four bytes each.</returns>
    public byte[] Complete()
    {
        byte[] colors = _colors!.Build();
        _colors = null;
        _shared = new PaletteLookup(colors, alphaBreaksTies: true);
        return colors;
    }

    /// <summary>Reduces a frame to its palette or the shared one.</summary>
    /// <returns>The indices and the colors; the caller disposes them.</returns>
    public IndexedImage Reduce(RasterImage frame, CancellationToken ct)
    {
        if (_shared is not { } shared)
        {
            return WuQuantizer.Quantize(frame, MaxColors, Opaque, dither: _dither, cancellationToken: ct);
        }

        byte[] row = ArrayPool<byte>.Shared.Rent(checked(frame.Width * 4));
        var indices = RasterImage.Create(frame.Width, frame.Height, PixelFormat.Indexed8);
        try
        {
            shared.Map(frame, row, Opaque, ignoreAlpha: false, _dither, indices, ct);
            return new IndexedImage(indices, shared.Palette.ToArray());
        }
        catch
        {
            indices.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(row);
        }
    }
}
