// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Tests.Fonts.OpenType;

/// <summary>Writes Type 2 charstrings from readable tokens: an <see cref="int"/> is a number, a <see cref="double"/> a 16.16 fixed number, a <see cref="string"/> an operator name, a <see cref="byte"/> array raw bytes.</summary>
internal static class Cs
{
    private static readonly Dictionary<string, byte[]> s_operators = new(StringComparer.Ordinal)
    {
        ["hstem"] = [1],
        ["vstem"] = [3],
        ["vmoveto"] = [4],
        ["rlineto"] = [5],
        ["hlineto"] = [6],
        ["vlineto"] = [7],
        ["rrcurveto"] = [8],
        ["callsubr"] = [10],
        ["return"] = [11],
        ["endchar"] = [14],
        ["hstemhm"] = [18],
        ["hintmask"] = [19],
        ["cntrmask"] = [20],
        ["rmoveto"] = [21],
        ["hmoveto"] = [22],
        ["vstemhm"] = [23],
        ["rcurveline"] = [24],
        ["rlinecurve"] = [25],
        ["vvcurveto"] = [26],
        ["hhcurveto"] = [27],
        ["callgsubr"] = [29],
        ["vhcurveto"] = [30],
        ["hvcurveto"] = [31],
        ["dotsection"] = [12, 0],
        ["and"] = [12, 3],
        ["or"] = [12, 4],
        ["not"] = [12, 5],
        ["abs"] = [12, 9],
        ["add"] = [12, 10],
        ["sub"] = [12, 11],
        ["div"] = [12, 12],
        ["neg"] = [12, 14],
        ["eq"] = [12, 15],
        ["drop"] = [12, 18],
        ["put"] = [12, 20],
        ["get"] = [12, 21],
        ["ifelse"] = [12, 22],
        ["random"] = [12, 23],
        ["mul"] = [12, 24],
        ["sqrt"] = [12, 26],
        ["dup"] = [12, 27],
        ["exch"] = [12, 28],
        ["index"] = [12, 29],
        ["roll"] = [12, 30],
        ["hflex"] = [12, 34],
        ["flex"] = [12, 35],
        ["hflex1"] = [12, 36],
        ["flex1"] = [12, 37],
    };

    public static byte[] Build(params object[] tokens)
    {
        var bytes = new List<byte>();
        foreach (object token in tokens)
        {
            switch (token)
            {
                case int value:
                    Number(bytes, value);
                    break;
                case double value:
                    int raw = (int)Math.Round(value * 65536);
                    bytes.Add(255);
                    bytes.Add((byte)(raw >> 24));
                    bytes.Add((byte)(raw >> 16));
                    bytes.Add((byte)(raw >> 8));
                    bytes.Add((byte)raw);
                    break;
                case string name:
                    bytes.AddRange(s_operators[name]);
                    break;
                case byte[] raw2:
                    bytes.AddRange(raw2);
                    break;
                default:
                    throw new ArgumentException("Unknown token " + token, nameof(tokens));
            }
        }

        return [.. bytes];
    }

    /// <summary>Splits a program such as <c>1 2 rlineto</c> into tokens: integers, decimal numbers and operator names.</summary>
    public static object[] Parse(string program)
    {
        return
        [
            .. program.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(static word =>
                int.TryParse(word, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer) ? integer
                : double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double real) ? (object)real
                : word),
        ];
    }

    /// <summary>Encodes a number in the shortest charstring form.</summary>
    public static void Number(List<byte> bytes, int value)
    {
        if (value is >= -107 and <= 107)
        {
            bytes.Add((byte)(value + 139));
        }
        else if (value is >= 108 and <= 1131)
        {
            int v = value - 108;
            bytes.Add((byte)((v >> 8) + 247));
            bytes.Add((byte)v);
        }
        else if (value is >= -1131 and <= -108)
        {
            int v = -value - 108;
            bytes.Add((byte)((v >> 8) + 251));
            bytes.Add((byte)v);
        }
        else
        {
            bytes.Add(28);
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)value);
        }
    }
}

