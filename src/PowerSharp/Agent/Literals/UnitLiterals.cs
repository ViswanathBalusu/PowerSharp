// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text.Json;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.AgentInterface.Operations;

/// <summary>
/// The length, angle and ratio literals of the agent interface (spec 04 section 6.13, FR-CORE-322 to FR-CORE-324): JSON numbers and
/// strings, read with the unit parsers of <c>PowerSharp.Primitives</c> and reported with the literal codes. Parsing a literal that is
/// right allocates nothing.
/// </summary>
internal static class UnitLiterals
{
    /// <summary>The most characters of a literal (FR-CORE-341).</summary>
    internal const int MaxTextLength = 1024;

    private const string ExpectedEmu = "an integer number of EMU, such as 914400";
    private const string ExpectedUnit = "a number and a unit (emu, pt, in, cm, mm, pc, px), such as 72pt or 2.54cm";
    private const string ExpectedPercent = "a number and %, a percent of the slide, such as 50%";
    private const string ExpectedAngle = "a number of degrees, or a number and a unit (deg, rad, turn), such as 45deg";
    private const string LengthHint = "Write a whole number of EMU (914400 is one inch), or a number with a unit: 72pt, 1in, 2.54cm, 10mm, 6pc or 96px. Use % only where the member says it is a percent of the slide.";
    private const string AngleHint = "Write degrees as a number, or '45deg'.";
    private const string RatioHint = "Write '75%' for seventy-five percent, or the fraction 0.75 as a number.";

    private static readonly string[] s_expectedLength = [ExpectedEmu, ExpectedUnit, ExpectedPercent];
    private static readonly string[] s_expectedAbsolute = [ExpectedEmu, ExpectedUnit];
    private static readonly string[] s_expectedAngle = [ExpectedAngle];

    /// <summary>Parses the string form of a length: a number with a unit, a percent or a whole number of EMU.</summary>
    /// <param name="text">The text.</param>
    /// <param name="length">The absolute length, or zero for a percent.</param>
    /// <param name="percent">The percent as a ratio, or <see langword="null"/> for an absolute length.</param>
    /// <param name="failure">The failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryParseLength(ReadOnlySpan<char> text, out Length length, out Ratio? percent, [NotNullWhen(false)] out ValueFailure? failure)
    {
        length = default;
        percent = null;
        if (text.Length > MaxTextLength)
        {
            failure = LiteralErrors.LongerThanAllowed("length", text.Length);
            return false;
        }

        UnitParseError error;
        ReadOnlySpan<char> body = text.Trim(" \t\r\n");
        if (!body.IsEmpty && body[^1] == '%')
        {
            if (UnitParsing.TryParseRatio(text, out Ratio ratio, out error))
            {
                percent = ratio;
                failure = null;
                return true;
            }

            failure = error.Failure == UnitParseFailure.OutOfRange
                ? Range("the percent '" + MessageText.Sanitize(body) + "' is too large; a percent is at most 2,147,483%", MessageText.Sanitize(body), "a percent between -2147483% and 2147483%", "Use a smaller value.")
                : Failure(
                    LiteralErrors.InvalidLength,
                    "'" + MessageText.Sanitize(body) + "' is not a percent: write the number directly before % without a space, as in 50% or 12.5%" + At(error),
                    s_expectedLength,
                    MessageText.Sanitize(body),
                    LengthHint);
            return false;
        }

        if (UnitParsing.TryParseLength(text, out length, out error))
        {
            failure = null;
            return true;
        }

        failure = Describe(body, error);
        return false;
    }

    /// <summary>Reads a length from a JSON integer (EMU) or a string, resolving a percent against the declared dimension.</summary>
    /// <param name="value">The JSON value.</param>
    /// <param name="reference">The dimension that the operation declares for a percent.</param>
    /// <param name="length">The length.</param>
    /// <param name="failure">The failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryReadLength(JsonElement value, ReferenceDimension reference, out Length length, [NotNullWhen(false)] out ValueFailure? failure)
    {
        length = default;
        if (value.ValueKind == JsonValueKind.Number)
        {
            if (value.TryGetInt64(out long emu))
            {
                length = new Length(emu);
                failure = null;
                return true;
            }

            failure = LengthNumber(value.GetRawText());
            return false;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            failure = LengthType(LiteralErrors.KindName(value.ValueKind));
            return false;
        }

        if (!TryParseLength(LiteralErrors.TextOf(value), out length, out Ratio? percent, out failure))
        {
            return false;
        }

        return percent is not { } ratio || TryResolvePercent(ratio, reference, out length, out failure);
    }

