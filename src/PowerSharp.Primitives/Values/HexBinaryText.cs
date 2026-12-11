// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;

namespace PowerSharp.Primitives.Values;

/// <summary>
/// Decodes <c>xsd:hexBinary</c> text into caller buffers without building a string (FR-CORE-284). Hexadecimal digits are
/// accepted in either case and XML whitespace (U+0020, U+0009, U+000D, U+000A) between them is skipped, also between the
/// two digits of a byte. Content that arrives in pieces uses <see cref="HexBinaryDecoder"/>.
/// </summary>
/// <remarks>Invalid input is reported as <see cref="OperationStatus.InvalidData"/>; a reader reports it as PS0410.</remarks>
public static class HexBinaryText
{
    /// <summary>Gets the number of bytes that text of a given length can decode to at most.</summary>
    /// <param name="encodedLength">The number of UTF-16 code units or UTF-8 bytes of the text, whitespace included.</param>
    /// <returns>The size of a buffer that always suffices for text of that length.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="encodedLength"/> is negative.</exception>
    public static int GetMaxDecodedLength(int encodedLength)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(encodedLength);
        return encodedLength / 2;
    }

    /// <summary>Decodes a complete <c>xsd:hexBinary</c> text.</summary>
    /// <param name="source">The text. It must be complete: it has an even number of digits.</param>
    /// <param name="destination">The span that receives the bytes. <see cref="GetMaxDecodedLength"/> gives a size that always suffices.</param>
    /// <param name="bytesWritten">The number of bytes written, also when the status is not <see cref="OperationStatus.Done"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>, <see cref="OperationStatus.DestinationTooSmall"/> or
    /// <see cref="OperationStatus.InvalidData"/> (a character that is not a digit, or an odd number of digits).
    /// Empty text and text of only whitespace decode to zero bytes.
    /// </returns>
    public static OperationStatus Decode(ReadOnlySpan<char> source, Span<byte> destination, out int bytesWritten)
    {
        var decoder = default(HexBinaryDecoder);
        return decoder.Decode(source, destination, true, out _, out bytesWritten);
    }

    /// <summary>Decodes a complete <c>xsd:hexBinary</c> text in UTF-8.</summary>
    /// <param name="source">The text. It must be complete: it has an even number of digits.</param>
    /// <param name="destination">The span that receives the bytes. <see cref="GetMaxDecodedLength"/> gives a size that always suffices.</param>
    /// <param name="bytesWritten">The number of bytes written, also when the status is not <see cref="OperationStatus.Done"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>, <see cref="OperationStatus.DestinationTooSmall"/> or
    /// <see cref="OperationStatus.InvalidData"/> (a byte that is not a digit, or an odd number of digits).
    /// Empty text and text of only whitespace decode to zero bytes.
    /// </returns>
    public static OperationStatus Decode(ReadOnlySpan<byte> source, Span<byte> destination, out int bytesWritten)
    {
        var decoder = default(HexBinaryDecoder);
        return decoder.Decode(source, destination, true, out _, out bytesWritten);
    }
}

/// <summary>
/// A streaming <c>xsd:hexBinary</c> decoder (FR-CORE-284). It accepts the text in pieces of any size, also pieces that
/// end between the two digits of a byte, and writes the bytes into buffers of the caller. The default value is a decoder
/// at the start of a text.
/// </summary>
/// <remarks>
/// This is a mutable value type that holds the state between calls. Keep it in a local variable or a field that is not
/// <see langword="readonly"/> and do not copy it between calls. A decoder that reported <see cref="OperationStatus.InvalidData"/>
/// is not usable any more.
/// </remarks>
public struct HexBinaryDecoder
{
    private bool _hasHighNibble;
    private int _highNibble;

    /// <summary>Gets a value that tells whether the text consumed so far has a whole number of bytes. It is true for a decoder that has consumed nothing.</summary>
    public readonly bool IsComplete => !_hasHighNibble;

