// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Primitives.Values;

namespace PowerSharp.Primitives;

/// <summary>Why a unit literal was rejected.</summary>
internal enum UnitParseFailure
{
    /// <summary>No failure.</summary>
    None = 0,

    /// <summary>The text is empty or only whitespace.</summary>
    Empty,

    /// <summary>The text is longer than 256 characters once trimmed (FR-CORE-239).</summary>
    TooLong,

    /// <summary>The text does not start with a number.</summary>
    InvalidNumber,

    /// <summary>A number without a unit starts with '+'.</summary>
    BarePlusSign,

    /// <summary>A length without a unit has a decimal point; a bare length is an integer EMU count.</summary>
    BareNotInteger,

    /// <summary>A number without a unit has no digit before or after its decimal point.</summary>
    BareDecimalForm,

    /// <summary>The text after the number is not a unit of the type.</summary>
    UnknownUnit,

    /// <summary>A percent length, which needs a reference dimension that a plain parser does not have.</summary>
    PercentLength,

    /// <summary>A space between a number and '%'.</summary>
    SpaceBeforePercent,

    /// <summary>The value does not fit in the range of the type.</summary>
    OutOfRange,
}

/// <summary>The failure of a unit literal and the index of the offending character in the original text.</summary>
/// <param name="Failure">The reason.</param>
/// <param name="Position">The zero-based index in the text that was given to the parser, before whitespace was trimmed.</param>
internal readonly record struct UnitParseError(UnitParseFailure Failure, int Position);

/// <summary>
/// A scanned literal: a number, optional spaces and a unit text (spec 04 section 6.13). The text is not copied.
/// </summary>
internal readonly ref struct UnitLiteral
{
    internal UnitLiteral(DecimalText number, ReadOnlySpan<char> numberText, ReadOnlySpan<char> unit, int numberPosition, int unitPosition, bool spaceBeforeUnit)
    {
        Number = number;
        NumberText = numberText;
        Unit = unit;
        NumberPosition = numberPosition;
        UnitPosition = unitPosition;
        SpaceBeforeUnit = spaceBeforeUnit;
    }

    /// <summary>Gets the scanned number.</summary>
    internal DecimalText Number { get; }

    /// <summary>Gets the characters of the number, sign included.</summary>
    internal ReadOnlySpan<char> NumberText { get; }

    /// <summary>Gets the unit text, empty for a number without a unit.</summary>
    internal ReadOnlySpan<char> Unit { get; }

    /// <summary>Gets the index of the first character of the number (its sign when it has one) in the original text.</summary>
    internal int NumberPosition { get; }

    /// <summary>Gets the index of the first character of the unit in the original text; for an empty unit, the end of the trimmed text.</summary>
    internal int UnitPosition { get; }

    /// <summary>Gets a value that tells whether one or more spaces separate the number from the unit.</summary>
    internal bool SpaceBeforeUnit { get; }
}

/// <summary>
/// Parsers of the absolute literal forms of Length, Angle and Ratio (spec 04 section 6.13, FR-CORE-010, FR-CORE-045,
/// FR-CORE-063): a number, optional spaces and a unit, or a number alone. Decimal text is converted exactly with
/// <see cref="DecimalText"/> (spec 04 section 6.2), ties away from zero; only "rad" goes through a double.
/// </summary>
/// <remarks>
/// <para>
/// Leading and trailing XML whitespace is ignored. Unit names are matched case-insensitively and only for ASCII
/// letters, whatever the current culture is. The number is a sign ('-' or, with a unit, '+'), digits and an optional
/// decimal point; exponents, group separators, Unicode digits and any other character are rejected. A number without
/// a unit must be written as a JSON number would be (no '+', digits on both sides of the point) and is an integer EMU
/// count for a length, degrees for an angle and a fraction of a whole for a ratio.
/// </para>
/// <para>
/// The parsers never throw: a failure is an <see cref="UnitParseError"/> that <see cref="CreateException"/> turns
/// into the <see cref="FormatException"/> of the public <c>Parse</c> methods. Nothing allocates.
/// </para>
/// </remarks>
internal static class UnitParsing
{
    private const int HalfTurnUnits = 10_800_000;
    private const double TwoPow31 = 2_147_483_648.0;

