// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing.Fonts;

/// <summary>
/// A tiny TrueType font with a <c>MATH</c> table of known values (spec 36 FR-TST-023): the bundled test font set has no math font, so
/// the tests of the math layout read the <c>MATH</c> data of this font. The font has 100 empty glyphs, 1000 font units per em and a
/// <c>MATH</c> table that <see cref="Table"/> builds byte by byte; the values are listed on <see cref="Table"/>, and the tests state
/// their expectations as numbers, not through this class.
/// </summary>
public static class MathTestFont
{
    /// <summary>The font units per em of the font.</summary>
    public const int UnitsPerEm = 1000;

    /// <summary>
    /// Builds the font.
    /// </summary>
    /// <param name="math">The <c>MATH</c> table, or <see langword="null"/> for a font without one.</param>
    /// <returns>The font data of a single face.</returns>
    public static byte[] Create(byte[]? math)
    {
        var tables = new List<(string Tag, byte[] Data)>
        {
            ("head", Head()),
            ("maxp", Maxp()),
            ("cmap", Cmap()),
            ("name", Name()),
            ("loca", new byte[202]),
            ("glyf", new byte[4]),
        };
        if (math is not null)
        {
            tables.Add(("MATH", math));
        }

        return Sfnt(tables);
    }

    /// <summary>
    /// Builds the <c>MATH</c> table. Constants: <c>ScriptPercentScaleDown</c> 80, <c>ScriptScriptPercentScaleDown</c> 60,
    /// <c>DelimitedSubFormulaMinHeight</c> 1500, <c>DisplayOperatorMinHeight</c> 1800, the math value records at the table positions 4 to 54
    /// are <c>100 + 3 × position</c> (position 54, <c>RadicalKernAfterDegree</c>, is −180), <c>RadicalDegreeBottomRaisePercent</c> 55.
    /// Italics corrections: glyph 10 is 40, glyph 11 is −5. Top-accent attachment: glyph 10 is 250. Extended shapes: glyphs 20 and 21.
    /// Kerning: glyph 10 top right has correction heights 100 and 300 and kern values −10, −20, −30; glyph 12 bottom right has
    /// the correction height −50 and kern values 8 and 12. Variants: <c>MinConnectorOverlap</c> 20; vertical glyph 40 has the variants
    /// (300, 200) and (301, 400) and an assembly with italics correction 5 and the parts (500, 0, 50, 300), extender (501, 50, 50, 200),
    /// (502, 50, 0, 300); vertical glyph 41 has the variant (41, 100) and no assembly; horizontal glyph 60 has the variant (61, 400).
    /// </summary>
    /// <returns>The table.</returns>
    public static byte[] Table()
    {
        var w = new Writer();
        w.U16(1, 0);
        int constantsField = w.Offset16();
        int glyphInfoField = w.Offset16();
        int variantsField = w.Offset16();

        w.Here16(constantsField, 0);
        w.U16(80, 60, 1500, 1800);
        for (int position = 4; position < 55; position++)
        {
            w.U16(position == 54 ? -180 : 100 + (3 * position));
            w.U16(0);
        }

        w.U16(55);

        w.Here16(glyphInfoField, 0);
        int info = w.Position;
        int italicsField = w.Offset16();
        int accentsField = w.Offset16();
        int shapesField = w.Offset16();
        int kernsField = w.Offset16();

        w.Here16(italicsField, info);
        int italics = w.Position;
        int italicsCoverage = w.Offset16();
        w.U16(2, 40, 0, -5, 0);
        w.Here16(italicsCoverage, italics);
        w.Coverage(10, 11);

        w.Here16(accentsField, info);
        int accents = w.Position;
        int accentCoverage = w.Offset16();
        w.U16(1, 250, 0);
        w.Here16(accentCoverage, accents);
        w.Coverage(10);

        w.Here16(shapesField, info);
        w.Coverage(20, 21);

        w.Here16(kernsField, info);
        int kerns = w.Position;
        int kernCoverage = w.Offset16();
        w.U16(2);
        int topRight = w.Offset16();
        w.U16(0, 0, 0);
        w.U16(0, 0);
        int bottomRight = w.Offset16();
        w.U16(0);
        w.Here16(topRight, kerns);
        w.U16(2, 100, 0, 300, 0, -10, 0, -20, 0, -30, 0);
        w.Here16(bottomRight, kerns);
        w.U16(1, -50, 0, 8, 0, 12, 0);
        w.Here16(kernCoverage, kerns);
        w.Coverage(10, 12);

        w.Here16(variantsField, 0);
        int variants = w.Position;
        w.U16(20);
        int verticalCoverage = w.Offset16();
        int horizontalCoverage = w.Offset16();
        w.U16(2, 1);
        int vertical0 = w.Offset16();
        int vertical1 = w.Offset16();
        int horizontal0 = w.Offset16();
        w.Here16(vertical0, variants);
        int construction = w.Position;
        int assemblyField = w.Offset16();
        w.U16(2, 300, 200, 301, 400);
        w.Here16(assemblyField, construction);
        w.U16(5, 0, 3);
        w.U16(500, 0, 50, 300, 0);
        w.U16(501, 50, 50, 200, 1);
        w.U16(502, 50, 0, 300, 0);
        w.Here16(vertical1, variants);
        w.U16(0, 1, 41, 100);
        w.Here16(horizontal0, variants);
        w.U16(0, 1, 61, 400);
        w.Here16(verticalCoverage, variants);
        w.Coverage(40, 41);
        w.Here16(horizontalCoverage, variants);
        w.Coverage(60);
        return w.ToArray();
    }

