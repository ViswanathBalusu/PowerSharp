// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.OpenType.Cff;

/// <summary>
/// Turns a bare CFF font program, as a PDF embeds it (<c>FontFile3</c> subtype <c>Type1C</c> for a name-keyed font and
/// <c>CIDFontType0C</c> for a CID-keyed one), into the OpenType font that <see cref="FontFace"/> reads (chapter 12 FR-LYT-030,
/// FR-LYT-032): the CFF data itself becomes the <c>CFF </c> table, and the small tables a face needs are made from what the CFF data
/// states, so that outlines, advances, glyph lookups and metrics take the paths of every other CFF face.
/// </summary>
/// <remarks>
/// <para>
/// What each table takes from the program. <c>head</c>: <c>unitsPerEm</c> is the reciprocal of the horizontal scale of the
/// <c>FontMatrix</c> (a Font DICT matrix of a CID-keyed font concatenates with that of the Top DICT; 1000 when there is none), and the
/// box is the <c>FontBBox</c>. <c>hhea</c> and <c>OS/2</c>: the ascender is the top of <c>FontBBox</c> (at least 0) and the descender its
/// bottom (at most 0), with no line gap; the Windows metrics are the same distances. <c>OS/2</c> also holds the weight and the style
/// bits from the <c>Weight</c> string, the font name and <c>ItalicAngle</c>, and the heights of the glyphs <c>x</c> and <c>H</c> of a
/// name-keyed font (half and seven tenths of the em when it lacks them). <c>name</c>: the family name (<c>FamilyName</c> of the Top
/// DICT, else the font name without its subset tag and style), the full name and the PostScript name of the Name INDEX. <c>cmap</c>
/// has no subtable, because a PDF maps its character codes through the CFF encoding or charset instead. There is no <c>hmtx</c>:
/// advances come from the charstrings, with <c>defaultWidthX</c> and <c>nominalWidthX</c>, as the face does for any CFF font without
/// <c>hmtx</c>.
/// </para>
/// <para>
/// Faults are reported with PS1202 and a default is used: a <c>FontMatrix</c> that is not a plain scale, Font DICTs of different
/// scales, a missing or empty <c>FontBBox</c> (the ascender and descender are 0.8 and -0.2 em then), a font without a name. The outlines
/// are never transformed by the matrix: they stay in the units of the charstrings. Data that is not a usable CFF font program is
/// reported with PS1201.
/// </para>
/// </remarks>
internal static class BareCffFace
{
    private const int DefaultUnitsPerEm = 1000;
    private const int MaxNameLength = 255;
    private const int HeadLength = 54;
    private const int HheaLength = 36;
    private const int MaxpLength = 6;
    private const int CmapLength = 4;
    private const string Structure = "face 0/CFF";
    private const uint NameTag = SfntTag.Name;

    /// <summary>Builds the OpenType font that wraps a bare CFF font program.</summary>
    /// <param name="cff">The CFF data, used as the <c>CFF </c> table as it is.</param>
    /// <param name="reporter">The reporter for PS1201 and for the faults of the wrapper (those of the CFF data itself are reported when the face reads its outlines).</param>
    /// <param name="partName">The name of the font data for diagnostics, or <see langword="null"/>.</param>
    /// <returns>The bytes of an OpenType font with CFF outlines.</returns>
    /// <exception cref="CorruptDocumentException">The data is not a usable CFF font program or it is larger than <c>Font.MaxFileSize</c> (PS1201, reported first).</exception>
    public static byte[] BuildSfnt(ReadOnlyMemory<byte> cff, DiagnosticsReporter reporter, string? partName)
    {
        ArgumentNullException.ThrowIfNull(reporter);
        FontFaults.RequireFileSize(reporter, partName, cff.Length + 4096L);
        CffTable table = ParseOrThrow(cff, reporter, partName);
        int unitsPerEm = ChooseUnitsPerEm(table, reporter, partName);
        (int ascent, int descent, int xMin, int xMax) = ReadBox(table, unitsPerEm, reporter, partName);
        (int weight, bool italic) = ReadStyle(table);
        bool bold = weight >= 700;
        int xHeight = GlyphTop(table, "x") ?? (unitsPerEm / 2);
        int capHeight = GlyphTop(table, "H") ?? (unitsPerEm * 7 / 10);
        string family = ChooseFamilyName(table, reporter, partName);

        var tables = new List<KeyValuePair<uint, ReadOnlyMemory<byte>>>(7)
        {
            new(SfntTag.Cff, cff),
            new(SfntTag.Head, MakeHead(unitsPerEm, xMin, descent, xMax, ascent, bold, italic)),
            new(SfntTag.Maxp, MakeMaxp(table.GlyphCount)),
            new(SfntTag.Hhea, MakeHhea(ascent, descent)),
            new(SfntTag.Os2, MakeOs2(weight, bold, italic, ascent, descent, xHeight, capHeight, (int)Math.Round(table.UnderlineThickness))),
            new(NameTag, MakeName(table, family)),
            new(SfntTag.Cmap, new byte[CmapLength]),
        };
        return FontProgramBuilder.Build(SfntDirectory.OpenTypeCffVersion, tables);
    }

