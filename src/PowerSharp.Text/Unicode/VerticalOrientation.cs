// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Unicode;

namespace PowerSharp.Text.Unicode;

/// <summary>The values of the property Vertical_Orientation (UAX #50): how a character sits in vertical text.</summary>
public enum VerticalOrientationClass
{
    /// <summary>R: the character is rotated 90 degrees clockwise, like Latin letters in vertical Japanese text.</summary>
    Rotated = 0,

    /// <summary>Tr: the character is rotated unless the font has a vertical alternate (<c>vert</c>, <c>vrt2</c>) for it.</summary>
    TransformedRotated = 1,

    /// <summary>Tu: the character stands upright, with the vertical alternate when the font has one, else the horizontal glyph.</summary>
    TransformedUpright = 2,

    /// <summary>U: the character stands upright, like ideographs.</summary>
    Upright = 3,
}

/// <summary>
/// Vertical_Orientation (UAX #50) and East_Asian_Width (UAX #11) lookups for vertical layout and font slot classification
/// (chapter 12 sections 6.3 and 6.12.4, FR-LYT-110 and FR-LYT-113).
/// </summary>
/// <remarks>
/// The lookups are by code point and follow the Unicode data of <see cref="UnicodeData.UnicodeVersion"/>. For a grapheme cluster the
/// orientation of its first code point applies to the whole cluster (UAX #50 section 4).
/// </remarks>
public static class VerticalOrientation
{
    /// <summary>Gets the Vertical_Orientation of a code point.</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <returns>The orientation class.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a code point.</exception>
    public static VerticalOrientationClass Get(int codePoint)
    {
        return UnicodeData.GetVerticalOrientation(codePoint) switch
        {
            UcdVerticalOrientation.Upright => VerticalOrientationClass.Upright,
            UcdVerticalOrientation.TransformedUpright => VerticalOrientationClass.TransformedUpright,
            UcdVerticalOrientation.TransformedRotated => VerticalOrientationClass.TransformedRotated,
            _ => VerticalOrientationClass.Rotated,
        };
    }

    /// <summary>Gets whether a code point stands upright in vertical text (<c>eaVert</c>).</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <param name="hasVerticalAlternate">Whether the face has a vertical alternate glyph (<c>vert</c> or <c>vrt2</c>) for the code point; it decides the characters of class Tr.</param>
    /// <returns><see langword="true"/> for U and Tu; for Tr when the face has a vertical alternate; <see langword="false"/> for R, and for Tr without an alternate, which rotate 90 degrees clockwise.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a code point.</exception>
    public static bool IsUpright(int codePoint, bool hasVerticalAlternate)
    {
        return Get(codePoint) switch
        {
            VerticalOrientationClass.Upright or VerticalOrientationClass.TransformedUpright => true,
            VerticalOrientationClass.TransformedRotated => hasVerticalAlternate,
            _ => false,
        };
    }

    /// <summary>Gets whether the shaper should look for a vertical alternate of the code point (class Tu or Tr).</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <returns><see langword="true"/> when the orientation depends on the font's vertical alternates.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a code point.</exception>
    public static bool UsesVerticalAlternate(int codePoint)
    {
        VerticalOrientationClass orientation = Get(codePoint);
        return orientation is VerticalOrientationClass.TransformedUpright or VerticalOrientationClass.TransformedRotated;
    }

    /// <summary>Gets the East_Asian_Width of a code point (UAX #11).</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <returns>The width class.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a code point.</exception>
    public static UnicodeEastAsianWidth GetEastAsianWidth(int codePoint)
    {
        return (UnicodeEastAsianWidth)(byte)UnicodeData.GetEastAsianWidth(codePoint);
    }

    /// <summary>Gets whether a code point takes a full-width cell in East Asian text: East_Asian_Width F or W, and A when the context is East Asian.</summary>
    /// <param name="codePoint">The code point, 0 to 0x10FFFF.</param>
    /// <param name="ambiguousIsWide">Whether characters of ambiguous width are wide: the run's language is Japanese, Chinese or Korean (section 6.4.2, rule 6).</param>
    /// <returns><see langword="true"/> for a character that is wide in the context.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="codePoint"/> is not a code point.</exception>
    public static bool IsEastAsianWide(int codePoint, bool ambiguousIsWide)
    {
        return UnicodeData.GetEastAsianWidth(codePoint) switch
        {
            UcdEastAsianWidth.Fullwidth or UcdEastAsianWidth.Wide => true,
            UcdEastAsianWidth.Ambiguous => ambiguousIsWide,
            _ => false,
        };
    }
}
