// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts;

/// <summary>A size variant of a glyph in a math construction: the variant glyph and its advance in the direction of stretching.</summary>
public readonly struct FontMathVariant
{
    internal FontMathVariant(ushort glyph, int advance)
    {
        Glyph = glyph;
        Advance = advance;
    }

    /// <summary>Gets the glyph ID of the variant.</summary>
    public ushort Glyph { get; }

    /// <summary>Gets the advance (<c>advanceMeasurement</c>) in font units, measured in the direction of the construction.</summary>
    public int Advance { get; }
}

/// <summary>A part of a glyph assembly, with its lengths in font units, measured in the direction of the construction.</summary>
public readonly struct FontMathPart
{
    internal FontMathPart(ushort glyph, int startConnectorLength, int endConnectorLength, int fullAdvance, bool isExtender)
    {
        Glyph = glyph;
        StartConnectorLength = startConnectorLength;
        EndConnectorLength = endConnectorLength;
        FullAdvance = fullAdvance;
        IsExtender = isExtender;
    }

    /// <summary>Gets the glyph ID of the part.</summary>
    public ushort Glyph { get; }

    /// <summary>Gets the length of the straight connector at the start (the bottom or the left end), in font units.</summary>
    public int StartConnectorLength { get; }

    /// <summary>Gets the length of the straight connector at the end (the top or the right end), in font units.</summary>
    public int EndConnectorLength { get; }

    /// <summary>Gets the full advance of the part, in font units.</summary>
    public int FullAdvance { get; }

    /// <summary>Gets a value indicating whether the part is an extender, which may be repeated or skipped (<c>EXTENDER_FLAG</c>).</summary>
    public bool IsExtender { get; }
}

/// <summary>An assembly of parts that builds a glyph of any size.</summary>
public sealed class FontMathAssembly
{
    internal FontMathAssembly(int italicsCorrection, FontMathPart[] parts)
    {
        ItalicsCorrection = italicsCorrection;
        Parts = parts;
    }

    /// <summary>Gets the italics correction of the assembled glyph, in font units.</summary>
    public int ItalicsCorrection { get; }

    /// <summary>Gets the parts, from bottom to top (vertical constructions) or from left to right (horizontal ones).</summary>
    public IReadOnlyList<FontMathPart> Parts { get; }
}

/// <summary>The construction of a stretchy glyph: its size variants, smallest first, and an optional assembly.</summary>
public sealed class FontMathConstruction
{
    internal FontMathConstruction(FontMathVariant[] variants, FontMathAssembly? assembly)
    {
        Variants = variants;
        Assembly = assembly;
    }

    /// <summary>Gets the size variants, in the order of the font (smallest first).</summary>
    public IReadOnlyList<FontMathVariant> Variants { get; }

    /// <summary>Gets the assembly, or <see langword="null"/> when the glyph has none.</summary>
    public FontMathAssembly? Assembly { get; }
}

/// <summary>The math kerning of one corner of a glyph: kern values for the ranges between correction heights.</summary>
public sealed class FontMathKern
{
    internal FontMathKern(int[] correctionHeights, int[] kernValues)
    {
        CorrectionHeights = correctionHeights;
        KernValues = kernValues;
    }

    /// <summary>Gets the correction heights in font units, from lowest to highest.</summary>
    public IReadOnlyList<int> CorrectionHeights { get; }

    /// <summary>Gets the kern values in font units: one more than the correction heights.</summary>
    public IReadOnlyList<int> KernValues { get; }

    /// <summary>
    /// Gets the kern value that applies at a height: the value of the range that holds it. A height below the first correction height
    /// gets the first value, a height at or above a correction height gets the value after it, and a height at or above the last
    /// correction height gets the last value.
    /// </summary>
    /// <param name="unitsAboveBaseline">The height above the baseline of the glyph, in font units (negative below it).</param>
    /// <returns>The kern value in font units.</returns>
    public int GetKernAt(double unitsAboveBaseline)
    {
        int index = 0;
        while (index < CorrectionHeights.Count && unitsAboveBaseline >= CorrectionHeights[index])
        {
            index++;
        }

        return KernValues[index];
    }
}

/// <summary>
/// The <c>MATH</c> table of a face (OpenType 1.9.1, chapter 12 FR-LYT-021) as the math layout of chapter 19 reads it: constants, glyph
/// information (italics correction, top-accent attachment, extended shapes, math kerning) and variants (size variants and glyph
/// assemblies). All values are in font units (<see cref="FontFace.UnitsPerEm"/> per em) at the default instance of the face; the device
/// tables and variation indexes that a font may attach to the values are not applied, which the specification leaves to the layout engine.
/// The table is validated when the face reads it, and a fault disables only the structure that holds it (PS1202).
/// </summary>
public sealed class FontMathTable
{
    private readonly MathTable _table;

