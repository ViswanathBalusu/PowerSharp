// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Animation;

/// <summary>
/// The number of repetitions of a time node (<c>repeatCount</c>, spec 20 section 3.2, FR-ANI-022): a count in thousandths of a
/// repetition, from 0 to 1,000,000 repetitions, or the explicit value <see cref="Indefinite"/>. The property that holds one is
/// <c>RepeatCount?</c> in the model, where <see langword="null"/> means that the attribute is absent.
/// </summary>
/// <remarks>
/// <para>
/// The file stores the count in thousandths: <c>repeatCount="2500"</c> is 2.5 repetitions. The value keeps the file's whole
/// thousandths, so <see cref="Thousandths"/> and <see cref="Count"/> convert in both directions without loss for whole thousandths;
/// <see cref="FromCount"/> rounds a count with more decimals to the nearest thousandth, ties away from zero (the thousandths
/// unit is the assumption of spec 20 open question 2, to be confirmed against team-created files).
/// </para>
/// <para>
/// The text form is the file form, the thousandths as invariant decimal digits (<c>"2500"</c>) or <c>indefinite</c>; it is not the
/// count (<c>2.5</c>). <see cref="Parse(string, IFormatProvider?)"/> and <see cref="ToString()"/> are exact inverses and do not
/// depend on the culture. Counts above 1,000,000 repetitions do not parse (FR-ANI-804); a reader reports PS2003 for them.
/// The default value is a count of 0 repetitions.
/// </para>
/// </remarks>
public readonly record struct RepeatCount : ISpanParsable<RepeatCount>, ISpanFormattable, IUtf8SpanFormattable
{
    /// <summary>The largest count in thousandths of a repetition, 1,000,000,000 (FR-ANI-804).</summary>
    public const uint MaxThousandths = 1_000_000_000;

    /// <summary>The largest count of repetitions, 1,000,000 (FR-ANI-804).</summary>
    public const double MaxCount = 1_000_000;

    // The thousandths of a repetition, or -1 for indefinite. The default value is 0.
    private readonly long _thousandths;

    private RepeatCount(long thousandths)
    {
        _thousandths = thousandths;
    }

    /// <summary>Gets the indefinite count, the file text <c>indefinite</c>.</summary>
    public static RepeatCount Indefinite => new(-1);

    /// <summary>Gets a count of exactly one repetition, 1000 thousandths, the default of a time node.</summary>
    public static RepeatCount One => new(1000);

    /// <summary>Gets a value that tells whether the count is indefinite.</summary>
    public bool IsIndefinite => _thousandths < 0;

    /// <summary>Gets the count in thousandths of a repetition, the value of the file, or <see langword="null"/> when the count is indefinite.</summary>
    public uint? Thousandths => _thousandths < 0 ? null : (uint)_thousandths;

    /// <summary>Gets the count of repetitions (2.5 for 2500 thousandths), or <see langword="null"/> when the count is indefinite.</summary>
    public double? Count => _thousandths < 0 ? null : _thousandths / 1000.0;

    /// <summary>Creates a count from thousandths of a repetition, the unit of the file.</summary>
    /// <param name="thousandths">The count in thousandths, 0 to <see cref="MaxThousandths"/>.</param>
    /// <returns>The count.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="thousandths"/> is above <see cref="MaxThousandths"/> (FR-ANI-804).</exception>
    public static RepeatCount FromThousandths(uint thousandths)
    {
        if (thousandths > MaxThousandths)
        {
            throw new ArgumentOutOfRangeException(nameof(thousandths), thousandths, "A repeat count cannot exceed 1,000,000 repetitions (1,000,000,000 thousandths).");
        }

        return new RepeatCount(thousandths);
    }

    /// <summary>Creates a count from a number of repetitions, rounded to the nearest thousandth with ties away from zero.</summary>
    /// <param name="count">The repetitions, 0 to <see cref="MaxCount"/>; 2.5 is 2500 thousandths.</param>
    /// <returns>The count.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="count"/> is NaN, negative or above <see cref="MaxCount"/> (FR-ANI-804).</exception>
    public static RepeatCount FromCount(double count)
    {
        // The comparison is false for NaN. The decimal conversion keeps 15 significant digits, so a count that came from whole
        // thousandths (at most 10 digits) returns to the same thousandths, and the rounding of the input is decimal, not binary.
        if (!(count >= 0 && count <= MaxCount))
        {
            throw new ArgumentOutOfRangeException(nameof(count), count, "A repeat count must be from 0 to 1,000,000 repetitions.");
        }

        decimal thousandths = Math.Round((decimal)count * 1000m, MidpointRounding.AwayFromZero);
        return new RepeatCount((long)thousandths);
    }

    /// <summary>Parses the file text of a repeat count.</summary>
    /// <param name="s">The text: <c>indefinite</c> or the thousandths of a repetition as unsigned decimal digits, for example <c>"2500"</c>.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a repeat count or is above <see cref="MaxThousandths"/>.</exception>
    public static RepeatCount Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return Parse(s.AsSpan(), provider);
    }

    /// <summary>Parses the file text of a repeat count.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <returns>The count.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a repeat count or is above <see cref="MaxThousandths"/>.</exception>
    public static RepeatCount Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        TimingText.Failure failure = TimingText.TryParse(s, MaxThousandths, out bool indefinite, out uint value);
        if (failure != TimingText.Failure.None)
        {
            throw TimingText.CreateException(s, nameof(RepeatCount), failure, "1,000,000,000 thousandths of a repetition");
        }

        return indefinite ? Indefinite : new RepeatCount(value);
    }

    /// <summary>Tries to parse the file text of a repeat count.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The count, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a repeat count not above <see cref="MaxThousandths"/>.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out RepeatCount result)
    {
        if (s is null)
        {
            result = default;
            return false;
        }

        return TryParse(s.AsSpan(), provider, out result);
    }

    /// <summary>Tries to parse the file text of a repeat count.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored: parsing never depends on a culture.</param>
    /// <param name="result">The count, or <c>default</c> when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a repeat count not above <see cref="MaxThousandths"/>.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out RepeatCount result)
    {
        if (TimingText.TryParse(s, MaxThousandths, out bool indefinite, out uint value) != TimingText.Failure.None)
        {
            result = default;
            return false;
        }

        result = indefinite ? Indefinite : new RepeatCount(value);
        return true;
    }

    /// <summary>Returns the file text of the count: the thousandths of a repetition as decimal digits, or <c>indefinite</c>.</summary>
    /// <returns>The text, independent of the current culture.</returns>
    public override string ToString()
    {
        return TimingText.ToText(IsIndefinite, (uint)Math.Max(_thousandths, 0));
    }

    /// <summary>Returns the file text of the count.</summary>
    /// <param name="format"><see langword="null"/>, an empty string or <c>G</c>, the only form.</param>
    /// <param name="formatProvider">Ignored: the text never depends on a culture.</param>
    /// <returns>The text.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public string ToString(string? format, IFormatProvider? formatProvider)
    {
        TimingText.CheckFormat(format, nameof(RepeatCount));
        return ToString();
    }

    /// <summary>Tries to write the file text of the count as UTF-16.</summary>
    /// <param name="destination">The span that receives the text.</param>
    /// <param name="charsWritten">The number of characters written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<char> destination, out int charsWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(RepeatCount));
        return TimingText.TryFormat(destination, IsIndefinite, (uint)Math.Max(_thousandths, 0), out charsWritten);
    }

    /// <summary>Tries to write the file text of the count as UTF-8.</summary>
    /// <param name="utf8Destination">The span that receives the text.</param>
    /// <param name="bytesWritten">The number of bytes written, or zero when the text does not fit.</param>
    /// <param name="format">The format string: empty or <c>G</c>.</param>
    /// <param name="provider">Ignored: the text never depends on a culture.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="utf8Destination"/>.</returns>
    /// <exception cref="FormatException"><paramref name="format"/> is not supported.</exception>
    public bool TryFormat(Span<byte> utf8Destination, out int bytesWritten, ReadOnlySpan<char> format, IFormatProvider? provider)
    {
        TimingText.CheckFormat(format, nameof(RepeatCount));
        return TimingText.TryFormat(utf8Destination, IsIndefinite, (uint)Math.Max(_thousandths, 0), out bytesWritten);
    }
}
