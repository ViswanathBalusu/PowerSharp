// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Tests.Formats.Ole;

/// <summary>
/// Writes [MS-OLEPS] property set streams byte by byte for the tests, from the layout of the specification and independently of the reader:
/// the 28-byte header, a 20-byte entry per section, and per section its size, its property count, an 8-byte table entry per property and the
/// typed values, each padded to 4 bytes. The typed values are written by the <see cref="Typed"/> helpers.
/// </summary>
internal sealed class PropertySetBuilder
{
    private readonly List<SectionBuilder> _sections = [];

    public SectionBuilder AddSection(Guid formatId, int? codePage = 1252)
    {
        var section = new SectionBuilder(formatId, codePage);
        _sections.Add(section);
        return section;
    }

    public byte[] ToArray()
    {
        var output = new List<byte>();
        output.AddRange([0xFE, 0xFF, 0, 0]);
        output.AddRange(Typed.U32(0x00020006));
        output.AddRange(new byte[16]);
        output.AddRange(Typed.U32((uint)_sections.Count));
        int offset = 28 + (_sections.Count * 20);
        var bodies = new List<byte[]>();
        foreach (SectionBuilder section in _sections)
        {
            byte[] body = section.ToArray();
            output.AddRange(section.FormatId.ToByteArray());
            output.AddRange(Typed.U32((uint)offset));
            bodies.Add(body);
            offset += body.Length;
        }

        foreach (byte[] body in bodies)
        {
            output.AddRange(body);
        }

        return [.. output];
    }
}

internal sealed class SectionBuilder
{
    private readonly List<(uint Id, byte[] Value, int? OffsetOverride)> _properties = [];
    private readonly int? _codePage;

    public SectionBuilder(Guid formatId, int? codePage)
    {
        FormatId = formatId;
        _codePage = codePage;
        if (codePage is int cp)
        {
            _properties.Add((1, Typed.I2((short)cp), null));
        }
    }

    public Guid FormatId { get; }

    public Encoding Encoding => Typed.GetEncoding(_codePage ?? 1252);

    public SectionBuilder Add(uint id, byte[] typedValue, int? offsetOverride = null)
    {
        _properties.Add((id, typedValue, offsetOverride));
        return this;
    }

    public SectionBuilder Dictionary(params (uint Id, string Name)[] entries)
    {
        var body = new List<byte>();
        body.AddRange(Typed.U32((uint)entries.Length));
        bool unicode = (_codePage ?? 1252) == 1200;
        foreach ((uint id, string name) in entries)
        {
            body.AddRange(Typed.U32(id));
            byte[] bytes = Encoding.GetBytes(name + "\0");
            body.AddRange(Typed.U32((uint)(unicode ? bytes.Length / 2 : bytes.Length)));
            body.AddRange(bytes);
            if (unicode)
            {
                while (body.Count % 4 != 0)
                {
                    body.Add(0);
                }
            }
        }

        _properties.Insert(0, (0, [.. body], null));
        return this;
    }

    public byte[] ToArray()
    {
        int count = _properties.Count;
        int position = 8 + (count * 8);
        var table = new List<byte>();
        var data = new List<byte>();
        foreach ((uint id, byte[] value, int? offsetOverride) in _properties)
        {
            table.AddRange(Typed.U32(id));
            table.AddRange(Typed.U32((uint)(offsetOverride ?? position)));
            data.AddRange(value);
            while (data.Count % 4 != 0)
            {
                data.Add(0);
            }

            position = 8 + (count * 8) + data.Count;
        }

        var section = new List<byte>();
        section.AddRange(Typed.U32((uint)(8 + table.Count + data.Count)));
        section.AddRange(Typed.U32((uint)count));
        section.AddRange(table);
        section.AddRange(data);
        return [.. section];
    }
}

/// <summary>Typed property values as [MS-OLEPS] writes them: type, 2 bytes of padding, then the value (not padded to 4 here; the section pads).</summary>
internal static class Typed
{
    public static Encoding GetEncoding(int codePage)
    {
        return codePage switch
        {
            1200 => Encoding.Unicode,
            65001 => Encoding.UTF8,
            _ => CodePagesEncodingProvider.Instance.GetEncoding(codePage)!,
        };
    }

    public static byte[] U32(uint value)
    {
        byte[] bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] Header(ushort type)
    {
        return [(byte)type, (byte)(type >> 8), 0, 0];
    }

    private static byte[] Join(params byte[][] parts)
    {
        return [.. parts.SelectMany(static p => p)];
    }

    public static byte[] I2(short value)
    {
        return Join(Header(2), BitConverter.GetBytes(value));
    }

    public static byte[] I4(int value)
    {
        return Join(Header(3), BitConverter.GetBytes(value));
    }

    public static byte[] UI4(uint value)
    {
        return Join(Header(0x13), BitConverter.GetBytes(value));
    }

    public static byte[] R8(double value)
    {
        return Join(Header(5), BitConverter.GetBytes(value));
    }

    public static byte[] Bool(bool value)
    {
        return Join(Header(0xB), BitConverter.GetBytes((short)(value ? -1 : 0)));
    }

    public static byte[] FileTime(long ticks)
    {
        return Join(Header(0x40), BitConverter.GetBytes(ticks));
    }

    public static byte[] LpStr(string text, int codePage = 1252)
    {
        byte[] chars = GetEncoding(codePage).GetBytes(text + "\0");
        return Join(Header(0x1E), U32((uint)chars.Length), chars);
    }

    public static byte[] LpWStr(string text)
    {
        byte[] chars = Encoding.Unicode.GetBytes(text + "\0");
        return Join(Header(0x1F), U32((uint)(chars.Length / 2)), chars);
    }

    public static byte[] Blob(byte[] bytes)
    {
        return Join(Header(0x41), U32((uint)bytes.Length), bytes);
    }

    public static byte[] Padded(byte[] value)
    {
        List<byte> list = [.. value];
        while (list.Count % 4 != 0)
        {
            list.Add(0);
        }

        return [.. list];
    }

    /// <summary>A <c>VT_VECTOR | VT_LPSTR</c>: a count, then each string with its own size and padding.</summary>
    public static byte[] VectorLpStr(IEnumerable<string> strings, int codePage = 1252)
    {
        var body = new List<byte>();
        string[] list = [.. strings];
        body.AddRange(U32((uint)list.Length));
        foreach (string s in list)
        {
            byte[] chars = GetEncoding(codePage).GetBytes(s + "\0");
            body.AddRange(U32((uint)chars.Length));
            body.AddRange(chars);
            while (body.Count % 4 != 0)
            {
                body.Add(0);
            }
        }

        return Join(Header(0x101E), [.. body]);
    }

    /// <summary>A <c>VT_VECTOR | VT_VARIANT</c> of elements that are typed values; each is padded to 4 bytes.</summary>
    public static byte[] VectorVariant(params byte[][] elements)
    {
        var body = new List<byte>();
        body.AddRange(U32((uint)elements.Length));
        foreach (byte[] element in elements)
        {
            body.AddRange(Padded(element));
        }

        return Join(Header(0x100C), [.. body]);
    }

    public static byte[] Raw(ushort type, params byte[] value)
    {
        return Join(Header(type), value);
    }
}
