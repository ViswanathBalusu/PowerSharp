// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>The values of a font descriptor (ISO 32000-2 Table 120), in thousandths of an em where they are distances.</summary>
/// <param name="Flags"><c>/Flags</c>.</param>
/// <param name="XMin">The left of <c>/FontBBox</c>.</param>
/// <param name="YMin">The bottom of <c>/FontBBox</c>.</param>
/// <param name="XMax">The right of <c>/FontBBox</c>.</param>
/// <param name="YMax">The top of <c>/FontBBox</c>.</param>
/// <param name="ItalicAngle"><c>/ItalicAngle</c>: degrees counter-clockwise from the vertical, negative for a font that leans to the right.</param>
/// <param name="Ascent"><c>/Ascent</c>: above the baseline.</param>
/// <param name="Descent"><c>/Descent</c>: below the baseline, not positive.</param>
/// <param name="CapHeight"><c>/CapHeight</c>.</param>
/// <param name="StemV"><c>/StemV</c>: the thickness of the dominant vertical stems.</param>
internal readonly record struct FontDescriptorValues(int Flags, int XMin, int YMin, int XMax, int YMax, double ItalicAngle, int Ascent, int Descent, int CapHeight, int StemV);

/// <summary>
/// Builds and writes font descriptors (spec 27 FR-PDF-188; ISO 32000-2 section 9.8): the flags, the box, the italic angle, the ascent, the
/// descent, the cap height and <c>/StemV</c> of a face, with the same rules for every font that the exporter writes.
/// </summary>
/// <remarks>
/// <para>
/// <b>Flags.</b> Symbolic (4) for the glyphs of a CIDFont, whose codes are glyph IDs and not characters of a standard encoding; Nonsymbolic (32)
/// for a simple font in WinAnsi encoding. FixedPitch (1) comes from <c>post</c> <c>isFixedPitch</c>; Serif (2) from the class of <c>OS/2</c>
/// <c>sFamilyClass</c> (oldstyle, transitional, modern, Clarendon, slab and freeform serifs) or, for the class 0 that classifies nothing, from the
/// PANOSE serif style; Italic (64) from <c>OS/2</c> <c>fsSelection</c>, <c>head</c> <c>macStyle</c> or a <c>post</c> italic angle that is not 0.
/// </para>
/// <para>
/// <b>Metrics.</b> The ascent and descent are those of <c>hhea</c> (at the instance for a variable font), the descent never positive. The cap
/// height is <c>OS/2</c> <c>sCapHeight</c> when the table has one and 70% of the ascent otherwise; it is not derived from glyph outlines, so the
/// value does not depend on which glyphs a document shows. The box is the <c>head</c> box of the whole font, also for a subset, which it contains;
/// a font without a usable box (missing or of no area) gets the em box from the descent to the ascent.
/// </para>
/// <para>
/// <b>StemV.</b> The weight table of section 6.9: see <see cref="GetStemV"/>.
/// </para>
/// </remarks>
internal static class FontDescriptorBuilder
{
    /// <summary>The flag of a font whose glyphs all have one advance.</summary>
    public const int FixedPitchFlag = 1;

    /// <summary>The flag of a font whose glyphs have serifs.</summary>
    public const int SerifFlag = 2;

    /// <summary>The flag of a font that uses glyphs outside the standard Latin character set; set for every CIDFont.</summary>
    public const int SymbolicFlag = 4;

    /// <summary>The flag of a font that uses the standard Latin character set; set for a simple font in WinAnsi encoding.</summary>
    public const int NonsymbolicFlag = 32;

    /// <summary>The flag of an italic font.</summary>
    public const int ItalicFlag = 64;

    private const int GlyphSpaceUnits = 1000;
    private const int WeightClassStep = 100;
    private const int HeadBoxOffset = 36;
    private const int HeadMinLength = 44;
    private const int Os2FamilyClassOffset = 30;
    private const int Os2PanoseOffset = 32;
    private const int Os2CapHeightOffset = 88;
    private const int Os2Version2Length = 90;
    private const int Os2CapHeightVersion = 2;

    // StemV by usWeightClass 100, 200, ... 900 (section 6.9): 80 for Regular and 140 for Bold, the stem widths that the Adobe font metrics of
    // Helvetica and Times give, 10 per class below Regular and 20 per class above it.
    private static ReadOnlySpan<int> StemVByWeightClass => [50, 60, 70, 80, 100, 120, 140, 160, 180];

