// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Formats.Odf.Values;

/// <summary>How the time zone of an <see cref="OdfDateTime"/> was written.</summary>
internal enum OdfDateTimeZone
{
    /// <summary>No zone: the value is a local time and is kept without conversion.</summary>
    None,

    /// <summary>The letter <c>Z</c>: the value is UTC.</summary>
    Utc,

    /// <summary>An offset <c>+hh:mm</c> or <c>-hh:mm</c> from UTC.</summary>
    Offset,
}

/// <summary>
/// A date or date and time of an ODF attribute or element (SR-ODP-006, ODF 1.4 Part 3 section 18.3.11 <c>dateOrDateTime</c>), kept in the form
/// it was read in so that writing it gives the same text: the fields as written, whether they have a time, how the zone was written and how many
/// fraction digits there were.
/// </summary>
/// <remarks>
/// <see cref="Value"/> holds the fields of the text. They are never converted to another zone: a value without a zone stays a local time, and a value
/// with an offset keeps the local time of that offset. <see cref="ToDateTimeOffset"/> tells the instant when there is a zone. A value that was read as
/// <c>-00:00</c> is written as <c>+00:00</c>.
/// </remarks>
internal readonly record struct OdfDateTime
{
    private const int MaxFractionDigits = 7;
    private const long MaxOffsetMinutes = 14 * 60;
    private const long TicksPerSecond = 10_000_000;

    private OdfDateTime(DateTime value, bool hasTime, OdfDateTimeZone zone, TimeSpan offset, int fractionDigits)
    {
        Value = value;
        HasTime = hasTime;
        Zone = zone;
        Offset = offset;
        FractionDigits = fractionDigits;
    }

    /// <summary>Gets the date and time fields as written, with an unspecified kind; midnight for a date without a time.</summary>
    public DateTime Value { get; }

    /// <summary>Gets a value indicating whether the text has a time (<c>xsd:dateTime</c>) and not only a date (<c>xsd:date</c>).</summary>
    public bool HasTime { get; }

    /// <summary>Gets how the zone was written.</summary>
    public OdfDateTimeZone Zone { get; }

    /// <summary>Gets the offset from UTC: zero unless <see cref="Zone"/> is <see cref="OdfDateTimeZone.Offset"/> (and it may be zero then, for <c>+00:00</c>).</summary>
    public TimeSpan Offset { get; }

    /// <summary>Gets the number of fraction digits of the seconds that are written, 0 to 7.</summary>
    public int FractionDigits { get; }

    /// <summary>Makes a new value in UTC, written with <c>Z</c> and with the fraction digits that the time needs.</summary>
    /// <param name="instant">The instant.</param>
    /// <returns>The value.</returns>
    public static OdfDateTime FromUtc(DateTimeOffset instant)
    {
        DateTime utc = instant.UtcDateTime;
        var fields = DateTime.SpecifyKind(utc, DateTimeKind.Unspecified);
        long fraction = fields.Ticks % TicksPerSecond;
        int digits = MaxFractionDigits;
        while (digits > 0 && fraction % 10 == 0)
        {
            fraction /= 10;
            digits--;
        }

        return new OdfDateTime(fields, true, OdfDateTimeZone.Utc, TimeSpan.Zero, digits);
    }

    /// <summary>
    /// Parses <c>yyyy-MM-dd</c> or <c>yyyy-MM-ddTHH:mm:ss</c> with an optional fraction of the seconds and an optional zone (<c>Z</c> or
    /// <c>+hh:mm</c> or <c>-hh:mm</c>, up to 14:00). The year has four digits from 0001, the hour is below 24 (<c>24:00:00</c> is invalid) and the
    /// second below 60. Fraction digits after the seventh are dropped.
    /// </summary>
    /// <param name="text">The attribute text; white space around it is ignored.</param>
    /// <param name="value">The value, or the default value when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the text is a valid date or date and time.</returns>
    public static bool TryParse(ReadOnlySpan<char> text, out OdfDateTime value)
    {
        value = default;
        ReadOnlySpan<char> rest = OdfValueSupport.Trim(text);
        if (!TryTakeDigits(ref rest, 4, out int year) || !TryTake(ref rest, '-')
            || !TryTakeDigits(ref rest, 2, out int month) || !TryTake(ref rest, '-')
            || !TryTakeDigits(ref rest, 2, out int day)
            || year < 1 || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(year, month))
        {
            return false;
        }

        var fields = new DateTime(year, month, day, 0, 0, 0, DateTimeKind.Unspecified);
        bool hasTime = false;
        int fractionDigits = 0;
        if (TryTake(ref rest, 'T'))
        {
            if (!TryTakeDigits(ref rest, 2, out int hour) || !TryTake(ref rest, ':')
                || !TryTakeDigits(ref rest, 2, out int minute) || !TryTake(ref rest, ':')
                || !TryTakeDigits(ref rest, 2, out int second)
                || hour > 23 || minute > 59 || second > 59)
            {
                return false;
            }

            long fraction = 0;
            if (TryTake(ref rest, '.'))
            {
                int digits = 0;
                while (!rest.IsEmpty && char.IsAsciiDigit(rest[0]))
                {
                    if (digits < MaxFractionDigits)
                    {
                        fraction = (fraction * 10) + (rest[0] - '0');
                    }

                    digits++;
                    rest = rest[1..];
                }

                if (digits == 0)
                {
                    return false;
                }

                fractionDigits = Math.Min(digits, MaxFractionDigits);
                for (int i = fractionDigits; i < MaxFractionDigits; i++)
                {
                    fraction *= 10;
                }
            }

            hasTime = true;
            fields = fields.AddHours(hour).AddMinutes(minute).AddSeconds(second).AddTicks(fraction);
        }

        if (!TryReadZone(ref rest, out OdfDateTimeZone zone, out TimeSpan offset) || !rest.IsEmpty)
        {
            return false;
        }

        value = new OdfDateTime(fields, hasTime, zone, offset, fractionDigits);
        return true;
    }

    /// <summary>Reads a date or date-time attribute and reports PS2308 when it is invalid.</summary>
    /// <param name="text">The attribute value, or <see langword="null"/> when the attribute is absent (nothing is reported).</param>
    /// <param name="scope">The operation scope that receives PS2308.</param>
    /// <param name="attribute">The qualified attribute name, the de-duplication key.</param>
    /// <param name="location">Where the attribute is, or <see langword="null"/>.</param>
    /// <param name="value">The value, when the method returns <see langword="true"/>.</param>
    /// <returns><see langword="true"/> when the attribute is present and valid.</returns>
    public static bool TryRead(string? text, OperationScope scope, string attribute, DiagnosticLocation? location, out OdfDateTime value)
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

    /// <summary>Gets the instant of a value that has a zone.</summary>
    /// <returns>The instant, or <see langword="null"/> when the value has no zone and is a local time, or when its UTC time is before year 1 or after year 9999.</returns>
    public DateTimeOffset? ToDateTimeOffset()
    {
        if (Zone == OdfDateTimeZone.None)
        {
            return null;
        }

        long utcTicks = Value.Ticks - Offset.Ticks;
        return utcTicks < 0 || utcTicks > DateTime.MaxValue.Ticks ? null : new DateTimeOffset(Value, Offset);
    }

    /// <summary>
    /// Gets the value for a property of the model that holds an instant: the instant, or for a value without a zone the same fields with the offset zero,
    /// so that nothing depends on the time zone of the computer (SR-ODP-006).
    /// </summary>
    /// <returns>The value, or <see langword="null"/> when the instant is outside the range of the type.</returns>
    public DateTimeOffset? ToLocalFields()
    {
        return Zone == OdfDateTimeZone.None ? new DateTimeOffset(Value, TimeSpan.Zero) : ToDateTimeOffset();
    }

    /// <summary>Writes the value in the form it was read in (date only or date and time, the same fraction digits, <c>Z</c>, an offset or no zone).</summary>
    /// <returns>The invariant text.</returns>
    public string Format()
    {
        var text = new StringBuilder(36);
        text.Append(Value.ToString(HasTime ? "yyyy-MM-dd'T'HH:mm:ss" : "yyyy-MM-dd", CultureInfo.InvariantCulture));
        if (HasTime && FractionDigits > 0)
        {
            string ticks = (Value.Ticks % TicksPerSecond).ToString("D7", CultureInfo.InvariantCulture);
            text.Append('.').Append(ticks, 0, FractionDigits);
        }

        switch (Zone)
        {
            case OdfDateTimeZone.Utc:
                text.Append('Z');
                break;
            case OdfDateTimeZone.Offset:
                long minutes = Math.Abs(Offset.Ticks / TimeSpan.TicksPerMinute);
                text.Append(Offset < TimeSpan.Zero ? '-' : '+')
                    .Append((minutes / 60).ToString("D2", CultureInfo.InvariantCulture))
                    .Append(':')
                    .Append((minutes % 60).ToString("D2", CultureInfo.InvariantCulture));
                break;
            default:
                break;
        }

        return text.ToString();
    }

    private static bool TryTake(ref ReadOnlySpan<char> text, char expected)
    {
        if (text.IsEmpty || text[0] != expected)
        {
            return false;
        }

        text = text[1..];
        return true;
    }

    private static bool TryTakeDigits(ref ReadOnlySpan<char> text, int count, out int value)
    {
        value = 0;
        if (text.Length < count)
        {
            return false;
        }

        for (int i = 0; i < count; i++)
        {
            if (!char.IsAsciiDigit(text[i]))
            {
                return false;
            }

            value = (value * 10) + (text[i] - '0');
        }

        text = text[count..];
        return true;
    }

    private static bool TryReadZone(ref ReadOnlySpan<char> text, out OdfDateTimeZone zone, out TimeSpan offset)
    {
        zone = OdfDateTimeZone.None;
        offset = TimeSpan.Zero;
        if (text.IsEmpty)
        {
            return true;
        }

        if (TryTake(ref text, 'Z'))
        {
            zone = OdfDateTimeZone.Utc;
            return true;
        }

        bool negative = text[0] == '-';
        if (!negative && text[0] != '+')
        {
            return false;
        }

        text = text[1..];
        if (!TryTakeDigits(ref text, 2, out int hours) || !TryTake(ref text, ':') || !TryTakeDigits(ref text, 2, out int minutes) || minutes > 59)
        {
            return false;
        }

        long total = (hours * 60L) + minutes;
        if (total > MaxOffsetMinutes)
        {
            return false;
        }

        zone = OdfDateTimeZone.Offset;
        offset = TimeSpan.FromMinutes(negative ? -total : total);
        return true;
    }
}
