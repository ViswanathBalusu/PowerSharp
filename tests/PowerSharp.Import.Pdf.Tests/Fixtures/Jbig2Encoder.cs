// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// Writes JBIG2 data for the tests (ITU-T T.88): region coders that follow the figures and tables of the standard pixel by pixel, and segments. What only
/// this encoder and the decoder agree on is not proven against the standard; the data of annex H and the codes of annex B are.
/// </summary>
internal static class Jbig2Encoder
{
    // Figures 3 to 6: the fixed pixels, and the adaptive ones at their nominal places as the last entries. The digit is the pixel in the context of the
    // prediction bit (figures 8 to 11).
    private static readonly (int X, int Y, int Prediction)[][] s_templates =
    [
        [
            (-1, -2, 0), (0, -2, 0), (1, -2, 1), (-2, -1, 1), (-1, -1, 1), (0, -1, 0), (1, -1, 0), (2, -1, 1), (-4, 0, 0), (-3, 0, 1), (-2, 0, 0), (-1, 0, 1),
            (3, -1, 0), (-3, -1, 0), (2, -2, 1), (-2, -2, 1),
        ],
        [
            (-1, -2, 0), (0, -2, 0), (1, -2, 1), (2, -2, 1), (-2, -1, 1), (-1, -1, 1), (0, -1, 0), (1, -1, 0), (2, -1, 1), (-3, 0, 1), (-2, 0, 0), (-1, 0, 1),
            (3, -1, 0),
        ],
        [(-1, -2, 0), (0, -2, 0), (1, -2, 1), (-2, -1, 1), (-1, -1, 1), (0, -1, 0), (1, -1, 0), (-2, 0, 0), (-1, 0, 1), (2, -1, 1)],
        [(-3, -1, 0), (-2, -1, 1), (-1, -1, 1), (0, -1, 0), (1, -1, 0), (-4, 0, 0), (-3, 0, 1), (-2, 0, 0), (-1, 0, 1), (2, -1, 1)],
    ];

    // Figures 12 and 13: the pixels of the decoded bitmap and those of the reference, the adaptive pixel first in both lists.
    private static readonly (int X, int Y)[] s_refined0 = [(-1, -1), (0, -1), (1, -1), (-1, 0)];
    private static readonly (int X, int Y)[] s_reference0 = [(-1, -1), (0, -1), (1, -1), (-1, 0), (0, 0), (1, 0), (-1, 1), (0, 1), (1, 1)];
    private static readonly (int X, int Y)[] s_refined1 = [(-1, -1), (0, -1), (1, -1), (-1, 0)];
    private static readonly (int X, int Y)[] s_reference1 = [(0, -1), (-1, 0), (0, 0), (1, 0), (0, 1), (1, 1)];

    public static MqContext[] Contexts(int count = 1 << 16)
    {
        return [.. Enumerable.Range(0, count).Select(static _ => new MqContext())];
    }

    public static (int X, int Y)[] Nominal(int template)
    {
        return [.. s_templates[template].TakeLast(template == 0 ? 4 : 1).Select(static p => (p.X, p.Y))];
    }

    /// <summary>Codes a generic region (section 6.2.5.7).</summary>
    public static void Generic(MqEncoder encoder, MqContext[] contexts, Picture picture, int template, (int X, int Y)[] pixels, bool prediction, Picture? skip = null)
    {
        (int X, int Y, int Prediction)[] all = [.. s_templates[template]];
        int predicted = all.Aggregate(0, static (value, pixel) => (value << 1) | pixel.Prediction);
        for (int i = 0; i < pixels.Length; i++)
        {
            all[all.Length - pixels.Length + i] = (pixels[i].X, pixels[i].Y, 0);
        }

        bool before = false;
        for (int y = 0; y < picture.Height; y++)
        {
            if (prediction)
            {
                bool same = Enumerable.Range(0, picture.Width).All(x => picture[x, y] == picture[x, y - 1]);
                encoder.Encode(contexts[predicted], same != before ? 1 : 0);
                before = same;
                if (same)
                {
                    continue;
                }
            }

            for (int x = 0; x < picture.Width; x++)
            {
                if (skip is not null && skip[x, y] != 0)
                {
                    continue;
                }

                int context = 0;
                foreach ((int dx, int dy, _) in all)
                {
                    context = (context << 1) | picture[x + dx, y + dy];
                }

                encoder.Encode(contexts[context], picture[x, y]);
            }
        }
    }

