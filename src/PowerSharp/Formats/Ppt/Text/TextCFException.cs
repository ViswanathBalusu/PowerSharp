// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats.Ppt.Writer;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>The bits of <c>CFMasks</c> ([MS-PPT] section 2.9.14): which fields a <see cref="TextCFException"/> holds.</summary>
[Flags]
internal enum CFMasks : uint
{
    /// <summary>No field.</summary>
    None = 0,

    /// <summary><c>fontStyle.bold</c> is valid.</summary>
    Bold = 1u << 0,

    /// <summary><c>fontStyle.italic</c> is valid.</summary>
    Italic = 1u << 1,

    /// <summary><c>fontStyle.underline</c> is valid.</summary>
    Underline = 1u << 2,

    /// <summary><c>fontStyle.shadow</c> is valid.</summary>
    Shadow = 1u << 4,

    /// <summary><c>fontStyle.fehint</c> is valid.</summary>
    FarEastHint = 1u << 5,

    /// <summary><c>fontStyle.kumi</c> is valid.</summary>
    Kumi = 1u << 7,

    /// <summary><c>fontStyle.emboss</c> is valid.</summary>
    Emboss = 1u << 9,

    /// <summary><c>fHasStyle</c>: <c>fontStyle</c> holds the run grouping of the PP9 properties.</summary>
    HasStyle = 0xFu << 10,

    /// <summary><c>fontRef</c> exists.</summary>
    Typeface = 1u << 16,

    /// <summary><c>fontSize</c> exists.</summary>
    Size = 1u << 17,

    /// <summary><c>color</c> exists.</summary>
    Color = 1u << 18,

    /// <summary><c>position</c> exists.</summary>
    Position = 1u << 19,

    /// <summary><c>oldEAFontRef</c> exists.</summary>
    OldEastAsianTypeface = 1u << 21,

    /// <summary><c>ansiFontRef</c> exists.</summary>
    AnsiTypeface = 1u << 22,

    /// <summary><c>symbolFontRef</c> exists.</summary>
    SymbolTypeface = 1u << 23,

    /// <summary>The bits any of which makes <c>fontStyle</c> exist.</summary>
    AnyStyle = Bold | Italic | Underline | Shadow | FarEastHint | Kumi | Emboss | HasStyle,
}

/// <summary>A <c>TextCFException</c> ([MS-PPT] section 2.9.13): the character formatting that differs from what the text inherits.</summary>
internal readonly record struct TextCFException
{
    private const int GroupShift = 10;

    /// <summary>Gets which fields are valid.</summary>
    internal CFMasks Masks { get; init; }

    /// <summary>Gets the <c>CFStyle</c>, whose flags have the positions of their mask bits.</summary>
    internal ushort FontStyle { get; init; }

    /// <summary>Gets the Latin font, an index of the font collection.</summary>
    internal ushort FontRef { get; init; }

    /// <summary>Gets the East Asian font.</summary>
    internal ushort OldEastAsianFontRef { get; init; }

    /// <summary>Gets the ANSI font.</summary>
    internal ushort AnsiFontRef { get; init; }

    /// <summary>Gets the symbol font.</summary>
    internal ushort SymbolFontRef { get; init; }

    /// <summary>Gets the size in points.</summary>
    internal short FontSize { get; init; }

    /// <summary>Gets the color.</summary>
    internal ColorIndexStruct Color { get; init; }

    /// <summary>Gets the offset from the baseline in percent.</summary>
    internal short Position { get; init; }

    /// <summary>Gets <c>pp9rt</c>, the run grouping of the PP9 properties.</summary>
    internal int StyleGroup => (FontStyle >> GroupShift) & 0xF;

    /// <summary>Returns whether any of the bits is set.</summary>
    /// <param name="bits">The bits.</param>
    /// <returns><see langword="true"/> when at least one is.</returns>
    internal bool Has(CFMasks bits)
    {
        return (Masks & bits) != 0;
    }

    /// <summary>Returns the value of a style flag, or <see langword="null"/> when the mask does not name it.</summary>
    /// <param name="flag">One of the style bits.</param>
    /// <returns>The value.</returns>
    internal bool? GetStyle(CFMasks flag)
    {
        return Has(flag) ? (FontStyle & (uint)flag) != 0 : null;
    }

    /// <summary>Reads the structure; the caller checks <see cref="TextAtomCursor.IsTruncated"/>.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The values; what the mask does not name is 0.</returns>
    internal static TextCFException Read(ref TextAtomCursor cursor)
    {
        var masks = (CFMasks)cursor.ReadUInt32();
        return new TextCFException
        {
            Masks = masks,
            FontStyle = (masks & CFMasks.AnyStyle) != 0 ? cursor.ReadUInt16() : (ushort)0,
            FontRef = (masks & CFMasks.Typeface) != 0 ? cursor.ReadUInt16() : (ushort)0,
            OldEastAsianFontRef = (masks & CFMasks.OldEastAsianTypeface) != 0 ? cursor.ReadUInt16() : (ushort)0,
            AnsiFontRef = (masks & CFMasks.AnsiTypeface) != 0 ? cursor.ReadUInt16() : (ushort)0,
            SymbolFontRef = (masks & CFMasks.SymbolTypeface) != 0 ? cursor.ReadUInt16() : (ushort)0,
            FontSize = (masks & CFMasks.Size) != 0 ? cursor.ReadInt16() : (short)0,
            Color = (masks & CFMasks.Color) != 0 ? ColorIndexStruct.Read(ref cursor) : default,
            Position = (masks & CFMasks.Position) != 0 ? cursor.ReadInt16() : (short)0,
        };
    }

    /// <summary>Writes the structure into the open atom: the masks and the fields that they name, in the order of <see cref="Read"/>.</summary>
    /// <param name="writer">The writer.</param>
    internal void Write(RecordWriter writer)
    {
        writer.WriteUInt32((uint)Masks);
        WriteUInt16(writer, CFMasks.AnyStyle, FontStyle);
        WriteUInt16(writer, CFMasks.Typeface, FontRef);
        WriteUInt16(writer, CFMasks.OldEastAsianTypeface, OldEastAsianFontRef);
        WriteUInt16(writer, CFMasks.AnsiTypeface, AnsiFontRef);
        WriteUInt16(writer, CFMasks.SymbolTypeface, SymbolFontRef);
        WriteUInt16(writer, CFMasks.Size, unchecked((ushort)FontSize));
        if (Has(CFMasks.Color))
        {
            Color.Write(writer);
        }

        WriteUInt16(writer, CFMasks.Position, unchecked((ushort)Position));
    }

    private void WriteUInt16(RecordWriter writer, CFMasks bits, ushort value)
    {
        if (Has(bits))
        {
            writer.WriteUInt16(value);
        }
    }
}