    private static CffTable ParseOrThrow(ReadOnlyMemory<byte> cff, DiagnosticsReporter reporter, string? partName)
    {
        // The faults of the CFF data are reported once, by the face, when it reads the table at its place in the wrapper; this
        // first pass is quiet and only decides what the wrapper tables say.
        var quiet = new DiagnosticsReporter(DiagnosticsSinks.Null);
        try
        {
            return CffTable.Parse(cff, new TableDiagnostics(quiet, partName, 0, SfntTag.Cff, 0));
        }
        catch (CorruptDocumentException)
        {
            // Parse again with the real reporter, which reports PS1201 and throws.
        }

        return CffTable.Parse(cff, new TableDiagnostics(reporter, partName, 0, SfntTag.Cff, 0));
    }

    private static int ChooseUnitsPerEm(CffTable table, DiagnosticsReporter reporter, string? partName)
    {
        double[] top = table.FontMatrix.ToArray();
        bool topExplicit = table.TopDict.Contains(CffDict.FontMatrix);
        double[]? first = null;
        bool mixed = false;
        for (int fd = 0; fd < Math.Max(1, table.FontDictCount); fd++)
        {
            ReadOnlySpan<double> own = table.GetFontDictMatrix(fd);
            double[] effective = own.Length == 6 ? (topExplicit ? Concatenate(own, top) : own.ToArray()) : top;
            if (first is null)
            {
                first = effective;
            }
            else if (Math.Abs(effective[0] - first[0]) > Math.Abs(first[0]) * 1e-6)
            {
                mixed = true;
            }
        }

        double[] matrix = first ?? top;
        if (mixed)
        {
            Fault(reporter, partName, "The Font DICTs have FontMatrix scales that differ; the units of the first Font DICT are used for all glyphs.");
        }

        double scale = matrix[0];
        if (!(scale > 0) || !double.IsFinite(scale) || 1.0 / scale > 1e9)
        {
            Fault(reporter, partName, "The FontMatrix has no positive horizontal scale; 1000 units per em are used.");
            return DefaultUnitsPerEm;
        }

        double tolerance = scale * 1e-6;
        if (Math.Abs(matrix[3] - scale) > tolerance || Math.Abs(matrix[1]) > tolerance || Math.Abs(matrix[2]) > tolerance || matrix[4] != 0 || matrix[5] != 0)
        {
            Fault(reporter, partName, "The FontMatrix is not a plain uniform scale; only its horizontal scale gives the units per em and the outlines are not transformed.");
        }

        double units = Math.Round(1.0 / scale, MidpointRounding.ToEven);
        if (units < HeadTable.MinUnitsPerEm || units > HeadTable.MaxUnitsPerEm)
        {
            int clamped = (int)Math.Clamp(units, HeadTable.MinUnitsPerEm, HeadTable.MaxUnitsPerEm);
            Fault(reporter, partName, string.Create(CultureInfo.InvariantCulture, $"The FontMatrix gives a unit of {units:R} per em, outside 16 to 16384; {clamped} is used."));
            return clamped;
        }

        return (int)units;
    }

    private static (int Ascent, int Descent, int XMin, int XMax) ReadBox(CffTable table, int unitsPerEm, DiagnosticsReporter reporter, string? partName)
    {
        ReadOnlySpan<double> box = table.FontBBox;
        double yMin = box[1];
        double yMax = box[3];
        if (table.TopDict.Contains(CffDict.FontBBox) && yMax > yMin && Math.Abs(yMin) < 1e9 && Math.Abs(yMax) < 1e9 && box[2] > box[0])
        {
            return (ToShort(Math.Ceiling(Math.Max(yMax, 0))), ToShort(Math.Floor(Math.Min(yMin, 0))), ToShort(Math.Floor(box[0])), ToShort(Math.Ceiling(box[2])));
        }

        Fault(reporter, partName, "The FontBBox is missing or empty; the ascender is 0.8 em and the descender -0.2 em.");
        return (ToShort(Math.Round(unitsPerEm * 0.8)), ToShort(-Math.Round(unitsPerEm * 0.2)), 0, ToShort(unitsPerEm));
    }