    /// <summary>Gets <c>/StemV</c> for a weight (FR-PDF-188): the nearest class of 100, halves up, clamped to 100 to 900, looked up in a fixed table.</summary>
    /// <param name="weightClass"><c>OS/2</c> <c>usWeightClass</c>, 1 to 1000.</param>
    /// <returns>50, 60, 70, 80, 100, 120, 140, 160 or 180 for the classes 100 to 900.</returns>
    public static int GetStemV(int weightClass)
    {
        int nearest = (Math.Max(weightClass, 0) + (WeightClassStep / 2)) / WeightClassStep;
        return StemVByWeightClass[Math.Clamp(nearest, 1, StemVByWeightClass.Length) - 1];
    }

    /// <summary>Takes the values of a descriptor from a face.</summary>
    /// <param name="face">The face; for a subset or a converted program, the face of the source font, which has the whole <c>OS/2</c>, <c>head</c> and <c>hhea</c>.</param>
    /// <param name="variation">The variation coordinates of the instance; the default for a static face.</param>
    /// <param name="symbolic"><see langword="true"/> for a CIDFont (the Symbolic flag); <see langword="false"/> for a simple font in WinAnsi encoding (the Nonsymbolic flag).</param>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public static FontDescriptorValues Describe(FontFace face, in VariationCoordinates variation, bool symbolic = true)
    {
        ArgumentNullException.ThrowIfNull(face);
        FontMetrics metrics = face.GetMetrics(variation);
        int unitsPerEm = face.UnitsPerEm;
        ReadOnlySpan<byte> os2 = face.GetTable(OpenTypeTag.Create("OS/2")).Span;
        ReadOnlySpan<byte> head = face.GetTable(OpenTypeTag.Create("head")).Span;

        int ascent = WidthArrayBuilder.ScaleToGlyphSpace(metrics.Ascender, unitsPerEm);
        int descent = WidthArrayBuilder.ScaleToGlyphSpace(Math.Min(metrics.Descender, 0), unitsPerEm);
        bool hasCapHeight = os2.Length >= Os2Version2Length
            && BinaryPrimitives.ReadUInt16BigEndian(os2) >= Os2CapHeightVersion
            && BinaryPrimitives.ReadInt16BigEndian(os2[Os2CapHeightOffset..]) > 0
            && metrics.CapHeight > 0;
        int capHeight = hasCapHeight
            ? WidthArrayBuilder.ScaleToGlyphSpace(metrics.CapHeight, unitsPerEm)
            : RoundDivide((long)ascent * 7, 10);
        double italicAngle = Math.Round(metrics.ItalicAngle.Degrees, 3, MidpointRounding.AwayFromZero);

        int flags = symbolic ? SymbolicFlag : NonsymbolicFlag;
        if (metrics.IsFixedPitch)
        {
            flags |= FixedPitchFlag;
        }

        if (IsSerif(os2))
        {
            flags |= SerifFlag;
        }

        if (face.IsItalic || italicAngle != 0)
        {
            flags |= ItalicFlag;
        }

        (int xMin, int yMin, int xMax, int yMax) = ReadBox(head, unitsPerEm) ?? (0, descent, GlyphSpaceUnits, ascent);
        return new FontDescriptorValues(flags, xMin, yMin, xMax, yMax, italicAngle, ascent, descent, capHeight, GetStemV(face.Weight));
    }

    /// <summary>Writes a font descriptor dictionary.</summary>
    /// <param name="values">The writer, at the place of a value.</param>
    /// <param name="fontName">The <c>/FontName</c>, the <c>/BaseFont</c> of the font, without the solidus.</param>
    /// <param name="descriptor">The values.</param>
    /// <param name="fontFileKey">The key of the font program, <c>FontFile2</c> or <c>FontFile3</c>; empty for a font without a program.</param>
    /// <param name="fontFile">The object number of the font program; ignored when <paramref name="fontFileKey"/> is empty.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void Write(PdfValueWriter values, string fontName, in FontDescriptorValues descriptor, ReadOnlySpan<byte> fontFileKey = default, int fontFile = 0)
    {
        ArgumentNullException.ThrowIfNull(values);
        values.BeginDictionary();
        WriteEntries(values, fontName, descriptor, fontFileKey, fontFile);
        values.EndDictionary();
    }

