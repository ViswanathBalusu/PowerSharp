// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.ComponentModel;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// The only number formatting that readers and writers use (FR-CORE-300): culture-independent, allocation-free
/// and identical with <c>InvariantGlobalization</c> on and off (FR-CORE-306). Every <c>TryFormat</c> overload has
/// a form for UTF-16 (<see cref="Span{T}"/> of <see cref="char"/>) and one for UTF-8 (<see cref="Span{T}"/> of
/// <see cref="byte"/>) that write the same ASCII characters (FR-CORE-305).
/// </summary>
/// <remarks>
/// <para>
/// Integers are written with ASCII digits, U+002D for negative values, no plus sign, no leading zeros and no group
/// separators (FR-CORE-301). The overloads for <see cref="decimal"/> are in the same type and follow
/// FR-CORE-303.
/// </para>
/// <para>
/// Every overload returns <see langword="false"/> and sets <c>written</c> to zero, without writing to the
/// destination, when the destination is too small for the whole text; it never writes a partial value.
/// </para>
/// </remarks>
[EditorBrowsable(EditorBrowsableState.Advanced)]
public static partial class InvariantFormat
{
    /// <summary>The length of the longest text of a 64-bit integer: "-9223372036854775808".</summary>
    internal const int MaxInt64Length = 20;

    /// <summary>Formats a 32-bit integer as UTF-16 text (FR-CORE-301).</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormat(int value, Span<char> destination, out int written)
    {
        return TryFormat((long)value, destination, out written);
    }

    /// <summary>Formats a 32-bit integer as UTF-8 text (FR-CORE-301).</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormat(int value, Span<byte> destination, out int written)
    {
        return TryFormat((long)value, destination, out written);
    }

    /// <summary>Formats a 64-bit integer as UTF-16 text (FR-CORE-301).</summary>
    /// <param name="value">The value to format. <see cref="long.MinValue"/> is supported.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of characters written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormat(long value, Span<char> destination, out int written)
    {
        Span<byte> text = stackalloc byte[MaxInt64Length];
        int length = FormatInt64(value, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Formats a 64-bit integer as UTF-8 text (FR-CORE-301).</summary>
    /// <param name="value">The value to format. <see cref="long.MinValue"/> is supported.</param>
    /// <param name="destination">The span that receives the digits. It is not written to when it is too small.</param>
    /// <param name="written">The number of bytes written, or zero when the method returns <see langword="false"/>.</param>
    /// <returns><see langword="true"/> when the whole text fit into <paramref name="destination"/>.</returns>
    public static bool TryFormat(long value, Span<byte> destination, out int written)
    {
        Span<byte> text = stackalloc byte[MaxInt64Length];
        int length = FormatInt64(value, text);
        return TryCopyAscii(text.Slice(0, length), destination, out written);
    }

    /// <summary>Writes the ASCII text of <paramref name="value"/> to the start of <paramref name="buffer"/>.</summary>
    /// <param name="value">The value to format.</param>
    /// <param name="buffer">A buffer of at least <see cref="MaxInt64Length"/> bytes.</param>
    /// <returns>The number of bytes written.</returns>
    internal static int FormatInt64(long value, Span<byte> buffer)
    {
        // The magnitude is computed in unsigned arithmetic so that long.MinValue needs no special case.
        ulong magnitude = value < 0 ? 0UL - (ulong)value : (ulong)value;
        int digitCount = CountDigits(magnitude);
        int start = 0;
        if (value < 0)
        {
            buffer[0] = (byte)'-';
            start = 1;
        }

        int end = start + digitCount;
        for (int i = end - 1; i >= start; i--)
        {
            ulong quotient = magnitude / 10;
            buffer[i] = (byte)('0' + (int)(magnitude - (quotient * 10)));
            magnitude = quotient;
        }

        return end;
    }

    /// <summary>Counts the decimal digits of <paramref name="magnitude"/>; zero has one digit.</summary>
    /// <param name="magnitude">The unsigned value.</param>
    /// <returns>A number from 1 to 20.</returns>
    internal static int CountDigits(ulong magnitude)
    {
        int count = 1;
        while (magnitude >= 10)
        {
            magnitude /= 10;
            count++;
        }

        return count;
    }

    /// <summary>Copies ASCII bytes to a UTF-16 destination as characters, all or nothing.</summary>
    /// <param name="text">The ASCII text.</param>
    /// <param name="destination">The destination.</param>
    /// <param name="written">The number of characters written, or zero when the destination is too small.</param>
    /// <returns><see langword="true"/> when the text fit.</returns>
    internal static bool TryCopyAscii(ReadOnlySpan<byte> text, Span<char> destination, out int written)
    {
        if (text.Length > destination.Length)
        {
            written = 0;
            return false;
        }

        for (int i = 0; i < text.Length; i++)
        {
            destination[i] = (char)text[i];
        }

        written = text.Length;
        return true;
    }

    /// <summary>Copies ASCII bytes to a UTF-8 destination, all or nothing.</summary>
    /// <param name="text">The ASCII text.</param>
    /// <param name="destination">The destination.</param>
    /// <param name="written">The number of bytes written, or zero when the destination is too small.</param>
    /// <returns><see langword="true"/> when the text fit.</returns>
    internal static bool TryCopyAscii(ReadOnlySpan<byte> text, Span<byte> destination, out int written)
    {
        if (text.Length > destination.Length)
        {
            written = 0;
            return false;
        }

        text.CopyTo(destination);
        written = text.Length;
        return true;
    }
}
