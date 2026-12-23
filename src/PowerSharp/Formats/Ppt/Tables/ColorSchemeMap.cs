// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using PowerSharp.Primitives.Colors;
using PowerSharp.Themes;

namespace PowerSharp.Formats.Ppt.Tables;

/// <summary>
/// The eight entries of a <c>ColorSchemeAtom</c> and the theme slots they stand for (spec 22 table 5.2.5, SR-PPT-020).
/// </summary>
/// <remarks>
/// Entries 6 and 7 are the hyperlink slots, not accents 3 and 4: PowerPoint 16.0 converts a fill with scheme index 6 to <c>hlink</c> and one with
/// index 7 to <c>folHlink</c>, and writes these two slots back as indexes 6 and 7. The accents 3 to 6 have no entry; <c>ThemeSynthesis</c> derives them.
/// </remarks>
internal static class ColorSchemeMap
{
    /// <summary>The number of entries of a scheme.</summary>
    internal const int Count = 8;

    private static readonly ThemeColorSlot[] s_slots =
    [
        ThemeColorSlot.Light1,
        ThemeColorSlot.Dark1,
        ThemeColorSlot.Light2,
        ThemeColorSlot.Dark2,
        ThemeColorSlot.Accent1,
        ThemeColorSlot.Accent2,
        ThemeColorSlot.Hyperlink,
        ThemeColorSlot.FollowedHyperlink,
    ];

    private static readonly SchemeColor[] s_colors =
    [
        SchemeColor.Background1,
        SchemeColor.Text1,
        SchemeColor.Background2,
        SchemeColor.Text2,
        SchemeColor.Accent1,
        SchemeColor.Accent2,
        SchemeColor.Hyperlink,
        SchemeColor.FollowedHyperlink,
    ];

    /// <summary>Finds the theme slot of a scheme index.</summary>
    /// <param name="index">The index.</param>
    /// <param name="slot">The slot.</param>
    /// <returns><see langword="false"/> when the index is outside 0 to 7; the caller reports PS2221.</returns>
    internal static bool TryGetSlot(int index, out ThemeColorSlot slot)
    {
        bool known = (uint)index < Count;
        slot = known ? s_slots[index] : default;
        return known;
    }

    /// <summary>Finds the color that a shape or a text uses for a scheme index; it goes through the color map of the page.</summary>
    /// <param name="index">The index.</param>
    /// <param name="color">The scheme color.</param>
    /// <returns><see langword="false"/> when the index is outside 0 to 7; the caller reports PS2221.</returns>
    internal static bool TryGetSchemeColor(int index, out SchemeColor color)
    {
        bool known = (uint)index < Count;
        color = known ? s_colors[index] : default;
        return known;
    }

    /// <summary>Finds the scheme index of a theme slot.</summary>
    /// <param name="slot">The slot.</param>
    /// <param name="index">The index.</param>
    /// <returns><see langword="false"/> for accents 3 to 6, which a scheme cannot hold.</returns>
    internal static bool TryGetIndex(ThemeColorSlot slot, out int index)
    {
        index = Array.IndexOf(s_slots, slot);
        return index >= 0;
    }
}

/// <summary>The colors of one <c>ColorSchemeAtom</c>. Two schemes are equal when their eight colors are.</summary>
internal sealed class PptColorScheme : IEquatable<PptColorScheme>
{
    /// <summary>The size of the atom: eight <c>ColorStruct</c> values of four bytes.</summary>
    internal const int AtomLength = ColorSchemeMap.Count * 4;

    private readonly Rgb24[] _colors;

    /// <summary>Makes a scheme.</summary>
    /// <param name="colors">The eight colors in the order of the atom.</param>
    internal PptColorScheme(ReadOnlySpan<Rgb24> colors)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(colors.Length, ColorSchemeMap.Count);
        _colors = colors.ToArray();
    }

    /// <summary>Gets a color.</summary>
    /// <param name="index">The scheme index, 0 to 7.</param>
    internal Rgb24 this[int index] => _colors[index];

    /// <summary>Reads the body of an atom.</summary>
    /// <param name="body">The body, of at least <see cref="AtomLength"/> bytes.</param>
    /// <returns>The scheme.</returns>
    internal static PptColorScheme Read(in ReadOnlySequence<byte> body)
    {
        Span<byte> data = stackalloc byte[AtomLength];
        body.Slice(0, AtomLength).CopyTo(data);
        Span<Rgb24> colors = stackalloc Rgb24[ColorSchemeMap.Count];
        for (int i = 0; i < colors.Length; i++)
        {
            colors[i] = new Rgb24(data[4 * i], data[(4 * i) + 1], data[(4 * i) + 2]);
        }

        return new PptColorScheme(colors);
    }

    /// <inheritdoc/>
    public bool Equals(PptColorScheme? other)
    {
        return other is not null && _colors.AsSpan().SequenceEqual(other._colors);
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return Equals(obj as PptColorScheme);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        foreach (Rgb24 color in _colors)
        {
            hash.Add(color);
        }

        return hash.ToHashCode();
    }
}