    /// <summary>Applies a percent to the declared dimension.</summary>
    /// <param name="percent">The percent.</param>
    /// <param name="reference">The declaration.</param>
    /// <param name="length">The length in EMU, a percent rounded to the nearest EMU.</param>
    /// <param name="failure"><c>PSA0408</c> without a dimension, <c>PSA0407</c> for a result that does not fit.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryResolvePercent(Ratio percent, ReferenceDimension reference, out Length length, [NotNullWhen(false)] out ValueFailure? failure)
    {
        length = default;
        string text = percent.ToString();
        if (reference.Value is not { } dimension)
        {
            failure = Failure(
                LiteralErrors.UnitNotAllowed,
                "'" + text + "' is a percent, and this member has no reference dimension to take a percent of",
                s_expectedAbsolute,
                text,
                "Write the length with an absolute unit instead: a whole number of EMU, or a number with emu, pt, in, cm, mm, pc or px, such as 72pt or 1in.");
            return false;
        }

        try
        {
            length = percent.Of(dimension);
            failure = null;
            return true;
        }
        catch (OverflowException)
        {
            failure = Range(
                "'" + text + "' is a percent of " + dimension.Emu.ToString(CultureInfo.InvariantCulture) + " EMU that does not fit in 64 bits",
                text,
                "a percent whose result fits in 64 bits of EMU",
                "Use a smaller percent.");
            return false;
        }
    }

    /// <summary>Describes a JSON number that is not an integer number of EMU.</summary>
    /// <param name="raw">The number as written.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure LengthNumber(string raw)
    {
        string found = MessageText.Sanitize(raw);
        return raw.AsSpan().IndexOfAny('.', 'e', 'E') < 0
            ? Range("the number " + found + " does not fit in 64 bits of EMU", found, "an integer between -9223372036854775808 and 9223372036854775807 EMU", "Use a smaller value.")
            : Failure(
                LiteralErrors.InvalidLength,
                "the number " + found + " is not an integer: a number is a whole count of EMU, and a fraction or an exponent is not accepted. Write the unit instead, as in 12.5pt",
                s_expectedAbsolute,
                found,
                LengthHint);
    }

    /// <summary>Describes a JSON value of a type that a length does not have.</summary>
    /// <param name="kind">The JSON type.</param>
    /// <returns>The failure.</returns>
    internal static ValueFailure LengthType(string kind)
    {
        return Failure(
            LiteralErrors.InvalidLength,
            "a length is a JSON integer or a string, not " + (kind is "array" or "object" ? "an " : "a ") + kind,
            s_expectedLength,
            kind,
            LengthHint);
    }

    /// <summary>Reads an angle from a JSON number (degrees) or a string with a unit.</summary>
    /// <param name="value">The JSON value.</param>
    /// <param name="angle">The angle, not normalized.</param>
    /// <param name="failure">The failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryReadAngle(JsonElement value, out Angle angle, [NotNullWhen(false)] out ValueFailure? failure)
    {
        angle = default;
        const string AngleRange = "-35791 to 35791 degrees";
        if (value.ValueKind == JsonValueKind.Number)
        {
            double units = value.TryGetDouble(out double degrees) ? Math.Round(degrees * Angle.UnitsPerDegree, MidpointRounding.AwayFromZero) : double.NaN;
            if (units >= int.MinValue && units <= int.MaxValue)
            {
                angle = new Angle((int)units);
                failure = null;
                return true;
            }

            string raw = LiteralErrors.RawOf(value);
            failure = Range("the angle " + raw + " is too large", raw, AngleRange, "Use a smaller value.");
            return false;
        }

        if (value.ValueKind != JsonValueKind.String)
        {
            string kind = LiteralErrors.KindName(value.ValueKind);
            failure = Failure(LiteralErrors.InvalidAngle, "an angle is a JSON number or a string, not " + (kind is "array" or "object" ? "an " : "a ") + kind, s_expectedAngle, kind, AngleHint);
            return false;
        }

        string text = LiteralErrors.TextOf(value);
        if (text.Length > MaxTextLength)
        {
            failure = LiteralErrors.LongerThanAllowed("angle", text.Length);
            return false;
        }

        if (UnitParsing.TryParseAngle(text, out angle, out UnitParseError error))
        {
            failure = null;
            return true;
        }

        string found = MessageText.Sanitize(text);
        failure = error.Failure == UnitParseFailure.OutOfRange
            ? Range("'" + found + "' is too large for an angle", found, AngleRange, "Use a smaller value.")
            : Failure(LiteralErrors.InvalidAngle, "'" + found + "' is not an angle" + At(error), s_expectedAngle, found, AngleHint);
        return false;
    }