    private static (int Weight, bool Italic) ReadStyle(CffTable table)
    {
        string? weightText = table.GetTopDictString(CffDict.Weight);
        string name = table.FontName;
        int weight = WeightFromText(weightText);
        if (weight == 0)
        {
            int dash = name.AsSpan().IndexOfAny('-', ',');
            weight = WeightFromText(dash >= 0 ? name.Substring(dash + 1) : name);
        }

        bool italic = table.ItalicAngle != 0 || Contains(name, "italic") || Contains(name, "oblique") || Contains(weightText, "italic") || Contains(weightText, "oblique");
        return (weight == 0 ? 400 : weight, italic);
    }

    private static int WeightFromText(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        // The most specific words first: "ExtraBold" before "Bold", "UltraLight" before "Light".
        if (Contains(text, "extralight") || Contains(text, "ultralight"))
        {
            return 200;
        }

        if (Contains(text, "extrabold") || Contains(text, "ultrabold"))
        {
            return 800;
        }

        if (Contains(text, "semibold") || Contains(text, "demibold") || Contains(text, "demi"))
        {
            return 600;
        }

        if (Contains(text, "thin") || Contains(text, "hairline"))
        {
            return 100;
        }

        if (Contains(text, "light"))
        {
            return 300;
        }

        if (Contains(text, "black") || Contains(text, "heavy"))
        {
            return 900;
        }

        if (Contains(text, "bold"))
        {
            return 700;
        }

        if (Contains(text, "medium"))
        {
            return 500;
        }

        return Contains(text, "regular") || Contains(text, "book") || Contains(text, "roman") || Contains(text, "normal") ? 400 : 0;
    }

