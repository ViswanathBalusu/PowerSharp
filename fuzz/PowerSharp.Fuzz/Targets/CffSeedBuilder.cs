// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// Writes Type 2 charstrings from text such as <c>50 100 0 rmoveto 200 700 rlineto endchar</c>: an integer or decimal is a number, a
/// word is an operator of the Type 2 charstring format (Adobe Technical Note 5177), and <c>0x</c> followed by two hexadecimal digits is
/// one raw byte (the mask after <c>hintmask</c>). The seeds of the CFF targets (T12.21.03) are written with it.
/// </summary>
internal static class Type2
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

    /// <summary>Compiles a charstring program.</summary>
    /// <param name="program">The program: numbers, operator names and <c>0xNN</c> bytes separated by spaces.</param>
    /// <returns>The charstring.</returns>
    /// <exception cref="ArgumentException">A word is neither a number nor an operator.</exception>
    public static byte[] Compile(string program)
    {
        List<byte> bytes = [];
        foreach (string word in program.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (s_operators.TryGetValue(word, out byte[]? op))
            {
                bytes.AddRange(op);
            }
            else if (word.StartsWith("0x", StringComparison.Ordinal))
            {
                bytes.Add(byte.Parse(word.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture));
            }
            else if (int.TryParse(word, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int integer))
            {
                Number(bytes, integer);
            }
            else if (double.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out double real))
            {
                int fixedPoint = (int)Math.Round(real * 65536);
                bytes.Add(255);
                bytes.Add((byte)(fixedPoint >> 24));
                bytes.Add((byte)(fixedPoint >> 16));
                bytes.Add((byte)(fixedPoint >> 8));
                bytes.Add((byte)fixedPoint);
            }
            else
            {
                throw new ArgumentException("Unknown charstring word '" + word + "'.", nameof(program));
            }
        }

        return [.. bytes];
    }

    /// <summary>Writes an integer in the shortest charstring form.</summary>
    /// <param name="bytes">The charstring so far.</param>
    /// <param name="value">The value.</param>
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

/// <summary>
/// Writes a CFF font program (Adobe Technical Note 5176) byte by byte: the header, the Name, Top DICT, String and Global Subr
/// INDEXes, a charset, an encoding or FDSelect, the CharStrings INDEX, and the Private DICT or the Font DICTs with their local
/// subroutines. DICT offsets use the five-byte integer form so that the layout is computed in one pass.
/// </summary>
internal sealed class CffSeedBuilder
{
    private const int TopCharset = 15;
    private const int TopEncoding = 16;
    private const int TopCharStrings = 17;
    private const int TopPrivate = 18;
    private const int PrivateSubrs = 19;
    private const int PrivateDefaultWidth = 20;
    private const int PrivateNominalWidth = 21;
    private const int TopFontBBox = 5;
    private const int TopRos = 0x0C1E;
    private const int TopFdArray = 0x0C24;
    private const int TopFdSelect = 0x0C25;

    /// <summary>Gets or sets the PostScript name of the font.</summary>
    public string FontName { get; set; } = "FuzzCff";

    /// <summary>Gets the custom strings, which have the SIDs from 391.</summary>
    public List<string> Strings { get; } = [];

    /// <summary>Gets the charstrings of the glyphs, <c>.notdef</c> first.</summary>
    public List<byte[]> Glyphs { get; } = [];

    /// <summary>Gets the global subroutines.</summary>
    public List<byte[]> GlobalSubrs { get; } = [];

    /// <summary>Gets the local subroutines of a name-keyed font.</summary>
    public List<byte[]> LocalSubrs { get; } = [];

    /// <summary>Gets or sets <c>defaultWidthX</c> of a name-keyed font.</summary>
    public int DefaultWidth { get; set; } = 500;

    /// <summary>Gets or sets <c>nominalWidthX</c> of a name-keyed font.</summary>
    public int NominalWidth { get; set; } = 600;

    /// <summary>Gets or sets the charset data, or <see langword="null"/> for the predefined charset <see cref="CharsetId"/>.</summary>
    public byte[]? Charset { get; set; }

    /// <summary>Gets or sets the predefined charset (0 ISOAdobe, 1 Expert, 2 ExpertSubset) used when <see cref="Charset"/> is <see langword="null"/>.</summary>
    public int CharsetId { get; set; }

    /// <summary>Gets or sets the encoding data, or <see langword="null"/> for the predefined encoding <see cref="EncodingId"/>.</summary>
    public byte[]? Encoding { get; set; }

