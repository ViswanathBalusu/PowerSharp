// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>
/// ISO 8601 durations of <c>presentation:duration</c> and <c>meta:editing-duration</c> (SR-ODP-005, ODF 1.4 Part 3 section 18.3.13
/// <c>duration</c>, <c>xsd:duration</c>): <c>-?P(nD)?(T(nH)?(nM)?(n(.n)?S)?)?</c> with at least one component. Only the seconds may have a
/// fraction. Years and months have no fixed length, so they are read only when they are zero (<c>P0Y0M0DT00H00M05S</c> is what some producers write);
/// a duration with a year or a month other than zero is invalid. The value is rounded to the 100 ns of <see cref="TimeSpan"/>, ties away from zero.
/// </summary>
internal static class OdfDuration
{
    private const ulong TicksPerSecond = 10_000_000;
    private const ulong TicksPerMinute = 60 * TicksPerSecond;
    private const ulong TicksPerHour = 60 * TicksPerMinute;
    private const ulong TicksPerDay = 24 * TicksPerHour;
    private const long TicksPerMillisecond = 10_000;

    /// <summary>Parses an ISO 8601 duration.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The duration, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a duration that fits in a <see cref="TimeSpan"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out TimeSpan value)
    {
        value = default;
        ReadOnlySpan<char> rest = OdfValueSupport.Trim(text);
        bool negative = !rest.IsEmpty && rest[0] == '-';
        if (negative)
        {
            rest = rest[1..];
        }

        if (rest.IsEmpty || rest[0] != 'P')
        {
            return false;
        }

        rest = rest[1..];
        Int128 ticks = 0;
        int components = 0;
        int lastOrder = -1;
        while (!rest.IsEmpty && rest[0] != 'T')
        {
            if (!TryReadComponent(ref rest, out OdfDecimal number, out char designator))
            {
                return false;
            }

            int order = designator switch { 'Y' => 0, 'M' => 1, 'D' => 2, _ => -1 };
            if (order <= lastOrder || number.Scale != 0 || (order < 2 && number.Mantissa != 0))
            {
                return false;
            }

            lastOrder = order;
            components++;
            if (order == 2)
            {
                ticks += number.Scale128(TicksPerDay);
            }
        }

        if (!rest.IsEmpty)
        {
            rest = rest[1..];
            int timeComponents = 0;
            lastOrder = -1;
            while (!rest.IsEmpty)
            {
                if (!TryReadComponent(ref rest, out OdfDecimal number, out char designator))
                {
                    return false;
                }

                int order = designator switch { 'H' => 0, 'M' => 1, 'S' => 2, _ => -1 };
                if (order <= lastOrder || (order < 2 && number.Scale != 0))
                {
                    return false;
                }

                lastOrder = order;
                timeComponents++;
                ticks += number.Scale128(order switch { 0 => TicksPerHour, 1 => TicksPerMinute, _ => TicksPerSecond });
            }

            if (timeComponents == 0)
            {
                return false;
            }

            components += timeComponents;
        }

        if (components == 0)
        {
            return false;
        }

        return OdfClockValue.TryMakeTimeSpan(negative ? -ticks : ticks, out value);
    }

    /// <summary>Reads a duration attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The duration, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out TimeSpan value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParse(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a duration as <c>PT&lt;n&gt;S</c>, the seconds with up to three decimals and no trailing zeros, for example <c>PT90S</c> and <c>PT1.5S</c>; a negative duration has a leading minus sign.</summary>
    /// <param name="value">The duration; rounded to a millisecond, ties away from zero.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(TimeSpan value)
    {
        Int128 milliseconds = OdfValueSupport.RoundDivide(value.Ticks, TicksPerMillisecond);
        return milliseconds < 0
            ? "-PT" + OdfValueSupport.FormatScaled(-milliseconds, 3) + "S"
            : "PT" + OdfValueSupport.FormatScaled(milliseconds, 3) + "S";
    }

    // Reads a number and the letter after it, and moves the text past both.
    private static bool TryReadComponent(ref ReadOnlySpan<char> rest, out OdfDecimal number, out char designator)
    {
        designator = '\0';
        if (!OdfDecimal.TryScan(rest, strict: true, out number, out int used) || used >= rest.Length)
        {
            return false;
        }

        designator = rest[used];
        rest = rest[(used + 1)..];
        return true;
    }
}

/// <summary>What a SMIL time attribute holds.</summary>
internal enum OdfSmilTimeKind
{
    /// <summary>A clock value: a time offset.</summary>
    Offset,

