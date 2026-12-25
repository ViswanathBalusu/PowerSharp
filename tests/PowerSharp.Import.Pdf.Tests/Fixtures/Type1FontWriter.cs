// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>The forms of a Type 1 font file.</summary>
internal enum Type1Form
{
    /// <summary>The encrypted portion as bytes, as in <c>/FontFile</c>.</summary>
    Raw,

    /// <summary>The encrypted portion as hexadecimal digits.</summary>
    Pfa,

    /// <summary>With the segment headers of Windows.</summary>
    Pfb,
}

/// <summary>Writes Type 1 fonts (Adobe Type 1 Font Format, chapters 2, 6 and 7) from charstrings in text form: numbers and command names.</summary>
internal sealed class Type1FontWriter
{
    private static readonly Dictionary<string, byte[]> s_commands = new()
    {
        ["hstem"] = [1],
        ["vstem"] = [3],
        ["vmoveto"] = [4],
        ["rlineto"] = [5],
        ["hlineto"] = [6],
        ["vlineto"] = [7],
        ["rrcurveto"] = [8],
        ["closepath"] = [9],
        ["callsubr"] = [10],
        ["return"] = [11],
        ["hsbw"] = [13],
        ["endchar"] = [14],
        ["rmoveto"] = [21],
        ["hmoveto"] = [22],
        ["vhcurveto"] = [30],
        ["hvcurveto"] = [31],
        ["dotsection"] = [12, 0],
        ["vstem3"] = [12, 1],
        ["hstem3"] = [12, 2],
        ["seac"] = [12, 6],
        ["sbw"] = [12, 7],
        ["div"] = [12, 12],
        ["callothersubr"] = [12, 16],
        ["pop"] = [12, 17],
        ["setcurrentpoint"] = [12, 33],
    };

    /// <summary>The first four subroutines that the specification requires (section 8.3).</summary>
    public static IReadOnlyList<string> StandardSubroutines { get; } =
    [
        "3 0 callothersubr pop pop setcurrentpoint return",
        "0 1 callothersubr return",
        "0 2 callothersubr return",
        "return",
    ];

    public Dictionary<string, string> Glyphs { get; init; } = new() { [".notdef"] = "0 250 hsbw endchar" };

    public IReadOnlyList<string> Subroutines { get; init; } = StandardSubroutines;

    public string Encoding { get; init; } = "/Encoding StandardEncoding def";

    public string Matrix { get; init; } = "[0.001 0 0 0.001 0 0]";

    public string Extra { get; init; } = string.Empty;

    /// <summary>The value of lenIV; not written when it is the default.</summary>
    public int RandomBytes { get; init; } = 4;

    public string ReadOperator { get; init; } = "RD";

    public static byte[] Assemble(string charstring)
    {
        List<byte> code = [];
        foreach (string word in charstring.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            if (s_commands.TryGetValue(word, out byte[]? command))
            {
                code.AddRange(command);
                continue;
            }

            int value = int.Parse(word, CultureInfo.InvariantCulture);
            if (value is >= -107 and <= 107)
            {
                code.Add((byte)(value + 139));
            }
            else if (value is >= 108 and <= 1131)
            {
                code.AddRange([(byte)(((value - 108) / 256) + 247), (byte)((value - 108) % 256)]);
            }
            else if (value is >= -1131 and <= -108)
            {
                code.AddRange([(byte)(((-value - 108) / 256) + 251), (byte)((-value - 108) % 256)]);
            }
            else
            {
                byte[] number = new byte[5];
                number[0] = 255;
                BinaryPrimitives.WriteInt32BigEndian(number.AsSpan(1), value);
                code.AddRange(number);
            }
        }

        return [.. code];
    }

    /// <summary>The encryption of section 7.1, with zeros as the random bytes.</summary>
    public static byte[] Encrypt(byte[] plain, int key, int randomBytes)
    {
        if (randomBytes < 0)
        {
            return plain;
        }

        byte[] cipher = new byte[plain.Length + randomBytes];
        for (int i = 0; i < cipher.Length; i++)
        {
            cipher[i] = (byte)((i < randomBytes ? 0 : plain[i - randomBytes]) ^ (key >> 8));
            key = ((cipher[i] + key) * 52845 + 22719) % 65536;
        }

        return cipher;
    }

    public byte[] Write(Type1Form form = Type1Form.Raw)
    {
        byte[] clear = Text($"%!PS-AdobeFont-1.0: TestFont 001.000\n11 dict begin\n/FontInfo 2 dict dup begin /FullName (Test \\) (Font)) readonly def end readonly def\n"
            + $"/FontName /TestFont def\n{Encoding}\n/PaintType 0 def /FontType 1 def\n/FontMatrix {Matrix} readonly def\n/FontBBox {{0 -200 1000 800}} readonly def\n{Extra}\ncurrentdict end\ncurrentfile eexec\n");
        byte[] cipher = Encrypt(WritePrivate(), 55665, 4);
        byte[] trailer = Text(string.Concat(Enumerable.Repeat(new string('0', 64) + "\n", 8)) + "cleartomark\n");
        return form switch
        {
            Type1Form.Pfb => [.. Segment(1, clear), .. Segment(2, cipher), .. Segment(1, trailer), 0x80, 3],
            Type1Form.Pfa => [.. clear, .. Text(string.Join('\n', Convert.ToHexStringLower(cipher).Chunk(64).Select(c => new string(c)))), (byte)'\n', .. trailer],
            _ => [.. clear, .. cipher, .. trailer],
        };
    }

    private static byte[] Text(string text)
    {
        return System.Text.Encoding.Latin1.GetBytes(text);
    }

    private static byte[] Segment(byte type, byte[] data)
    {
        byte[] header = [0x80, type, 0, 0, 0, 0];
        BinaryPrimitives.WriteInt32LittleEndian(header.AsSpan(2), data.Length);
        return [.. header, .. data];
    }

    private byte[] WritePrivate()
    {
        List<byte> bytes = [.. Text("dup /Private 8 dict dup begin\n/RD {string currentfile exch readstring pop} executeonly def\n/ND {noaccess def} executeonly def\n/NP {noaccess put} executeonly def\n/BlueValues [] def\n/password 5839 def\n")];
        if (RandomBytes != 4)
        {
            bytes.AddRange(Text($"/lenIV {RandomBytes} def\n"));
        }

        bytes.AddRange(Text($"/Subrs {Subroutines.Count} array\n"));
        for (int i = 0; i < Subroutines.Count; i++)
        {
            Entry($"dup {i}", Subroutines[i], "NP");
        }

        bytes.AddRange(Text($"ND\n2 index /CharStrings {Glyphs.Count} dict dup begin\n"));
        foreach ((string name, string charstring) in Glyphs)
        {
            Entry("/" + name, charstring, "ND");
        }

        bytes.AddRange(Text("end\nend\nreadonly put\nnoaccess put\ndup/FontName get exch definefont pop\nmark currentfile closefile\n"));
        return [.. bytes];

        void Entry(string start, string charstring, string end)
        {
            byte[] cipher = Encrypt(Assemble(charstring), 4330, RandomBytes);
            bytes.AddRange(Text($"{start} {cipher.Length} {ReadOperator} "));
            bytes.AddRange(cipher);
            bytes.AddRange(Text($" {end}\n"));
        }
    }
}
