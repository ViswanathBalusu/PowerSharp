// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Writes big-endian font structures byte by byte, with placeholders for offsets that are patched once their target is written. The
/// seed fonts of the font table targets (T12.21.03) are made with it, so that a seed holds exactly the tables a target needs and
/// does not depend on a font file or on the parsers under test.
/// </summary>
internal sealed class FontBytes
{
    private readonly List<byte> _bytes = [];

    /// <summary>Gets the position of the next byte.</summary>
    public int Position => _bytes.Count;

    /// <summary>Writes <c>uint8</c> values.</summary>
    /// <param name="values">The values; the low eight bits of each are written.</param>
    /// <returns>This writer.</returns>
    public FontBytes U8(params int[] values)
    {
        foreach (int value in values)
        {
            _bytes.Add((byte)value);
        }

        return this;
    }

    /// <summary>Writes <c>uint16</c> or <c>int16</c> values.</summary>
    /// <param name="values">The values; the low sixteen bits of each are written.</param>
    /// <returns>This writer.</returns>
    public FontBytes U16(params int[] values)
    {
        foreach (int value in values)
        {
            _bytes.Add((byte)(value >> 8));
            _bytes.Add((byte)value);
        }

        return this;
    }

    /// <summary>Writes a <c>uint24</c>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    public FontBytes U24(int value)
    {
        _bytes.Add((byte)(value >> 16));
        _bytes.Add((byte)(value >> 8));
        _bytes.Add((byte)value);
        return this;
    }

    /// <summary>Writes a <c>uint32</c> or <c>int32</c>.</summary>
    /// <param name="value">The value.</param>
    /// <returns>This writer.</returns>
    public FontBytes U32(uint value)
    {
        return U16((int)(value >> 16), (int)(value & 0xFFFF));
    }

    /// <summary>Writes a four-character tag.</summary>
    /// <param name="tag">The tag.</param>
    /// <returns>This writer.</returns>
    public FontBytes Tag(string tag)
    {
        return U32(FontContainers.Tag(tag));
    }

    /// <summary>Writes raw bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>This writer.</returns>
    public FontBytes Bytes(ReadOnlySpan<byte> bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    /// <summary>Pads with zeros to a multiple of <paramref name="alignment"/> bytes.</summary>
    /// <param name="alignment">The alignment.</param>
    /// <returns>This writer.</returns>
    public FontBytes Align(int alignment)
    {
        while (_bytes.Count % alignment != 0)
        {
            _bytes.Add(0);
        }

        return this;
    }

    /// <summary>Writes a zero <c>Offset16</c> and returns its position.</summary>
    /// <returns>The position of the placeholder.</returns>
    public int Offset16()
    {
        int at = Position;
        U16(0);
        return at;
    }

    /// <summary>Writes a zero <c>Offset32</c> and returns its position.</summary>
    /// <returns>The position of the placeholder.</returns>
    public int Offset32()
    {
        int at = Position;
        U32(0);
        return at;
    }

    /// <summary>Patches an <c>Offset16</c> to point from <paramref name="from"/> to the current position.</summary>
    /// <param name="at">The position of the placeholder.</param>
    /// <param name="from">The position that the offset is relative to.</param>
    public void Here16(int at, int from)
    {
        Set16(at, Position - from);
    }

    /// <summary>Patches an <c>Offset32</c> to point from <paramref name="from"/> to the current position.</summary>
    /// <param name="at">The position of the placeholder.</param>
    /// <param name="from">The position that the offset is relative to.</param>
    public void Here32(int at, int from)
    {
        int value = Position - from;
        Set16(at, value >> 16);
        Set16(at + 2, value & 0xFFFF);
    }

    /// <summary>Sets a <c>uint16</c> at a position.</summary>
    /// <param name="at">The position.</param>
    /// <param name="value">The value.</param>
    public void Set16(int at, int value)
    {
        _bytes[at] = (byte)(value >> 8);
        _bytes[at + 1] = (byte)value;
    }

    /// <summary>Writes a Coverage table of format 1 and returns its position.</summary>
    /// <param name="glyphs">The glyph IDs in ascending order.</param>
    /// <returns>The position of the table.</returns>
    public int Coverage1(params int[] glyphs)
    {
        int at = Position;
        U16(1, glyphs.Length).U16(glyphs);
        return at;
    }

    /// <summary>Writes a Coverage table of format 2 and returns its position.</summary>
    /// <param name="ranges">The ranges: first glyph, last glyph, coverage index of the first.</param>
    /// <returns>The position of the table.</returns>
    public int Coverage2(params (int Start, int End, int Index)[] ranges)
    {
        int at = Position;
        U16(2, ranges.Length);
        foreach ((int start, int end, int index) in ranges)
        {
            U16(start, end, index);
        }

        return at;
    }

    /// <summary>Writes a Class Definition table of format 1 and returns its position.</summary>
    /// <param name="startGlyph">The first glyph.</param>
    /// <param name="classes">The class of each glyph from <paramref name="startGlyph"/>.</param>
    /// <returns>The position of the table.</returns>
    public int ClassDef1(int startGlyph, params int[] classes)
    {
        int at = Position;
        U16(1, startGlyph, classes.Length).U16(classes);
        return at;
    }

    /// <summary>Writes a Class Definition table of format 2 and returns its position.</summary>
    /// <param name="ranges">The ranges: first glyph, last glyph, class.</param>
    /// <returns>The position of the table.</returns>
    public int ClassDef2(params (int Start, int End, int Class)[] ranges)
    {
        int at = Position;
        U16(2, ranges.Length);
        foreach ((int start, int end, int value) in ranges)
        {
            U16(start, end, value);
        }

        return at;
    }

    /// <summary>Gets the bytes.</summary>
    /// <returns>A copy of the bytes written so far.</returns>
    public byte[] ToArray()
    {
        return [.. _bytes];
    }
}