    /// <summary>Codes a refinement (section 6.3.5.6).</summary>
    public static void Refinement(
        MqEncoder encoder,
        MqContext[] contexts,
        Picture picture,
        Picture reference,
        int offsetX,
        int offsetY,
        int template,
        (int X, int Y)[]? pixels = null,
        bool prediction = false)
    {
        (int X, int Y)[] refined = [.. template == 0 ? s_refined0 : s_refined1];
        (int X, int Y)[] around = [.. template == 0 ? s_reference0 : s_reference1];
        int predicted = 1 << (around.Length - 1 - Array.IndexOf(around, (0, 0)));
        if (pixels is not null)
        {
            refined[0] = pixels[0];
            around[0] = pixels[1];
        }

        bool before = false;
        for (int y = 0; y < picture.Height; y++)
        {
            bool typical = false;
            if (prediction)
            {
                typical = Enumerable.Range(0, picture.Width).All(x => Uniform(x, y) is not { } value || value == picture[x, y]);
                encoder.Encode(contexts[predicted], typical != before ? 1 : 0);
                before = typical;
            }

            for (int x = 0; x < picture.Width; x++)
            {
                if (typical && Uniform(x, y) is not null)
                {
                    continue;
                }

                int context = 0;
                foreach ((int dx, int dy) in refined)
                {
                    context = (context << 1) | picture[x + dx, y + dy];
                }

                foreach ((int dx, int dy) in around)
                {
                    context = (context << 1) | reference[x - offsetX + dx, y - offsetY + dy];
                }

                encoder.Encode(contexts[context], picture[x, y]);
            }
        }

        int? Uniform(int x, int y)
        {
            int value = reference[x - offsetX, y - offsetY];
            for (int i = 0; i < 9; i++)
            {
                if (reference[x - offsetX + (i % 3) - 1, y - offsetY + (i / 3) - 1] != value)
                {
                    return null;
                }
            }

            return value;
        }
    }

    /// <summary>Makes a segment: header and data.</summary>
    public static byte[] Segment(int number, int type, int page, int[] references, byte[] data, bool unknownLength = false)
    {
        List<byte> bytes = [.. Int32(number), (byte)type];
        if (references.Length <= 4)
        {
            bytes.Add((byte)(references.Length << 5));
        }
        else
        {
            bytes.AddRange(Int32(unchecked((int)0xE0000000) | references.Length));
            bytes.AddRange(new byte[(references.Length + 8) / 8]);
        }

        foreach (int reference in references)
        {
            bytes.AddRange(number <= 256 ? [(byte)reference] : number <= 65536 ? Int32(reference)[2..] : Int32(reference));
        }

        bytes.Add((byte)page);
        return [.. bytes, .. unknownLength ? [0xFF, 0xFF, 0xFF, 0xFF] : Int32(data.Length), .. data];
    }

    public static byte[] Page(int number, int width, int height, int flags = 0, int striping = 0)
    {
        return Segment(number, 48, 1, [], [.. Int32(width), .. Int32(height), .. new byte[8], (byte)flags, .. Int32(striping)[2..]]);
    }

    public static byte[] Region(int width, int height, int x, int y, int combination = 0)
    {
        return [.. Int32(width), .. Int32(height), .. Int32(x), .. Int32(y), (byte)combination];
    }

    public static byte[] Pixels(IEnumerable<(int X, int Y)> pixels)
    {
        return [.. pixels.SelectMany(static p => new[] { (byte)(sbyte)p.X, (byte)(sbyte)p.Y })];
    }

    public static byte[] GenericData(Picture picture, int x, int y, int template, (int X, int Y)[]? pixels = null, bool prediction = false, int combination = 0)
    {
        pixels ??= Nominal(template);
        var encoder = new MqEncoder();
        Generic(encoder, Contexts(), picture, template, pixels, prediction);
        return
        [
            .. Region(picture.Width, picture.Height, x, y, combination), (byte)((template << 1) | (prediction ? 8 : 0)), .. Pixels(pixels), .. encoder.Finish(),
        ];
    }

    public static byte[] Int32(int value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteInt32BigEndian(bytes, value);
        return bytes;
    }
}