    /// <summary>
    /// Writes the entries of a font descriptor into a dictionary that the caller has opened, in the order <c>/Type</c>, <c>/FontName</c>,
    /// <c>/Flags</c>, <c>/FontBBox</c>, <c>/ItalicAngle</c>, <c>/Ascent</c>, <c>/Descent</c>, <c>/CapHeight</c>, <c>/StemV</c> and the font file; the
    /// caller may add entries (<c>/CIDSet</c>) and closes the dictionary.
    /// </summary>
    /// <param name="values">The writer, inside the dictionary.</param>
    /// <param name="fontName">The <c>/FontName</c>, the <c>/BaseFont</c> of the font, without the solidus.</param>
    /// <param name="descriptor">The values.</param>
    /// <param name="fontFileKey">The key of the font program, <c>FontFile2</c> or <c>FontFile3</c>; empty for a font without a program.</param>
    /// <param name="fontFile">The object number of the font program; ignored when <paramref name="fontFileKey"/> is empty.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static void WriteEntries(PdfValueWriter values, string fontName, in FontDescriptorValues descriptor, ReadOnlySpan<byte> fontFileKey = default, int fontFile = 0)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(fontName);
        values.WriteName("Type"u8);
        values.WriteName("FontDescriptor"u8);
        values.WriteName("FontName"u8);
        values.WriteName(fontName);
        values.WriteName("Flags"u8);
        values.WriteInteger(descriptor.Flags);
        values.WriteName("FontBBox"u8);
        values.BeginArray();
        values.WriteInteger(descriptor.XMin);
        values.WriteInteger(descriptor.YMin);
        values.WriteInteger(descriptor.XMax);
        values.WriteInteger(descriptor.YMax);
        values.EndArray();
        values.WriteName("ItalicAngle"u8);
        values.WriteReal(descriptor.ItalicAngle);
        values.WriteName("Ascent"u8);
        values.WriteInteger(descriptor.Ascent);
        values.WriteName("Descent"u8);
        values.WriteInteger(descriptor.Descent);
        values.WriteName("CapHeight"u8);
        values.WriteInteger(descriptor.CapHeight);
        values.WriteName("StemV"u8);
        values.WriteInteger(descriptor.StemV);
        if (!fontFileKey.IsEmpty)
        {
            values.WriteName(fontFileKey);
            values.WriteReference(fontFile);
        }
    }

    // Classes 1 to 5 and 7 of sFamilyClass are the serif designs (oldstyle, transitional, modern, Clarendon, slab, freeform); class 0 leaves it to
    // PANOSE, whose serif styles 2 to 10 are the serifed ones.
    private static bool IsSerif(ReadOnlySpan<byte> os2)
    {
        if (os2.Length <= Os2FamilyClassOffset)
        {
            return false;
        }

        byte familyClass = os2[Os2FamilyClassOffset];
        if (familyClass != 0)
        {
            return familyClass is (>= 1 and <= 5) or 7;
        }

        const int SerifFamilyType = 2;
        return os2.Length > Os2PanoseOffset + 1 && os2[Os2PanoseOffset] == SerifFamilyType && os2[Os2PanoseOffset + 1] is >= 2 and <= 10;
    }

    // The box of head, scaled outward to whole thousandths; null when the table is short or the box is empty or inverted.
    private static (int XMin, int YMin, int XMax, int YMax)? ReadBox(ReadOnlySpan<byte> head, int unitsPerEm)
    {
        if (head.Length < HeadMinLength)
        {
            return null;
        }

        int xMin = BinaryPrimitives.ReadInt16BigEndian(head[HeadBoxOffset..]);
        int yMin = BinaryPrimitives.ReadInt16BigEndian(head[(HeadBoxOffset + 2)..]);
        int xMax = BinaryPrimitives.ReadInt16BigEndian(head[(HeadBoxOffset + 4)..]);
        int yMax = BinaryPrimitives.ReadInt16BigEndian(head[(HeadBoxOffset + 6)..]);
        if (xMax <= xMin || yMax <= yMin)
        {
            return null;
        }

        return (FloorScaled(xMin, unitsPerEm), FloorScaled(yMin, unitsPerEm), -FloorScaled(-xMax, unitsPerEm), -FloorScaled(-yMax, unitsPerEm));
    }

    // numerator / denominator rounded to the nearest integer, halves away from zero; the denominator is positive.
    private static int RoundDivide(long numerator, long denominator)
    {
        long half = denominator / 2;
        return (int)(numerator >= 0 ? (numerator + half) / denominator : -((-numerator + half) / denominator));
    }

    // floor(value * 1000 / unitsPerEm) for any sign.
    private static int FloorScaled(int value, int unitsPerEm)
    {
        return (int)Math.DivRem((long)value * GlyphSpaceUnits, unitsPerEm, out long remainder) - (remainder < 0 ? 1 : 0);
    }
}