    /// <summary>Gets or sets the predefined encoding (0 Standard, 1 Expert) used when <see cref="Encoding"/> is <see langword="null"/>.</summary>
    public int EncodingId { get; set; }

    /// <summary>Gets or sets the Font DICTs of a CID-keyed font (default width, nominal width and local subroutines each); a non-null value makes the font CID-keyed.</summary>
    public List<(int DefaultWidth, int NominalWidth, List<byte[]> LocalSubrs)>? FontDicts { get; set; }

    /// <summary>Gets or sets the FDSelect data of a CID-keyed font.</summary>
    public byte[]? FdSelect { get; set; }

    /// <summary>Writes a charset of format 0: one SID per glyph after <c>.notdef</c>.</summary>
    /// <param name="sids">The SIDs.</param>
    /// <returns>The charset.</returns>
    public static byte[] Charset0(params int[] sids)
    {
        return new FontBytes().U8(0).U16(sids).ToArray();
    }

    /// <summary>Writes a charset of format 1: ranges of consecutive SIDs.</summary>
    /// <param name="ranges">The first SID and the number of SIDs after it in each range.</param>
    /// <returns>The charset.</returns>
    public static byte[] Charset1(params (int First, int Left)[] ranges)
    {
        FontBytes bytes = new FontBytes().U8(1);
        foreach ((int first, int left) in ranges)
        {
            bytes.U16(first).U8(left);
        }

        return bytes.ToArray();
    }

    /// <summary>Writes an encoding of format 0: the code of each glyph after <c>.notdef</c>.</summary>
    /// <param name="codes">The codes.</param>
    /// <returns>The encoding.</returns>
    public static byte[] Encoding0(params int[] codes)
    {
        return new FontBytes().U8(0, codes.Length).U8(codes).ToArray();
    }

    /// <summary>Writes an FDSelect of format 3: ranges of glyphs that use one Font DICT.</summary>
    /// <param name="glyphCount">The number of glyphs, which closes the last range.</param>
    /// <param name="ranges">The first glyph and the Font DICT of each range.</param>
    /// <returns>The FDSelect.</returns>
    public static byte[] FdSelect3(int glyphCount, params (int First, int Fd)[] ranges)
    {
        FontBytes bytes = new FontBytes().U8(3).U16(ranges.Length);
        foreach ((int first, int fd) in ranges)
        {
            bytes.U16(first).U8(fd);
        }

        return bytes.U16(glyphCount).ToArray();
    }

    /// <summary>Writes an INDEX.</summary>
    /// <param name="items">The items.</param>
    /// <returns>The INDEX.</returns>
    public static byte[] Index(IReadOnlyList<byte[]> items)
    {
        if (items.Count == 0)
        {
            return [0, 0];
        }

        int total = 1;
        foreach (byte[] item in items)
        {
            total += item.Length;
        }

        int offSize = total <= 0xFF ? 1 : total <= 0xFFFF ? 2 : total <= 0xFFFFFF ? 3 : 4;
        List<byte> bytes = [(byte)(items.Count >> 8), (byte)items.Count, (byte)offSize];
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

    /// <summary>Writes the CFF font program.</summary>
    /// <returns>The bytes.</returns>
    public byte[] Build()
    {
        bool cid = FontDicts is not null;
        byte[] header = [1, 0, 4, 4];
        byte[] names = Index([System.Text.Encoding.Latin1.GetBytes(FontName)]);
        byte[] strings = Index([.. Strings.Select(static s => System.Text.Encoding.Latin1.GetBytes(s))]);
        byte[] globals = Index(GlobalSubrs);
        byte[] charStrings = Index(Glyphs);

        // The Top DICT has a fixed length, so the length of its INDEX is known before the offsets in it are.
        int topIndexLength = Index([TopDict(cid, 0, 0, 0, 0, 0, 0, 0)]).Length;
        int position = header.Length + names.Length + topIndexLength + strings.Length + globals.Length;
        int charsetOffset = Charset is null ? CharsetId : position;
        position += Charset?.Length ?? 0;
        int encodingOffset = cid ? 0 : Encoding is null ? EncodingId : position;
        position += cid ? 0 : Encoding?.Length ?? 0;
        int fdSelectOffset = position;
        position += cid ? FdSelect?.Length ?? 0 : 0;
        int charStringsOffset = position;
        position += charStrings.Length;

        List<byte> tail = [];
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
            // The FDArray comes first (its Font DICTs have a fixed length), then each Private DICT with its local subroutines.
            List<(int DefaultWidth, int NominalWidth, List<byte[]> LocalSubrs)> fontDicts = FontDicts!;
            int fdArrayLength = Index([.. fontDicts.Select(static _ => FontDict(0, 0))]).Length;
            fdArrayOffset = position;
            int privatePosition = position + fdArrayLength;
            List<byte[]> fontDictBytes = [];
            List<byte> privates = [];
            foreach ((int defaultWidth, int nominalWidth, List<byte[]> localSubrs) in fontDicts)
            {
                byte[] privateDict = PrivateDict(defaultWidth, nominalWidth, localSubrs.Count > 0);
                fontDictBytes.Add(FontDict(privateDict.Length, privatePosition + privates.Count));
                privates.AddRange(privateDict);
                if (localSubrs.Count > 0)
                {
                    privates.AddRange(Index(localSubrs));
                }
            }

            tail.AddRange(Index(fontDictBytes));
            tail.AddRange(privates);
        }

        List<byte> bytes = [];
        bytes.AddRange(header);
        bytes.AddRange(names);
        bytes.AddRange(Index([TopDict(cid, charsetOffset, encodingOffset, charStringsOffset, privateSize, privateOffset, fdArrayOffset, fdSelectOffset)]));
        bytes.AddRange(strings);
        bytes.AddRange(globals);
        bytes.AddRange(Charset ?? []);
        bytes.AddRange(cid ? FdSelect ?? [] : Encoding ?? []);
        bytes.AddRange(charStrings);
        bytes.AddRange(tail);
        return [.. bytes];
    }

