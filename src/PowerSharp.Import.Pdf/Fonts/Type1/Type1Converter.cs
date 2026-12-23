// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Text;
using PowerSharp.Text.Fonts.OpenType.Cff;

namespace PowerSharp.Import.Pdf.Fonts.Type1;

/// <summary>
/// Writes the glyphs of a Type 1 font program as a CFF font program (Adobe Technical Notes #5176 and #5177), which the font engine loads like any other
/// (T31.12.07, FR-IMP-199): its outlines, and the font file that the exporters embed, then come from one place.
/// </summary>
/// <remarks>
/// The outlines are mapped by <c>/FontMatrix</c> to an em of 1000 units, the default of CFF; coordinates keep a precision of 1/65536 unit. Hints are
/// dropped. All glyphs are converted at once, within 256 times the operations that one glyph may use; those after that are empty (PS3104).
/// </remarks>
internal static class Type1Converter
{
    private const int GlyphsAtFullCost = 256;
    private const int StandardStringCount = CffStandardStrings.Count;
    private const double UnitsPerEm = 1000;

    // Names that CFF has itself must use its string IDs: the predefined encodings refer to them (Technical Note #5176, chapters 10 and 12).
    private static readonly Dictionary<string, int> s_standardStrings = ReadStandardStrings();

    /// <summary>Converts a font program.</summary>
    /// <param name="program">The font program.</param>
    /// <param name="guard">Cancellation and reports of the import.</param>
    /// <returns>The CFF data; the glyph names are those of the program, after <c>.notdef</c>.</returns>
    public static byte[] ToCff(Type1Program program, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(guard);
        var interpreter = new Type1Charstrings(program, guard);
        List<string> names = [".notdef"];
        foreach (string name in program.GlyphNames)
        {
            if (name != ".notdef" && names.Count < ushort.MaxValue - StandardStringCount)
            {
                names.Add(name);
            }
        }

        var charstrings = new List<byte[]>(names.Count);
        var bounds = new Bounds();
        bool isDamaged = false;
        foreach (string name in names)
        {
            bool isWithinBudget = interpreter.TotalOperations < (long)GlyphsAtFullCost * TextLimits.MaxCharstringOperations;
            bool isSound = isWithinBudget && interpreter.Run(name);
            isDamaged |= !isSound && name != ".notdef";
            charstrings.Add(WriteCharstring(isWithinBudget ? interpreter.Width : 0, isSound ? interpreter.Path : null, program.FontMatrix, bounds));
        }

        if (isDamaged)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return Assemble(names, charstrings, bounds);
    }

    private static byte[] WriteCharstring(double width, CharstringPath? path, IReadOnlyList<double> matrix, Bounds bounds)
    {
        var output = new List<byte>();
        Number(output, ToFixed(width * matrix[0] * UnitsPerEm));
        if (path is not null)
        {
            int x = 0;
            int y = 0;
            int c = 0;
            foreach (byte verb in path.Verbs)
            {
                int points = verb switch { CharstringPath.CubicVerb => 3, CharstringPath.CloseVerb => 0, _ => 1 };
                for (int i = 0; i < points; i++)
                {
                    double sourceX = path.Coordinates[c++] / 65536.0;
                    double sourceY = path.Coordinates[c++] / 65536.0;
                    int nextX = ToFixed(((sourceX * matrix[0]) + (sourceY * matrix[2]) + matrix[4]) * UnitsPerEm);
                    int nextY = ToFixed(((sourceX * matrix[1]) + (sourceY * matrix[3]) + matrix[5]) * UnitsPerEm);
                    Number(output, nextX - x);
                    Number(output, nextY - y);
                    bounds.Add(nextX >> 16, nextY >> 16);
                    (x, y) = (nextX, nextY);
                }

                if (points > 0)
                {
                    // rmoveto, rlineto or rrcurveto
                    output.Add(verb == CharstringPath.MoveVerb ? (byte)21 : verb == CharstringPath.LineVerb ? (byte)5 : (byte)8);
                }
            }
        }

        output.Add(14);
        return [.. output];
    }

    // The differences of two coordinates must fit as well.
    private static int ToFixed(double value)
    {
        return double.IsFinite(value) ? (int)Math.Round(Math.Clamp(value, -16000, 16000) * 65536, MidpointRounding.AwayFromZero) : 0;
    }

