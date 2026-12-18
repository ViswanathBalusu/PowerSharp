// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Numerics;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// One Type 0 font of the document (spec 27 FR-PDF-186, FR-PDF-212): a font face at one set of variation coordinates in one embedding mode,
/// its object number and the glyphs that the pages have shown with it so far. <see cref="PdfFontRegistry"/> creates it at the first use of the face.
/// </summary>
/// <remarks>
/// The object number is the one that the resource dictionaries of the pages name; the body, the descendant font, the descriptor and the font
/// program are written at <c>EndDocument</c> by the font body writer, which reads <see cref="GetUsedGlyphs"/> once the last page is done. The set
/// of used glyphs only grows. An instance is not thread-safe.
/// </remarks>
internal sealed class PdfFont
{
    // Glyph IDs are 16-bit CIDs, so a face has at most 65,536 glyphs and the bit set is at most 1,024 words.
    private ulong[]? _bits;
    private int _usedCount;

    internal PdfFont(int index, int objectNumber, IFontFaceRef face, VariationCoordinates variation, PdfFontEmbedding embedding)
    {
        Index = index;
        ObjectNumber = objectNumber;
        Face = face;
        Variation = variation;
        Embedding = embedding;
    }

    /// <summary>Gets the position of the font in the order of first use, from 0; the body writer writes fonts in this order.</summary>
    public int Index { get; }

    /// <summary>Gets the object number of the Type 0 font, allocated at the first use of the face and written at <c>EndDocument</c>.</summary>
    public int ObjectNumber { get; }

    /// <summary>Gets the face of the first use; later uses of an equal face (same font program hash, face index and variation coordinates) share this font. For a variable face at coordinates other than the default it is the static instance that <see cref="PdfFontRegistry"/> made (FR-PDF-211), so the embedders, widths, descriptor and <c>ToUnicode</c> map read the instance.</summary>
    public IFontFaceRef Face { get; }

    /// <summary>Gets the identity of <see cref="Face"/>.</summary>
    public FontFaceIdentity Identity => Face.Identity;

    /// <summary>Gets the location of the variable-font instance, or the default coordinates for a static face (FR-PDF-211).</summary>
    public VariationCoordinates Variation { get; }

    /// <summary>Gets the embedding mode.</summary>
    public PdfFontEmbedding Embedding { get; }

    /// <summary>Gets the number of different glyphs shown so far.</summary>
    public int UsedGlyphCount => _usedCount;

    /// <summary>Tells whether a glyph has been shown with this font.</summary>
    /// <param name="glyphId">The glyph ID in the font program.</param>
    /// <returns><see langword="true"/> when a page shows the glyph.</returns>
    public bool IsUsed(uint glyphId)
    {
        ulong[]? bits = _bits;
        if (bits is null)
        {
            return false;
        }

        uint word = glyphId >> 6;
        return word < (uint)bits.Length && (bits[word] & (1UL << (int)(glyphId & 63))) != 0;
    }

    /// <summary>Gets the glyphs shown so far.</summary>
    /// <returns>The glyph IDs in ascending order, each once; empty when none was shown. Glyph 0 is in the list only if a page shows it.</returns>
    public ushort[] GetUsedGlyphs()
    {
        ulong[]? bits = _bits;
        if (bits is null || _usedCount == 0)
        {
            return [];
        }

        ushort[] glyphs = new ushort[_usedCount];
        int count = 0;
        for (int word = 0; word < bits.Length; word++)
        {
            ulong value = bits[word];
            while (value != 0)
            {
                int bit = BitOperations.TrailingZeroCount(value);
                glyphs[count++] = (ushort)((word << 6) | bit);
                value &= value - 1;
            }
        }

        return glyphs;
    }

    // The caller has checked that the glyph ID is below the glyph count of the face.
    internal void AddGlyph(uint glyphId)
    {
        _bits ??= new ulong[(Face.GlyphCount + 63) >> 6];
        uint word = glyphId >> 6;
        ulong mask = 1UL << (int)(glyphId & 63);
        if ((_bits[word] & mask) == 0)
        {
            _bits[word] |= mask;
            _usedCount++;
        }
    }
}