/// <summary>Codes integers and identifiers with their arithmetic contexts (ITU-T T.88 annex A).</summary>
internal sealed class IntegerEncoder(MqEncoder encoder)
{
    private readonly Dictionary<string, MqContext[]> _contexts = [];

    /// <summary>Codes a value of one of the procedures, for example "IADT"; <see langword="null"/> is the out-of-band value.</summary>
    public void Encode(string procedure, int? value)
    {
        long magnitude = Math.Abs((long)(value ?? 0));
        string bits = value is null or < 0 ? "1" : "0";
        (string prefix, int length, int offset) = magnitude switch
        {
            < 4 => ("0", 2, 0),
            < 20 => ("10", 4, 4),
            < 84 => ("110", 6, 20),
            < 340 => ("1110", 8, 84),
            < 4436 => ("11110", 12, 340),
            _ => ("11111", 32, 4436),
        };
        bits += prefix + Convert.ToString(magnitude - offset, 2).PadLeft(length, '0');
        MqContext[] contexts = Get(procedure, 512);
        int previous = 1;
        foreach (char bit in bits)
        {
            encoder.Encode(contexts[previous], bit - '0');
            previous = previous < 256 ? (previous * 2) + bit - '0' : ((((previous * 2) + bit - '0') & 511) | 256);
        }
    }

    public void EncodeId(int id, int length)
    {
        MqContext[] contexts = Get("IAID", 1 << length);
        int previous = 1;
        for (int i = length - 1; i >= 0; i--)
        {
            int bit = (id >> i) & 1;
            encoder.Encode(contexts[previous], bit);
            previous = (previous * 2) + bit;
        }
    }

    private MqContext[] Get(string procedure, int count)
    {
        if (!_contexts.TryGetValue(procedure, out MqContext[]? contexts))
        {
            _contexts[procedure] = contexts = Jbig2Encoder.Contexts(count);
        }

        return contexts;
    }
}