    private static byte[] Head()
    {
        var w = new Writer();
        w.U16(1, 0);               // version 1.0
        w.U32(0x00010000);         // fontRevision
        w.U32(0);                  // checkSumAdjustment, set when the font is built
        w.U32(0x5F0F3CF5);         // magicNumber
        w.U16(0, UnitsPerEm);      // flags, unitsPerEm
        w.U32(0);                  // created
        w.U32(0);
        w.U32(0);                  // modified
        w.U32(0);
        w.U16(0, 0, 0, 0);         // bounding box
        w.U16(0, 8, 2);            // macStyle, lowestRecPPEM, fontDirectionHint
        w.U16(0, 0);               // indexToLocFormat (short), glyphDataFormat
        return w.ToArray();
    }

    private static byte[] Maxp()
    {
        var w = new Writer();
        w.U32(0x00005000);
        w.U16(100);
        return w.ToArray();
    }

    private static byte[] Name()
    {
        (int Id, string Value)[] records = [(1, "Math Test"), (2, "Regular"), (4, "Math Test"), (6, "MathTest-Regular")];
        var w = new Writer();
        w.U16(0, records.Length, 6 + (12 * records.Length));
        int offset = 0;
        foreach ((int id, string value) in records)
        {
            int length = value.Length * 2;
            w.U16(3, 1, 0x409, id, length, offset);
            offset += length;
        }

        foreach ((_, string value) in records)
        {
            w.Bytes(System.Text.Encoding.BigEndianUnicode.GetBytes(value));
        }

        return w.ToArray();
    }

    private static byte[] Cmap()
    {
        var w = new Writer();
        w.U16(0, 1, 3, 1);
        w.U32(12);
        w.U16(4, 24, 0, 2, 2, 0, 0);       // format 4: one segment, the terminator
        w.U16(0xFFFF, 0, 0xFFFF, 1, 0);
        return w.ToArray();
    }

    private static byte[] Sfnt(List<(string Tag, byte[] Data)> tables)
    {
        tables.Sort(static (left, right) => string.CompareOrdinal(left.Tag, right.Tag));
        int count = tables.Count;
        int dataStart = 12 + (16 * count);
        var body = new List<byte>();
        var directory = new Writer();
        directory.U32(0x00010000);
        int searchRange = 16;
        int entrySelector = 4;
        while (searchRange * 2 <= count * 16)
        {
            searchRange *= 2;
            entrySelector++;
        }

        directory.U16(count, searchRange, entrySelector, (count * 16) - searchRange);
        int headChecksumPosition = -1;
        foreach ((string tag, byte[] data) in tables)
        {
            if (tag == "head")
            {
                headChecksumPosition = dataStart + body.Count + 8;
            }

            directory.Bytes(System.Text.Encoding.ASCII.GetBytes(tag));
            directory.U32(Checksum(data));
            directory.U32((uint)(dataStart + body.Count));
            directory.U32((uint)data.Length);
            body.AddRange(data);
            while (body.Count % 4 != 0)
            {
                body.Add(0);
            }
        }

        byte[] font = [.. directory.ToArray(), .. body];

        // The checkSumAdjustment of head makes the sum of the whole file 0xB1B0AFBA; the table checksum of head counts it as zero.
        BinaryPrimitives.WriteUInt32BigEndian(font.AsSpan(headChecksumPosition), unchecked(0xB1B0AFBA - Checksum(font)));
        return font;
    }

    private static uint Checksum(byte[] data)
    {
        uint sum = 0;
        for (int i = 0; i < data.Length; i += 4)
        {
            uint word = 0;
            for (int k = 0; k < 4; k++)
            {
                word = (word << 8) | (i + k < data.Length ? data[i + k] : (uint)0);
            }

            sum = unchecked(sum + word);
        }

        return sum;
    }

    /// <summary>A big-endian byte writer with the offset bookkeeping of font tables.</summary>
    private sealed class Writer
    {
        private readonly List<byte> _bytes = [];

        public int Position => _bytes.Count;

        public void U16(params int[] values)
        {
            foreach (int value in values)
            {
                _bytes.Add((byte)(value >> 8));
                _bytes.Add((byte)value);
            }
        }

        public void U32(uint value)
        {
            _bytes.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
        }

        public void Bytes(byte[] value)
        {
            _bytes.AddRange(value);
        }

        public int Offset16()
        {
            int field = Position;
            U16(0);
            return field;
        }

        public void Here16(int field, int parent)
        {
            int offset = Position - parent;
            _bytes[field] = (byte)(offset >> 8);
            _bytes[field + 1] = (byte)offset;
        }

        public void Coverage(params int[] glyphs)
        {
            U16(1, glyphs.Length);
            U16(glyphs);
        }

        public byte[] ToArray()
        {
            return [.. _bytes];
        }
    }
}
