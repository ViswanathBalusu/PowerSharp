// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives;

namespace PowerSharp.RichText;

/// <summary>
/// A reference from a typeface to a font of the theme (FR-TXT-085): the typeface of a run that reads <c>+mj-lt</c> and the
/// five like it names the major or minor font of the theme instead of an installed font. The theme of the element's master
/// resolves it (spec 08, spec 11 section 6.1.2).
/// </summary>
public enum ThemeFontRef
{
    /// <summary>The Latin font of the major (heading) collection, <c>+mj-lt</c>.</summary>
    MajorLatin = 0,

    /// <summary>The Latin font of the minor (body) collection, <c>+mn-lt</c>.</summary>
    MinorLatin = 1,

    /// <summary>The East Asian font of the major collection, <c>+mj-ea</c>.</summary>
    MajorEastAsian = 2,

    /// <summary>The East Asian font of the minor collection, <c>+mn-ea</c>.</summary>
    MinorEastAsian = 3,

    /// <summary>The complex-script font of the major collection, <c>+mj-cs</c>.</summary>
    MajorComplexScript = 4,

    /// <summary>The complex-script font of the minor collection, <c>+mn-cs</c>.</summary>
    MinorComplexScript = 5,
}

/// <summary>
/// A font reference of a run or bullet: <c>a:latin</c>, <c>a:ea</c>, <c>a:cs</c>, <c>a:sym</c> and <c>a:buFont</c>
/// (<c>CT_TextFont</c>; spec 11 FR-TXT-085, SR-TXT-098). The record is immutable.
/// </summary>
/// <remarks>
/// A typeface may be empty (SR-TXT-100 reads a missing <c>typeface</c> as empty). The values keep what the file declared:
/// <see cref="PitchFamily"/> and <see cref="Charset"/> are the unsigned byte values (a file that writes charset
/// <c>-122</c> yields 134, SR-TXT-099), and <see langword="null"/> means not declared.
/// </remarks>
public sealed record TextFont
{
    private readonly string _typeface = string.Empty;
    private readonly string? _panose;

    /// <summary>Initializes a font reference.</summary>
    /// <param name="typeface">The typeface name, or a theme reference such as <c>+mn-lt</c>. May be empty.</param>
    /// <param name="panose">The PANOSE classification as 20 hexadecimal digits, or <see langword="null"/>.</param>
    /// <param name="pitchFamily">The pitch and family byte, or <see langword="null"/> when not declared.</param>
    /// <param name="charset">The character set byte, or <see langword="null"/> when not declared.</param>
    /// <exception cref="ArgumentNullException"><paramref name="typeface"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="panose"/> is not 20 hexadecimal digits.</exception>
    public TextFont(string typeface, string? panose = null, byte? pitchFamily = null, byte? charset = null)
    {
        ArgumentNullException.ThrowIfNull(typeface);
        _typeface = typeface;
        _panose = ValidatePanose(panose, nameof(panose));
        PitchFamily = pitchFamily;
        Charset = charset;
    }

    /// <summary>Gets the typeface name, which may be empty, or a theme reference.</summary>
    /// <exception cref="ArgumentNullException">The value assigned in an object initializer or <see langword="with"/> expression is <see langword="null"/>.</exception>
    public string Typeface
    {
        get => _typeface;
        init
        {
            ArgumentNullException.ThrowIfNull(value);
            _typeface = value;
        }
    }

    /// <summary>Gets the PANOSE classification as 20 hexadecimal digits in the case the file used, or <see langword="null"/>.</summary>
    /// <exception cref="ArgumentException">The value assigned in an object initializer or <see langword="with"/> expression is not 20 hexadecimal digits.</exception>
    public string? Panose
    {
        get => _panose;
        init => _panose = ValidatePanose(value, nameof(Panose));
    }

