// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Import.Pdf.Tests.Fixtures;

/// <summary>
/// Writes small TrueType fonts (OpenType specification 1.9.1) for tests: an em of 1000 units, glyph g a square from (0, 0) to (100 g, 100 g) with the advance
/// 100 g + 100, and only the optional tables that the test asks for. Glyph 0 is empty.
/// </summary>
internal sealed class TrueTypeFontWriter
{
    private readonly List<(int Platform, int Encoding, (int Code, int Glyph)[] Map)> _maps = [];

    public int GlyphCount { get; init; } = 10;

    public string? Family { get; init; }

    public string[]? GlyphNames { get; init; }

    public byte[]? Panose { get; init; }

    public bool HasOs2 { get; init; } = true;

    public bool HasHhea { get; init; } = true;

    public ushort Advance { get; init; }

    public TrueTypeFontWriter Map(int platform, int encoding, params (int Code, int Glyph)[] map)
    {
        _maps.Add((platform, encoding, map));
        return this;
    }

    public FontFace Load()
    {
        return FontFace.Load(Write()).Single();
    }

    public byte[] Write()
    {
        var tables = new SortedDictionary<string, byte[]>(StringComparer.Ordinal)
        {
            ["head"] = Bytes(0x00010000, 0x00010000, 0, 0x5F0F3CF5, S(0, 1000), 0, 0, 0, 0, S(0, 0), S(1000, 1000), S(0, 8), S(2, 1), S(0)),
            ["maxp"] = Bytes(0x00010000, S(GlyphCount, 4), S(1, 0), S(0, 1), S(0, 0), S(0, 0), S(0, 0), S(0, 0)),
            ["hmtx"] = Bytes([.. Enumerable.Range(0, GlyphCount).Select(g => (object)S(GetAdvance(g), 0))]),
        };
        if (HasHhea)
        {
            tables["hhea"] = Bytes(0x00010000, S(750, -250), S(0, 1100), S(0, 0), S(1000, 1), S(0, 0), S(0, 0), S(0, 0), S(0, GlyphCount));
        }

        if (HasOs2)
        {
            tables["OS/2"] = Bytes(S(4, 500), S(400, 5), S(0, 650), S(700, 0), S(140, 650), S(700, 0), S(480, 50), S(300, 0), Panose ?? new byte[10], 0, 0, 0, 0, "TEST"u8.ToArray(), S(64, 32), S(255, 750), S(-250, 0), S(750, 250), 1, 0, S(500, 700), S(0, 32), S(1));
        }

        List<byte> glyf = [];
        List<byte> loca = [];
        for (int glyph = 0; glyph < GlyphCount; glyph++)
        {
            loca.AddRange(Bytes(glyf.Count));
            if (glyph > 0)
            {
                int size = glyph * 100;

                // One contour of four points with coordinates of two bytes: (0, 0), (0, size), (size, size), (size, 0).
                glyf.AddRange(Bytes(S(1, 0), S(0, size), S(size, 3), S(0), new byte[] { 1, 1, 1, 1 }, S(0, 0), S(size, 0), S(0, size), S(0, -size)));
                glyf.AddRange(new byte[(4 - (glyf.Count % 4)) % 4]);
            }
        }

        loca.AddRange(Bytes(glyf.Count));
        tables["glyf"] = [.. glyf];
        tables["loca"] = [.. loca];
        if (_maps.Count > 0)
        {
            tables["cmap"] = WriteCmap();
        }

        if (Family is not null)
        {
            byte[] name = Encoding.BigEndianUnicode.GetBytes(Family);
            tables["name"] = Bytes(S(0, 1), S(18), S(3, 1), S(0x409, 1), S(name.Length, 0), name);
        }

        if (GlyphNames is not null)
        {
            tables["post"] = Bytes(0x00020000, 0, 0, 0, 0, 0, 0, 0, S(GlyphNames.Length),
                Enumerable.Range(0, GlyphNames.Length).SelectMany(i => S(258 + i)).ToArray(),
                GlyphNames.SelectMany(n => Encoding.ASCII.GetBytes(n).Prepend((byte)n.Length)).ToArray());
        }

        return Assemble(tables);
    }

    private int GetAdvance(int glyph)
    {
        return Advance > 0 ? Advance : (glyph * 100) + 100;
    }

    private byte[] WriteCmap()
    {
        List<byte> header = [.. S(0, _maps.Count)];
        List<byte> subtables = [];
        foreach ((int platform, int encoding, (int Code, int Glyph)[] map) in _maps)
        {
            header.AddRange(S(platform, encoding));
            header.AddRange(Bytes(4 + (8 * _maps.Count) + subtables.Count));
            if (platform == 1)
            {
                byte[] codes = new byte[256];
                foreach ((int code, int glyph) in map)
                {
                    codes[code] = (byte)glyph;
                }

                subtables.AddRange(Bytes(S(0, 262), S(0), codes));
                continue;
            }

            subtables.AddRange(Bytes(S(12, 0), 16 + (12 * map.Length), 0, map.Length));
            foreach ((int code, int glyph) in map.OrderBy(m => m.Code))
            {
                subtables.AddRange(Bytes(code, code, glyph));
            }
        }

        return [.. header, .. subtables];
    }

    private static byte[] Assemble(SortedDictionary<string, byte[]> tables)
    {
        List<byte> directory = [.. Bytes(0x00010000, S(tables.Count, 0), S(0, 0))];
        List<byte> data = [];
        foreach ((string tag, byte[] table) in tables)
        {
            directory.AddRange(Encoding.ASCII.GetBytes(tag));
            directory.AddRange(Bytes(0, 12 + (16 * tables.Count) + data.Count, table.Length));
            data.AddRange(table);
            data.AddRange(new byte[(4 - (data.Count % 4)) % 4]);
        }

        return [.. directory, .. data];
    }

    private static byte[] S(params int[] values)
    {
        byte[] bytes = new byte[values.Length * 2];
        for (int i = 0; i < values.Length; i++)
        {
            BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(2 * i), unchecked((ushort)values[i]));
        }

        return bytes;
    }

    private static byte[] Bytes(params object[] parts)
    {
        List<byte> bytes = [];
        foreach (object part in parts)
        {
            if (part is byte[] data)
            {
                bytes.AddRange(data);
                continue;
            }

            byte[] number = new byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, (int)part);
            bytes.AddRange(number);
        }

        return [.. bytes];
    }
}

/// <summary>A provider of the fonts that a test gives it; the fallback is its last face when that has the character.</summary>
internal sealed class ListFontProvider(params FontFace[] faces) : IFontProvider
{
    public long Version => 1;

    public FontResolution Resolve(in FontRequest request)
    {
        string family = request.Family;
        FontFace? face = faces.FirstOrDefault(f => f.FamilyName == family);
        return new FontResolution(face, request, request.Bold, request.Italic);
    }

    public FontFace? FindFallback(in FallbackRequest request)
    {
        int character = char.ConvertToUtf32(request.Cluster, 0);
        return faces.LastOrDefault(f => f.TryGetGlyph(character, out _));
    }

    public IReadOnlyList<FontFamilyInfo> GetFamilies()
    {
        return [.. faces.Select(f => new FontFamilyInfo(f.FamilyName, 1, [f.SubfamilyName])).OrderBy(f => f.Name, StringComparer.Ordinal)];
    }
}