    /// <summary>
    /// Reads a ratio from a JSON number, a fraction of a whole (0.75), or a string ending in <c>%</c> (<c>"75%"</c>), and checks its
    /// range. A number above 1 for a parameter limited to 0 to 1 is <c>PSA0403</c> with the percent form in the hint (FR-CORE-324).
    /// </summary>
    /// <param name="value">The JSON value.</param>
    /// <param name="subject">The name of the value for the message, such as <c>the member 'alpha'</c>.</param>
    /// <param name="minimum">The smallest fraction.</param>
    /// <param name="maximum">The largest fraction.</param>
    /// <param name="ratio">The ratio.</param>
    /// <param name="failure">The failure, or <see langword="null"/> on success.</param>
    /// <returns><see langword="true"/> on success.</returns>
    internal static bool TryReadRatio(JsonElement value, string subject, double minimum, double maximum, out Ratio ratio, [NotNullWhen(false)] out ValueFailure? failure)
    {
        ratio = default;
        string range = minimum.ToString("0.###", CultureInfo.InvariantCulture) + " to " + maximum.ToString("0.###", CultureInfo.InvariantCulture);
        string[] Expected()
        {
            return ["a number from " + range + ", or a percent string such as \"75%\""];
        }

        double number = 0;
        bool fromPercent = false;
        if (value.ValueKind == JsonValueKind.String)
        {
            string text = LiteralErrors.TextOf(value);
            if (text.Length > MaxTextLength)
            {
                failure = LiteralErrors.LongerThanAllowed("ratio", text.Length);
                return false;
            }

            ReadOnlySpan<char> body = text.AsSpan().Trim(" \t\r\n");
            UnitParseError error = default;
            if (body.IsEmpty || body[^1] != '%' || !UnitParsing.TryParseRatio(body, out Ratio parsed, out error))
            {
                string found = MessageText.Sanitize(text);
                failure = Failure(
                    LiteralErrors.InvalidRatio,
                    "The value of " + subject + " is not a fraction: found the string '" + found + "'" + (error.Failure == UnitParseFailure.None ? "" : At(error)),
                    Expected(),
                    found,
                    RatioHint);
                return false;
            }

            number = parsed.Units / (double)Ratio.UnitsPerWhole;
            fromPercent = true;
        }
        else if (value.ValueKind != JsonValueKind.Number || !value.TryGetDouble(out number) || !double.IsFinite(number))
        {
            string kind = LiteralErrors.KindName(value.ValueKind);
            failure = Failure(LiteralErrors.InvalidRatio, "The value of " + subject + " is not a fraction: found " + kind, Expected(), kind, RatioHint);
            return false;
        }

        if (number < minimum || number > maximum || Math.Abs(number) > int.MaxValue / (double)Ratio.UnitsPerWhole)
        {
            string shown = value.ValueKind == JsonValueKind.String ? MessageText.Sanitize(LiteralErrors.TextOf(value)) : LiteralErrors.RawOf(value);
            bool looksLikePercent = !fromPercent && number > maximum && number <= 100 && maximum == 1;
            failure = Failure(
                minimum == 0 && maximum == 1 && number > 1 ? LiteralErrors.InvalidRatio : LiteralErrors.OutOfRange,
                "The value " + shown + " of " + subject + " is outside " + range,
                Expected(),
                shown,
                looksLikePercent
                    ? "A fraction is from 0 to 1; for " + shown + " percent write \"" + shown + "%\" or " + (number / 100).ToString("0.####", CultureInfo.InvariantCulture) + "."
                    : "Use a value from " + range + ".");
            return false;
        }

        ratio = Ratio.FromFraction(number);
        failure = null;
        return true;
    }

    private static ValueFailure Describe(ReadOnlySpan<char> body, UnitParseError error)
    {
        string found = MessageText.Sanitize(body);
        return error.Failure switch
        {
            UnitParseFailure.Empty => Failure(LiteralErrors.InvalidLength, "the text is empty", s_expectedLength, found, LengthHint),
            UnitParseFailure.BareNotInteger => Failure(
                LiteralErrors.InvalidLength,
                "'" + found + "' has a fraction but no unit: a number without a unit is a whole number of EMU. Write the unit, as in " + found + "pt" + At(error),
                s_expectedLength,
                found,
                LengthHint),
            UnitParseFailure.BarePlusSign => Failure(LiteralErrors.InvalidLength, "'" + found + "' starts with '+', which a number without a unit cannot; write it without the sign", s_expectedLength, found, LengthHint),
            UnitParseFailure.UnknownUnit => Failure(
                LiteralErrors.InvalidLength,
                "the unit in '" + found + "' is not one of emu, pt, in, cm, mm, pc, px or %" + At(error),
                s_expectedLength,
                found,
                LengthHint),
            UnitParseFailure.OutOfRange => Range("'" + found + "' does not fit in 64 bits of EMU", found, "a length that fits in 64 bits of EMU", "Use a smaller value."),
            _ => Failure(LiteralErrors.InvalidLength, "'" + found + "' does not start with a number" + At(error), s_expectedLength, found, LengthHint),
        };
    }

    private static string At(UnitParseError error)
    {
        return " (at position " + error.Position.ToString(CultureInfo.InvariantCulture) + ")";
    }

    private static ValueFailure Failure(string code, string detail, IReadOnlyList<string> expected, string found, string hint)
    {
        return new ValueFailure(code, detail.EndsWith('.') ? detail : detail + ".", expected, found, hint);
    }

    private static ValueFailure Range(string detail, string found, string range, string hint)
    {
        return Failure(LiteralErrors.OutOfRange, detail, [range], found, hint);
    }
}
