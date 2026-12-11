// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace PowerSharp.RichText;

/// <summary>
/// A table that maps the members of an enumeration to the exact, case-sensitive tokens of its schema simple type and back
/// (FR-TXT-006, FR-CORE-140). The enumeration lists its schema members first, in schema order, and ends with an
/// <c>Unknown</c> member whose value is the number of tokens.
/// </summary>
/// <typeparam name="TEnum">An enumeration with the default <see cref="int"/> underlying type.</typeparam>
internal sealed class TextEnumTokens<TEnum>
    where TEnum : unmanaged, Enum
{
    private readonly string[] _tokens;
    private readonly TEnum _unknown;

    /// <summary>Initializes the table.</summary>
    /// <param name="tokens">The tokens, indexed by the value of the member they belong to.</param>
    /// <param name="unknown">The <c>Unknown</c> member, whose value must equal the number of tokens.</param>
    /// <exception cref="ArgumentException">The enumeration is not <see cref="int"/>-based, or <paramref name="unknown"/> is not the value after the last token.</exception>
    internal TextEnumTokens(string[] tokens, TEnum unknown)
    {
        ArgumentNullException.ThrowIfNull(tokens);
        if (Unsafe.SizeOf<TEnum>() != sizeof(int))
        {
            throw new ArgumentException("The enumeration must have the default int underlying type.", nameof(unknown));
        }

        if (ToInt(unknown) != tokens.Length)
        {
            throw new ArgumentException("The Unknown member must have the value that follows the last schema member.", nameof(unknown));
        }

        _tokens = tokens;
        _unknown = unknown;
    }

    /// <summary>Gets the number of schema tokens, which is also the value of the <c>Unknown</c> member.</summary>
    internal int Count => _tokens.Length;

    /// <summary>Gets the schema tokens in schema order.</summary>
    internal IReadOnlyList<string> Tokens => _tokens;

    /// <summary>Gets the <c>Unknown</c> member.</summary>
    internal TEnum Unknown => _unknown;

    /// <summary>Tells whether a value is one of the schema members.</summary>
    /// <param name="value">The value to test.</param>
    /// <returns><see langword="true"/> for a schema member; <see langword="false"/> for <c>Unknown</c> and for a number that is not a member.</returns>
    internal bool IsKnown(TEnum value)
    {
        return (uint)ToInt(value) < (uint)_tokens.Length;
    }

    /// <summary>Gets the token of a schema member.</summary>
    /// <param name="value">A member other than <c>Unknown</c>.</param>
    /// <returns>The schema token.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is <c>Unknown</c> or not a member.</exception>
    internal string ToToken(TEnum value)
    {
        int index = ToInt(value);
        if ((uint)index >= (uint)_tokens.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "The value has no schema token.");
        }

        return _tokens[index];
    }

    /// <summary>Maps a token to its member; every other spelling (including a different case) is <c>Unknown</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member, or <c>Unknown</c>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="token"/> is <see langword="null"/>.</exception>
    internal TEnum Parse(string token)
    {
        ArgumentNullException.ThrowIfNull(token);
        return Parse(token.AsSpan());
    }

    /// <summary>Maps a token to its member; every other spelling (including a different case) is <c>Unknown</c>.</summary>
    /// <param name="token">The attribute value.</param>
    /// <returns>The member, or <c>Unknown</c>.</returns>
    internal TEnum Parse(ReadOnlySpan<char> token)
    {
        for (int i = 0; i < _tokens.Length; i++)
        {
            if (token.SequenceEqual(_tokens[i].AsSpan()))
            {
                return FromInt(i);
            }
        }

        return _unknown;
    }

    private static int ToInt(TEnum value)
    {
        return Unsafe.As<TEnum, int>(ref value);
    }

    private static TEnum FromInt(int value)
    {
        return Unsafe.As<int, TEnum>(ref value);
    }
}

