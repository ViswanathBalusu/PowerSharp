// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.AgentInterface;

/// <summary>
/// The text range at the end of an element ref, <c>@start..end</c> (spec 38 section 4.1, production <c>range</c>): UTF-16 offsets within
/// the addressed text, start inclusive and end exclusive.
/// </summary>
/// <remarks>
/// The syntax only requires <c>0 &lt;= Start &lt;= End</c>; whether the range fits the addressed text and does not split a surrogate pair
/// is checked when the ref is resolved (FR-AIX-103). An empty range (<c>@4..4</c>) is a caret position.
/// </remarks>
public readonly struct RefRange : IEquatable<RefRange>
{
    /// <summary>Creates a range.</summary>
    /// <param name="start">The first UTF-16 offset, inclusive.</param>
    /// <param name="end">The UTF-16 offset after the last character, exclusive.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="start"/> is negative or <paramref name="end"/> is less than it.</exception>
    public RefRange(int start, int end)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(start);
        ArgumentOutOfRangeException.ThrowIfLessThan(end, start);
        Start = start;
        End = end;
    }

    /// <summary>Gets the first UTF-16 offset, inclusive.</summary>
    public int Start { get; }

    /// <summary>Gets the UTF-16 offset after the last character, exclusive.</summary>
    public int End { get; }

    /// <summary>Gets the number of UTF-16 code units in the range.</summary>
    public int Length => End - Start;

    /// <summary>Tells whether two ranges are equal.</summary>
    /// <param name="left">The left range.</param>
    /// <param name="right">The right range.</param>
    /// <returns><see langword="true"/> when start and end are equal.</returns>
    public static bool operator ==(RefRange left, RefRange right)
    {
        return left.Equals(right);
    }

    /// <summary>Tells whether two ranges differ.</summary>
    /// <param name="left">The left range.</param>
    /// <param name="right">The right range.</param>
    /// <returns><see langword="true"/> when start or end differ.</returns>
    public static bool operator !=(RefRange left, RefRange right)
    {
        return !left.Equals(right);
    }

    /// <summary>Tells whether this range equals another.</summary>
    /// <param name="other">The other range.</param>
    /// <returns><see langword="true"/> when start and end are equal.</returns>
    public bool Equals(RefRange other)
    {
        return Start == other.Start && End == other.End;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is RefRange other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Start, End);
    }

    /// <summary>Returns the canonical text of the range as it ends a ref, for example <c>@10..25</c>.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return string.Create(FormattedLength, this, static (span, range) => range.WriteTo(span));
    }

    /// <summary>Gets the length of the canonical text including the leading <c>@</c>.</summary>
    internal int FormattedLength => 3 + RefGrammar.DigitCount((uint)Start) + RefGrammar.DigitCount((uint)End);

    /// <summary>Writes the canonical text including the leading <c>@</c>.</summary>
    /// <param name="destination">The span, at least <see cref="FormattedLength"/> long.</param>
    /// <returns>The number of characters written.</returns>
    internal int WriteTo(Span<char> destination)
    {
        destination[0] = '@';
        int written = 1 + RefGrammar.WriteDigits(destination[1..], (uint)Start);
        destination[written++] = '.';
        destination[written++] = '.';
        written += RefGrammar.WriteDigits(destination[written..], (uint)End);
        return written;
    }
}