    /// <summary>Gets the pitch and family byte (<c>pitchFamily</c>), or <see langword="null"/> when not declared.</summary>
    public byte? PitchFamily { get; init; }

    /// <summary>Gets the character set byte (<c>charset</c>), or <see langword="null"/> when not declared.</summary>
    public byte? Charset { get; init; }

    /// <summary>
    /// Gets the theme font that <see cref="Typeface"/> names (<c>+mj-lt</c>, <c>+mn-lt</c>, <c>+mj-ea</c>, <c>+mn-ea</c>,
    /// <c>+mj-cs</c> or <c>+mn-cs</c>, compared ordinally), or <see langword="null"/> when it names a font.
    /// </summary>
    public ThemeFontRef? ThemeReference => TextTokens.ParseThemeFont(_typeface);

    /// <summary>Creates a font reference that names a theme font.</summary>
    /// <param name="reference">The theme font.</param>
    /// <returns>A font whose typeface is the token of <paramref name="reference"/>.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="reference"/> is not a member of <see cref="ThemeFontRef"/>.</exception>
    public static TextFont FromTheme(ThemeFontRef reference)
    {
        return new TextFont(TextTokens.ToTypeface(reference));
    }

    /// <summary>Deconstructs the font into its four declared values.</summary>
    /// <param name="typeface">The typeface.</param>
    /// <param name="panose">The PANOSE digits, or <see langword="null"/>.</param>
    /// <param name="pitchFamily">The pitch and family byte, or <see langword="null"/>.</param>
    /// <param name="charset">The character set byte, or <see langword="null"/>.</param>
    public void Deconstruct(out string typeface, out string? panose, out byte? pitchFamily, out byte? charset)
    {
        typeface = _typeface;
        panose = _panose;
        pitchFamily = PitchFamily;
        charset = Charset;
    }

    private static string? ValidatePanose(string? panose, string paramName)
    {
        if (panose is null)
        {
            return null;
        }

        if (panose.Length != 20)
        {
            throw new ArgumentException("A PANOSE classification is 20 hexadecimal digits.", paramName);
        }

        for (int i = 0; i < panose.Length; i++)
        {
            if (!char.IsAsciiHexDigit(panose[i]))
            {
                throw new ArgumentException("A PANOSE classification is 20 hexadecimal digits; the character at the given index is not one.", paramName);
            }
        }

        return panose;
    }
}

/// <summary>
/// One tab stop of a paragraph (<c>a:tab</c>, <c>CT_TextTabStop</c>; spec 11 FR-TXT-045, SR-TXT-052). The position keeps
/// its precision in EMU (FR-TXT-007).
/// </summary>
/// <remarks>
/// When <see cref="Alignment"/> is <see cref="TabAlignment.Unknown"/>, <see cref="RawToken"/> holds the token of the file so
/// that a writer re-emits it (SR-TXT-167); for every other alignment <see cref="RawToken"/> is <see langword="null"/>.
/// The default value is a left tab at position zero.
/// </remarks>
public readonly record struct TabStop
{
    /// <summary>Initializes a tab stop.</summary>
    /// <param name="position">The position from the left edge of the text rectangle, within <c>ST_Coordinate32</c>. Negative positions are valid because files hold them.</param>
    /// <param name="alignment">The alignment.</param>
    /// <param name="rawToken">The token of an unknown alignment; required exactly when <paramref name="alignment"/> is <see cref="TabAlignment.Unknown"/>.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is outside <c>ST_Coordinate32</c>, or <paramref name="alignment"/> is not a member.</exception>
    /// <exception cref="ArgumentException"><paramref name="rawToken"/> is missing for an unknown alignment, or given for a known one.</exception>
    public TabStop(Length position, TabAlignment alignment, string? rawToken = null)
    {
        if (!position.IsCoordinate32)
        {
            throw new ArgumentOutOfRangeException(nameof(position), position, "A tab position must fit in a signed 32-bit EMU value.");
        }

        TextValueChecks.CheckToken(TextTokens.TabAlign.IsKnown(alignment), alignment == TabAlignment.Unknown, rawToken, nameof(alignment), nameof(rawToken));
        Position = position;
        Alignment = alignment;
        RawToken = rawToken;
    }

    /// <summary>Gets the position of the tab stop from the left edge of the text rectangle.</summary>
    public Length Position { get; }

    /// <summary>Gets the alignment of text at the tab stop.</summary>
    public TabAlignment Alignment { get; }

    /// <summary>Gets the token of an unknown <see cref="Alignment"/>, or <see langword="null"/> for a schema alignment.</summary>
    public string? RawToken { get; }
}