    private static void Number(List<byte> output, int value)
    {
        if ((value & 0xFFFF) != 0)
        {
            output.Add(255);
            output.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
            return;
        }

        int whole = value >> 16;
        switch (whole)
        {
            case >= -107 and <= 107:
                output.Add((byte)(whole + 139));
                break;
            case >= 108 and <= 1131:
                output.AddRange([(byte)(247 + ((whole - 108) >> 8)), (byte)(whole - 108)]);
                break;
            case >= -1131 and <= -108:
                output.AddRange([(byte)(251 + ((-whole - 108) >> 8)), (byte)(-whole - 108)]);
                break;
            default:
                output.AddRange([28, (byte)(whole >> 8), (byte)whole]);
                break;
        }
    }

    private static Dictionary<string, int> ReadStandardStrings()
    {
        var ids = new Dictionary<string, int>(StandardStringCount, StringComparer.Ordinal);
        for (int id = 0; id < StandardStringCount; id++)
        {
            ids.Add(CffStandardStrings.Get(id)!, id);
        }

        return ids;
    }

    private static byte[] Assemble(List<string> names, List<byte[]> charstrings, Bounds bounds)
    {
        // The offsets of the Top DICT are written in five bytes each, so its size does not depend on them.
        List<byte> output = [1, 0, 4, 4];
        Index(output, ["PowerSharpType1"u8.ToArray()]);
        int topSize = TopDict(bounds, 0, 0, 0, 0).Count;
        List<byte[]> strings = [];
        int[] ids = new int[names.Count];
        for (int i = 1; i < names.Count; i++)
        {
            if (!s_standardStrings.TryGetValue(names[i], out ids[i]))
            {
                ids[i] = StandardStringCount + strings.Count;
                strings.Add(Encoding.Latin1.GetBytes(names[i]));
            }
        }

        List<byte> after = [];
        Index(after, strings);
        Index(after, []);
        int charset = output.Count + 2 + 1 + (2 * 4) + topSize + after.Count;
        int charstringsStart = charset + 1 + (2 * (names.Count - 1));
        List<byte> glyphs = [];
        Index(glyphs, charstrings);
        int privateStart = charstringsStart + glyphs.Count;

        // defaultWidthX and nominalWidthX are 0.
        byte[] privateDict = [139, 20, 139, 21];
        Index(output, [[.. TopDict(bounds, charset, charstringsStart, privateDict.Length, privateStart)]]);
        output.AddRange(after);
        output.Add(0);
        for (int i = 1; i < names.Count; i++)
        {
            int sid = ids[i];
            output.AddRange([(byte)(sid >> 8), (byte)sid]);
        }

        output.AddRange(glyphs);
        output.AddRange(privateDict);
        return [.. output];
    }

    private static List<byte> TopDict(Bounds bounds, int charset, int charstrings, int privateSize, int privateStart)
    {
        List<byte> dict = [];
        foreach (int value in bounds.ToArray())
        {
            Integer(dict, value);
        }

        dict.Add(5);
        Integer(dict, charset);
        dict.Add(15);
        Integer(dict, charstrings);
        dict.Add(17);
        Integer(dict, privateSize);
        Integer(dict, privateStart);
        dict.Add(18);
        return dict;
    }

    private static void Integer(List<byte> output, int value)
    {
        output.AddRange([29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
    }

    private static void Index(List<byte> output, List<byte[]> items)
    {
        output.AddRange([(byte)(items.Count >> 8), (byte)items.Count]);
        if (items.Count == 0)
        {
            return;
        }

        output.Add(4);
        int offset = 1;
        foreach (byte[] item in items)
        {
            Offset(output, offset);
            offset += item.Length;
        }

        Offset(output, offset);
        foreach (byte[] item in items)
        {
            output.AddRange(item);
        }

        static void Offset(List<byte> output, int value)
        {
            output.AddRange([(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value]);
        }
    }

    private sealed class Bounds
    {
        private int _left = int.MaxValue;
        private int _bottom = int.MaxValue;
        private int _right = int.MinValue;
        private int _top = int.MinValue;

        public void Add(int x, int y)
        {
            _left = Math.Min(_left, x);
            _bottom = Math.Min(_bottom, y);
            _right = Math.Max(_right, x + 1);
            _top = Math.Max(_top, y + 1);
        }

        public int[] ToArray()
        {
            return _left > _right ? [0, 0, 0, 0] : [_left, _bottom, _right, _top];
        }
    }
}