/// <summary>
/// The token tables of the text enumerations (spec 11 section 5, FR-TXT-006, SR-TXT-167). Tokens are case-sensitive. The
/// property that holds an <c>Unknown</c> member keeps the raw token itself; these tables map the schema members only.
/// </summary>
internal static class TextTokens
{
    /// <summary>Tokens of <see cref="TextAlignment"/> (<c>ST_TextAlignType</c>).</summary>
    internal static readonly TextEnumTokens<TextAlignment> Alignment = new(
        ["l", "ctr", "r", "just", "justLow", "dist", "thaiDist"],
        TextAlignment.Unknown);

    /// <summary>Tokens of <see cref="TextAnchor"/> (<c>ST_TextAnchoringType</c>).</summary>
    internal static readonly TextEnumTokens<TextAnchor> Anchor = new(
        ["t", "ctr", "b", "just", "dist"],
        TextAnchor.Unknown);

    /// <summary>Tokens of <see cref="VerticalTextKind"/> (<c>ST_TextVerticalType</c>).</summary>
    internal static readonly TextEnumTokens<VerticalTextKind> VerticalText = new(
        ["horz", "vert", "vert270", "wordArtVert", "eaVert", "mongolianVert", "wordArtVertRtl"],
        VerticalTextKind.Unknown);

    /// <summary>Tokens of <see cref="TextVerticalOverflow"/> (<c>ST_TextVertOverflowType</c>).</summary>
    internal static readonly TextEnumTokens<TextVerticalOverflow> VerticalOverflow = new(
        ["overflow", "ellipsis", "clip"],
        TextVerticalOverflow.Unknown);

    /// <summary>Tokens of <see cref="TextHorizontalOverflow"/> (<c>ST_TextHorzOverflowType</c>).</summary>
    internal static readonly TextEnumTokens<TextHorizontalOverflow> HorizontalOverflow = new(
        ["overflow", "clip"],
        TextHorizontalOverflow.Unknown);

    /// <summary>Tokens of <see cref="TextWrapping"/> (<c>ST_TextWrappingType</c>).</summary>
    internal static readonly TextEnumTokens<TextWrapping> Wrapping = new(
        ["none", "square"],
        TextWrapping.Unknown);

    /// <summary>Tokens of <see cref="FontAlignment"/> (<c>ST_TextFontAlignType</c>).</summary>
    internal static readonly TextEnumTokens<FontAlignment> FontAlign = new(
        ["auto", "t", "ctr", "base", "b"],
        FontAlignment.Unknown);

    /// <summary>Tokens of <see cref="TabAlignment"/> (<c>ST_TextTabAlignType</c>).</summary>
    internal static readonly TextEnumTokens<TabAlignment> TabAlign = new(
        ["l", "ctr", "r", "dec"],
        TabAlignment.Unknown);

    /// <summary>Tokens of <see cref="TextUnderline"/> (<c>ST_TextUnderlineType</c>).</summary>
    internal static readonly TextEnumTokens<TextUnderline> Underline = new(
        [
            "none", "words", "sng", "dbl", "heavy", "dotted", "dottedHeavy", "dash", "dashHeavy", "dashLong", "dashLongHeavy",
            "dotDash", "dotDashHeavy", "dotDotDash", "dotDotDashHeavy", "wavy", "wavyHeavy", "wavyDbl",
        ],
        TextUnderline.Unknown);

    /// <summary>Tokens of <see cref="TextStrike"/> (<c>ST_TextStrikeType</c>).</summary>
    internal static readonly TextEnumTokens<TextStrike> Strike = new(
        ["noStrike", "sngStrike", "dblStrike"],
        TextStrike.Unknown);

    /// <summary>Tokens of <see cref="TextCaps"/> (<c>ST_TextCapsType</c>).</summary>
    internal static readonly TextEnumTokens<TextCaps> Caps = new(
        ["none", "small", "all"],
        TextCaps.Unknown);

