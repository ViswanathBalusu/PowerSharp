// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Spreadsheet;

/// <summary>What a parsed section formats; the first matching rule of this list decides.</summary>
internal enum NumberFormatSectionKind : byte
{
    /// <summary>Only literals, fills, colors and conditions (or nothing at all).</summary>
    Literal,

    /// <summary>The <c>General</c> format.</summary>
    General,

    /// <summary>Digit placeholders without a fraction bar or an exponent.</summary>
    Numeric,

    /// <summary>Scientific notation (an <c>E+</c> or <c>E-</c> token).</summary>
    Scientific,

    /// <summary>A fraction (a fraction bar between digit placeholders).</summary>
    Fraction,

    /// <summary>Date and time tokens, elapsed time or a system date or time tag.</summary>
    DateTime,

    /// <summary>The text value <c>@</c> without digit placeholders.</summary>
    Text,
}

/// <summary>
/// One section of a <see cref="NumberFormatCode"/>: the text between two separating semicolons, with its tokens, its optional
/// color and its optional condition (spec 16 section 6.13.1). A section is immutable.
/// </summary>
public sealed class NumberFormatSection
{
    private readonly NumberFormatToken[] _tokens;

    internal NumberFormatSection(string text, NumberFormatToken[] tokens, int? colorNumber, NumberFormatCondition? condition)
    {
        Text = text;
        _tokens = tokens;
        ColorNumber = colorNumber;
        Condition = condition;

        int scaling = 0;
        int percent = 0;
        bool digits = false;
        bool isDateTime = false;
        NumberFormatSectionKind kind = NumberFormatSectionKind.Literal;
        bool hasText = false;
        bool hasGeneral = false;
        bool hasExponent = false;
        bool hasFraction = false;
        for (int i = 0; i < tokens.Length; i++)
        {
            NumberFormatToken token = tokens[i];
            IsApproximated |= token.Char == NumberFormatToken.Approximated && token.Kind is (NumberFormatTokenKind.Ignored or NumberFormatTokenKind.Year);
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Digit:
                    digits |= token.Part != NumberFormatDigitPart.Exponent;
                    break;
                case NumberFormatTokenKind.Scaling:
                    scaling++;
                    break;
                case NumberFormatTokenKind.Grouping:
                    HasGrouping = true;
                    break;
                case NumberFormatTokenKind.Percent:
                    percent++;
                    break;
                case NumberFormatTokenKind.DecimalPoint:
                    HasDecimalPoint = true;
                    break;
                case NumberFormatTokenKind.Exponent:
                    hasExponent = true;
                    break;
                case NumberFormatTokenKind.FractionSlash:
                    hasFraction = true;
                    break;
                case NumberFormatTokenKind.TextValue:
                    hasText = true;
                    break;
                case NumberFormatTokenKind.General:
                    hasGeneral = true;
                    break;
                case NumberFormatTokenKind.AmPm:
                    Has12HourDesignator = true;
                    isDateTime = true;
                    break;
                case NumberFormatTokenKind.Year:
                case NumberFormatTokenKind.Month:
                case NumberFormatTokenKind.Minute:
                case NumberFormatTokenKind.Day:
                case NumberFormatTokenKind.Hour:
                case NumberFormatTokenKind.Second:
                case NumberFormatTokenKind.FractionalSeconds:
                case NumberFormatTokenKind.Elapsed:
                    isDateTime = true;
                    break;
                case NumberFormatTokenKind.EraName:
                    isDateTime = true;
                    IsApproximated = true;
                    break;
                case NumberFormatTokenKind.Locale:
                    isDateTime |= token.Char != '\0';
                    IsApproximated |= LocaleTags.AsksForCalendarOrDigits(token.Count);
                    break;
                default:
                    break;
            }
        }

        if (isDateTime)
        {
            kind = NumberFormatSectionKind.DateTime;
        }
        else if (hasText && !digits)
        {
            kind = NumberFormatSectionKind.Text;
        }
        else if (hasExponent)
        {
            kind = NumberFormatSectionKind.Scientific;
        }
        else if (hasFraction)
        {
            kind = NumberFormatSectionKind.Fraction;
        }
        else if (digits)
        {
            kind = NumberFormatSectionKind.Numeric;
        }
        else if (hasGeneral)
        {
            kind = NumberFormatSectionKind.General;
        }

        IsDateTime = isDateTime;
        IsPercent = percent > 0;
        PercentCount = percent;
        ScalingCount = scaling;
        HasDigitPlaceholders = digits;
        HasText = hasText;
        Kind = kind;
    }

    /// <summary>Gets the section that the parser substitutes for an invalid code, and the section of an empty code.</summary>
    internal static NumberFormatSection General { get; } = new("General", [new NumberFormatToken(NumberFormatTokenKind.General)], null, null);

    /// <summary>Gets the text of the section as written, without the separating semicolons.</summary>
    public string Text { get; }

    /// <summary>Gets the palette number (1 to 56) of the section's color token, or <see langword="null"/> when the section has none. <c>[Black]</c> is 1 and <c>[Cyan]</c> is 8 (section 6.13.10).</summary>
    public int? ColorNumber { get; }

    /// <summary>Gets a value indicating whether the section has an effective condition such as <c>[&gt;100]</c>. A condition in the third section is ignored (section 6.13.1) and does not count.</summary>
    public bool HasCondition => Condition.HasValue;

    /// <summary>Gets a value indicating whether the section has date or time tokens.</summary>
    public bool IsDateTime { get; }

    /// <summary>Gets a value indicating whether the section has a <c>%</c> outside literals.</summary>
    public bool IsPercent { get; }

    /// <summary>Gets the section condition, or <see langword="null"/>.</summary>
    internal NumberFormatCondition? Condition { get; }

    /// <summary>Gets the tokens of the section, in the order written, with the replacements for unsupported tokens applied.</summary>
    internal ReadOnlySpan<NumberFormatToken> Tokens => _tokens;

    /// <summary>Gets what the section formats.</summary>
    internal NumberFormatSectionKind Kind { get; }

    /// <summary>Gets a value indicating whether the section has an <c>@</c>.</summary>
    internal bool HasText { get; }

    /// <summary>Gets a value indicating whether the section has digit placeholders other than the digits of an exponent.</summary>
    internal bool HasDigitPlaceholders { get; }

    /// <summary>Gets a value indicating whether the section has a decimal point.</summary>
    internal bool HasDecimalPoint { get; }

    /// <summary>Gets a value indicating whether the integer part has a grouping comma.</summary>
    internal bool HasGrouping { get; }

    /// <summary>Gets the number of scaling commas, each of which divides by 1,000.</summary>
    internal int ScalingCount { get; }

    /// <summary>Gets the number of <c>%</c> tokens, each of which multiplies by 100.</summary>
    internal int PercentCount { get; }

    /// <summary>Gets a value indicating whether the section has a 12-hour designator (<c>AM/PM</c> or <c>A/P</c>).</summary>
    internal bool Has12HourDesignator { get; }

    /// <summary>Gets a value indicating whether the section asks for an era, a calendar or a numeral system that the engine shows in the closest way it has.</summary>
    internal bool IsApproximated { get; }

    /// <summary>Gets a value indicating whether the section is exactly the <c>General</c> format: one <c>General</c> token, no color and no condition.</summary>
    internal bool IsPlainGeneral => _tokens.Length == 1 && _tokens[0].Kind == NumberFormatTokenKind.General && ColorNumber is null && Condition is null;

    /// <inheritdoc />
    public override string ToString()
    {
        return Text;
    }
}