    /// <summary>Decodes the next piece of a UTF-16 text.</summary>
    /// <param name="source">The piece. Whitespace is skipped.</param>
    /// <param name="destination">The span that receives the bytes of this call.</param>
    /// <param name="isFinalBlock"><see langword="true"/> when no more text follows, so that a lone digit is an error.</param>
    /// <param name="charsConsumed">The number of characters of <paramref name="source"/> that were taken: all of them for <see cref="OperationStatus.Done"/>, the index of the offending character for <see cref="OperationStatus.InvalidData"/>.</param>
    /// <param name="bytesWritten">The number of bytes written to <paramref name="destination"/>.</param>
    /// <returns>
    /// <see cref="OperationStatus.Done"/>: the whole piece was consumed (and, for the final block, the text is complete).
    /// <see cref="OperationStatus.DestinationTooSmall"/>: <paramref name="destination"/> is full; call again with the rest of the source and a new destination.
    /// <see cref="OperationStatus.InvalidData"/>: a character that is not a hexadecimal digit or, for the final block, an odd number of digits.
    /// </returns>
    public OperationStatus Decode(ReadOnlySpan<char> source, Span<byte> destination, bool isFinalBlock, out int charsConsumed, out int bytesWritten)
    {
        int written = 0;
        for (int i = 0; i < source.Length; i++)
        {
            Step step = Accept(source[i], destination, ref written);
            if (step != Step.Accepted)
            {
                charsConsumed = i;
                bytesWritten = written;
                return step == Step.DestinationFull ? OperationStatus.DestinationTooSmall : OperationStatus.InvalidData;
            }
        }

        charsConsumed = source.Length;
        bytesWritten = written;
        return isFinalBlock && !IsComplete ? OperationStatus.InvalidData : OperationStatus.Done;
    }

    /// <summary>Decodes the next piece of a UTF-8 text.</summary>
    /// <param name="source">The piece. Whitespace is skipped.</param>
    /// <param name="destination">The span that receives the bytes of this call.</param>
    /// <param name="isFinalBlock"><see langword="true"/> when no more text follows, so that a lone digit is an error.</param>
    /// <param name="bytesConsumed">The number of bytes of <paramref name="source"/> that were taken: all of them for <see cref="OperationStatus.Done"/>, the index of the offending byte for <see cref="OperationStatus.InvalidData"/>.</param>
    /// <param name="bytesWritten">The number of bytes written to <paramref name="destination"/>.</param>
    /// <returns>See <see cref="Decode(ReadOnlySpan{char}, Span{byte}, bool, out int, out int)"/>.</returns>
    public OperationStatus Decode(ReadOnlySpan<byte> source, Span<byte> destination, bool isFinalBlock, out int bytesConsumed, out int bytesWritten)
    {
        int written = 0;
        for (int i = 0; i < source.Length; i++)
        {
            Step step = Accept(source[i], destination, ref written);
            if (step != Step.Accepted)
            {
                bytesConsumed = i;
                bytesWritten = written;
                return step == Step.DestinationFull ? OperationStatus.DestinationTooSmall : OperationStatus.InvalidData;
            }
        }

        bytesConsumed = source.Length;
        bytesWritten = written;
        return isFinalBlock && !IsComplete ? OperationStatus.InvalidData : OperationStatus.Done;
    }

    private static int DigitValue(int c)
    {
        if (c >= '0' && c <= '9')
        {
            return c - '0';
        }

        if (c >= 'A' && c <= 'F')
        {
            return c - 'A' + 10;
        }

        return c >= 'a' && c <= 'f' ? c - 'a' + 10 : -1;
    }

    private Step Accept(int c, Span<byte> destination, ref int written)
    {
        if (c == ' ' || c == '\t' || c == '\r' || c == '\n')
        {
            return Step.Accepted;
        }

        int digit = DigitValue(c);
        if (digit < 0)
        {
            return Step.Invalid;
        }

        if (!_hasHighNibble)
        {
            _highNibble = digit;
            _hasHighNibble = true;
            return Step.Accepted;
        }

        if (written >= destination.Length)
        {
            return Step.DestinationFull;
        }

        destination[written++] = (byte)((_highNibble << 4) | digit);
        _hasHighNibble = false;
        return Step.Accepted;
    }

    private enum Step
    {
        Accepted,
        DestinationFull,
        Invalid,
    }
}