/// <summary>The form of a <see cref="TextSpacing"/> (<c>a:spcPct</c> or <c>a:spcPts</c>).</summary>
public enum TextSpacingUnit
{
    /// <summary>A percentage of the line height (<c>a:spcPct</c>).</summary>
    Percent = 0,

    /// <summary>A distance in points (<c>a:spcPts</c>).</summary>
    Points = 1,
}

/// <summary>
/// A line or paragraph spacing value, either a percentage (<c>a:spcPct</c>, 0 % to 13200 %) or a distance in points
/// (<c>a:spcPts</c>, 0 pt to 1584 pt), with the declared form kept (spec 11 FR-TXT-044, SR-TXT-050). Create values with
/// <see cref="FromPercent(Ratio)"/> and <see cref="FromPoints(Length)"/>. The default value is 0 %.
/// </summary>
public readonly record struct TextSpacing
{
    private TextSpacing(TextSpacingUnit unit, Ratio percent, Length points)
    {
        Unit = unit;
        Percent = percent;
        Points = points;
    }

    /// <summary>Gets the declared form.</summary>
    public TextSpacingUnit Unit { get; }

    /// <summary>Gets the percentage for <see cref="TextSpacingUnit.Percent"/> (100,000 units is 100 %); zero for the point form.</summary>
    public Ratio Percent { get; }

    /// <summary>Gets the distance for <see cref="TextSpacingUnit.Points"/>, in whole 1/100 pt; zero for the percentage form.</summary>
    public Length Points { get; }

    /// <summary>Creates a percentage spacing.</summary>
    /// <param name="percent">The percentage, from 0 % to 13200 % (0 to 13,200,000 units).</param>
    /// <returns>The spacing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="percent"/> is outside 0 % to 13200 %.</exception>
    public static TextSpacing FromPercent(Ratio percent)
    {
        if (percent.Units < 0 || percent.Units > TextValueChecks.MaxSpacingPercentUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(percent), percent, "A spacing percentage must be from 0 % to 13200 %.");
        }

        return new TextSpacing(TextSpacingUnit.Percent, percent, Length.Zero);
    }

    /// <summary>Creates a spacing in points.</summary>
    /// <param name="points">The distance, from 0 pt to 1584 pt. It is rounded to whole 1/100 pt, ties away from zero (FR-TXT-007).</param>
    /// <returns>The spacing.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="points"/> is outside 0 pt to 1584 pt.</exception>
    public static TextSpacing FromPoints(Length points)
    {
        long centipoints = points.ToCentipoints();
        if (centipoints < 0 || centipoints > TextValueChecks.MaxSpacingCentipoints)
        {
            throw new ArgumentOutOfRangeException(nameof(points), points, "A spacing in points must be from 0 pt to 1584 pt.");
        }

        return new TextSpacing(TextSpacingUnit.Points, Ratio.Zero, Length.FromCentipoints(centipoints));
    }
}

/// <summary>Ranges and checks shared by the value types of the text model.</summary>
internal static class TextValueChecks
{
    /// <summary>The largest spacing percentage (<c>ST_TextSpacingPercent</c>), 13200 %, in 1/100,000.</summary>
    internal const int MaxSpacingPercentUnits = 13_200_000;