    internal FontMathTable(MathTable table)
    {
        _table = table;
    }

    /// <summary>Gets a value indicating whether the constants are present and valid; when they are not, every constant reads as 0.</summary>
    public bool HasConstants => _table.HasConstants;

    /// <summary>Gets the minimum overlap of connecting glyphs in an assembly, in font units; 0 when the table has no variants.</summary>
    public int MinConnectorOverlap => _table.MinConnectorOverlap;

    /// <summary>Gets a constant of the <c>MathConstants</c> table.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The value in font units; for the three percentage constants the percentage; 0 when the constants are absent.</returns>
    public int GetConstant(MathConstant constant)
    {
        return _table.GetConstant(constant);
    }

    /// <summary>Gets the italics correction of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="value">The correction in font units.</param>
    /// <returns><see langword="true"/> when the glyph has one; the correction is 0 for any other glyph.</returns>
    public bool TryGetItalicsCorrection(ushort glyph, out int value)
    {
        bool found = _table.TryGetItalicsCorrection(glyph, out MathValue record);
        value = found ? record.Value : 0;
        return found;
    }

    /// <summary>Gets the top-accent attachment of a glyph: the horizontal position at which accents are centered.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="value">The attachment point in font units.</param>
    /// <returns><see langword="true"/> when the glyph has one; otherwise the center of its advance applies.</returns>
    public bool TryGetTopAccentAttachment(ushort glyph, out int value)
    {
        bool found = _table.TryGetTopAccentAttachment(glyph, out MathValue record);
        value = found ? record.Value : 0;
        return found;
    }

    /// <summary>Tells whether a glyph is an extended shape: a variant stretched vertically that is positioned by its ink box.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsExtendedShape(ushort glyph)
    {
        return _table.IsExtendedShape(glyph);
    }

    /// <summary>Gets the math kerning of a corner of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="corner">The corner.</param>
    /// <param name="kern">The kerning.</param>
    /// <returns><see langword="true"/> when the glyph has kerning at that corner; the kerning is 0 otherwise.</returns>
    public bool TryGetKern(ushort glyph, MathKernCorner corner, [NotNullWhen(true)] out FontMathKern? kern)
    {
        if (!_table.TryGetKern(glyph, corner, out MathKern source))
        {
            kern = null;
            return false;
        }

        int count = source.HeightCount;
        int[] heights = new int[count];
        int[] values = new int[count + 1];
        for (int i = 0; i < count; i++)
        {
            heights[i] = source.GetCorrectionHeight(i).Value;
        }

        for (int i = 0; i <= count; i++)
        {
            values[i] = source.GetKernValue(i).Value;
        }

        kern = new FontMathKern(heights, values);
        return true;
    }

    /// <summary>Gets the vertical construction (size variants and assembly) of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="construction">The construction.</param>
    /// <returns><see langword="true"/> when the glyph can grow vertically.</returns>
    public bool TryGetVerticalConstruction(ushort glyph, [NotNullWhen(true)] out FontMathConstruction? construction)
    {
        bool found = _table.TryGetVerticalConstruction(glyph, out MathGlyphConstruction source);
        construction = found ? Copy(source) : null;
        return found;
    }

    /// <summary>Gets the horizontal construction (size variants and assembly) of a glyph.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="construction">The construction.</param>
    /// <returns><see langword="true"/> when the glyph can grow horizontally.</returns>
    public bool TryGetHorizontalConstruction(ushort glyph, [NotNullWhen(true)] out FontMathConstruction? construction)
    {
        bool found = _table.TryGetHorizontalConstruction(glyph, out MathGlyphConstruction source);
        construction = found ? Copy(source) : null;
        return found;
    }

    private static FontMathConstruction Copy(MathGlyphConstruction source)
    {
        var variants = new FontMathVariant[source.VariantCount];
        for (int i = 0; i < variants.Length; i++)
        {
            MathGlyphVariant variant = source.GetVariant(i);
            variants[i] = new FontMathVariant(variant.Glyph, variant.AdvanceMeasurement);
        }

        FontMathAssembly? assembly = null;
        if (source.HasAssembly)
        {
            MathGlyphAssembly sourceAssembly = source.Assembly;
            var parts = new FontMathPart[sourceAssembly.PartCount];
            for (int i = 0; i < parts.Length; i++)
            {
                MathGlyphPart part = sourceAssembly.GetPart(i);
                parts[i] = new FontMathPart(part.Glyph, part.StartConnectorLength, part.EndConnectorLength, part.FullAdvance, part.IsExtender);
            }

            assembly = new FontMathAssembly(sourceAssembly.ItalicsCorrection.Value, parts);
        }

        return new FontMathConstruction(variants, assembly);
    }
}
