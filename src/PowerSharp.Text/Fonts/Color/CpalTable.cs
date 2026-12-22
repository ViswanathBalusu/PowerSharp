// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Colors;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Text.Fonts.Color;

/// <summary>The first palette of a <c>CPAL</c> table (OpenType 1.9.1, "CPAL — Color Palette Table"; FR-LYT-334): sRGB colors with straight alpha.</summary>
internal sealed class CpalTable
{
    /// <summary>The tag <c>CPAL</c>.</summary>
    public const uint Tag = 0x4350414C;

    /// <summary>The palette index that stands for the color of the text.</summary>
    public const int ForegroundIndex = 0xFFFF;

    private readonly ColorF[] _colors;

    private CpalTable(ColorF[] colors)
    {
        _colors = colors;
    }

    /// <summary>Gets the colors of the palette.</summary>
    public ReadOnlyMemory<ColorF> Colors => _colors;

    /// <summary>Reads palette 0.</summary>
    /// <param name="data">The table.</param>
    /// <param name="diagnostics">Receives the faults of the table.</param>
    /// <returns>The palette, or <see langword="null"/> when the table is damaged.</returns>
    public static CpalTable? Parse(ReadOnlySpan<byte> data, in TableDiagnostics diagnostics)
    {
        var reader = new FontDataReader(data);
        _ = reader.ReadUInt16();
        int entries = reader.ReadUInt16();
        int palettes = reader.ReadUInt16();
        int records = reader.ReadUInt16();
        uint recordsOffset = reader.ReadUInt32();
        int first = reader.ReadUInt16();
        if (reader.IsFaulted || palettes == 0 || first + entries > records || !FontDataReader.IsRangeValid(data.Length, recordsOffset + (4L * first), 4L * entries))
        {
            diagnostics.Fault(0, "The CPAL table has no usable palette; the color glyphs that need it are not used.");
            return null;
        }

        var colors = new ColorF[entries];
        ReadOnlySpan<byte> bgra = data.Slice((int)(recordsOffset + (4L * first)), 4 * entries);
        for (int i = 0; i < entries; i++)
        {
            colors[i] = new ColorF(bgra[(4 * i) + 2] / 255f, bgra[(4 * i) + 1] / 255f, bgra[4 * i] / 255f, bgra[(4 * i) + 3] / 255f);
        }

        return new CpalTable(colors);
    }

    /// <summary>Gets a color.</summary>
    /// <param name="index">The palette index; <see cref="ForegroundIndex"/> is the color of the text.</param>
    /// <param name="alpha">The factor of the alpha; it is limited to 0 to 1.</param>
    /// <param name="textColor">The color of the text.</param>
    /// <param name="color">Receives the color.</param>
    /// <returns><see langword="false"/> when the palette has no such entry.</returns>
    public bool TryGetColor(int index, float alpha, ColorF textColor, out ColorF color)
    {
        if (index != ForegroundIndex && index >= _colors.Length)
        {
            color = default;
            return false;
        }

        ColorF entry = index == ForegroundIndex ? textColor : _colors[index];
        color = entry with { A = entry.A * Math.Clamp(alpha, 0f, 1f) };
        return true;
    }
}
