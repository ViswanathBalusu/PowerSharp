// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using PowerSharp.Formats.Ppt.Writer;

namespace PowerSharp.Formats.Ppt.Text;

/// <summary>The bits of <c>PFMasks</c> ([MS-PPT] section 2.9.21): which fields a <see cref="TextPFException"/> holds.</summary>
[Flags]
internal enum PFMasks : uint
{
    /// <summary>No field.</summary>
    None = 0,

    /// <summary><c>bulletFlags.fHasBullet</c> is valid.</summary>
    HasBullet = 1u << 0,

    /// <summary><c>bulletFlags.fBulletHasFont</c> is valid.</summary>
    BulletHasFont = 1u << 1,

    /// <summary><c>bulletFlags.fBulletHasColor</c> is valid.</summary>
    BulletHasColor = 1u << 2,

    /// <summary><c>bulletFlags.fBulletHasSize</c> is valid.</summary>
    BulletHasSize = 1u << 3,

    /// <summary><c>bulletFontRef</c> exists.</summary>
    BulletFont = 1u << 4,

    /// <summary><c>bulletColor</c> exists.</summary>
    BulletColor = 1u << 5,

    /// <summary><c>bulletSize</c> exists.</summary>
    BulletSize = 1u << 6,

    /// <summary><c>bulletChar</c> exists.</summary>
    BulletChar = 1u << 7,

    /// <summary><c>leftMargin</c> exists.</summary>
    LeftMargin = 1u << 8,

    /// <summary><c>indent</c> exists.</summary>
    Indent = 1u << 10,

    /// <summary><c>textAlignment</c> exists.</summary>
    Align = 1u << 11,

    /// <summary><c>lineSpacing</c> exists.</summary>
    LineSpacing = 1u << 12,

    /// <summary><c>spaceBefore</c> exists.</summary>
    SpaceBefore = 1u << 13,

    /// <summary><c>spaceAfter</c> exists.</summary>
    SpaceAfter = 1u << 14,

    /// <summary><c>defaultTabSize</c> exists.</summary>
    DefaultTabSize = 1u << 15,

    /// <summary><c>fontAlign</c> exists.</summary>
    FontAlign = 1u << 16,

    /// <summary><c>wrapFlags.charWrap</c> is valid.</summary>
    CharWrap = 1u << 17,

    /// <summary><c>wrapFlags.wordWrap</c> is valid.</summary>
    WordWrap = 1u << 18,

    /// <summary><c>wrapFlags.overflow</c> is valid.</summary>
    Overflow = 1u << 19,

    /// <summary><c>tabStops</c> exists.</summary>
    TabStops = 1u << 20,

    /// <summary><c>textDirection</c> exists.</summary>
    TextDirection = 1u << 21,

    /// <summary>The bits any of which makes <c>bulletFlags</c> exist.</summary>
    AnyBulletFlag = HasBullet | BulletHasFont | BulletHasColor | BulletHasSize,

    /// <summary>The bits any of which makes <c>wrapFlags</c> exist.</summary>
    AnyWrapFlag = CharWrap | WordWrap | Overflow,
}

/// <summary>A <c>ColorIndexStruct</c>: a color of the scheme, or an sRGB color when <paramref name="Index"/> is 0xFE.</summary>
/// <param name="Red">The red component.</param>
/// <param name="Green">The green component.</param>
/// <param name="Blue">The blue component.</param>
/// <param name="Index">The index: 0 to 7 a slot of the scheme, 0xFE sRGB, 0xFF undefined.</param>
internal readonly record struct ColorIndexStruct(byte Red, byte Green, byte Blue, byte Index)
{
    /// <summary>The index of an sRGB color.</summary>
    internal const byte SRgb = 0xFE;

    /// <summary>The index of a color that is not defined.</summary>
    internal const byte Undefined = 0xFF;

    internal static ColorIndexStruct Read(ref TextAtomCursor cursor)
    {
        return new ColorIndexStruct(cursor.ReadByte(), cursor.ReadByte(), cursor.ReadByte(), cursor.ReadByte());
    }

    /// <summary>Writes the structure into the open atom.</summary>
    /// <param name="writer">The writer.</param>
    internal void Write(RecordWriter writer)
    {
        writer.Write([Red, Green, Blue, Index]);
    }
}