    /// <summary>The keyword <c>indefinite</c>.</summary>
    Indefinite,

    /// <summary>The keyword <c>media</c> (the intrinsic duration of the element), valid for <c>smil:dur</c> only.</summary>
    Media,
}

/// <summary>A SMIL time value: an offset, or a keyword.</summary>
/// <param name="Kind">What the value is.</param>
/// <param name="Offset">The offset of an <see cref="OdfSmilTimeKind.Offset"/>; zero for a keyword.</param>
internal readonly record struct OdfSmilTime(OdfSmilTimeKind Kind, TimeSpan Offset);

/// <summary>
/// SMIL clock values of <c>smil:dur</c> and the offsets of <c>smil:begin</c> (SR-ODP-005, SMIL 3.0 section 5.4.3 and ODF 1.4 Part 3 section
/// 19.2). The forms are the full clock value <c>H+:MM:SS(.f+)?</c>, the partial clock value <c>MM:SS(.f+)?</c> and the timecount <c>n(.f+)?</c>
/// with the metric <c>h</c>, <c>min</c>, <c>s</c> or <c>ms</c> (seconds when there is none); minutes and seconds have two digits below 60. An offset
/// of <c>smil:begin</c> may have a sign. Values are rounded to the 100 ns of <see cref="TimeSpan"/>, ties away from zero.
/// </summary>
internal static class OdfClockValue
{
    private const ulong TicksPerMillisecond = 10_000;
    private const ulong TicksPerSecond = 10_000_000;
    private const ulong TicksPerMinute = 60 * TicksPerSecond;
    private const ulong TicksPerHour = 60 * TicksPerMinute;
    private const int MaxHourDigits = 12;

    /// <summary>Parses a clock value.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="allowSign">Whether a leading <c>+</c> or <c>-</c> is read (the offset of <c>smil:begin</c>).</param>
    /// <param name="value">The time, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a clock value that fits in a <see cref="TimeSpan"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, bool allowSign, out TimeSpan value)
    {
        value = default;
        ReadOnlySpan<char> rest = OdfValueSupport.Trim(text);
        bool negative = false;
        if (allowSign && !rest.IsEmpty && rest[0] is '+' or '-')
        {
            negative = rest[0] == '-';
            rest = rest[1..];
        }

        int colons = 0;
        foreach (char c in rest)
        {
            if (c == ':')
            {
                colons++;
            }
        }

        Int128 ticks;
        if (colons == 0)
        {
            if (!TryParseTimecount(rest, out ticks))
            {
                return false;
            }
        }
        else if (colons > 2 || !TryParseClock(rest, colons == 2, out ticks))
        {
            return false;
        }

        return TryMakeTimeSpan(negative ? -ticks : ticks, out value);
    }

    /// <summary>Parses <c>smil:dur</c>: a clock value without a sign, <c>indefinite</c> or <c>media</c>.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The time, or the default value when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    public static bool TryParseDuration(ReadOnlySpan<char> text, out OdfSmilTime value)
    {
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (body.SequenceEqual("indefinite"))
        {
            value = new OdfSmilTime(OdfSmilTimeKind.Indefinite, TimeSpan.Zero);
            return true;
        }

        if (body.SequenceEqual("media"))
        {
            value = new OdfSmilTime(OdfSmilTimeKind.Media, TimeSpan.Zero);
            return true;
        }

        return TryParseOffset(body, allowSign: false, out value);
    }

    /// <summary>Parses an offset value of <c>smil:begin</c>: a clock value that may have a sign, or <c>indefinite</c>. Syncbase, event and list forms are not offsets and are invalid here.</summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The time, or the default value when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is valid.</returns>
    public static bool TryParseBegin(ReadOnlySpan<char> text, out OdfSmilTime value)
    {
        ReadOnlySpan<char> body = OdfValueSupport.Trim(text);
        if (body.SequenceEqual("indefinite"))
        {
            value = new OdfSmilTime(OdfSmilTimeKind.Indefinite, TimeSpan.Zero);
            return true;
        }

        return TryParseOffset(body, allowSign: true, out value);
    }

    /// <summary>Reads a <c>smil:dur</c> attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The time, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryReadDuration(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out OdfSmilTime value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParseDuration(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Reads a <c>smil:begin</c> offset attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The time, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryReadBegin(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out OdfSmilTime value)
    {
        ArgumentNullException.ThrowIfNull(scope);
        value = default;
        if (text is null)
        {
            return false;
        }

        if (TryParseBegin(text, out value))
        {
            return true;
        }

        OdfValueSupport.ReportInvalid(scope, attribute, location);
        return false;
    }

