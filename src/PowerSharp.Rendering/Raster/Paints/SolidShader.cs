// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Raster.Compositing;

namespace PowerSharp.Rendering.Raster.Paints;

/// <summary>
/// The shader of a <c>SolidPaint</c>: the constant colour that the span compositor composites with source-over (spec 25 section 4.7,
/// FR-RAS-130, T25.03.01).
/// </summary>
/// <remarks>
/// <para>
/// The straight-alpha <see cref="ColorF"/> of the paint is quantized once with <see cref="ColorFExtensions.ToRgba8"/> and premultiplied
/// with <see cref="Div255"/> once per command: each colour channel becomes div255(channel × alpha) of the quantized channel, so the
/// result is the same on every platform and SIMD width and no colour channel exceeds the alpha. The compositor takes its constant-colour
/// path for the result: an opaque colour fills a run of full coverage without reading the surface, a colour of alpha 0 changes no pixel
/// (<see cref="SpanSource.IsTransparent"/>), and any other colour is blended.
/// </para>
/// <para>
/// A solid paint has no geometry, so it has no paint space and needs no per-pixel evaluation; it is therefore a constant
/// <see cref="SpanSource"/> and not an <see cref="ISpanShader"/>.
/// </para>
/// </remarks>
internal static class SolidShader
{
    /// <summary>Converts the straight-alpha colour of a solid paint to the constant source of the compositor.</summary>
    /// <param name="color">The colour of the paint.</param>
    /// <returns>The premultiplied 8-bit colour: each channel div255(channel × alpha) of the quantized colour.</returns>
    internal static SpanSource Create(ColorF color)
    {
        Rgba32 rgba = color.ToRgba8();
        return SpanSource.Solid(
            Div255.Multiply(rgba.R, rgba.A),
            Div255.Multiply(rgba.G, rgba.A),
            Div255.Multiply(rgba.B, rgba.A),
            rgba.A);
    }
}
