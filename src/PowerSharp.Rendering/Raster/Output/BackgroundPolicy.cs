// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Runtime.InteropServices;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Raster.Output;

/// <summary>
/// What a page starts with and what its transparency is flattened onto (spec 25 section 4.12, FR-RAS-282, FR-RAS-283, T25.09.03).
/// </summary>
/// <remarks>
/// An output has alpha when it is <c>Rgba32</c>, or an indexed PNG or GIF with its transparent palette entry, and not JPEG. The flattening colour is
/// <see cref="RasterOptions.BackgroundColor"/> when that is opaque, otherwise white: a translucent colour has already been filled as
/// the background, over which white gives the colour as it looks on paper.
/// </remarks>
/// <param name="Fill">The premultiplied colour that fills the surface first, or <see langword="null"/> to start transparent.</param>
/// <param name="SkipBackgroundArtifacts">Whether the commands inside background artifacts are not drawn.</param>
/// <param name="FlattenOnto">The opaque colour to flatten onto after rendering, or <see langword="null"/> for an output with alpha.</param>
internal readonly record struct BackgroundPolicy(Rgba32? Fill, bool SkipBackgroundArtifacts, Rgba32? FlattenOnto)
{
    private static readonly Rgba32 s_white = new(255, 255, 255, 255);

    /// <summary>Gets a value that tells whether the output of the options keeps transparency.</summary>
    internal static bool HasAlpha(RasterOptions options)
    {
        return options.Format != RasterFormat.Jpeg
            && (options.PixelFormat == RasterPixelFormat.Rgba32
                || (options.PixelFormat is RasterPixelFormat.Indexed4 or RasterPixelFormat.Indexed8
                    && (options.Format is RasterFormat.Gif or RasterFormat.Png
                        || (options.Format == RasterFormat.WebP && options.Background == RasterBackground.Transparent))));
    }

    /// <summary>Decides the policy of one page.</summary>
    /// <param name="options">The validated options of the render.</param>
    /// <param name="pageBackground">The background of the display list.</param>
    internal static BackgroundPolicy Resolve(RasterOptions options, ColorF? pageBackground)
    {
        bool alpha = HasAlpha(options);
        Rgba32? chosen = options.BackgroundColor?.ToRgba8();
        Rgba32? onto = alpha ? null : FlatteningColor(options);
        return options.Background switch
        {
            RasterBackground.Transparent => new BackgroundPolicy(null, true, onto),
            RasterBackground.Color => new BackgroundPolicy(Premultiply(chosen ?? s_white), false, onto),
            _ => new BackgroundPolicy(
                pageBackground is { } page ? Premultiply(page.ToRgba8()) : alpha ? null : s_white,
                false,
                onto),
        };
    }

    /// <summary>Gets the colour that transparency is flattened onto: the background colour of the options when it is opaque, otherwise white.</summary>
    internal static Rgba32 FlatteningColor(RasterOptions options)
    {
        return options.BackgroundColor?.ToRgba8() is { A: 255 } opaque ? opaque : s_white;
    }

    /// <summary>Fills a transparent page surface before the page is drawn.</summary>
    internal void Begin(IRasterSurface surface)
    {
        if (Fill is not { } fill)
        {
            return;
        }

        uint pixel = MemoryMarshal.Read<uint>([fill.R, fill.G, fill.B, fill.A]);
        for (int y = 0; y < surface.Height; y++)
        {
            MemoryMarshal.Cast<byte, uint>(surface.GetRow(y)).Fill(pixel);
        }
    }

    private static Rgba32 Premultiply(Rgba32 colour)
    {
        return new Rgba32(
            Compositing.Div255.Multiply(colour.R, colour.A),
            Compositing.Div255.Multiply(colour.G, colour.A),
            Compositing.Div255.Multiply(colour.B, colour.A),
            colour.A);
    }
}