    /// <summary>Writes a time as <c>&lt;n&gt;s</c> with up to three decimals and no trailing zeros, for example <c>5s</c> and <c>0.25s</c>; a negative offset has a leading minus sign.</summary>
    /// <param name="value">The time; rounded to a millisecond, ties away from zero.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(TimeSpan value)
    {
        Int128 milliseconds = OdfValueSupport.RoundDivide(value.Ticks, (long)TicksPerMillisecond);
        return OdfValueSupport.FormatScaled(milliseconds, 3) + "s";
    }

    /// <summary>Writes a SMIL time value: <c>indefinite</c>, <c>media</c> or the offset as <see cref="Format(TimeSpan)"/> does.</summary>
    /// <param name="value">The time.</param>
    /// <returns>The invariant text.</returns>
    public static string Format(OdfSmilTime value)
    {
        return value.Kind switch
        {
            OdfSmilTimeKind.Indefinite => "indefinite",
            OdfSmilTimeKind.Media => "media",
            _ => Format(value.Offset),
        };
    }

    /// <summary>Makes a <see cref="TimeSpan"/> from a count of 100 ns ticks.</summary>
    /// <param name="ticks">The ticks.</param>
    /// <param name="value">The time span, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the ticks fit in 64 bits.</returns>
    internal static bool TryMakeTimeSpan(Int128 ticks, out TimeSpan value)
    {
        if (ticks < long.MinValue || ticks > long.MaxValue)
        {
            value = default;
            return false;
        }

        value = new TimeSpan((long)ticks);
        return true;
    }

    private static bool TryParseOffset(ReadOnlySpan<char> body, bool allowSign, out OdfSmilTime value)
    {
        if (TryParse(body, allowSign, out TimeSpan offset))
        {
            value = new OdfSmilTime(OdfSmilTimeKind.Offset, offset);
            return true;
        }

        value = default;
        return false;
    }

    private static bool TryParseTimecount(ReadOnlySpan<char> text, out Int128 ticks)
    {
        ticks = 0;
        if (!OdfDecimal.TryScan(text, strict: true, out OdfDecimal number, out int used))
        {
            return false;
        }

        ReadOnlySpan<char> metric = text[used..];
        ulong factor;
        if (metric.IsEmpty || metric.SequenceEqual("s"))
        {
            factor = TicksPerSecond;
        }
        else if (metric.SequenceEqual("h"))
        {
            factor = TicksPerHour;
        }
        else if (metric.SequenceEqual("min"))
        {
            factor = TicksPerMinute;
        }
        else if (metric.SequenceEqual("ms"))
        {
            factor = TicksPerMillisecond;
        }
        else
        {
            return false;
        }

        ticks = number.Scale128(factor);
        return true;
    }

    // H+:MM:SS(.f+)? when hasHours, otherwise MM:SS(.f+)?
    private static bool TryParseClock(ReadOnlySpan<char> text, bool hasHours, out Int128 ticks)
    {
        ticks = 0;
        ReadOnlySpan<char> rest = text;
        if (hasHours)
        {
            int digits = 0;
            ulong hours = 0;
            while (digits < rest.Length && char.IsAsciiDigit(rest[digits]))
            {
                if (digits == MaxHourDigits)
                {
                    return false;
                }

                hours = (hours * 10) + (uint)(rest[digits] - '0');
                digits++;
            }

            if (digits == 0 || digits >= rest.Length || rest[digits] != ':')
            {
                return false;
            }

            ticks = (Int128)hours * TicksPerHour;
            rest = rest[(digits + 1)..];
        }

        if (rest.Length < 3 || !char.IsAsciiDigit(rest[0]) || !char.IsAsciiDigit(rest[1]) || rest[2] != ':')
        {
            return false;
        }

        int minutes = ((rest[0] - '0') * 10) + (rest[1] - '0');
        rest = rest[3..];
        if (minutes > 59 || !OdfDecimal.TryScan(rest, strict: true, out OdfDecimal seconds, out int used) || used != rest.Length || seconds.IntegerDigitCount != 2)
        {
            return false;
        }

        if (seconds.Mantissa / OdfDecimal.PowerOfTen(seconds.Scale) > 59)
        {
            return false;
        }

        ticks += (Int128)minutes * (long)TicksPerMinute;
        ticks += seconds.Scale128(TicksPerSecond);
        return true;
    }
}
