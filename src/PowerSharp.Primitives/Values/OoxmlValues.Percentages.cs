// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

public static partial class OoxmlValues
{
    private const long UnitsPerPercentSign = 1_000;

    private const long PercentageWholeUnits = Ratio.UnitsPerWhole;

    /// <summary>
    /// Parses a percentage (<c>ST_Percentage</c>, <c>ST_PositivePercentage</c>, <c>ST_FixedPercentage</c>,
    /// <c>ST_PositiveFixedPercentage</c>) into a <see cref="Ratio"/> of 1/100,000 units (FR-CORE-270 to FR-CORE-273).
    /// </summary>
    /// <param name="s">The text. Leading and trailing XML whitespace is ignored.</param>
    /// <param name="type">The simple type whose range is enforced.</param>
    /// <param name="syntax">
    /// <see cref="OoxmlValueSyntax.Transitional"/> accepts the integer form ("75000") and the percent form ("75%", "-12.5%");
    /// <see cref="OoxmlValueSyntax.Strict"/> accepts the percent form and reports the integer form as non-canonical.
    /// </param>
    /// <returns>
    /// <list type="bullet">
    /// <item><description><see cref="ValueParseStatus.Ok"/>: the canonical form of the syntax, inside the range of the type.</description></item>
    /// <item><description><see cref="ValueParseStatus.NonCanonical"/> (PS0412): the integer form with Strict syntax, or a percent form with a leading '+', ".5%" or "5.%".</description></item>
    /// <item><description><see cref="ValueParseStatus.Rounded"/>: a percent form that is not a whole number of units (1% = 1,000 units, so more than three decimals) and changed by rounding to nearest, ties away from zero (PS0413); or an integer form with a decimal point (PS0412).</description></item>
    /// <item><description><see cref="ValueParseStatus.Clamped"/> (PS0411): a value outside the range of the type; the value is the nearest bound.</description></item>
    /// <item><description><see cref="ValueParseStatus.Invalid"/> (PS0410): anything else, and texts longer than 256 characters.</description></item>
    /// <item><description><see cref="ValueParseStatus.Empty"/>: the text is empty or only whitespace.</description></item>
    /// </list>
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="type"/> or <paramref name="syntax"/> is not a defined member.</exception>
    public static ValueParseResult<Ratio> ParsePercentage(ReadOnlySpan<char> s, PercentageType type, OoxmlValueSyntax syntax)
    {
        long min;
        long max;
        switch (type)
        {
            case PercentageType.Percentage:
                min = int.MinValue;
                max = int.MaxValue;
                break;
            case PercentageType.PositivePercentage:
                min = 0;
                max = int.MaxValue;
                break;
            case PercentageType.FixedPercentage:
                min = -PercentageWholeUnits;
                max = PercentageWholeUnits;
                break;
            case PercentageType.PositiveFixedPercentage:
                min = 0;
                max = PercentageWholeUnits;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(type), type, "The value is not a PercentageType member.");
        }

        if (syntax != OoxmlValueSyntax.Transitional && syntax != OoxmlValueSyntax.Strict)
        {
            throw new ArgumentOutOfRangeException(nameof(syntax), syntax, "The value is not an OoxmlValueSyntax member.");
        }

        if (TryReadPlainInteger(s, out long plain))
        {
            if (plain >= min && plain <= max)
            {
                return syntax == OoxmlValueSyntax.Strict
                    ? new ValueParseResult<Ratio>(new Ratio((int)plain), ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue)
                    : ValueParseResult<Ratio>.Ok(new Ratio((int)plain));
            }
        }
        else if (TryReadPlainDecimal(s, out ulong digits, out int scale, out int suffixStart) && suffixStart == s.Length - 1 && s[suffixStart] == '%')
        {
            long magnitude = (long)ScalePlainDecimal(digits, scale, UnitsPerPercentSign, out bool isExact);
            plain = s[0] == '-' ? -magnitude : magnitude;
            if (isExact && plain >= min && plain <= max)
            {
                return ValueParseResult<Ratio>.Ok(new Ratio((int)plain));
            }
        }

        return ParsePercentageInAnyForm(s, min, max, syntax);
    }

    /// <summary>The general parser behind <see cref="ParsePercentage"/>, for the range of a type.</summary>
    internal static ValueParseResult<Ratio> ParsePercentageInAnyForm(ReadOnlySpan<char> s, long min, long max, OoxmlValueSyntax syntax)
    {
        if (s.Length > MaxNumericTextLength)
        {
            return ValueParseResult<Ratio>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        ReadOnlySpan<char> text = XmlWhitespace.Trim(s);
        if (text.Length == 0)
        {
            return ValueParseResult<Ratio>.Empty();
        }

        if (!DecimalText.TryScan(text, out DecimalText number))
        {
            return ValueParseResult<Ratio>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        if (number.SuffixStart == text.Length)
        {
            ValueParseResult<long> integer = ParseIntegerInAnyForm(text, min, max, ParseStrictness.Lenient);
            if (!integer.HasValue)
            {
                return new ValueParseResult<Ratio>(default, integer.Status, integer.DiagnosticCode);
            }

            if (syntax == OoxmlValueSyntax.Strict && integer.Status == ValueParseStatus.Ok)
            {
                return new ValueParseResult<Ratio>(new Ratio((int)integer.Value), ValueParseStatus.NonCanonical, ValueDiagnosticCodes.NonCanonicalValue);
            }

            return new ValueParseResult<Ratio>(new Ratio((int)integer.Value), integer.Status, integer.DiagnosticCode);
        }

        if (text.Length - number.SuffixStart != 1 || text[number.SuffixStart] != '%')
        {
            return ValueParseResult<Ratio>.Invalid(ValueDiagnosticCodes.InvalidValue);
        }

        // The ECMA-376 Strict pattern is -?[0-9]+(\.[0-9]+)?%: no plus sign, and a digit on both sides of the point.
        bool nonCanonical = number.HasPlusSign || number.IntegerDigitCount == 0 || (number.HasPoint && number.FractionDigitCount == 0);
        ScaledDecimal scaled = number.Scale(UnitsPerPercentSign, 1);
        ValueParseStatus status = nonCanonical ? ValueParseStatus.NonCanonical : ValueParseStatus.Ok;
        string? code = nonCanonical ? ValueDiagnosticCodes.NonCanonicalValue : null;
        long units = scaled.Value;
        if (!scaled.IsOverflow && !scaled.IsExact)
        {
            status = ValueParseStatus.Rounded;
            code = ValueDiagnosticCodes.PrecisionReduced;
        }

        if (units < min)
        {
            units = min;
            status = ValueParseStatus.Clamped;
            code = ValueDiagnosticCodes.ValueClamped;
        }
        else if (units > max)
        {
            units = max;
            status = ValueParseStatus.Clamped;
            code = ValueDiagnosticCodes.ValueClamped;
        }

        return new ValueParseResult<Ratio>(new Ratio((int)units), status, code);
    }
}
