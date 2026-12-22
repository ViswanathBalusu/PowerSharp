// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;
using PowerSharp.Primitives.Colors;
using PowerSharp.Text.Fonts.Color;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts;

/// <summary>The color glyphs of a face (FR-LYT-334 to FR-LYT-337).</summary>
public sealed partial class FontFace
{
    private readonly Lock _colorLock = new();
    private ColrHolder? _colr;

    /// <summary>Gets a glyph of the <c>COLR</c> table as drawing commands. A glyph of version 1 is preferred over one of version 0.</summary>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="textColor">The color of the text, which layers without a palette color have.</param>
    /// <param name="coordinates">The variation instance.</param>
    /// <param name="cancellationToken">Cancels the reading.</param>
    /// <returns>
    /// The glyph, or <see langword="null"/> when the table has no usable color glyph of that ID. Damaged parts of a glyph and parts beyond
    /// the limits of chapter 12 section 8.2 are left out, and PS1202 is reported to the reporter of the face's load.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not a glyph of the face.</exception>
    public ColorGlyph? GetColorGlyph(ushort glyphId, ColorF textColor, in VariationCoordinates coordinates = default, CancellationToken cancellationToken = default)
    {
        RequireGlyph(glyphId);
        if ((ColorFormats & (ColorGlyphFormats.ColrV0 | ColorGlyphFormats.ColrV1)) == 0 || GetColrTable() is not { } table)
        {
            return null;
        }

        if ((ColorFormats & ColorGlyphFormats.ColrV1) != 0 && ColrV1.Read(table, glyphId, textColor, coordinates, cancellationToken) is { } graph)
        {
            return ColrRecorder.Record(this, ColorGlyphFormats.ColrV1, graph, coordinates, cancellationToken);
        }

        return ColrV0.Read(table, glyphId, textColor) is { } layers
            ? ColrRecorder.Record(this, ColorGlyphFormats.ColrV0, layers, coordinates, cancellationToken)
            : null;
    }

    /// <summary>Gets the picture of a glyph from the <c>sbix</c> or the <c>CBDT</c> table.</summary>
    /// <param name="glyphId">The glyph.</param>
    /// <param name="pixelsPerEm">
    /// The resolution that is needed. The picture comes from the smallest strike that is not smaller, or from the largest one.
    /// </param>
    /// <returns>The picture, or <see langword="null"/> when the face has none of the glyph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not a glyph of the face, or <paramref name="pixelsPerEm"/> is NaN.</exception>
    public ColorGlyphBitmap? GetBitmapGlyph(ushort glyphId, float pixelsPerEm)
    {
        RequireGlyph(glyphId);
        if (float.IsNaN(pixelsPerEm))
        {
            throw new ArgumentOutOfRangeException(nameof(pixelsPerEm), pixelsPerEm, "The resolution must be a number.");
        }

        if ((ColorFormats & ColorGlyphFormats.Sbix) != 0 && _directory.TryGetTable(SbixTag, out ReadOnlyMemory<byte> sbix)
            && SbixTable.Read(sbix, glyphId, GlyphCount, UnitsPerEm, pixelsPerEm) is { } bitmap)
        {
            return bitmap;
        }

        return (ColorFormats & ColorGlyphFormats.Cbdt) != 0 && _directory.TryGetTable(CbdtTag, out ReadOnlyMemory<byte> images)
            && _directory.TryGetTable(CbdtTable.LocationTag, out ReadOnlyMemory<byte> locations)
            ? CbdtTable.Read(locations, images, glyphId, UnitsPerEm, pixelsPerEm)
            : null;
    }

    /// <summary>Gets the document of the <c>SVG</c> table that has a glyph.</summary>
    /// <param name="glyphId">The glyph.</param>
    /// <returns>
    /// The document, plain or compressed with gzip, in which the element with the ID <c>glyph</c> followed by the glyph ID is the glyph; or
    /// <see langword="null"/> when there is none. The font is untrusted and the document is not checked.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="glyphId"/> is not a glyph of the face.</exception>
    public ReadOnlyMemory<byte>? GetSvgGlyphDocument(ushort glyphId)
    {
        RequireGlyph(glyphId);
        return (ColorFormats & ColorGlyphFormats.Svg) != 0 && _directory.TryGetTable(SvgTag, out ReadOnlyMemory<byte> table)
            ? SvgTable.Read(table, glyphId)
            : null;
    }

    /// <summary>Gets the colors of the first palette of the <c>CPAL</c> table, which the documents of the <c>SVG</c> table may use.</summary>
    /// <returns>The colors; empty when the face has no usable palette.</returns>
    public ReadOnlyMemory<ColorF> GetColorPalette()
    {
        return TableDiagnostics.TryOpen(_directory, CpalTable.Tag, _reporter, out ReadOnlyMemory<byte> data, out TableDiagnostics diagnostics)
            && CpalTable.Parse(data.Span, diagnostics) is { } palette
            ? palette.Colors
            : ReadOnlyMemory<ColorF>.Empty;
    }

    private ColrTable? GetColrTable()
    {
        ColrHolder? holder = Volatile.Read(ref _colr);
        if (holder is not null)
        {
            return holder.Table;
        }

        lock (_colorLock)
        {
            // Read under the lock, so that the faults of a damaged table are reported once.
            holder = _colr;
            if (holder is null)
            {
                holder = new ColrHolder(ColrTable.Load(Checked(ColrTable.Tag), _reporter, GlyphCount));
                Volatile.Write(ref _colr, holder);
            }

            return holder.Table;
        }
    }

    private sealed record ColrHolder(ColrTable? Table);
}