/// <summary>Writes bits and Huffman codes, whose tables are the codes that annex B of ITU-T T.88 prints.</summary>
internal sealed class HuffmanEncoder
{
    /// <summary>The lines of tables B.1 to B.15 as "lowest:highest:bits:code", taken from the text of the standard.</summary>
    public static readonly string[] Tables =
    [
        string.Empty,
        "0:15:4:0 16:271:8:10 272:65807:16:110 65808:max:32:111",
        "0:0:0:0 1:1:0:10 2:2:0:110 3:10:3:1110 11:74:6:11110 75:max:32:111110 OOB:111111",
        "-256:-1:8:11111110 0:0:0:0 1:1:0:10 2:2:0:110 3:10:3:1110 11:74:6:11110 min:-257:32:11111111 75:max:32:1111110 OOB:111110",
        "1:1:0:0 2:2:0:10 3:3:0:110 4:11:3:1110 12:75:6:11110 76:max:32:11111",
        "-255:0:8:1111110 1:1:0:0 2:2:0:10 3:3:0:110 4:11:3:1110 12:75:6:11110 min:-256:32:1111111 76:max:32:111110",
        "-2048:-1025:10:11100 -1024:-513:9:1000 -512:-257:8:1001 -256:-129:7:1010 -128:-65:6:11101 -64:-33:5:11110 -32:-1:5:1011 0:127:7:00 128:255:7:010 "
            + "256:511:8:011 512:1023:9:1100 1024:2047:10:1101 min:-2049:32:111110 2048:max:32:111111",
        "-1024:-513:9:1000 -512:-257:8:000 -256:-129:7:1001 -128:-65:6:11010 -64:-33:5:11011 -32:-1:5:1010 0:31:5:1011 32:63:5:11100 64:127:6:11101 "
            + "128:255:7:1100 256:511:8:001 512:1023:9:010 1024:2047:10:011 min:-1025:32:11110 2048:max:32:11111",
        "-15:-8:3:11111100 -7:-6:1:111111100 -5:-4:1:11111101 -3:-3:0:111111101 -2:-2:0:1111100 -1:-1:0:1010 0:1:1:00 2:2:0:11010 3:3:0:111010 4:19:4:100 "
            + "20:21:1:111011 22:37:4:1011 38:69:5:1100 70:133:6:11011 134:261:7:11100 262:389:7:111100 390:645:8:1111101 646:1669:10:111101 "
            + "min:-16:32:111111110 1670:max:32:111111111 OOB:01",
        "-31:-16:4:11111100 -15:-12:2:111111100 -11:-8:2:11111101 -7:-6:1:111111101 -5:-4:1:1111100 -3:-2:1:1010 -1:0:1:010 1:2:1:011 3:4:1:11010 "
            + "5:6:1:111010 7:38:5:100 39:42:2:111011 43:74:5:1011 75:138:6:1100 139:266:7:11011 267:522:8:11100 523:778:8:111100 779:1290:9:1111101 "
            + "1291:3338:11:111101 min:-32:32:111111110 3339:max:32:111111111 OOB:00",
        "-21:-6:4:1111010 -5:-5:0:11111100 -4:-4:0:1111011 -3:-3:0:11000 -2:1:2:00 2:2:0:11001 3:3:0:110110 4:4:0:1111100 5:5:0:11111101 6:69:6:01 "
            + "70:101:5:11010 102:133:5:110111 134:197:6:111000 198:325:7:111001 326:581:8:111010 582:1093:9:111011 1094:2117:10:111100 "
            + "2118:4165:11:1111101 min:-22:32:11111110 4166:max:32:11111111 OOB:10",
        "1:1:0:0 2:3:1:10 4:4:0:1100 5:6:1:1101 7:8:1:11100 9:12:2:11101 13:16:2:111100 17:20:2:1111010 21:28:3:1111011 29:44:4:1111100 45:76:5:1111101 "
            + "77:140:6:1111110 141:max:32:1111111",
        "1:1:0:0 2:2:0:10 3:4:1:110 5:5:0:11100 6:7:1:11101 8:9:1:111100 10:10:0:1111010 11:12:1:1111011 13:16:2:1111100 17:24:3:1111101 25:40:4:1111110 "
            + "41:72:5:11111110 73:max:32:11111111",
        "1:1:0:0 2:2:0:100 3:3:0:1100 4:4:0:11100 5:6:1:1101 7:14:3:101 15:16:1:111010 17:20:2:111011 21:28:3:111100 29:44:4:111101 45:76:5:111110 "
            + "77:140:6:1111110 141:max:32:1111111",
        "-2:-2:0:100 -1:-1:0:101 0:0:0:0 1:1:0:110 2:2:0:111",
        "-24:-9:4:1111100 -8:-5:2:111100 -4:-3:1:11100 -2:-2:0:1100 -1:-1:0:100 0:0:0:0 1:1:0:101 2:2:0:1101 3:4:1:11101 5:8:2:111101 9:24:4:1111101 "
            + "min:-25:32:1111110 25:max:32:1111111",
    ];

    private readonly System.Text.StringBuilder _bits = new();

    /// <summary>Writes a value with a standard table or with a table in the same notation.</summary>
    public void Encode(string table, long? value)
    {
        foreach (string line in table.Split(' '))
        {
            string[] parts = line.Split(':');
            if (parts[0] == "OOB")
            {
                if (value is null)
                {
                    _ = _bits.Append(parts[1]);
                    return;
                }

                continue;
            }

            long low = parts[0] == "min" ? int.MinValue : long.Parse(parts[0], System.Globalization.CultureInfo.InvariantCulture);
            long high = parts[1] == "max" ? int.MaxValue : long.Parse(parts[1], System.Globalization.CultureInfo.InvariantCulture);
            if (value >= low && value <= high)
            {
                _ = _bits.Append(parts[3]);
                Bits(parts[0] == "min" ? high - value.Value : value.Value - low, int.Parse(parts[2], System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
        }

        throw new ArgumentOutOfRangeException(nameof(value), value, table);
    }

    public void Encode(int table, long? value)
    {
        Encode(Tables[table], value);
    }

    public void Bits(long value, int count)
    {
        if (count > 0)
        {
            _ = _bits.Append(Convert.ToString(value, 2).PadLeft(count, '0'));
        }
    }

    public void Align()
    {
        while (_bits.Length % 8 != 0)
        {
            _ = _bits.Append('0');
        }
    }

    public void Bytes(byte[] bytes)
    {
        Align();
        foreach (byte value in bytes)
        {
            Bits(value, 8);
        }
    }

    public byte[] Finish()
    {
        Align();
        string bits = _bits.ToString();
        return [.. Enumerable.Range(0, bits.Length / 8).Select(i => Convert.ToByte(bits.Substring(i * 8, 8), 2))];
    }
}
