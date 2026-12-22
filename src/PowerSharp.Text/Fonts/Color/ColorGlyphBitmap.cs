// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>The picture of a color glyph from a <c>CBDT</c> or <c>sbix</c> table (FR-LYT-337): an encoded image and where it lies.</summary>
/// <remarks>The font is untrusted and the data is not checked: it need not be an image of the expected format.</remarks>
public sealed class ColorGlyphBitmap
{
    internal ColorGlyphBitmap(ColorGlyphFormats format, ReadOnlyMemory<byte> data, int pixelsPerEm, PointF origin, SizeF? size)
    {
        Format = format;
        Data = data;
        PixelsPerEm = pixelsPerEm;
        Origin = origin;
        Size = size;
    }

    /// <summary>Gets the format the picture was read from: <see cref="ColorGlyphFormats.Cbdt"/> or <see cref="ColorGlyphFormats.Sbix"/>.</summary>
    public ColorGlyphFormats Format { get; }

    /// <summary>Gets the image file: PNG for <c>CBDT</c>; PNG, JPEG or TIFF for <c>sbix</c>.</summary>
    public ReadOnlyMemory<byte> Data { get; }

    /// <summary>Gets the size of the strike: the pixels of the image per em.</summary>
    public int PixelsPerEm { get; }

    /// <summary>Gets the lower left corner of the image in font units, y up, from the glyph origin.</summary>
    public PointF Origin { get; }

    /// <summary>Gets the size of the image in font units, or <see langword="null"/> when each of its pixels is one pixel of the strike.</summary>
    public SizeF? Size { get; }
}
