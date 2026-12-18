// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Rendering.Raster.Compositing;

/// <summary>
/// A paint source that produces the premultiplied colours of one row segment (spec 25 section 6.4, FR-RAS-046, FR-RAS-130). The span
/// compositor asks it for the pixels of a run and combines them with the coverage of the run and the surface.
/// </summary>
/// <remarks>
/// <para>
/// <b>Contract.</b> <see cref="Shade"/> writes 8-bit premultiplied RGBA (red, green, blue, alpha in memory order), every colour channel at
/// most the alpha of its pixel, for the pixels (<c>x</c>, <c>y</c>) up to (<c>x</c> + n − 1, <c>y</c>), where n is the length of the
/// destination divided by 4. The value of a pixel depends only on its own device position and on the state of the shader, never on how
/// the run was split into segments, so that every SIMD width and every segmentation gives the same surface (RR-RAS-012). A shader that is
/// asked for a segment never reads or writes outside it. The compositor calls it for segments of at most
/// <see cref="SpanCompositor.MaxShaderSegment"/> pixels, on the thread of the render, one segment after the other.
/// </para>
/// <para>
/// A colour channel above the alpha of its pixel is not a valid premultiplied value; the compositor clamps the result of the
/// composition to 255, deterministically on every path, but the shader is wrong.
/// </para>
/// </remarks>
internal interface ISpanShader
{
    /// <summary>
    /// Gets a value that tells whether every pixel that <see cref="Shade"/> writes has alpha 255. The compositor then writes the pixels of
    /// a full-coverage run straight into the surface (the fill fast path); a shader that cannot promise it returns <see langword="false"/>.
    /// </summary>
    bool IsOpaque { get; }

    /// <summary>Writes the premultiplied pixels of a row segment.</summary>
    /// <param name="x">The device column of the first pixel.</param>
    /// <param name="y">The device row.</param>
    /// <param name="destination">Receives the pixels: 4 bytes each, a whole number of pixels, at most 4 × 1,024 bytes.</param>
    void Shade(int x, int y, Span<byte> destination);
}
