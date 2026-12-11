// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Animation;

/// <summary>
/// A time of the timing tree (<c>ST_TLTime</c>, spec 20 section 3.2, FR-ANI-021): a whole number of milliseconds from 0 to
/// 4,294,967,295, or the explicit value <see cref="Indefinite"/>. The attributes that hold one (<c>dur</c>, <c>repeatDur</c>,
/// <c>delay</c>, <c>advAuto</c>) are <c>TimeValue?</c> in the model, where <see langword="null"/> means that the attribute is absent.
/// </summary>
/// <remarks>
/// <para>
/// The text form is the file form: the milliseconds as invariant decimal digits (<c>"1500"</c>) or <c>indefinite</c>.
/// <see cref="Parse(string, IFormatProvider?)"/> and <see cref="ToString()"/> are exact inverses; neither depends on the culture.
/// Text above <see cref="MaxMilliseconds"/> does not parse (FR-ANI-804); a reader reports PS2003 for it.
/// </para>
/// <para>
/// Computations saturate: <see cref="Add"/> and <see cref="Multiply"/> stop at <see cref="MaxMilliseconds"/> instead of overflowing,
/// and an indefinite operand makes the result indefinite. The default value is 0 ms. Equality compares the value; an indefinite time
/// equals only another indefinite time.
/// </para>
/// </remarks>
public readonly record struct TimeValue : ISpanParsable<TimeValue>, ISpanFormattable, IUtf8SpanFormattable
{
    /// <summary>The largest time, 4,294,967,295 ms (FR-ANI-804).</summary>
    public const uint MaxMilliseconds = uint.MaxValue;

    // The milliseconds, or -1 for indefinite. The default value is 0 ms.
    private readonly long _milliseconds;

    private TimeValue(long milliseconds)
    {
        _milliseconds = milliseconds;
    }

    /// <summary>Gets the indefinite time, the file text <c>indefinite</c>.</summary>
    public static TimeValue Indefinite => new(-1);

    /// <summary>Gets the time of 0 ms. Equal to <see langword="default"/>.</summary>
    public static TimeValue Zero => default;

    /// <summary>Gets a value that tells whether the time is indefinite.</summary>
    public bool IsIndefinite => _milliseconds < 0;

    /// <summary>Gets the time in whole milliseconds, or <see langword="null"/> when the time is indefinite.</summary>
    public uint? Milliseconds => _milliseconds < 0 ? null : (uint)_milliseconds;

    /// <summary>Gets the time, or <see langword="null"/> when the time is indefinite.</summary>
    public TimeSpan? Time => _milliseconds < 0 ? null : new TimeSpan(_milliseconds * TimeSpan.TicksPerMillisecond);

    /// <summary>Creates a time from a number of milliseconds.</summary>
    /// <param name="milliseconds">The milliseconds; every value is valid.</param>
    /// <returns>The time.</returns>
    public static TimeValue FromMilliseconds(uint milliseconds)
    {
        return new TimeValue(milliseconds);
    }

    /// <summary>Creates a time from a time span, rounded to the nearest millisecond with ties away from zero.</summary>
    /// <param name="time">The time span, from zero to <see cref="MaxMilliseconds"/> ms.</param>
    /// <returns>The time.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="time"/> is negative or above <see cref="MaxMilliseconds"/> ms (FR-ANI-804).</exception>
    public static TimeValue FromTimeSpan(TimeSpan time)
    {
        long ticks = time.Ticks;
        if (ticks < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(time), time, "A time cannot be negative.");
        }

        long milliseconds = (ticks / TimeSpan.TicksPerMillisecond)
            + ((ticks % TimeSpan.TicksPerMillisecond) >= TimeSpan.TicksPerMillisecond / 2 ? 1 : 0);
        if (milliseconds > MaxMilliseconds)
        {
            throw new ArgumentOutOfRangeException(nameof(time), time, "A time cannot exceed 4,294,967,295 ms.");
        }

        return new TimeValue(milliseconds);
    }

    /// <summary>Adds two times, stopping at <see cref="MaxMilliseconds"/> instead of overflowing.</summary>
    /// <param name="left">The first time.</param>
    /// <param name="right">The second time.</param>
    /// <returns>The sum: indefinite when either operand is indefinite, otherwise the sum limited to <see cref="MaxMilliseconds"/>.</returns>
    public static TimeValue Add(TimeValue left, TimeValue right)
    {
        if (left.IsIndefinite || right.IsIndefinite)
        {
            return Indefinite;
        }

        return new TimeValue(Math.Min(left._milliseconds + right._milliseconds, MaxMilliseconds));
    }

    /// <summary>Adds two times, stopping at <see cref="MaxMilliseconds"/> instead of overflowing.</summary>
    /// <param name="left">The first time.</param>
    /// <param name="right">The second time.</param>
    /// <returns>The result of <see cref="Add"/>.</returns>
    public static TimeValue operator +(TimeValue left, TimeValue right)
    {
        return Add(left, right);
    }

    /// <summary>
    /// Multiplies the time by a repeat count, the repeated duration of FR-ANI-405: the product is rounded to the nearest millisecond
    /// with ties away from zero and stops at <see cref="MaxMilliseconds"/> instead of overflowing.
    /// </summary>
    /// <param name="repeat">The repeat count.</param>
    /// <returns>Indefinite when the time or the count is indefinite, otherwise the product limited to <see cref="MaxMilliseconds"/>.</returns>
    public TimeValue Multiply(RepeatCount repeat)
    {
        if (IsIndefinite || repeat.IsIndefinite)
        {
            return Indefinite;
        }

        // At most 2^32 * 10^9 < 2^62: the product fits in 64 bits.
        ulong product = (ulong)_milliseconds * repeat.Thousandths.GetValueOrDefault();
        ulong rounded = (product + 500) / 1000;
        return new TimeValue((long)Math.Min(rounded, MaxMilliseconds));
    }

    /// <summary>Parses the file text of a time.</summary>
    /// <param name="s">The text: <c>indefinite</c> or unsigned decimal digits, for example <c>"1500"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The time.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a time or is above <see cref="MaxMilliseconds"/>.</exception>
    public static TimeValue Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses the file text of a time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The time.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a time or is above <see cref="MaxMilliseconds"/>.</exception>
    public static TimeValue Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        TimingText.Failure failure = TimingText.TryParse(s, MaxMilliseconds, out bool indefinite, out uint value);
        if (failure != TimingText.Failure.None)
        {
            throw TimingText.CreateException(s, nameof(TimeValue), failure, "4,294,967,295 ms");
        }

        return indefinite ? Indefinite : new TimeValue(value);
    }

    /// <summary>Tries to parse the file text of a time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The time, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a time not above <see cref="MaxMilliseconds"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out TimeValue result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>Tries to parse the file text of a time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The time, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a time not above <see cref="MaxMilliseconds"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out TimeValue result)
    {
        if (TimingText.TryParse(s, MaxMilliseconds, out bool indefinite, out uint value) != TimingText.Failure.None)
        {
            result = default;
            return false;
        }

        result = indefinite ? Indefinite : new TimeValue(value);
        return true;
    }

    /// <summary>Returns the file text of the time: the milliseconds as decimal digits, or <c>indefinite</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return TimingText.ToText(IsIndefinite, (uint)Math.Max(_milliseconds, 0));
    }

    /// <summary>Returns the file text of the time.</summary>
    /// <param name="format"><see langword="null"/>, an empty string or <c>G</c>, the only form.</param>
    /// <param name="formatProvider">Ignored: the text never depends on a culture.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        TimingText.CheckFormat(format, nameof(TimeValue));
        return ToString();
    }

    /// <summary>Tries to write the file text of the time as UTF-16.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(TimeValue));
        return TimingText.TryFormat(destination, IsIndefinite, (uint)Math.Max(_milliseconds, 0), out charsWritten);
    }

    /// <summary>Tries to write the file text of the time as UTF-8.</summary>
    /// <param name="utf8Destination">The span that receives the text.</param>
    /// <param name="bytesWritten">The number of bytes written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="utf8Destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(TimeValue));
        return TimingText.TryFormat(utf8Destination, IsIndefinite, (uint)Math.Max(_milliseconds, 0), out bytesWritten);
    }
}