/// <summary>A sink that writes the outline as text: <c>M x y</c>, <c>L x y</c>, <c>C x1 y1 x2 y2 x y</c> and <c>Z</c>.</summary>
internal sealed class RecordingPathSink : ICharstringPathSink
{
    private readonly List<string> _commands = [];

    public IReadOnlyList<string> Commands => _commands;

    public string Text => string.Join(" ", _commands);

    public void MoveTo(float x, float y)
    {
        _commands.Add("M " + F(x) + " " + F(y));
    }

    public void LineTo(float x, float y)
    {
        _commands.Add("L " + F(x) + " " + F(y));
    }

    public void CubicTo(float x1, float y1, float x2, float y2, float x, float y)
    {
        _commands.Add("C " + F(x1) + " " + F(y1) + " " + F(x2) + " " + F(y2) + " " + F(x) + " " + F(y));
    }

    public void ClosePath()
    {
        _commands.Add("Z");
    }

    private static string F(float value)
    {
        return value.ToString("R", CultureInfo.InvariantCulture);
    }
}

/// <summary>A Font DICT of a CID-keyed test font: its Private DICT values and local subroutines, and the encoded operands of its <c>FontMatrix</c> when it has one.</summary>
internal sealed record CffTestFontDict(int DefaultWidth, int NominalWidth, IReadOnlyList<byte[]> LocalSubrs, byte[]? FontMatrixOperands = null);

/// <summary>Builds CFF fonts byte by byte. Offsets in DICTs use the five-byte integer form so that the layout can be computed in one pass.</summary>
internal sealed class CffFontBuilder
{
    public string FontName { get; set; } = "TestFont";

    public List<string> Strings { get; } = [];

    public List<byte[]> Glyphs { get; } = [];

    public List<byte[]> GlobalSubrs { get; } = [];

    public List<byte[]> LocalSubrs { get; } = [];

    public int DefaultWidth { get; set; } = 500;

    public int NominalWidth { get; set; } = 600;

    /// <summary>Gets or sets the charset bytes, or <see langword="null"/> for a predefined charset given by <see cref="CharsetId"/>.</summary>
    public byte[]? Charset { get; set; }

    public int CharsetId { get; set; }

    /// <summary>Gets or sets the encoding bytes, or <see langword="null"/> for a predefined encoding given by <see cref="EncodingId"/>.</summary>
    public byte[]? Encoding { get; set; }

    public int EncodingId { get; set; }

    /// <summary>Gets or sets extra Top DICT bytes written first.</summary>
    public byte[] ExtraTopDict { get; set; } = [];

    /// <summary>Gets or sets extra Private DICT bytes written first.</summary>
    public byte[] ExtraPrivateDict { get; set; } = [];

    /// <summary>Gets or sets the Font DICTs; a non-null value makes the font CID-keyed.</summary>
    public List<CffTestFontDict>? FontDicts { get; set; }

    /// <summary>Gets or sets the FDSelect bytes of a CID-keyed font.</summary>
    public byte[]? FdSelect { get; set; }

    public byte Major { get; set; } = 1;

    public bool OmitCharStrings { get; set; }