    /// <summary>The largest spacing in points (<c>ST_TextSpacingPoint</c>), 1584 pt, in 1/100 pt.</summary>
    internal const long MaxSpacingCentipoints = 158_400;

    /// <summary>The smallest bullet size percentage (<c>ST_TextBulletSizePercent</c>), 25 %, in 1/100,000.</summary>
    internal const int MinBulletSizePercentUnits = 25_000;

    /// <summary>The largest bullet size percentage, 400 %, in 1/100,000.</summary>
    internal const int MaxBulletSizePercentUnits = 400_000;

    /// <summary>The smallest bullet size in points (<c>ST_TextFontSize</c>), 1 pt, in 1/100 pt.</summary>
    internal const long MinBulletSizeCentipoints = 100;

    /// <summary>The largest bullet size in points, 4000 pt, in 1/100 pt.</summary>
    internal const long MaxBulletSizeCentipoints = 400_000;

    /// <summary>The smallest <c>startAt</c> of an automatic number (<c>ST_TextBulletStartAtNum</c>).</summary>
    internal const int MinStartAt = 1;

    /// <summary>The largest <c>startAt</c> of an automatic number.</summary>
    internal const int MaxStartAt = 32_767;

    /// <summary>The smallest <c>fontScale</c> of a normal autofit (<c>ST_TextFontScalePercent</c>), 1 %, in 1/100,000.</summary>
    internal const int MinFontScaleUnits = 1_000;

    /// <summary>The largest <c>fontScale</c>, 100 %, in 1/100,000.</summary>
    internal const int MaxFontScaleUnits = 100_000;

    /// <summary>Checks that an unknown enumeration member comes with its raw token and a schema member without one.</summary>
    /// <param name="isKnown">Whether the member is a schema member.</param>
    /// <param name="isUnknown">Whether the member is the <c>Unknown</c> member.</param>
    /// <param name="rawToken">The raw token.</param>
    /// <param name="memberParamName">The name of the parameter that holds the member.</param>
    /// <param name="tokenParamName">The name of the parameter that holds the token.</param>
    internal static void CheckToken(bool isKnown, bool isUnknown, string? rawToken, string memberParamName, string tokenParamName)
    {
        if (!isKnown && !isUnknown)
        {
            throw new ArgumentOutOfRangeException(memberParamName, "The value is not a member of the enumeration.");
        }

        if (isUnknown && string.IsNullOrEmpty(rawToken))
        {
            throw new ArgumentException("An unknown value must keep its raw token so that it can be written back.", tokenParamName);
        }

        if (!isUnknown && rawToken is not null)
        {
            throw new ArgumentException("Only an unknown value has a raw token.", tokenParamName);
        }
    }

    /// <summary>Checks a ratio against an inclusive range of units.</summary>
    /// <param name="value">The value.</param>
    /// <param name="min">The smallest units.</param>
    /// <param name="max">The largest units.</param>
    /// <param name="paramName">The parameter name.</param>
    /// <param name="message">The exception message.</param>
    internal static void CheckRatio(Ratio value, int min, int max, string paramName, string message)
    {
        if (value.Units < min || value.Units > max)
        {
            throw new ArgumentOutOfRangeException(paramName, value, message);
        }
    }

    /// <summary>Finds the first character that XML 1.0 does not allow in text, including an unpaired surrogate.</summary>
    /// <param name="text">The text.</param>
    /// <returns>The index of the character, or -1 when every character is allowed.</returns>
    internal static int FindInvalidXmlCharacter(string text)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c))
            {
                if (i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
                {
                    i++;
                    continue;
                }

                return i;
            }

            if (char.IsLowSurrogate(c))
            {
                return i;
            }

            bool allowed = c is '\t' or '\n' or '\r' || (c >= ' ' && c <= '�');
            if (!allowed)
            {
                return i;
            }
        }

        return -1;
    }
}