    private static bool Contains(string? text, string word)
    {
        return text is not null && text.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private static int? GlyphTop(CffTable table, string glyphName)
    {
        if (!table.TryGetGlyphByName(glyphName, out int glyph))
        {
            return null;
        }

        var sink = new TopSink();
        try
        {
            if (!table.TryDrawGlyph(glyph, sink, out _) || !sink.HasPoints || sink.MaxY <= 0 || sink.MaxY > short.MaxValue)
            {
                return null;
            }
        }
        catch (CorruptDocumentException)
        {
            // The glyph needs more operations than Font.MaxCharstringOperations; PS1201 was reported and the glyph has no height.
            return null;
        }

        return (int)Math.Ceiling(sink.MaxY);
    }

    private static string ChooseFamilyName(CffTable table, DiagnosticsReporter reporter, string? partName)
    {
        string? family = Trim(table.GetTopDictString(CffDict.FamilyName));
        if (family is null)
        {
            string stripped = StripSubsetTag(table.FontName);
            int dash = stripped.AsSpan().IndexOfAny('-', ',');
            family = Trim(dash >= 0 ? stripped.Substring(0, dash) : stripped);
        }

        if (family is null)
        {
            Fault(reporter, partName, "The font has no name; 'Unnamed' is used as the family name.");
            return "Unnamed";
        }

        return family;
    }

    private static string StripSubsetTag(string name)
    {
        // A PDF subset tag is six capital letters and a plus sign (ISO 32000-2, 9.6.4).
        if (name.Length > 7 && name[6] == '+')
        {
            for (int i = 0; i < 6; i++)
            {
                if (name[i] is < 'A' or > 'Z')
                {
                    return name;
                }
            }

            return name.Substring(7);
        }

        return name;
    }

    private static string? Trim(string? text)
    {
        if (text is null)
        {
            return null;
        }

        string trimmed = text.Trim();
        if (trimmed.Length > MaxNameLength)
        {
            trimmed = trimmed.Substring(0, MaxNameLength);
        }

        return trimmed.Length == 0 ? null : trimmed;
    }

    private static byte[] MakeHead(int unitsPerEm, int xMin, int yMin, int xMax, int yMax, bool bold, bool italic)
    {
        byte[] head = new byte[HeadLength];
        Span<byte> span = head;
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(4), 0x00010000);
        BinaryPrimitives.WriteUInt32BigEndian(span.Slice(12), HeadTable.ExpectedMagicNumber);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(16), 0x0001);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(18), (ushort)unitsPerEm);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(36), (short)xMin);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(38), (short)yMin);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(40), (short)xMax);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(42), (short)yMax);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(44), (ushort)((bold ? 1 : 0) | (italic ? 2 : 0)));
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(46), 8);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(48), 2);
        return head;
    }

    private static byte[] MakeMaxp(int glyphCount)
    {
        byte[] maxp = new byte[MaxpLength];
        BinaryPrimitives.WriteUInt32BigEndian(maxp, 0x00005000);
        BinaryPrimitives.WriteUInt16BigEndian(maxp.AsSpan(4), (ushort)Math.Min(glyphCount, ushort.MaxValue));
        return maxp;
    }

    private static byte[] MakeHhea(int ascent, int descent)
    {
        byte[] hhea = new byte[HheaLength];
        Span<byte> span = hhea;
        BinaryPrimitives.WriteUInt32BigEndian(span, 0x00010000);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(4), (short)ascent);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(6), (short)descent);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(18), 1);
        return hhea;
    }

    private static byte[] MakeOs2(int weight, bool bold, bool italic, int ascent, int descent, int xHeight, int capHeight, int underlineThickness)
    {
        byte[] os2 = new byte[Os2Table.Version2Length];
        Span<byte> span = os2;
        int selection = (italic ? Os2Table.SelectionItalic : 0) | (bold ? Os2Table.SelectionBold : 0) | (!bold && !italic ? Os2Table.SelectionRegular : 0) | Os2Table.SelectionUseTypoMetrics;
        BinaryPrimitives.WriteUInt16BigEndian(span, 2);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(4), (ushort)weight);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(6), 5);

        // Strikeout: half the x-height above the baseline, as thick as the underline (chapter 12 section 6.1.3, FR-LYT-004).
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(26), ToShort(Math.Max(underlineThickness, 1)));
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(28), ToShort(xHeight / 2));
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(62), (ushort)selection);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(68), (short)ascent);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(70), (short)descent);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(74), (ushort)ascent);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(76), (ushort)-descent);
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(86), ToShort(xHeight));
        BinaryPrimitives.WriteInt16BigEndian(span.Slice(88), ToShort(capHeight));
        return os2;
    }

    private static byte[] MakeName(CffTable table, string family)
    {
        var records = new List<(int NameId, byte[] Value)>(3) { (1, Encode(family)) };
        string? fullName = Trim(table.GetTopDictString(CffDict.FullName));
        if (fullName is not null)
        {
            records.Add((4, Encode(fullName)));
        }

        string? postScript = Trim(table.FontName);
        if (postScript is not null)
        {
            records.Add((6, Encode(postScript)));
        }

        int stringOffset = 6 + (12 * records.Count);
        int total = stringOffset;
        foreach ((int _, byte[] value) in records)
        {
            total += value.Length;
        }

        byte[] name = new byte[total];
        Span<byte> span = name;
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(2), (ushort)records.Count);
        BinaryPrimitives.WriteUInt16BigEndian(span.Slice(4), (ushort)stringOffset);
        int storage = 0;
        for (int i = 0; i < records.Count; i++)
        {
            (int nameId, byte[] value) = records[i];
            Span<byte> record = span.Slice(6 + (12 * i), 12);
            BinaryPrimitives.WriteUInt16BigEndian(record, 3);
            BinaryPrimitives.WriteUInt16BigEndian(record.Slice(2), 1);
            BinaryPrimitives.WriteUInt16BigEndian(record.Slice(4), 0x0409);
            BinaryPrimitives.WriteUInt16BigEndian(record.Slice(6), (ushort)nameId);
            BinaryPrimitives.WriteUInt16BigEndian(record.Slice(8), (ushort)value.Length);
            BinaryPrimitives.WriteUInt16BigEndian(record.Slice(10), (ushort)storage);
            value.CopyTo(span.Slice(stringOffset + storage));
            storage += value.Length;
        }

        return name;
    }

    private static byte[] Encode(string text)
    {
        return System.Text.Encoding.BigEndianUnicode.GetBytes(text);
    }

    private static double[] Concatenate(ReadOnlySpan<double> first, ReadOnlySpan<double> second)
    {
        return
        [
            (first[0] * second[0]) + (first[1] * second[2]),
            (first[0] * second[1]) + (first[1] * second[3]),
            (first[2] * second[0]) + (first[3] * second[2]),
            (first[2] * second[1]) + (first[3] * second[3]),
            (first[4] * second[0]) + (first[5] * second[2]) + second[4],
            (first[4] * second[1]) + (first[5] * second[3]) + second[5],
        ];
    }

    private static short ToShort(double value)
    {
        return (short)Math.Clamp(value, short.MinValue, short.MaxValue);
    }

    private static void Fault(DiagnosticsReporter reporter, string? partName, string fault)
    {
        FontFaults.ReportFault(reporter, partName, 0, Structure, fault);
    }

    /// <summary>Finds the highest point a charstring draws, control points included.</summary>
    private sealed class TopSink : ICharstringPathSink
    {
        public bool HasPoints { get; private set; }

        public float MaxY { get; private set; } = float.MinValue;

        public void MoveTo(float x, float y)
        {
            Add(y);
        }

        public void LineTo(float x, float y)
        {
            Add(y);
        }

        public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
        {
            Add(y1);
            Add(y2);
            Add(y);
        }

        public void ClosePath()
        {
        }

        private void Add(float y)
        {
            HasPoints = true;
            MaxY = Math.Max(MaxY, y);
        }
    }
}