    private static byte[] Int32(int value)
    {
        return [29, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }

    private static byte[] Int(int value)
    {
        List<byte> bytes = [];
        if (value is >= -1131 and <= 1131)
        {
            // The charstring and DICT forms of an integer in this range are the same.
            Type2.Number(bytes, value);
            return [.. bytes];
        }

        return value is >= short.MinValue and <= short.MaxValue ? [28, (byte)(value >> 8), (byte)value] : Int32(value);
    }

    private static byte[] Op(int op)
    {
        return op >= 0x0C00 ? [12, (byte)(op - 0x0C00)] : [(byte)op];
    }

    private static byte[] FontDict(int privateSize, int privateOffset)
    {
        return [.. Int32(privateSize), .. Int32(privateOffset), .. Op(TopPrivate)];
    }

    private static byte[] PrivateDict(int defaultWidth, int nominalWidth, bool hasSubrs)
    {
        List<byte> bytes = [];
        bytes.AddRange([.. Int(defaultWidth), .. Op(PrivateDefaultWidth), .. Int(nominalWidth), .. Op(PrivateNominalWidth)]);
        if (hasSubrs)
        {
            // Subrs is relative to the Private DICT; the INDEX follows the DICT, whose length includes this five-byte operand and its operator.
            bytes.AddRange([.. Int32(bytes.Count + 6), .. Op(PrivateSubrs)]);
        }

        return [.. bytes];
    }

    private static byte[] TopDict(bool cid, int charset, int encoding, int charStrings, int privateSize, int privateOffset, int fdArray, int fdSelect)
    {
        List<byte> bytes = [];
        if (cid)
        {
            // ROS: the strings 391 and 392 (when the font has them; a name that is not there reads as a missing string), supplement 0.
            bytes.AddRange([.. Int32(391), .. Int32(392), .. Int32(0), .. Op(TopRos)]);
        }

        bytes.AddRange([.. Int(-50), .. Int(-250), .. Int(1000), .. Int(850), .. Op(TopFontBBox)]);
        bytes.AddRange([.. Int32(charset), .. Op(TopCharset)]);
        if (!cid)
        {
            bytes.AddRange([.. Int32(encoding), .. Op(TopEncoding)]);
        }

        bytes.AddRange([.. Int32(charStrings), .. Op(TopCharStrings)]);
        if (cid)
        {
            bytes.AddRange([.. Int32(fdArray), .. Op(TopFdArray), .. Int32(fdSelect), .. Op(TopFdSelect)]);
        }
        else
        {
            bytes.AddRange([.. Int32(privateSize), .. Int32(privateOffset), .. Op(TopPrivate)]);
        }

        return [.. bytes];
    }
}
