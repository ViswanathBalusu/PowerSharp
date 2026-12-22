// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Numerics;
using System.Threading;
using PowerSharp.Graphics;
using PowerSharp.Primitives.Colors;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Color;

namespace PowerSharp.Rendering.Text;

/// <summary>A color glyph that can be drawn.</summary>
/// <param name="Format">The font format it comes from.</param>
/// <param name="Content">The drawing commands.</param>
/// <param name="ToEm">The transform from the space of the commands to em units with the y axis up.</param>
internal sealed record ColorGlyphContent(ColorGlyphFormats Format, DisplayList Content, Matrix3x2 ToEm);

/// <summary>What a color glyph depends on.</summary>
/// <param name="Face">The face.</param>
/// <param name="GlyphId">The glyph.</param>
/// <param name="Coordinates">The variation instance.</param>
/// <param name="TextColor">The color of the text.</param>
/// <param name="PixelsPerEm">The resolution for pictures; 0 for a face without them.</param>
internal readonly record struct ColorGlyphKey(FontFace Face, ushort GlyphId, VariationCoordinates Coordinates, ColorF TextColor, int PixelsPerEm);

/// <summary>
/// Picks the format of a color glyph (FR-LYT-338): <c>COLR</c> version 1, version 0, <c>SVG</c>, then a picture. A glyph that has none of
/// them, or none that can be read, is drawn as the outline of the font.
/// </summary>
internal static class ColorGlyphSelector
{
    private const ColorGlyphFormats Pictures = ColorGlyphFormats.Sbix | ColorGlyphFormats.Cbdt;

    // Pictures are chosen for this resolution, which printers and high-resolution screens have.
    private const float PicturePixelsPerInch = 300f;
    private const float PointsPerInch = 72f;

    /// <summary>Makes the key of a glyph.</summary>
    internal static ColorGlyphKey GetKey(FontFace face, ushort glyphId, in VariationCoordinates coordinates, ColorF textColor, float emSize)
    {
        int pixels = (face.ColorFormats & Pictures) == 0 ? 0 : (int)MathF.Ceiling(Math.Clamp(emSize * PicturePixelsPerInch / PointsPerInch, 1f, 65535f));
        return new ColorGlyphKey(face, glyphId, coordinates, textColor, pixels);
    }

    /// <summary>Reads a glyph.</summary>
    /// <returns>The first form of the glyph that draws something, or <see langword="null"/>.</returns>
    internal static ColorGlyphContent? Select(PageBuildState page, in ColorGlyphKey key)
    {
        float scale = 1f / key.Face.UnitsPerEm;
        if (key.Face.GetColorGlyph(key.GlyphId, key.TextColor, key.Coordinates, page.CancellationToken) is { Content.CommandCount: > 0 } glyph)
        {
            return new ColorGlyphContent(glyph.Format, glyph.Content, Matrix3x2.CreateScale(scale));
        }

        return SvgGlyphRenderer.Read(page, key) ?? BitmapGlyphRenderer.Read(page, key);
    }
}

/// <summary>The color glyphs that a session has read. Thread-safe and bounded.</summary>
internal sealed class ColorGlyphCache
{
    private const int Capacity = 4096;

    private readonly ConcurrentDictionary<ColorGlyphKey, Lazy<ColorGlyphContent?>> _glyphs = [];

    /// <summary>Gets the documents of the <c>SVG</c> tables.</summary>
    internal SvgGlyphDocuments Documents { get; } = new();

    /// <summary>Gets a glyph, or <see langword="null"/> when it has no colors of its own.</summary>
    internal ColorGlyphContent? Get(PageBuildState page, ColorGlyphKey key)
    {
        if (!_glyphs.TryGetValue(key, out Lazy<ColorGlyphContent?>? entry))
        {
            entry = new Lazy<ColorGlyphContent?>(() => ColorGlyphSelector.Select(page, key), LazyThreadSafetyMode.ExecutionAndPublication);
            if (_glyphs.Count < Capacity)
            {
                entry = _glyphs.GetOrAdd(key, entry);
            }
        }

        try
        {
            return entry.Value;
        }
        catch (OperationCanceledException)
        {
            // A canceled build must not decide what later builds see.
            _ = _glyphs.TryRemove(key, out _);
            throw;
        }
    }

    /// <summary>Drops everything.</summary>
    internal void Clear()
    {
        _glyphs.Clear();
        Documents.Clear();
    }
}