/// <summary>A <c>TabStop</c>.</summary>
/// <param name="Position">The position in master units.</param>
/// <param name="Type">The <c>TextTabTypeEnum</c> value.</param>
internal readonly record struct PptTabStop(short Position, ushort Type)
{
    /// <summary>Reads a <c>TabStops</c> structure; its size is bounded by the bytes that are there.</summary>
    internal static PptTabStop[] ReadAll(ref TextAtomCursor cursor)
    {
        int count = Math.Min(cursor.ReadUInt16(), cursor.Remaining / 4);
        if (count == 0)
        {
            return [];
        }

        var tabs = new PptTabStop[count];
        for (int i = 0; i < count; i++)
        {
            tabs[i] = new PptTabStop(cursor.ReadInt16(), cursor.ReadUInt16());
        }

        return tabs;
    }

    /// <summary>Writes the count and the tab stops into the open atom.</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="tabs">The tab stops, at most 65,535 of them.</param>
    internal static void WriteAll(RecordWriter writer, IReadOnlyList<PptTabStop> tabs)
    {
        writer.WriteUInt16((ushort)tabs.Count);
        foreach (PptTabStop tab in tabs)
        {
            writer.WriteInt16(tab.Position);
            writer.WriteUInt16(tab.Type);
        }
    }
}

