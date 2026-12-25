// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Imaging.Svg;

/// <summary>
/// Shapes SVG text with the font system of chapter 12 (spec 14 section 6.9.9, FR-IMG-516): the families of <c>font-family</c> resolve
/// through an <see cref="IFontProvider"/>, generic families map to lists of common faces, a character that the face lacks takes the
/// fallback of the provider, and <see cref="TextShaper"/> shapes each stretch that one face covers (bidirectional reordering is the
/// layout's, which gives one direction per run).
/// </summary>
/// <remarks>
/// <para>
/// <b>Families.</b> The families are tried in order and the first that resolves wins. A missing family is stood in for by the families that
/// stand in for it in the text of a slide (<see cref="BuiltInSubstitutions"/>: Liberation Sans for Arial), before the next one of the list is
/// tried; <c>serif</c>, <c>sans-serif</c>, <c>monospace</c>,
/// <c>cursive</c> and <c>fantasy</c> are tried as the faces in <see cref="GetGenericFamilies"/> in order, and when no family resolves
/// the first family of the provider is the last resort. A face that lacks bold or italic is drawn with the synthetic bold and oblique that
/// the resolution asks for (an eighth of a point per em for bold, 12 degrees for oblique, as the other renderers of the library do).
/// </para>
/// <para>
/// <b>Fallback.</b> A character that the resolved face has no glyph for, other than white space, controls and combining marks (which stay
/// with the face of the character before them), is asked of <see cref="IFontProvider.FindFallback"/> once; when nothing covers it, the face
/// shows its own missing-glyph form. The metrics of decorations come from the face of the item.
/// </para>
/// </remarks>
internal sealed class SvgFontTextShaper : ISvgTextShaper
{
    // An eighth of a point of embolden per em of the font size: visibly bold at body sizes without closing counters.
    private const float SyntheticBoldWidth = 1f / 32f;

    // The oblique of faces that have no italic: 12 degrees, in radians.
    private const float SyntheticObliqueAngle = 12f * (MathF.PI / 180f);

    private readonly IFontProvider _provider;
    private readonly Dictionary<(string Family, bool Bold, bool Italic), FontResolution?> _resolutions = [];
    private readonly Dictionary<(int CodePoint, bool Bold, bool Italic), FontFace?> _fallbacks = [];

    /// <summary>Initializes a shaper over a font provider.</summary>
    /// <param name="provider">The provider.</param>
    /// <exception cref="ArgumentNullException"><paramref name="provider"/> is <see langword="null"/>.</exception>
    internal SvgFontTextShaper(IFontProvider provider)
    {
        ArgumentNullException.ThrowIfNull(provider);
        _provider = provider;
    }

    /// <summary>Gets the faces that a generic family stands for, in order of preference.</summary>
    /// <param name="generic">The generic family, case-insensitively.</param>
    /// <returns>The names of the faces, or an empty list for a name that is not a generic family.</returns>
    internal static IReadOnlyList<string> GetGenericFamilies(string generic)
    {
        ArgumentNullException.ThrowIfNull(generic);
        if (generic.Equals("serif", StringComparison.OrdinalIgnoreCase))
        {
            return ["Times New Roman", "Noto Serif", "DejaVu Serif", "Liberation Serif", "Georgia"];
        }

        if (generic.Equals("sans-serif", StringComparison.OrdinalIgnoreCase))
        {
            return ["Arial", "Noto Sans", "DejaVu Sans", "Liberation Sans", "Helvetica"];
        }

        if (generic.Equals("monospace", StringComparison.OrdinalIgnoreCase))
        {
            return ["Courier New", "Noto Sans Mono", "DejaVu Sans Mono", "Liberation Mono", "Consolas"];
        }

        if (generic.Equals("cursive", StringComparison.OrdinalIgnoreCase))
        {
            return ["Comic Sans MS", "Noto Sans", "DejaVu Sans"];
        }

        if (generic.Equals("fantasy", StringComparison.OrdinalIgnoreCase))
        {
            return ["Impact", "Noto Sans", "DejaVu Sans"];
        }

        return [];
    }

    /// <inheritdoc/>
    public bool TryShape(string text, in SvgTextFont font, bool rightToLeft, List<SvgShapedItem> items)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(items);
        if (text.Length == 0 || !(font.Size > 0f) || !float.IsFinite(font.Size))
        {
            return false;
        }

        FontResolution? primary = Resolve(font);
        if (primary?.Face is not { } primaryFace)
        {
            return false;
        }

