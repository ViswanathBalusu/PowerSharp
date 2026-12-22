// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Graphics;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>A color glyph of a <c>COLR</c> table as drawing commands (FR-LYT-334, FR-LYT-335).</summary>
/// <remarks>Import <see cref="Content"/> with <c>DisplayListBuilder.ImportSubList</c>. The coordinates are font units with the y axis up and the glyph origin at 0, 0.</remarks>
public sealed class ColorGlyph
{
    internal ColorGlyph(ColorGlyphFormats format, DisplayList content, RectangleF bounds)
    {
        Format = format;
        Content = content;
        Bounds = bounds;
    }

    /// <summary>Gets the format the glyph was read from: <see cref="ColorGlyphFormats.ColrV1"/> or <see cref="ColorGlyphFormats.ColrV0"/>.</summary>
    public ColorGlyphFormats Format { get; }

    /// <summary>Gets the drawing commands.</summary>
    public DisplayList Content { get; }

    /// <summary>Gets an area that contains everything the glyph draws; it may be larger than that.</summary>
    public RectangleF Bounds { get; }
}