/// <summary>A <c>TextPFException</c> ([MS-PPT] section 2.9.20): the paragraph formatting that differs from what the text inherits.</summary>
internal readonly record struct TextPFException
{
    private const int BulletIsOn = 1;
    private const int BulletHasOwnFont = 2;
    private const int BulletHasOwnColor = 4;
    private const int BulletHasOwnSize = 8;

    /// <summary>Gets which fields are valid.</summary>
    internal PFMasks Masks { get; init; }

    /// <summary>Gets the <c>BulletFlags</c>.</summary>
    internal ushort BulletFlags { get; init; }

    /// <summary>Gets the bullet character.</summary>
    internal char BulletChar { get; init; }

    /// <summary>Gets the font of the bullet, an index of the font collection.</summary>
    internal ushort BulletFontRef { get; init; }

    /// <summary>Gets the size of the bullet: positive a percentage, negative points.</summary>
    internal short BulletSize { get; init; }

    /// <summary>Gets the color of the bullet.</summary>
    internal ColorIndexStruct BulletColor { get; init; }

    /// <summary>Gets the <c>TextAlignmentEnum</c> value.</summary>
    internal ushort Alignment { get; init; }

    /// <summary>Gets the line spacing: not negative a percentage, negative master units.</summary>
    internal short LineSpacing { get; init; }

    /// <summary>Gets the space before, with the sign convention of <see cref="LineSpacing"/>.</summary>
    internal short SpaceBefore { get; init; }

    /// <summary>Gets the space after, with the sign convention of <see cref="LineSpacing"/>.</summary>
    internal short SpaceAfter { get; init; }

    /// <summary>Gets the left margin in master units.</summary>
    internal short LeftMargin { get; init; }

    /// <summary>Gets the position of the first line in master units, from the same origin as <see cref="LeftMargin"/>.</summary>
    internal short Indent { get; init; }

    /// <summary>Gets the default tab size in master units.</summary>
    internal ushort DefaultTabSize { get; init; }

    /// <summary>Gets the tab stops, or <see langword="null"/>.</summary>
    internal PptTabStop[]? TabStops { get; init; }

    /// <summary>Gets the <c>TextFontAlignmentEnum</c> value.</summary>
    internal ushort FontAlign { get; init; }

    /// <summary>Gets the <c>PFWrapFlags</c>.</summary>
    internal ushort WrapFlags { get; init; }

    /// <summary>Gets the <c>TextDirectionEnum</c> value.</summary>
    internal ushort TextDirection { get; init; }

    /// <summary>Gets <c>fHasBullet</c>.</summary>
    internal bool IsBulletOn => (BulletFlags & BulletIsOn) != 0;

    /// <summary>Gets <c>fBulletHasFont</c>.</summary>
    internal bool IsBulletFontOwn => (BulletFlags & BulletHasOwnFont) != 0;

    /// <summary>Gets <c>fBulletHasColor</c>.</summary>
    internal bool IsBulletColorOwn => (BulletFlags & BulletHasOwnColor) != 0;

    /// <summary>Gets <c>fBulletHasSize</c>.</summary>
    internal bool IsBulletSizeOwn => (BulletFlags & BulletHasOwnSize) != 0;

    /// <summary>Returns whether any of the bits is set.</summary>
    /// <param name="bits">The bits.</param>
    /// <returns><see langword="true"/> when at least one is.</returns>
    internal bool Has(PFMasks bits)
    {
        return (Masks & bits) != 0;
    }

    /// <summary>Reads the structure; the caller checks <see cref="TextAtomCursor.IsTruncated"/>.</summary>
    /// <param name="cursor">The cursor.</param>
    /// <returns>The values; what the mask does not name is 0.</returns>
    internal static TextPFException Read(ref TextAtomCursor cursor)
    {
        var masks = (PFMasks)cursor.ReadUInt32();

        // Object initializers evaluate in order, which is the order of the fields in the file.
        return new TextPFException
        {
            Masks = masks,
            BulletFlags = (masks & PFMasks.AnyBulletFlag) != 0 ? cursor.ReadUInt16() : (ushort)0,
            BulletChar = (masks & PFMasks.BulletChar) != 0 ? (char)cursor.ReadUInt16() : '\0',
            BulletFontRef = (masks & PFMasks.BulletFont) != 0 ? cursor.ReadUInt16() : (ushort)0,
            BulletSize = (masks & PFMasks.BulletSize) != 0 ? cursor.ReadInt16() : (short)0,
            BulletColor = (masks & PFMasks.BulletColor) != 0 ? ColorIndexStruct.Read(ref cursor) : default,
            Alignment = (masks & PFMasks.Align) != 0 ? cursor.ReadUInt16() : (ushort)0,
            LineSpacing = (masks & PFMasks.LineSpacing) != 0 ? cursor.ReadInt16() : (short)0,
            SpaceBefore = (masks & PFMasks.SpaceBefore) != 0 ? cursor.ReadInt16() : (short)0,
            SpaceAfter = (masks & PFMasks.SpaceAfter) != 0 ? cursor.ReadInt16() : (short)0,
            LeftMargin = (masks & PFMasks.LeftMargin) != 0 ? cursor.ReadInt16() : (short)0,
            Indent = (masks & PFMasks.Indent) != 0 ? cursor.ReadInt16() : (short)0,
            DefaultTabSize = (masks & PFMasks.DefaultTabSize) != 0 ? cursor.ReadUInt16() : (ushort)0,
            TabStops = (masks & PFMasks.TabStops) != 0 ? PptTabStop.ReadAll(ref cursor) : null,
            FontAlign = (masks & PFMasks.FontAlign) != 0 ? cursor.ReadUInt16() : (ushort)0,
            WrapFlags = (masks & PFMasks.AnyWrapFlag) != 0 ? cursor.ReadUInt16() : (ushort)0,
            TextDirection = (masks & PFMasks.TextDirection) != 0 ? cursor.ReadUInt16() : (ushort)0,
        };
    }

    /// <summary>Writes the structure into the open atom: the masks and the fields that they name, in the order of <see cref="Read"/>.</summary>
    /// <param name="writer">The writer.</param>
    internal void Write(RecordWriter writer)
    {
        writer.WriteUInt32((uint)Masks);
        WriteUInt16(writer, PFMasks.AnyBulletFlag, BulletFlags);
        WriteUInt16(writer, PFMasks.BulletChar, BulletChar);
        WriteUInt16(writer, PFMasks.BulletFont, BulletFontRef);
        WriteInt16(writer, PFMasks.BulletSize, BulletSize);
        if (Has(PFMasks.BulletColor))
        {
            BulletColor.Write(writer);
        }

        WriteUInt16(writer, PFMasks.Align, Alignment);
        WriteInt16(writer, PFMasks.LineSpacing, LineSpacing);
        WriteInt16(writer, PFMasks.SpaceBefore, SpaceBefore);
        WriteInt16(writer, PFMasks.SpaceAfter, SpaceAfter);
        WriteInt16(writer, PFMasks.LeftMargin, LeftMargin);
        WriteInt16(writer, PFMasks.Indent, Indent);
        WriteUInt16(writer, PFMasks.DefaultTabSize, DefaultTabSize);
        if (Has(PFMasks.TabStops))
        {
            PptTabStop.WriteAll(writer, TabStops ?? []);
        }

        WriteUInt16(writer, PFMasks.FontAlign, FontAlign);
        WriteUInt16(writer, PFMasks.AnyWrapFlag, WrapFlags);
        WriteUInt16(writer, PFMasks.TextDirection, TextDirection);
    }

    private void WriteUInt16(RecordWriter writer, PFMasks bits, ushort value)
    {
        if (Has(bits))
        {
            writer.WriteUInt16(value);
        }
    }

    private void WriteInt16(RecordWriter writer, PFMasks bits, short value)
    {
        WriteUInt16(writer, bits, unchecked((ushort)value));
    }
}
