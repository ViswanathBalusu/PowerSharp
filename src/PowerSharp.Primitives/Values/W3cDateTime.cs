// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// A <c>dcterms:W3CDTF</c> date-time that remembers how it was written: its precision, whether it carried a time zone
/// designator and how many fraction digits it had, so that an unchanged value is written back character for character
/// (FR-CORE-282, SR-CORE-047). Nothing in this type depends on the host time zone or culture.
/// </summary>
/// <param name="Value">
/// The date and time. Parts the text did not have are the first of the period (month 1, day 1) or zero, so "2020" is
/// 2020-01-01T00:00:00. The offset is the one written; it is zero when the text had none (<paramref name="HasOffset"/> is
/// <see langword="false"/>), in which case the value is a floating time that a reader may interpret as UTC.
/// </param>
/// <param name="Precision">The finest part the text had.</param>
/// <param name="HasOffset">Whether the text ended in a time zone designator, "Z" or "+hh:mm" or "-hh:mm".</param>
public readonly record struct W3cDateTime(DateTimeOffset Value, W3cPrecision Precision, bool HasOffset)
{
    /// <summary>The largest value of <see cref="FractionDigits"/> that is written; larger values are written as this.</summary>
    public const int MaxFractionDigits = 255;

    private const int MaxFormattedLength = 288;

    private const long TicksPerSecond = 10_000_000;

    /// <summary>
    /// Gets the number of digits after the decimal point that the text had; <see cref="Precision"/> is
    /// <see cref="W3cPrecision.FractionalSeconds"/> then. The value 0 means "as few digits as the value needs, at least one",
    /// which is what a new value gets. Digits beyond the 7 that <see cref="DateTimeOffset"/> keeps are written as zeros.
    /// </summary>
    public int FractionDigits { get; init; }

    /// <summary>
    /// Gets a value that tells whether the offset was written as "Z" rather than as "+00:00" or "-00:00". It matters only
    /// for <see cref="HasOffset"/> and an offset of zero.
    /// </summary>
    public bool IsZulu { get; init; }

    /// <summary>Creates the value that writers emit for a new date-time: UTC, whole seconds, "YYYY-MM-DDThh:mm:ssZ" (FR-CORE-283).</summary>
    /// <param name="value">The instant. It is converted to UTC by its own offset; the host time zone plays no part. Fractions of a second are dropped.</param>
    /// <returns>A value with <see cref="Precision"/> <see cref="W3cPrecision.Seconds"/>, an offset of zero and the "Z" designator.</returns>
    public static W3cDateTime FromUtc(DateTimeOffset value)
    {
        DateTimeOffset utc = value.ToUniversalTime();
        return new W3cDateTime(new DateTimeOffset(utc.Ticks - (utc.Ticks % TicksPerSecond), TimeSpan.Zero), W3cPrecision.Seconds, true)
        {
            IsZulu = true,
        };
    }

    /// <summary>
    /// Returns the W3CDTF text of the value, as <see cref="TryFormat(Span{char}, out int)"/> writes it. It never depends on the
    /// current culture (the compiler-generated record text printed the <see cref="DateTimeOffset"/> with it).
    /// </summary>
    /// <returns>The W3CDTF text.</returns>
    public override string ToString()
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        int length = Write(buffer);
        return new string(buffer.Slice(0, length));
    }

    /// <summary>Writes the value in the form it was read in, or in the form of <see cref="FromUtc"/> for a new value.</summary>
    /// <param name="destination">The span that receives the characters. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public bool TryFormat(Span<char> destination, out int written)
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        int length = Write(buffer);
        if (length > destination.Length)
        {
            written = 0;
            return false;
        }

        buffer.Slice(0, length).CopyTo(destination);
        written = length;
        return true;
    }

    /// <summary>Writes the value in UTF-8 in the form it was read in, or in the form of <see cref="FromUtc"/> for a new value.</summary>
    /// <param name="destination">The span that receives the bytes. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="destination"/> had room for the text.</returns>
    public bool TryFormat(Span<byte> destination, out int written)
    {
        Span<char> buffer = stackalloc char[MaxFormattedLength];
        int length = Write(buffer);
        if (length > destination.Length)
        {
            written = 0;
            return false;
        }

        for (int i = 0; i < length; i++)
        {
            destination[i] = (byte)buffer[i];
        }

        written = length;
        return true;
    }

    private int Write(Span<char> buffer)
    {
        DateTimeOffset value = Value;
        int index = 0;
        WriteDigits(buffer, ref index, value.Year, 4);
        if (Precision >= W3cPrecision.YearMonth)
        {
            buffer[index++] = '-';
            WriteDigits(buffer, ref index, value.Month, 2);
        }

        if (Precision >= W3cPrecision.Date)
        {
            buffer[index++] = '-';
            WriteDigits(buffer, ref index, value.Day, 2);
        }

        if (Precision >= W3cPrecision.Minutes)
        {
            buffer[index++] = 'T';
            WriteDigits(buffer, ref index, value.Hour, 2);
            buffer[index++] = ':';
            WriteDigits(buffer, ref index, value.Minute, 2);
        }

        if (Precision >= W3cPrecision.Seconds)
        {
            buffer[index++] = ':';
            WriteDigits(buffer, ref index, value.Second, 2);
        }

        if (Precision >= W3cPrecision.FractionalSeconds)
        {
            buffer[index++] = '.';
            WriteFraction(buffer, ref index, (int)(value.Ticks % TicksPerSecond), Math.Clamp(FractionDigits, 0, MaxFractionDigits));
        }

        if (HasOffset)
        {
            TimeSpan offset = value.Offset;
            if (offset == TimeSpan.Zero && IsZulu)
            {
                buffer[index++] = 'Z';
            }
            else
            {
                buffer[index++] = offset < TimeSpan.Zero ? '-' : '+';
                long minutes = Math.Abs(offset.Ticks) / TimeSpan.TicksPerMinute;
                WriteDigits(buffer, ref index, (int)(minutes / 60), 2);
                buffer[index++] = ':';
                WriteDigits(buffer, ref index, (int)(minutes % 60), 2);
            }
        }

        return index;
    }

    private static void WriteDigits(Span<char> buffer, ref int index, int value, int width)
    {
        for (int i = width - 1; i >= 0; i--)
        {
            buffer[index + i] = (char)('0' + (value % 10));
            value /= 10;
        }

        index += width;
    }

    private static void WriteFraction(Span<char> buffer, ref int index, int ticks, int digits)
    {
        int start = index;
        WriteDigits(buffer, ref index, ticks, 7);
        if (digits == 0)
        {
            int end = index;
            while (end - start > 1 && buffer[end - 1] == '0')
            {
                end--;
            }

            index = end;
            return;
        }

        if (digits < 7)
        {
            index = start + digits;
            return;
        }

        for (int i = 7; i < digits; i++)
        {
            buffer[index++] = '0';
        }
    }
}
