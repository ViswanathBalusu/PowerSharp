// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const long LineWidthMaxEmu = 20_116_800;

    /// <summary>
    /// Parses a coordinate (<c>ST_Coordinate</c> and its relatives, spec 04 section 5.3) into a <see cref="Length"/>
    /// in EMU (FR-CORE-250, FR-CORE-252, FR-CORE-253).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored.</param>
    /// <param name="type">The simple type whose range and lexical forms are enforced.</param>
    /// <param name="strictness">
    /// <see cref="ParseStrictness.Lenient"/> accepts a universal measure in a type that allows only integers, a fractional
    /// integer form ("12.5") and the non-canonical number forms of a universal measure ("+1in", ".5in"); <see cref="ParseStrictness.Strict"/> reports them as invalid.
    /// </param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: an integer EMU value inside the range, or, for <see cref="CoordinateType.Coordinate"/> and <see cref="CoordinateType.Coordinate32"/>, a universal measure inside the range.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412, lenient only): a universal measure in a type that allows only integers, or a universal measure with a non-canonical number form.</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/> (PS0412, lenient only): an integer form with a decimal point.</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): a value outside the range of the type; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace.</description></item>
    /// </list>
    /// A universal measure is rounded to the nearest EMU with ties away from zero; that rounding is not reported.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> or <paramref name="strictness"/> is not a defined member.</exception>
    public static ValueParseResult<Length> ParseCoordinate(ReadOnlySpan<char> s, CoordinateType type, ParseStrictness strictness)
    {
        GetCoordinateRange(type, out long min, out long max, out bool allowsMeasure);
        if (strictness != ParseStrictness.Lenient && strictness != ParseStrictness.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(strictness), strictness, "The value is not a ParseStrictness member.");
        }

        if (TryReadPlainInteger(s, out long plain))
        {
            if (plain >= min && plain <= max)
            {
                return ValueParseResult<Length>.Ok(new Length(plain));
            }
        }
        else if (allowsMeasure && TryReadPlainMeasure(s, out long measure) && measure >= min && measure <= max)
        {
            return ValueParseResult<Length>.Ok(new Length(measure));
        }

        return ParseCoordinateInAnyForm(s, min, max, allowsMeasure, strictness);
    }

    /// <summary>The general parser behind <see cref="ParseCoordinate"/>, for the range of a type.</summary>
    internal static ValueParseResult<Length> ParseCoordinateInAnyForm(ReadOnlySpan<char> s, long min, long max, bool allowsMeasure, ParseStrictness strictness)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Length>.Empty();
        }

        if (!DecimalText.TryScan(text, out DecimalText number))
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        if (number.SuffixStart == text.Length)
        {
            ValueParseResult<long> integer = ParseIntegerInAnyForm(text, min, max, strictness);
            return new ValueParseResult<Length>(new Length(integer.Value), integer.Status, integer.DiagnosticCode);
        }

        ValueParseResult<long> measure = ScaleUniversalMeasure(text, in number, false, strictness);
        if (measure.Status == ValueParseStatus.Invalid || (!allowsMeasure && strictness == ParseStrictness.Strict))
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        long emu = measure.Value;
        ValueParseStatus status = measure.Status;
        if (!allowsMeasure)
        {
            status = status.MostSevere(ValueParseStatus.NonCanonical);
        }

        if (emu < min)
        {
            emu = min;
            status = ValueParseStatus.Clamped;
        }
        else if (emu > max)
        {
            emu = max;
            status = ValueParseStatus.Clamped;
        }

        return new ValueParseResult<Length>(new Length(emu), status, CoordinateCode(status));
    }

    /// <summary>
    /// Parses a universal measure (<c>ST_UniversalMeasure</c>, <c>ST_PositiveUniversalMeasure</c>): a decimal number
    /// followed by mm, cm, in, pt, pc or pi, converted with exact decimal arithmetic (FR-CORE-251).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored.</param>
    /// <param name="positiveOnly"><see langword="true"/> for the positive variant, which rejects a minus sign.</param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: the pattern <c>-?[0-9]+(\.[0-9]+)?</c> followed by a lowercase suffix; the value is rounded to the nearest EMU, ties away from zero (pc and pi are both 152,400 EMU).</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): a number form the schema pattern does not allow but readers tolerate: a leading '+', ".5" or "5.".</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): the value is outside the range of <see cref="long"/> EMU; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0418): a missing, unknown or upper-case suffix, a space before the suffix, an exponent, a minus sign with <paramref name="positiveOnly"/>, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace.</description></item>
    /// </list>
    /// </returns>
    public static ValueParseResult<Length> ParseUniversalMeasure(ReadOnlySpan<char> s, bool positiveOnly)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidUniversalMeasure);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Length>.Empty();
        }

        if (!DecimalText.TryScan(text, out DecimalText number))
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidUniversalMeasure);
        }

        ValueParseResult<long> measure = ScaleUniversalMeasure(text, in number, positiveOnly, ParseStrictness.Lenient);
        if (measure.Status == ValueParseStatus.Invalid)
        {
            return ValueParseResult<Length>.Invalid(ValueDiagnosticCodes.InvalidUniversalMeasure);
        }

        return new ValueParseResult<Length>(new Length(measure.Value), measure.Status, CoordinateCode(measure.Status));
    }

    private static ValueParseResult<long> ScaleUniversalMeasure(ReadOnlySpan<char> text, in DecimalText number, bool positiveOnly, ParseStrictness strictness)
    {
        if (!TryGetMeasureFactor(text.Slice(number.SuffixStart), out long factor) || (positiveOnly && number.IsNegative))
        {
            return ValueParseResult<long>.Invalid(ValueDiagnosticCodes.InvalidUniversalMeasure);
        }

        // The ECMA-376 pattern is -?[0-9]+(\.[0-9]+)?: no plus sign, and a digit on both sides of the point.
        bool nonCanonical = number.HasPlusSign || number.IntegerDigitCount == 0 || (number.HasPoint && number.FractionDigitCount == 0);
        if (nonCanonical && strictness == ParseStrictness.Strict)
        {
            return ValueParseResult<long>.Invalid(ValueDiagnosticCodes.InvalidUniversalMeasure);
        }

        ScaledDecimal scaled = number.Scale(factor, 1);
        ValueParseStatus status = scaled.IsOverflow ? ValueParseStatus.Clamped : nonCanonical ? ValueParseStatus.NonCanonical : ValueParseStatus.Ok;
        return new ValueParseResult<long>(scaled.Value, status, CoordinateCode(status));
    }

    private static bool TryReadPlainMeasure(ReadOnlySpan<char> text, out long emu)
    {
        emu = 0;
        if (!TryReadPlainDecimal(text, out ulong digits, out int scale, out int suffixStart) || !TryGetMeasureFactor(text.Slice(suffixStart), out long factor))
        {
            return false;
        }

        long magnitude = (long)ScalePlainDecimal(digits, scale, (ulong)factor, out _);
        emu = text[0] == '-' ? -magnitude : magnitude;
        return true;
    }

    private static bool TryGetMeasureFactor(ReadOnlySpan<char> suffix, out long factor)
    {
        factor = 0;
        if (suffix.Length != 2)
        {
            return false;
        }

        char first = suffix[0];
        char second = suffix[1];
        if (first == 'm' && second == 'm')
        {
            factor = Length.EmuPerMillimeter;
        }
        else if (first == 'c' && second == 'm')
        {
            factor = Length.EmuPerCentimeter;
        }
        else if (first == 'i' && second == 'n')
        {
            factor = Length.EmuPerInch;
        }
        else if (first == 'p' && second == 't')
        {
            factor = Length.EmuPerPoint;
        }
        else if (first == 'p' && (second == 'c' || second == 'i'))
        {
            factor = Length.EmuPerPica;
        }
        else
        {
            return false;
        }

        return true;
    }

    internal static void GetCoordinateRange(CoordinateType type, out long min, out long max, out bool allowsMeasure)
    {
        switch (type)
        {
            case CoordinateType.Coordinate:
                min = Length.MinCoordinate.Emu;
                max = Length.MaxCoordinate.Emu;
                allowsMeasure = true;
                break;
            case CoordinateType.CoordinateUnqualified:
                min = Length.MinCoordinate.Emu;
                max = Length.MaxCoordinate.Emu;
                allowsMeasure = false;
                break;
            case CoordinateType.Coordinate32:
                min = int.MinValue;
                max = int.MaxValue;
                allowsMeasure = true;
                break;
            case CoordinateType.Coordinate32Unqualified:
                min = int.MinValue;
                max = int.MaxValue;
                allowsMeasure = false;
                break;
            case CoordinateType.PositiveCoordinate:
                min = 0;
                max = Length.MaxCoordinate.Emu;
                allowsMeasure = false;
                break;
            case CoordinateType.PositiveCoordinate32:
                min = 0;
                max = int.MaxValue;
                allowsMeasure = false;
                break;
            case CoordinateType.LineWidth:
                min = 0;
                max = LineWidthMaxEmu;
                allowsMeasure = false;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not a CoordinateType member.");
        }
    }

    private static string? CoordinateCode(ValueParseStatus status)
    {
        switch (status)
        {
            case ValueParseStatus.NonCanonical:
            case ValueParseStatus.Rounded:
                return ValueDiagnosticCodes.NonCanonicalValue;
            case ValueParseStatus.Clamped:
                return ValueDiagnosticCodes.ValueClamped;
            default:
                return null;
        }
    }
}