        // Split the text into stretches that one face covers.
        int start = 0;
        FontFace current = primaryFace;
        bool currentSynthetic = true;
        int index = 0;
        while (index < text.Length)
        {
            int units = char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]) ? 2 : 1;
            int codePoint = units == 2 ? char.ConvertToUtf32(text[index], text[index + 1]) : text[index];
            FontFace face = current;
            bool synthetic = currentSynthetic;
            if (!IsNeutral(codePoint))
            {
                if (primaryFace.TryGetGlyph(codePoint, out _))
                {
                    face = primaryFace;
                    synthetic = true;
                }
                else if (FindFallback(codePoint, font) is { } fallback)
                {
                    face = fallback;
                    synthetic = false;
                }
                else
                {
                    face = primaryFace;
                    synthetic = true;
                }
            }

            if (!ReferenceEquals(face, current) && index > start)
            {
                items.Add(Shape(text, start, index - start, current, currentSynthetic ? primary : null, font, rightToLeft));
                start = index;
            }

            current = face;
            currentSynthetic = synthetic;
            index += units;
        }

        items.Add(Shape(text, start, text.Length - start, current, currentSynthetic ? primary : null, font, rightToLeft));
        return true;
    }

    private static bool IsNeutral(int codePoint)
    {
        UnicodeCategory category = CharUnicodeInfo.GetUnicodeCategory(codePoint);
        return category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.SpaceSeparator
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.NonSpacingMark
            or UnicodeCategory.EnclosingMark or UnicodeCategory.SpacingCombiningMark;
    }

    private FontFace? FindFallback(int codePoint, in SvgTextFont font)
    {
        (int CodePoint, bool Bold, bool Italic) key = (codePoint, font.Bold, font.Italic);
        if (!_fallbacks.TryGetValue(key, out FontFace? face))
        {
            face = _provider.FindFallback(new FallbackRequest(char.ConvertFromUtf32(codePoint), font.Bold, font.Italic));
            _fallbacks[key] = face;
        }

        return face;
    }

    private FontResolution? Resolve(in SvgTextFont font)
    {
        foreach (string family in font.Families)
        {
            IReadOnlyList<string> generic = GetGenericFamilies(family);
            if (generic.Count == 0)
            {
                if (ResolveFamily(family, font) is { } named)
                {
                    return named;
                }

                foreach (string substitute in BuiltInSubstitutions.GetSubstitutes(family))
                {
                    if (ResolveFamily(substitute, font) is { } standIn)
                    {
                        return standIn;
                    }
                }

                continue;
            }

            foreach (string candidate in generic)
            {
                if (ResolveFamily(candidate, font) is { } found)
                {
                    return found;
                }
            }
        }

        // The last resort: the first family of the provider.
        IReadOnlyList<FontFamilyInfo> families = _provider.GetFamilies();
        return families.Count > 0 ? ResolveFamily(families[0].Name, font) : null;
    }

    private FontResolution? ResolveFamily(string family, in SvgTextFont font)
    {
        (string Family, bool Bold, bool Italic) key = (family, font.Bold, font.Italic);
        if (!_resolutions.TryGetValue(key, out FontResolution? resolution))
        {
            FontResolution answer = _provider.Resolve(new FontRequest(family, font.Bold, font.Italic));
            resolution = answer.IsResolved ? answer : null;
            _resolutions[key] = resolution;
        }

        return resolution;
    }

    private static SvgShapedItem Shape(string text, int start, int length, FontFace face, FontResolution? style, in SvgTextFont font, bool rightToLeft)
    {
        TextDirection direction = rightToLeft ? TextDirection.RightToLeft : TextDirection.LeftToRight;
        ShapedText shaped = TextShaper.Shared.Shape(text, start, length, new ShapingRequest(face, font.Size, direction, ScriptTag.Unspecified, LanguageSystemTag.Default, false));
        float scale = font.Size / face.UnitsPerEm;
        int count = shaped.GlyphCount;
        uint[] ids = new uint[count];
        float[] advances = new float[count];
        var offsets = new PointF[count];
        var clusters = new GlyphCluster[count];
        for (int i = 0; i < count; i++)
        {
            GlyphPosition position = shaped.Positions[i];
            ids[i] = shaped.GlyphIds[i];
            advances[i] = position.XAdvance * scale;
            offsets[i] = new PointF(position.XOffset * scale, -position.YOffset * scale);
            Range range = shaped.GetClusterRange(i);
            clusters[i] = new GlyphCluster(range.Start.Value, range.End.Value - range.Start.Value);
        }

        FontMetrics metrics = face.Metrics;
        float underline = metrics.UnderlineThickness * scale;
        float strike = metrics.StrikeoutSize * scale;
        float fallbackThickness = font.Size / 20f;
        var drawn = new SvgTextMetrics(
            metrics.Ascender * scale,
            -metrics.Descender * scale,
            metrics.UnderlinePosition * scale,
            underline > 0f ? underline : fallbackThickness,
            metrics.StrikeoutPosition * scale,
            strike > 0f ? strike : fallbackThickness);
        SyntheticStyle synthetic = style is null
            ? SyntheticStyle.None
            : new SyntheticStyle(style.SyntheticBold ? SyntheticBoldWidth : 0f, style.SyntheticItalic ? SyntheticObliqueAngle : 0f);
        return new SvgShapedItem(start, length, face, font.Size, synthetic, ids, advances, offsets, clusters, drawn);
    }
}
