// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Rendering.Equations.Layout;

/// <summary>A size variant of a stretchy glyph at a font size.</summary>
/// <param name="Glyph">The glyph ID of the variant.</param>
/// <param name="Advance">The advance in the direction of stretching, in points.</param>
internal readonly record struct MathVariant(ushort Glyph, float Advance);

/// <summary>A part of a glyph assembly at a font size, with every length in points in the direction of stretching.</summary>
/// <param name="Glyph">The glyph ID of the part.</param>
/// <param name="StartConnectorLength">The connector length at the start (bottom or left), in points.</param>
/// <param name="EndConnectorLength">The connector length at the end (top or right), in points.</param>
/// <param name="FullAdvance">The full advance of the part, in points.</param>
/// <param name="IsExtender">Whether the part may be repeated or skipped.</param>
internal readonly record struct MathAssemblyPart(ushort Glyph, float StartConnectorLength, float EndConnectorLength, float FullAdvance, bool IsExtender);

/// <summary>An assembly of parts at a font size.</summary>
/// <param name="ItalicsCorrection">The italics correction of the assembled glyph, in points.</param>
/// <param name="MinConnectorOverlap">The minimum overlap of connecting parts (<c>minConnectorOverlap</c> of the face), in points.</param>
/// <param name="Parts">The parts, from bottom to top (vertical) or left to right (horizontal).</param>
internal sealed record MathAssembly(float ItalicsCorrection, float MinConnectorOverlap, MathAssemblyPart[] Parts);

/// <summary>The construction of a stretchy glyph at a font size: its size variants, smallest first, and an optional assembly.</summary>
/// <param name="Variants">The size variants in the order of the font.</param>
/// <param name="Assembly">The assembly, or <see langword="null"/>.</param>
internal sealed record MathConstruction(MathVariant[] Variants, MathAssembly? Assembly);

/// <summary>
/// The data of the <c>MATH</c> table of one face for the math layout of chapter 19 (FR-MTH-180, FR-LYT-021; T19.12.01), read through the
/// <see cref="FontMathTable"/> of the face (chapter 12) and scaled to the size of the text it is asked for: constants, italics
/// corrections, top-accent attachments, extended-shape flags, math kerning and vertical and horizontal constructions.
/// </summary>
/// <remarks>
/// <para>
/// Lengths are in points: a value of the font in font units times the font size over <see cref="UnitsPerEm"/>. The three percentage
/// constants (<see cref="MathConstant.ScriptPercentScaleDown"/>, <see cref="MathConstant.ScriptScriptPercentScaleDown"/> and
/// <see cref="MathConstant.RadicalDegreeBottomRaisePercent"/>) are not lengths and are never scaled. A glyph without an entry in a
/// structure reads as no correction (0), the center of its advance for accents, no kerning, and no construction, as the table says.
/// </para>
/// <para>
/// The data is immutable and thread-safe. Faults of the table (PS1202) were reported when the face read it; a face without a usable
/// table has no <see cref="MathFontData"/>, and the font selection of FR-MTH-181 falls back from there. Device tables and variation
/// indexes of the values are not applied (they are corrections for display sizes that the layout engine may ignore).
/// </para>
/// </remarks>
internal sealed class MathFontData
{
    private readonly FontMathTable _table;

    private MathFontData(FontFace face, FontMathTable table)
    {
        Face = face;
        _table = table;
        UnitsPerEm = face.UnitsPerEm;
    }

    /// <summary>Gets the face the data belongs to.</summary>
    public FontFace Face { get; }

    /// <summary>Gets the number of font units per em of the face.</summary>
    public int UnitsPerEm { get; }

    /// <summary>Gets a value indicating whether the <c>MathConstants</c> table is present and valid; when it is not, every constant reads as 0.</summary>
    public bool HasConstants => _table.HasConstants;

    /// <summary>Gets the data of a face.</summary>
    /// <param name="face">The face.</param>
    /// <returns>The data, or <see langword="null"/> when the face has no usable <c>MATH</c> table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public static MathFontData? Create(FontFace face)
    {
        ArgumentNullException.ThrowIfNull(face);
        FontMathTable? table = face.GetMathTable();
        return table is null ? null : new MathFontData(face, table);
    }

    /// <summary>Tells whether a constant is a percentage, which scaling leaves alone.</summary>
    /// <param name="constant">The constant.</param>
    /// <returns><see langword="true"/> for the three percentage constants.</returns>
    public static bool IsPercentage(MathConstant constant)
    {
        return constant is MathConstant.ScriptPercentScaleDown or MathConstant.ScriptScriptPercentScaleDown or MathConstant.RadicalDegreeBottomRaisePercent;
    }

    /// <summary>Gets the factor that turns font units into points at a size.</summary>
    /// <param name="fontSize">The font size in points, 0 or more and finite.</param>
    /// <returns>The size over <see cref="UnitsPerEm"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public float GetScale(float fontSize)
    {
        if (!float.IsFinite(fontSize) || fontSize < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(fontSize), fontSize, "The font size must be finite and not negative.");
        }