    /// <summary>Parses a length literal.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">The length in EMU, or <c>default</c> on failure.</param>
    /// <param name="error">The failure, or <c>default</c> on success.</param>
    /// <returns><see langword="true"/> when the text is an absolute length literal that fits in 64 bits of EMU.</returns>
    internal static bool TryParseLength(ReadOnlySpan<char> text, out Length result, out UnitParseError error)
    {
        result = default;
        if (!TryScan(text, out UnitLiteral literal, out error))
        {
            return false;
        }

        long numerator;
        if (literal.Unit.IsEmpty)
        {
            if (!CheckBare(literal, integerOnly: true, out error))
            {
                return false;
            }

            numerator = 1;
        }
        else if (IsUnit(literal.Unit, "%"))
        {
            error = new UnitParseError(UnitParseFailure.PercentLength, literal.UnitPosition);
            return false;
        }
        else if (!TryGetLengthFactor(literal.Unit, out numerator))
        {
            error = new UnitParseError(UnitParseFailure.UnknownUnit, literal.UnitPosition);
            return false;
        }

        if (!TryScale(literal, numerator, long.MinValue, long.MaxValue, out long emu, out error))
        {
            return false;
        }

        result = new Length(emu);
        return true;
    }

    /// <summary>Parses an angle literal.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">The angle, or <c>default</c> on failure.</param>
    /// <param name="error">The failure, or <c>default</c> on success.</param>
    /// <returns><see langword="true"/> when the text is an angle literal that fits in 32 bits of 1/60,000 degree.</returns>
    internal static bool TryParseAngle(ReadOnlySpan<char> text, out Angle result, out UnitParseError error)
    {
        result = default;
        if (!TryScan(text, out UnitLiteral literal, out error))
        {
            return false;
        }

        long numerator;
        if (literal.Unit.IsEmpty)
        {
            if (!CheckBare(literal, integerOnly: false, out error))
            {
                return false;
            }

            numerator = Angle.UnitsPerDegree;
        }
        else if (IsUnit(literal.Unit, "deg"))
        {
            numerator = Angle.UnitsPerDegree;
        }
        else if (IsUnit(literal.Unit, "turn"))
        {
            numerator = Angle.FullCircleUnits;
        }
        else if (IsUnit(literal.Unit, "rad"))
        {
            return TryParseRadians(literal, out result, out error);
        }
        else
        {
            error = new UnitParseError(UnitParseFailure.UnknownUnit, literal.UnitPosition);
            return false;
        }

        if (!TryScale(literal, numerator, int.MinValue, int.MaxValue, out long units, out error))
        {
            return false;
        }

        result = new Angle((int)units);
        return true;
    }

    /// <summary>Parses a ratio literal.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">The ratio, or <c>default</c> on failure.</param>
    /// <param name="error">The failure, or <c>default</c> on success.</param>
    /// <returns><see langword="true"/> when the text is a ratio literal that fits in 32 bits of 1/100,000.</returns>
    internal static bool TryParseRatio(ReadOnlySpan<char> text, out Ratio result, out UnitParseError error)
    {
        result = default;
        if (!TryScan(text, out UnitLiteral literal, out error))
        {
            return false;
        }

        long numerator;
        if (literal.Unit.IsEmpty)
        {
            if (!CheckBare(literal, integerOnly: false, out error))
            {
                return false;
            }

            numerator = Ratio.UnitsPerWhole;
        }
        else if (IsUnit(literal.Unit, "%"))
        {
            if (literal.SpaceBeforeUnit)
            {
                error = new UnitParseError(UnitParseFailure.SpaceBeforePercent, literal.NumberPosition + literal.NumberText.Length);
                return false;
            }

            numerator = Ratio.UnitsPerWhole / 100;
        }
        else
        {
            error = new UnitParseError(UnitParseFailure.UnknownUnit, literal.UnitPosition);
            return false;
        }

        if (!TryScale(literal, numerator, int.MinValue, int.MaxValue, out long units, out error))
        {
            return false;
        }

        result = new Ratio((int)units);
        return true;
    }