    /// <summary>Encodes a DICT integer in the five-byte form.</summary>
    public static byte[] Int32(int value)
    {
        return [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    /// <summary>Encodes a DICT integer in the shortest form.</summary>
    public static byte[] Int(int value)
    {
        var bytes = new List<byte>();
        if (value is >= -107 and <= 107 or >= 108 and <= 1131 or >= -1131 and <= -108)
        {
            Cs.Number(bytes, value);
            return [.. bytes];
        }

        return value is >= short.MinValue and <= short.MaxValue ? [28, (byte)(value >> 8), (byte)value] : Int32(value);
    }

    /// <summary>Writes an INDEX with a given offset size (0 picks the smallest).</summary>
    public static byte[] Index(IReadOnlyList<byte[]> items, int offSize = 0)
    {
        if (items.Count == 0)
        {
            return [0, 0];
        }

        int total = items.Sum(static item => item.Length) + 1;
        if (offSize == 0)
        {
            offSize = total <= 0xFF ? 1 : total <= 0xFFFF ? 2 : total <= 0xFFFFFF ? 3 : 4;
        }

        var bytes = new List<byte> { (byte)(items.Count >> 8), (byte)items.Count, (byte)offSize };
        int offset = 1;
        for (int i = 0; i <= items.Count; i++)
        {
            for (int b = offSize - 1; b >= 0; b--)
            {
                bytes.Add((byte)(offset >> (8 * b)));
            }

            if (i < items.Count)
            {
                offset += items[i].Length;
            }
        }

        foreach (byte[] item in items)
        {
            bytes.AddRange(item);
        }

        return [.. bytes];
    }

    public static byte[] Op(int op)
    {
        return op >= 0x0C00 ? [12, (byte)(op - 0x0C00)] : [(byte)op];
    }

    public byte[] Build()
    {
        bool cid = FontDicts is not null;
        byte[] header = [Major, 0, 4, 4];
        byte[] names = Index([Encoding8(FontName)]);
        byte[] strings = Index([.. Strings.Select(Encoding8)]);
        byte[] globals = Index(GlobalSubrs);
        byte[] charStrings = Index(Glyphs);

        // The Top DICT has a fixed length, so its INDEX length is known before the offsets are.
        byte[] topProbe = TopDict(cid, 0, 0, OmitCharStrings ? -1 : 0, 0, 0, 0, 0);
        int topIndexLength = Index([topProbe]).Length;
        int position = header.Length + names.Length + topIndexLength + strings.Length + globals.Length;

        int charsetOffset = Charset is null ? CharsetId : position;
        position += Charset?.Length ?? 0;
        int encodingOffset = cid ? 0 : Encoding is null ? EncodingId : position;
        position += cid ? 0 : Encoding?.Length ?? 0;
        int fdSelectOffset = position;
        position += cid ? FdSelect?.Length ?? 0 : 0;
        int charStringsOffset = position;
        position += charStrings.Length;

        var tail = new List<byte>();
        int privateSize = 0;
        int privateOffset = 0;
        int fdArrayOffset = 0;
        if (!cid)
        {
            byte[] privateDict = PrivateDict(DefaultWidth, NominalWidth, LocalSubrs.Count > 0);
            privateSize = privateDict.Length;
            privateOffset = position;
            tail.AddRange(privateDict);
            if (LocalSubrs.Count > 0)
            {
                tail.AddRange(Index(LocalSubrs));
            }
        }
        else
        {
            // FDArray first (fixed-length Font DICTs), then each Private DICT with its local subroutines.
            List<CffTestFontDict> fontDicts = FontDicts!;
            int fdArrayLength = Index([.. fontDicts.Select(static fd => FontDict(0, 0, fd.FontMatrixOperands))]).Length;
            fdArrayOffset = position;
            int privatePosition = position + fdArrayLength;
            var fontDictBytes = new List<byte[]>();
            var privates = new List<byte>();
            foreach (CffTestFontDict fd in fontDicts)
            {
                byte[] privateDict = PrivateDict(fd.DefaultWidth, fd.NominalWidth, fd.LocalSubrs.Count > 0);
                fontDictBytes.Add(FontDict(privateDict.Length, privatePosition + privates.Count, fd.FontMatrixOperands));
                privates.AddRange(privateDict);
                if (fd.LocalSubrs.Count > 0)
                {
                    privates.AddRange(Index(fd.LocalSubrs));
                }
            }

            tail.AddRange(Index(fontDictBytes));
            tail.AddRange(privates);
        }

        byte[] top = TopDict(cid, charsetOffset, encodingOffset, OmitCharStrings ? -1 : charStringsOffset, privateSize, privateOffset, fdArrayOffset, fdSelectOffset);
        var bytes = new List<byte>();
        bytes.AddRange(header);
        bytes.AddRange(names);
        bytes.AddRange(Index([top]));
        bytes.AddRange(strings);
        bytes.AddRange(globals);
        bytes.AddRange(Charset ?? []);
        if (!cid)
        {
            bytes.AddRange(Encoding ?? []);
        }
        else
        {
            bytes.AddRange(FdSelect ?? []);
        }

        bytes.AddRange(charStrings);
        bytes.AddRange(tail);
        return [.. bytes];
    }

    private static byte[] Encoding8(string text)
    {
        return System.Text.Encoding.Latin1.GetBytes(text);
    }

    private static byte[] FontDict(int privateSize, int privateOffset, byte[]? fontMatrixOperands = null)
    {
        byte[] matrix = fontMatrixOperands is null ? [] : [.. fontMatrixOperands, .. Op(CffDict.FontMatrix)];
        return [.. matrix, .. Int32(privateSize), .. Int32(privateOffset), .. Op(CffDict.Private)];
    }

    private byte[] TopDict(bool cid, int charset, int encoding, int charStrings, int privateSize, int privateOffset, int fdArray, int fdSelect)
    {
        var bytes = new List<byte>();
        if (cid)
        {
            // ROS: the strings 391 and 392 of the String INDEX, supplement 0.
            bytes.AddRange([.. Int32(391), .. Int32(392), .. Int32(0), .. Op(CffDict.Ros)]);
        }

        bytes.AddRange(ExtraTopDict);
        bytes.AddRange([.. Int32(charset), .. Op(CffDict.Charset)]);
        if (!cid)
        {
            bytes.AddRange([.. Int32(encoding), .. Op(CffDict.Encoding)]);
        }

        if (charStrings >= 0)
        {
            bytes.AddRange([.. Int32(charStrings), .. Op(CffDict.CharStrings)]);
        }

        if (cid)
        {
            bytes.AddRange([.. Int32(fdArray), .. Op(CffDict.FdArray), .. Int32(fdSelect), .. Op(CffDict.FdSelect)]);
        }
        else
        {
            bytes.AddRange([.. Int32(privateSize), .. Int32(privateOffset), .. Op(CffDict.Private)]);
        }

        return [.. bytes];
    }

    private byte[] PrivateDict(int defaultWidth, int nominalWidth, bool hasSubrs)
    {
        var bytes = new List<byte>();
        bytes.AddRange(ExtraPrivateDict);
        bytes.AddRange([.. Int(defaultWidth), .. Op(CffDict.DefaultWidthX), .. Int(nominalWidth), .. Op(CffDict.NominalWidthX)]);
        if (hasSubrs)
        {
            // Subrs is relative to the Private DICT; the INDEX follows the DICT, whose length includes this five-byte operand.
            int length = bytes.Count + 6;
            bytes.AddRange([.. Int32(length), .. Op(CffDict.Subrs)]);
        }

        return [.. bytes];
    }
}

/// <summary>Helpers to run fonts made by <see cref="CffFontBuilder"/>.</summary>
internal static class CffTestFonts
{
    public static (CffTable Table, CollectingDiagnosticsSink Sink) Parse(byte[] cff)
    {
        (TableDiagnostics diagnostics, CollectingDiagnosticsSink sink) = TableBytes.Context("CFF ");
        return (CffTable.Parse(cff, diagnostics), sink);
    }

    /// <summary>A name-keyed font whose glyph 1 is the charstring.</summary>
    public static CffFontBuilder WithGlyph(byte[] charstring)
    {
        var builder = new CffFontBuilder();
        builder.Glyphs.Add(Cs.Build("endchar"));
        builder.Glyphs.Add(charstring);
        return builder;
    }

    /// <summary>Draws glyph 1 of a name-keyed font with that charstring.</summary>
    public static string Draw(params object[] tokens)
    {
        (CffTable table, _) = Parse(WithGlyph(Cs.Build(tokens)).Build());
        var sink = new RecordingPathSink();
        Assert.IsTrue(table.TryDrawGlyph(1, sink, out _));
        return sink.Text;
    }

    /// <summary>Interprets glyph 1 and returns the outcome.</summary>
    public static CharstringError Error(CffFontBuilder builder, int glyphId = 1)
    {
        (CffTable table, _) = Parse(builder.Build());
        return table.Interpret(glyphId, new CharstringPath(), out _);
    }
}
