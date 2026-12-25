// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Spreadsheet;

/// <summary>The kinds of token of a parsed number-format section (spec 16 section 6.13.1).</summary>
internal enum NumberFormatTokenKind : byte
{
    /// <summary>Literal text in <see cref="NumberFormatToken.Text"/>: quoted text, an escaped character, <c>_x</c> (one space) or a character without a token meaning.</summary>
    Literal,

    /// <summary>A digit placeholder <c>0</c>, <c>#</c> or <c>?</c> in <see cref="NumberFormatToken.Char"/>, with its <see cref="NumberFormatToken.Part"/>.</summary>
    Digit,

    /// <summary>The decimal point. A section has at most one.</summary>
    DecimalPoint,

    /// <summary>A comma between integer placeholders that groups thousands.</summary>
    Grouping,

    /// <summary>A comma after the last digit placeholder that divides by 1,000.</summary>
    Scaling,

    /// <summary>A <c>%</c>, which multiplies by 100 and is shown.</summary>
    Percent,

    /// <summary>Scientific notation <c>E+</c>, <c>E-</c>, <c>e+</c> or <c>e-</c>: the letter in <see cref="NumberFormatToken.Char"/> and the sign in <see cref="NumberFormatToken.Count"/> (1 for <c>+</c>, 0 for <c>-</c>).</summary>
    Exponent,

    /// <summary>The fraction bar. <see cref="NumberFormatToken.Count"/> is the fixed denominator, or 0 when the denominator is variable.</summary>
    FractionSlash,

    /// <summary>A fill <c>*x</c> (the repeated character in <see cref="NumberFormatToken.Char"/>). It emits nothing.</summary>
    Fill,

    /// <summary>The text value <c>@</c>.</summary>
    TextValue,

    /// <summary>The <c>General</c> format.</summary>
    General,

    /// <summary>A year: <see cref="NumberFormatToken.Count"/> letters. One or two give two digits, more give four.</summary>
    Year,

    /// <summary>A month: <see cref="NumberFormatToken.Count"/> letters (1 and 2 numeric, 3 abbreviated name, 4 name, 5 first letter, more the name).</summary>
    Month,

    /// <summary>A minute: <see cref="NumberFormatToken.Count"/> letters (1 or 2).</summary>
    Minute,

    /// <summary>A day: <see cref="NumberFormatToken.Count"/> letters (1 and 2 numeric, 3 abbreviated day name, 4 or more the day name).</summary>
    Day,

    /// <summary>An hour: <see cref="NumberFormatToken.Count"/> letters (1 or 2 are used).</summary>
    Hour,

    /// <summary>A second: <see cref="NumberFormatToken.Count"/> letters (1 or 2 are used).</summary>
    Second,

    /// <summary>Fractional seconds: <see cref="NumberFormatToken.Count"/> digits after the decimal point.</summary>
    FractionalSeconds,

    /// <summary>A 12-hour clock designator. <see cref="NumberFormatToken.Count"/> is 2 for <c>AM/PM</c> and 1 for <c>A/P</c>; <see cref="NumberFormatToken.Char"/> is <c>a</c> when the designator is written in lower case.</summary>
    AmPm,

    /// <summary>Elapsed time <c>[h]</c>, <c>[m]</c> or <c>[s]</c>: the lower-case unit in <see cref="NumberFormatToken.Char"/> and the number of letters in <see cref="NumberFormatToken.Count"/>.</summary>
    Elapsed,

    /// <summary>A locale or currency tag <c>[$sym-LCID]</c>: the symbol in <see cref="NumberFormatToken.Text"/> (possibly empty), the LCID in <see cref="NumberFormatToken.Count"/> (-1 without one). <see cref="NumberFormatToken.Char"/> is <c>D</c> for the system long date tag and <c>T</c> for the system long time tag.</summary>
    Locale,

    /// <summary>A token that is accepted and has no effect: calendar prefixes <c>B1</c> and <c>B2</c>, <c>[DBNum1]</c> to <c>[DBNum4]</c> and the <c>[NatNum…]</c> tags.</summary>
    Ignored,

    /// <summary>An era name <c>g</c>, <c>gg</c> or <c>ggg</c>. It emits nothing but marks a date section.</summary>
    EraName,

    /// <summary>Parser only: a <c>.</c> that is not resolved yet. Never in a finished section.</summary>
    RawDot,

    /// <summary>Parser only: a <c>,</c> that is not resolved yet. Never in a finished section.</summary>
    RawComma,

    /// <summary>Parser only: a <c>/</c> that is not resolved yet. Never in a finished section.</summary>
    RawSlash,

    /// <summary>Parser only: a digit <c>1</c> to <c>9</c> that is not resolved yet. Never in a finished section.</summary>
    RawDigit,

    /// <summary>Parser only: an <c>m</c> run that is a month or a minute, not decided yet. Never in a finished section.</summary>
    RawMonthOrMinute,
}

/// <summary>The part of a numeric section that a digit placeholder belongs to.</summary>
internal enum NumberFormatDigitPart : byte
{
    /// <summary>Not a digit placeholder, or not assigned.</summary>
    None,

    /// <summary>Before the decimal point (the whole part of a fraction code).</summary>
    Integer,

    /// <summary>After the decimal point.</summary>
    Fraction,

    /// <summary>The numerator of a fraction code.</summary>
    Numerator,

    /// <summary>The denominator of a fraction code with a variable denominator.</summary>
    Denominator,

    /// <summary>The exponent of scientific notation.</summary>
    Exponent,
}

/// <summary>One token of a parsed section. Which members carry data depends on <see cref="Kind"/>.</summary>
/// <param name="Kind">The kind of token.</param>
/// <param name="Count">A repeat count, denominator, sign or LCID, by kind.</param>
/// <param name="Text">The literal text or the currency symbol.</param>
/// <param name="Char">A placeholder, letter or unit character, by kind.</param>
/// <param name="Part">The part of the number a digit placeholder belongs to.</param>
internal readonly record struct NumberFormatToken(
    NumberFormatTokenKind Kind,
    int Count = 0,
    string? Text = null,
    char Char = '\0',
    NumberFormatDigitPart Part = NumberFormatDigitPart.None)
{
    /// <summary>The <see cref="Char"/> of a token that asks for something the engine does not have and shows in the closest way it can: a calendar, an era year or a numeral system.</summary>
    internal const char Approximated = '~';
}