    /// <summary>Creates the exception of a public <c>Parse</c> method.</summary>
    /// <param name="text">The text that was given to the parser.</param>
    /// <param name="typeName">The name of the parsed type: "Length", "Angle" or "Ratio".</param>
    /// <param name="error">The failure.</param>
    /// <returns>A <see cref="FormatException"/> whose message names the type, the reason and the position.</returns>
    internal static FormatException CreateException(ReadOnlySpan<char> text, string typeName, UnitParseError error)
    {
        const int MaxShownLength = 48;
        string shown = text.Length <= MaxShownLength
            ? text.ToString()
            : string.Concat(text.Slice(0, MaxShownLength), "...");

        string reason = error.Failure switch
        {
            UnitParseFailure.Empty => "the text is empty",
            UnitParseFailure.TooLong => "the text is longer than 256 characters",
            UnitParseFailure.InvalidNumber => "a number was expected",
            UnitParseFailure.BarePlusSign => "a number without a unit cannot start with '+'",
            UnitParseFailure.BareNotInteger => "a number without a unit must be a whole number of EMU",
            UnitParseFailure.BareDecimalForm => "a number without a unit needs digits before and after the decimal point",
            UnitParseFailure.UnknownUnit => typeName switch
            {
                nameof(Length) => "the unit must be emu, pt, in, cm, mm, pc or px",
                nameof(Angle) => "the unit must be deg, rad or turn",
                _ => "the unit must be %",
            },
            UnitParseFailure.PercentLength => "a percent length needs a reference dimension, which Parse does not have",
            UnitParseFailure.SpaceBeforePercent => "no space is allowed before '%'",
            UnitParseFailure.OutOfRange => "the value is out of range",
            _ => "the text is not valid",
        };

        return new FormatException(
            string.Create(
                CultureInfo.InvariantCulture,
                $"'{shown}' is not a valid {typeName} literal: {reason} (at position {error.Position})."));
    }

    private static bool TryScan(ReadOnlySpan<char> text, out UnitLiteral literal, out UnitParseError error)
    {
        literal = default;
        ReadOnlySpan<char> body = XmlWhitespace.Trim(text);
        if (body.IsEmpty)
        {
            error = new UnitParseError(UnitParseFailure.Empty, 0);
            return false;
        }

        // The body is a slice of the text: it starts after the leading whitespace.
        int offset = 0;
        while (XmlWhitespace.IsWhitespace(text[offset]))
        {
            offset++;
        }

        if (body.Length > DecimalText.MaxTextLength)
        {
            error = new UnitParseError(UnitParseFailure.TooLong, offset + DecimalText.MaxTextLength);
            return false;
        }

        if (!DecimalText.TryScan(body, out DecimalText number))
        {
            error = new UnitParseError(UnitParseFailure.InvalidNumber, offset + FindNumberError(body));
            return false;
        }

        int unitStart = number.SuffixStart;
        while (unitStart < body.Length && body[unitStart] == ' ')
        {
            unitStart++;
        }

        literal = new UnitLiteral(number, body.Slice(0, number.SuffixStart), body.Slice(unitStart), offset, offset + unitStart, unitStart > number.SuffixStart);
        error = default;
        return true;
    }

    // The index of the first character that cannot belong to a number: after an optional sign, a point that no digit follows, or the first character.
    private static int FindNumberError(ReadOnlySpan<char> body)
    {
        int index = body[0] == '-' || body[0] == '+' ? 1 : 0;
        if (index < body.Length && body[index] == '.')
        {
            return index + 1;
        }

        return index;
    }

