// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;
using PowerSharp.Primitives;

namespace PowerSharp.Animation;

/// <summary>
/// The position of a keyframe in the simple duration of its behavior (<c>ST_TLTimeAnimateValueTime</c>, <c>p:tav@tm</c>, spec 20
/// section 3.2): a fraction from 0 to 1, stored in 1/100,000 as the file does, or the explicit value <see cref="Indefinite"/>.
/// </summary>
/// <remarks>
/// <para>
/// The text form is the file form: the units of 1/100,000 as invariant decimal digits, 0 to 100,000 (<c>"50000"</c> is the middle
/// of the duration), or <c>indefinite</c>. <see cref="Parse(string, IFormatProvider?)"/> and <see cref="ToString()"/> are exact
/// inverses and do not depend on the culture. Values above 100,000 do not parse (FR-ANI-804); a reader reports PS2003 for them.
/// </para>
/// <para>
/// An indefinite key time holds the value of the previous keyframe (FR-ANI-413). The default value is the start, fraction 0.
/// </para>
/// </remarks>
public readonly record struct KeyTime : ISpanParsable<KeyTime>, ISpanFormattable, IUtf8SpanFormattable
{
    /// <summary>The end of the duration in units of 1/100,000, 100,000 (fraction 1).</summary>
    public const int MaxUnits = Ratio.UnitsPerWhole;

    // The units of 1/100,000, or -1 for indefinite. The default value is 0, the start.
    private readonly int _units;

    private KeyTime(int units)
    {
        _units = units;
    }

    /// <summary>Gets the indefinite key time, the file text <c>indefinite</c>.</summary>
    public static KeyTime Indefinite => new(-1);

    /// <summary>Gets the start of the duration, fraction 0. Equal to <see langword="default"/>.</summary>
    public static KeyTime Start => default;

    /// <summary>Gets the end of the duration, fraction 1 (100,000 units).</summary>
    public static KeyTime End => new(MaxUnits);

    /// <summary>Gets a value that tells whether the key time is indefinite.</summary>
    public bool IsIndefinite => _units < 0;

    /// <summary>Gets the position as a ratio of the simple duration, 0 to 100,000 units, or <see langword="null"/> when the key time is indefinite.</summary>
    public Ratio? Fraction => _units < 0 ? null : new Ratio(_units);

    /// <summary>Creates a key time from a ratio of the simple duration.</summary>
    /// <param name="ratio">The position, 0 to 100,000 units (fraction 0 to 1).</param>
    /// <returns>The key time.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="ratio"/> is negative or above 100,000 units (FR-ANI-804).</exception>
    public static KeyTime FromRatio(Ratio ratio)
    {
        if (ratio.Units is < 0 or > MaxUnits)
        {
            throw new ArgumentOutOfRangeException(nameof(ratio), ratio, "A key time must be from 0 to 100% of the simple duration.");
        }

        return new KeyTime(ratio.Units);
    }

    /// <summary>Creates a key time from a fraction of the simple duration, rounded to the nearest 1/100,000 with ties away from zero.</summary>
    /// <param name="fraction">The position, 0 to 1; 0.5 is the middle.</param>
    /// <returns>The key time.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="fraction"/> is NaN, infinite, or not from 0 to 1 (FR-ANI-804).</exception>
    public static KeyTime FromFraction(double fraction)
    {
        // The comparison is false for NaN.
        if (!(fraction >= 0 && fraction <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(fraction), fraction, "A key time must be a fraction from 0 to 1 of the simple duration.");
        }

        return FromRatio(Ratio.FromFraction(fraction));
    }

    /// <summary>Parses the file text of a key time.</summary>
    /// <param name="s">The text: <c>indefinite</c> or the units of 1/100,000 as unsigned decimal digits, for example <c>"50000"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The key time.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a key time or is above 100,000.</exception>
    public static KeyTime Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses the file text of a key time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The key time.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a key time or is above 100,000.</exception>
    public static KeyTime Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        TimingText.Failure failure = TimingText.TryParse(s, MaxUnits, out bool indefinite, out uint value);
        if (failure != TimingText.Failure.None)
        {
            throw TimingText.CreateException(s, nameof(KeyTime), failure, "100,000 units of 1/100,000");
        }

        return indefinite ? Indefinite : new KeyTime((int)value);
    }

    /// <summary>Tries to parse the file text of a key time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The key time, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a key time not above 100,000.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out KeyTime result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>Tries to parse the file text of a key time.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The key time, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a key time not above 100,000.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out KeyTime result)
    {
        if (TimingText.TryParse(s, MaxUnits, out bool indefinite, out uint value) != TimingText.Failure.None)
        {
            result = default;
            return false;
        }

        result = indefinite ? Indefinite : new KeyTime((int)value);
        return true;
    }

    /// <summary>Returns the file text of the key time: the units of 1/100,000 as decimal digits, or <c>indefinite</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return TimingText.ToText(IsIndefinite, (uint)Math.Max(_units, 0));
    }

    /// <summary>Returns the file text of the key time.</summary>
    /// <param name="format"><see langword="null"/>, an empty string or <c>G</c>, the only form.</param>
    /// <param name="formatProvider">Ignored: the text never depends on a culture.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        TimingText.CheckFormat(format, nameof(KeyTime));
        return ToString();
    }

    /// <summary>Tries to write the file text of the key time as UTF-16.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(KeyTime));
        return TimingText.TryFormat(destination, IsIndefinite, (uint)Math.Max(_units, 0), out charsWritten);
    }

    /// <summary>Tries to write the file text of the key time as UTF-8.</summary>
    /// <param name="utf8Destination">The span that receives the text.</param>
    /// <param name="bytesWritten">The number of bytes written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="utf8Destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(KeyTime));
        return TimingText.TryFormat(utf8Destination, IsIndefinite, (uint)Math.Max(_units, 0), out bytesWritten);
    }
}