        return fontSize / UnitsPerEm;
    }

    /// <summary>Gets a constant as the font stores it, in font units (the percentage constants in percent).</summary>
    /// <param name="constant">The constant.</param>
    /// <returns>The value; 0 when the constants are absent.</returns>
    public int GetRawConstant(MathConstant constant)
    {
        return _table.GetConstant(constant);
    }

    /// <summary>Gets a constant scaled to a font size.</summary>
    /// <param name="constant">The constant.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The value in points; for the percentage constants (see <see cref="IsPercentage"/>) the percentage, unscaled; 0 when the constants are absent.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public float GetConstant(MathConstant constant, float fontSize)
    {
        float scale = GetScale(fontSize);
        int value = _table.GetConstant(constant);
        return IsPercentage(constant) ? value : value * scale;
    }

    /// <summary>Gets the minimum overlap of connecting parts of an assembly at a font size.</summary>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The overlap in points.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public float GetMinConnectorOverlap(float fontSize)
    {
        return _table.MinConnectorOverlap * GetScale(fontSize);
    }

    /// <summary>Gets the italics correction of a glyph at a font size.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The correction in points; 0 for a glyph without one.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public float GetItalicsCorrection(ushort glyph, float fontSize)
    {
        float scale = GetScale(fontSize);
        return _table.TryGetItalicsCorrection(glyph, out int value) ? value * scale : 0;
    }

    /// <summary>Gets the top-accent attachment of a glyph at a font size.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <param name="attachment">The horizontal position of the attachment point from the origin of the glyph, in points.</param>
    /// <returns><see langword="true"/> when the glyph has one; otherwise accents center over the advance of the glyph.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public bool TryGetTopAccentAttachment(ushort glyph, float fontSize, out float attachment)
    {
        float scale = GetScale(fontSize);
        bool found = _table.TryGetTopAccentAttachment(glyph, out int value);
        attachment = found ? value * scale : 0;
        return found;
    }

    /// <summary>Tells whether a glyph is an extended shape, which neighbours position by its ink box.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <returns><see langword="true"/> when it is.</returns>
    public bool IsExtendedShape(ushort glyph)
    {
        return _table.IsExtendedShape(glyph);
    }

    /// <summary>Gets the math kerning of a corner of a glyph at a height.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="corner">The corner.</param>
    /// <param name="height">The height above the baseline of the glyph, in points (negative below it).</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>
    /// The kern in points (negative moves the neighbour closer): the value of the range that holds the height, which is the first range
    /// below the first correction height and the last range at or above the last one; 0 for a glyph without kerning at that corner.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public float GetKern(ushort glyph, MathKernCorner corner, float height, float fontSize)
    {
        float scale = GetScale(fontSize);
        if (scale == 0 || !float.IsFinite(height) || !_table.TryGetKern(glyph, corner, out FontMathKern? kern))
        {
            return 0;
        }

        // The height is converted in double precision, so that a height that is exactly a correction height lands on it.
        return kern.GetKernAt(height * (double)UnitsPerEm / fontSize) * scale;
    }

    /// <summary>Gets the vertical construction of a glyph at a font size.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The construction, or <see langword="null"/> when the glyph cannot grow vertically.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public MathConstruction? GetVerticalConstruction(ushort glyph, float fontSize)
    {
        float scale = GetScale(fontSize);
        return _table.TryGetVerticalConstruction(glyph, out FontMathConstruction? source) ? Scale(source, scale) : null;
    }

    /// <summary>Gets the horizontal construction of a glyph at a font size.</summary>
    /// <param name="glyph">The glyph ID.</param>
    /// <param name="fontSize">The font size in points.</param>
    /// <returns>The construction, or <see langword="null"/> when the glyph cannot grow horizontally.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fontSize"/> is negative, infinite or not a number.</exception>
    public MathConstruction? GetHorizontalConstruction(ushort glyph, float fontSize)
    {
        float scale = GetScale(fontSize);
        return _table.TryGetHorizontalConstruction(glyph, out FontMathConstruction? source) ? Scale(source, scale) : null;
    }

    private MathConstruction Scale(FontMathConstruction source, float scale)
    {
        var variants = new MathVariant[source.Variants.Count];
        for (int i = 0; i < variants.Length; i++)
        {
            variants[i] = new MathVariant(source.Variants[i].Glyph, source.Variants[i].Advance * scale);
        }

        MathAssembly? assembly = null;
        if (source.Assembly is { } sourceAssembly)
        {
            var parts = new MathAssemblyPart[sourceAssembly.Parts.Count];
            for (int i = 0; i < parts.Length; i++)
            {
                FontMathPart part = sourceAssembly.Parts[i];
                parts[i] = new MathAssemblyPart(part.Glyph, part.StartConnectorLength * scale, part.EndConnectorLength * scale, part.FullAdvance * scale, part.IsExtender);
            }

            assembly = new MathAssembly(sourceAssembly.ItalicsCorrection * scale, _table.MinConnectorOverlap * scale, parts);
        }

        return new MathConstruction(variants, assembly);
    }
}
