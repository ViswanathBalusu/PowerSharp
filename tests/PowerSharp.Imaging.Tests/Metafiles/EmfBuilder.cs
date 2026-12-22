// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Imaging.Tests.Metafiles;

/// <summary>
/// Writes enhanced metafiles by hand from the record layouts of [MS-EMF] section 2.3. The reference device has 1000 pixels on 254 mm, so a pixel
/// is 0.254 mm or 0.72 pt, and the frame is as large as the picture.
/// </summary>
internal sealed class EmfBuilder
{
    internal const float PointsPerPixel = 0.72f;

    private readonly List<byte[]> _records = [];
    private readonly int _width;
    private readonly int _height;

    internal EmfBuilder(int width = 100, int height = 100)
    {
        _width = width;
        _height = height;
    }

    internal int[]? Frame { get; init; }

    internal int Micrometers { get; init; } = 254_000;

    internal ushort Handles { get; init; } = 32;

    private static int[] NoBounds => [0, 0, -1, -1];

    internal static byte[] Bytes(params object[] values)
    {
        var stream = new MemoryStream();
        using var writer = new BinaryWriter(stream);
        foreach (object value in values)
        {
            switch (value)
            {
                case int number:
                    writer.Write(number);
                    break;
                case uint number:
                    writer.Write(number);
                    break;
                case float number:
                    writer.Write(number);
                    break;
                case short number:
                    writer.Write(number);
                    break;
                case ushort number:
                    writer.Write(number);
                    break;
                case byte number:
                    writer.Write(number);
                    break;
                case int[] numbers:
                    Array.ForEach(numbers, writer.Write);
                    break;
                case float[] numbers:
                    Array.ForEach(numbers, writer.Write);
                    break;
                case short[] numbers:
                    Array.ForEach(numbers, writer.Write);
                    break;
                case byte[] bytes:
                    writer.Write(bytes);
                    break;
                case string text:
                    writer.Write(Encoding.Unicode.GetBytes(text));
                    break;
                default:
                    throw new ArgumentException(value.GetType().Name);
            }
        }

        return stream.ToArray();
    }

    /// <summary>Makes a bitmap of 32 bits per pixel, whose rows go from the bottom to the top. Pixels are 0xAARRGGBB, given from the top.</summary>
    internal static byte[] Header(int width, int height, short bits, params int[] palette)
    {
        return Bytes(40, width, height, (short)1, bits, 0, 0, 0, 0, palette.Length, 0, palette);
    }

    internal static int[] Pixels(int width, params uint[] fromTop)
    {
        int[] result = new int[fromTop.Length];
        int rows = fromTop.Length / width;
        for (int i = 0; i < result.Length; i++)
        {
            result[i] = (int)fromTop[((rows - 1 - (i / width)) * width) + (i % width)];
        }

        return result;
    }

    internal static byte[] Region(params int[] boxes)
    {
        return Bytes(32, 1, boxes.Length / 4, boxes.Length * 4, 0, 0, 100, 100, boxes);
    }

    internal EmfBuilder Raw(byte[] record)
    {
        _records.Add(record);
        return this;
    }

    internal EmfBuilder Record(int type, params object[] values)
    {
        byte[] body = Bytes(values);
        byte[] record = new byte[(8 + body.Length + 3) & ~3];
        BinaryPrimitives.WriteInt32LittleEndian(record, type);
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(4), record.Length);
        body.CopyTo(record, 8);
        return Raw(record);
    }

    internal EmfBuilder Bounded(int type, params object[] values)
    {
        return Record(type, [NoBounds, .. values]);
    }

    internal EmfBuilder Select(uint handle)
    {
        return Record(37, handle);
    }

    /// <summary>Creates and selects a solid brush with a color 0xBBGGRR.</summary>
    internal EmfBuilder Brush(int handle, int color, int style = 0, int hatch = 0)
    {
        return Record(39, handle, style, color, hatch).Record(37, handle);
    }

    internal EmfBuilder Pen(int handle, int style, int width, int color)
    {
        return Record(38, handle, style, width, 0, color).Record(37, handle);
    }

    internal EmfBuilder NoPen()
    {
        return Select(0x80000008);
    }

    internal EmfBuilder Rectangle(int left, int top, int right, int bottom)
    {
        return Record(43, left, top, right, bottom);
    }

    internal EmfBuilder Font(int handle, int height, string family, int escapement = 0, int weight = 400, byte charset = 0, byte underline = 0)
    {
        byte[] name = new byte[64];
        Encoding.Unicode.GetBytes(family).CopyTo(name, 0);
        return Record(82, handle, height, 0, escapement, escapement, weight, (byte)0, underline, (byte)0, charset, 0, name).Record(37, handle);
    }

    internal EmfBuilder Text(int x, int y, string text, int options = 0, int[]? box = null, int[]? dx = null, int type = 84, byte[]? ansi = null)
    {
        const int Fixed = 76;
        byte[] characters = ansi ?? Encoding.Unicode.GetBytes(text);
        byte[] padded = new byte[(characters.Length + 3) & ~3];
        characters.CopyTo(padded, 0);
        int count = ansi?.Length ?? text.Length;
        return Bounded(
            type, 2, 1f, 1f, x, y, count, Fixed, options, box ?? [0, 0, -1, -1], dx is null ? 0 : Fixed + padded.Length, padded, dx ?? []);
    }

    internal EmfBuilder StretchDibits(int[] place, int[] source, byte[] header, byte[] bits, uint operation = 0x00CC0020)
    {
        const int Fixed = 80;
        return Bounded(
            81, place[0], place[1], source, Fixed, header.Length, Fixed + header.Length, bits.Length, 0, operation, place[2], place[3], header, bits);
    }

    /// <summary>Writes BITBLT, STRETCHBLT, ALPHABLEND or TRANSPARENTBLT, which differ in the size of the source and the meaning of one field.</summary>
    internal EmfBuilder Blt(int type, int[] place, uint operation, int[] source, byte[]? header, byte[]? bits, int background = 0xFFFFFF)
    {
        int size = type == 76 ? 100 : 108;
        object[] extent = type == 76 ? [] : [source[2], source[3]];
        int info = header?.Length ?? 0;
        return Bounded(
            type,
            [
                place, operation, source[0], source[1], 1f, 0f, 0f, 1f, 0f, 0f, background, 0, info == 0 ? 0 : size, info,
                info == 0 ? 0 : size + info, bits?.Length ?? 0, .. extent, header ?? [], bits ?? [],
            ]);
    }

    internal EmfBuilder Comment(byte[] data)
    {
        return Record(70, data.Length, data);
    }

    internal byte[] ToArray(bool withEnd = true)
    {
        byte[] end = Bytes(14, 20, 0, 16, 20);
        int length = 108 + _records.Sum(r => r.Length) + (withEnd ? end.Length : 0);
        byte[] header = Bytes(
            1, 108, 0, 0, _width - 1, _height - 1, Frame ?? [0, 0, (int)MathF.Round(_width * 25.4f), (int)MathF.Round(_height * 25.4f)], 0x464D4520, 0x10000,
            length, _records.Count + 2, Handles, (ushort)0, 0, 0, 0, 1000, 1000, 254, 254, 0, 0, 0, Micrometers, Micrometers);
        return [.. header, .. _records.SelectMany(r => r), .. withEnd ? end : []];
    }
}
