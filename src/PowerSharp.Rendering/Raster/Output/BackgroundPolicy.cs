// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Surfaces;

namespace PowerSharp.Rendering.Raster.Output;

/// <summary>
/// What a page starts with and what its transparency is flattened onto (spec 25 section 4.12, FR-RAS-282, FR-RAS-283, T25.09.03).
/// </summary>
/// <remarks>
/// An output has alpha when it is <c>Rgba32</c>, or an indexed GIF with its transparent index, and not JPEG. The flattening colour is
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
                || (options.Format == RasterFormat.Gif && options.PixelFormat is RasterPixelFormat.Indexed4 or RasterPixelFormat.Indexed8));
    }

    /// <summary>Decides the policy of one page.</summary>
    /// <param name="options">The validated options of the render.</param>
    /// <param name="pageBackground">The background of the display list.</param>
    internal static BackgroundPolicy Resolve(RasterOptions options, ColorF? pageBackground)
    {
        bool alpha = HasAlpha(options);
        Rgba32? chosen = options.BackgroundColor?.ToRgba8();
        Rgba32? onto = alpha ? null : chosen is { A: 255 } opaque ? opaque : s_white;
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

    /// <summary>Fills a transparent page surface and tells the context what to leave out, before the page is executed.</summary>
    internal void Begin(RenderContext context)
    {
        context.SkipBackgroundArtifacts = SkipBackgroundArtifacts;
        if (Fill is { } fill)
        {
            context.Target.Fill(fill.R, fill.G, fill.B, fill.A);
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