    /// <summary>Tokens of <see cref="AutoNumberScheme"/> (<c>ST_TextAutonumberScheme</c>).</summary>
    internal static readonly TextEnumTokens<AutoNumberScheme> AutoNumber = new(
        [
            "alphaLcParenBoth", "alphaUcParenBoth", "alphaLcParenR", "alphaUcParenR", "alphaLcPeriod", "alphaUcPeriod",
            "arabicParenBoth", "arabicParenR", "arabicPeriod", "arabicPlain",
            "romanLcParenBoth", "romanUcParenBoth", "romanLcParenR", "romanUcParenR", "romanLcPeriod", "romanUcPeriod",
            "circleNumDbPlain", "circleNumWdBlackPlain", "circleNumWdWhitePlain", "arabicDbPeriod", "arabicDbPlain",
            "ea1ChsPeriod", "ea1ChsPlain", "ea1ChtPeriod", "ea1ChtPlain", "ea1JpnChsDbPeriod", "ea1JpnKorPlain", "ea1JpnKorPeriod",
            "arabic1Minus", "arabic2Minus", "hebrew2Minus",
            "thaiAlphaPeriod", "thaiAlphaParenR", "thaiAlphaParenBoth", "thaiNumPeriod", "thaiNumParenR", "thaiNumParenBoth",
            "hindiAlphaPeriod", "hindiNumPeriod", "hindiNumParenR", "hindiAlpha1Period",
        ],
        AutoNumberScheme.Unknown);

    /// <summary>Tokens of <see cref="TextWarpPreset"/> (<c>ST_TextShapeType</c>).</summary>
    internal static readonly TextEnumTokens<TextWarpPreset> WarpPreset = new(
        [
            "textNoShape", "textPlain", "textStop", "textTriangle", "textTriangleInverted", "textChevron", "textChevronInverted",
            "textRingInside", "textRingOutside", "textArchUp", "textArchDown", "textCircle", "textButton", "textArchUpPour",
            "textArchDownPour", "textCirclePour", "textButtonPour", "textCurveUp", "textCurveDown", "textCanUp", "textCanDown",
            "textWave1", "textWave2", "textDoubleWave1", "textWave4", "textInflate", "textDeflate", "textInflateBottom",
            "textDeflateBottom", "textInflateTop", "textDeflateTop", "textDeflateInflate", "textDeflateInflateDeflate",
            "textFadeRight", "textFadeLeft", "textFadeUp", "textFadeDown", "textSlantUp", "textSlantDown", "textCascadeUp",
            "textCascadeDown",
        ],
        TextWarpPreset.Unknown);

    /// <summary>The typefaces that name a theme font instead of a font (FR-TXT-085), in the order of <see cref="ThemeFontRef"/>.</summary>
    private static readonly string[] s_themeFontTypefaces = ["+mj-lt", "+mn-lt", "+mj-ea", "+mn-ea", "+mj-cs", "+mn-cs"];

    /// <summary>Gets the typeface text of a theme font reference, such as <c>+mj-lt</c>.</summary>
    /// <param name="reference">A defined reference.</param>
    /// <returns>The typeface.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reference"/> is not a member of <see cref="ThemeFontRef"/>.</exception>
    internal static string ToTypeface(ThemeFontRef reference)
    {
        if ((uint)reference >= (uint)s_themeFontTypefaces.Length)
        {
            throw new ArgumentOutOfRangeException(nameof(reference), reference, "The value is not a theme font reference.");
        }

        return s_themeFontTypefaces[(int)reference];
    }

    /// <summary>Recognizes a typeface that names a theme font. The comparison is ordinal (SR-THM-043).</summary>
    /// <param name="typeface">The <c>typeface</c> attribute.</param>
    /// <returns>The reference, or <see langword="null"/> when the typeface names a font.</returns>
    internal static ThemeFontRef? ParseThemeFont(string typeface)
    {
        if (typeface.Length != 6 || typeface[0] != '+')
        {
            return null;
        }

        for (int i = 0; i < s_themeFontTypefaces.Length; i++)
        {
            if (string.Equals(typeface, s_themeFontTypefaces[i], StringComparison.Ordinal))
            {
                return (ThemeFontRef)i;
            }
        }

        return null;
    }
}