    private static bool CheckBare(UnitLiteral literal, bool integerOnly, out UnitParseError error)
    {
        DecimalText number = literal.Number;
        int sign = number.HasPlusSign || number.IsNegative ? 1 : 0;
        int pointPosition = literal.NumberPosition + sign + number.IntegerDigitCount;
        if (number.HasPlusSign)
        {
            error = new UnitParseError(UnitParseFailure.BarePlusSign, literal.NumberPosition);
            return false;
        }

        if (integerOnly)
        {
            if (number.HasPoint)
            {
                error = new UnitParseError(UnitParseFailure.BareNotInteger, pointPosition);
                return false;
            }
        }
        else if (number.IntegerDigitCount == 0 || (number.HasPoint && number.FractionDigitCount == 0))
        {
            error = new UnitParseError(UnitParseFailure.BareDecimalForm, pointPosition);
            return false;
        }

        error = default;
        return true;
    }

    private static bool TryScale(UnitLiteral literal, long numerator, long min, long max, out long value, out UnitParseError error)
    {
        ScaledDecimal scaled = literal.Number.Scale(numerator, 1);
        if (scaled.IsOverflow || scaled.Value < min || scaled.Value > max)
        {
            value = 0;
            error = new UnitParseError(UnitParseFailure.OutOfRange, literal.NumberPosition);
            return false;
        }

        value = scaled.Value;
        error = default;
        return true;
    }

    // Radians are the one irrational unit: the exact decimal is read as the nearest double (correctly rounded by the
    // runtime) and converted with the expression of Angle.FromRadians, so Parse("x rad") equals Angle.FromRadians(x).
    private static bool TryParseRadians(UnitLiteral literal, out Angle result, out UnitParseError error)
    {
        result = default;
        double radians = double.Parse(literal.NumberText, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
        double rounded = Math.Round(radians * HalfTurnUnits / Math.PI, MidpointRounding.AwayFromZero);
        if (!(rounded >= -TwoPow31 && rounded < TwoPow31))
        {
            error = new UnitParseError(UnitParseFailure.OutOfRange, literal.NumberPosition);
            return false;
        }

        result = new Angle((int)rounded);
        error = default;
        return true;
    }

    private static bool TryGetLengthFactor(ReadOnlySpan<char> unit, out long emuPerUnit)
    {
        if (IsUnit(unit, "emu"))
        {
            emuPerUnit = 1;
        }
        else if (IsUnit(unit, "pt"))
        {
            emuPerUnit = Length.EmuPerPoint;
        }
        else if (IsUnit(unit, "in"))
        {
            emuPerUnit = Length.EmuPerInch;
        }
        else if (IsUnit(unit, "cm"))
        {
            emuPerUnit = Length.EmuPerCentimeter;
        }
        else if (IsUnit(unit, "mm"))
        {
            emuPerUnit = Length.EmuPerMillimeter;
        }
        else if (IsUnit(unit, "pc"))
        {
            emuPerUnit = Length.EmuPerPica;
        }
        else if (IsUnit(unit, "px"))
        {
            emuPerUnit = Length.EmuPerPixelAt96Dpi;
        }
        else
        {
            emuPerUnit = 0;
            return false;
        }

        return true;
    }

    // Compares with a lowercase ASCII token, folding only A-Z, so no culture (Turkish dotless i, Kelvin sign) can match.
    private static bool IsUnit(ReadOnlySpan<char> unit, ReadOnlySpan<char> lowercaseToken)
    {
        if (unit.Length != lowercaseToken.Length)
        {
            return false;
        }

        for (int i = 0; i < unit.Length; i++)
        {
            char c = unit[i];
            if (c >= 'A' && c <= 'Z')
            {
                c = (char)(c + ('a' - 'A'));
            }

            if (c != lowercaseToken[i])
            {
                return false;
            }
        }

        return true;
    }
}
