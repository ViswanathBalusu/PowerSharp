// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Imaging.Svg;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Imaging.Metafiles;

/// <summary>A logical font: the fields of the LogFont object that drawing uses.</summary>
internal sealed record LogFont
{
    /// <summary>Gets the height in logical units: the em height when negative, the cell height when positive.</summary>
    internal float Height { get; init; }

    /// <summary>Gets the average character width, or 0 for the natural width.</summary>
    internal float Width { get; init; }

    /// <summary>Gets the angle of the baseline in tenths of degrees, counterclockwise.</summary>
    internal int Escapement { get; init; }

    internal int Weight { get; init; }

    internal bool Italic { get; init; }

    internal bool Underline { get; init; }

    internal bool StrikeOut { get; init; }

    internal byte Charset { get; init; }

    internal byte PitchAndFamily { get; init; }

    internal string Face { get; init; } = "";
}

/// <summary>A logical font matched to a face.</summary>
/// <param name="Face">The face.</param>
/// <param name="SyntheticBold">Whether the face has to be emboldened.</param>
/// <param name="SyntheticItalic">Whether the face has to be slanted.</param>
/// <param name="IsRequested">Whether the face is the one that was asked for and not a substitute.</param>
internal sealed record ResolvedFont(FontFace Face, bool SyntheticBold, bool SyntheticItalic, bool IsRequested)
{
    // xAvgCharWidth is the second field of the OS/2 table.
    private const int AverageWidthOffset = 2;

    private static readonly OpenTypeTag s_os2 = OpenTypeTag.Create("OS/2");

    /// <summary>Gets the em size for a font height (spec 14 section 6.7.6).</summary>
    internal float EmSize(float height)
    {
        FontMetrics metrics = Face.Metrics;
        int cell = metrics.WinAscent + metrics.WinDescent;
        return height <= 0 || cell <= 0 ? Math.Abs(height) : height * Face.UnitsPerEm / cell;
    }

    /// <summary>Gets how much the glyphs are stretched for a requested average width.</summary>
    internal float WidthScale(float width, float emSize)
    {
        ReadOnlySpan<byte> table = Face.GetTable(s_os2).Span;
        int average = table.Length >= AverageWidthOffset + 2 ? BinaryPrimitives.ReadInt16BigEndian(table[AverageWidthOffset..]) : 0;
        float natural = average * emSize / Face.UnitsPerEm;
        return width == 0 || !(natural > 0) ? 1f : Math.Abs(width) / natural;
    }
}

/// <summary>Matches logical fonts to the faces of the font provider of chapter 12, with its substitution (FR-IMG-401).</summary>
internal sealed class LogFontResolver
{
    private readonly IFontProvider _provider;
    private readonly Dictionary<(string Family, bool Bold, bool Italic, byte Pitch), ResolvedFont?> _fonts = [];
    private readonly Dictionary<(int CodePoint, bool Bold, bool Italic), FontFace?> _fallbacks = [];

    internal LogFontResolver(IFontProvider provider)
    {
        _provider = provider;
    }

    /// <summary>Gets the face of a font, or <see langword="null"/> when the provider has no font at all.</summary>
    internal ResolvedFont? Resolve(LogFont font)
    {
        // A leading @ asks for the vertical form of an East Asian face; the glyphs are those of the face itself.
        return Resolve(font.Face.TrimStart('@'), font.Weight >= 600, font.Italic, font.PitchAndFamily);
    }

    internal ResolvedFont? Resolve(string family, bool bold, bool italic, byte pitchAndFamily = 0)
    {
        (string, bool, bool, byte) key = (family, bold, italic, pitchAndFamily);
        if (_fonts.TryGetValue(key, out ResolvedFont? known))
        {
            return known;
        }

        ResolvedFont? result = family.Length > 0 ? Ask(family, family, bold, italic) : null;
        if (result is null)
        {
            string generic = (pitchAndFamily & 3) == 1 ? "monospace" : (pitchAndFamily & 0xF0) == 0x10 ? "serif" : "sans-serif";
            foreach (string candidate in SvgFontTextShaper.GetGenericFamilies(generic))
            {
                if ((result = Ask(candidate, family, bold, italic)) is not null)
                {
                    break;
                }
            }
        }

        if (result is null && _provider.GetFamilies() is { Count: > 0 } families)
        {
            result = Ask(families[0].Name, family, bold, italic);
        }

        _fonts[key] = result;
        return result;
    }

    /// <summary>Gets a face that has a character, or <see langword="null"/>.</summary>
    internal FontFace? FindFallback(int codePoint, bool bold, bool italic)
    {
        (int, bool, bool) key = (codePoint, bold, italic);
        if (!_fallbacks.TryGetValue(key, out FontFace? face))
        {
            face = _provider.FindFallback(new FallbackRequest(char.ConvertFromUtf32(codePoint), bold, italic));
            _fallbacks[key] = face;
        }

        return face;
    }

    private ResolvedFont? Ask(string family, string requested, bool bold, bool italic)
    {
        FontResolution answer = _provider.Resolve(new FontRequest(family, bold, italic));
        if (!answer.IsResolved || answer.Face is not { } face)
        {
            return null;
        }

        bool same = IsName(face.FamilyName) || IsName(face.FullName) || IsName(face.TypographicFamilyName);
        return new ResolvedFont(face, answer.SyntheticBold, answer.SyntheticItalic, same);

        bool IsName(string? name)
        {
            return string.Equals(name, requested, StringComparison.OrdinalIgnoreCase);
        }
    }
}
