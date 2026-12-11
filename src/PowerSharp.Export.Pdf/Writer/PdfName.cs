// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers;
using System.Text.Unicode;

namespace PowerSharp.Export.Pdf.Writer;

/// <summary>
/// Writes PDF name objects (ISO 32000-2 section 7.3.5): a solidus followed by the bytes of the name, with every byte outside
/// <c>0x21</c> to <c>0x7E</c> and every delimiter or <c>#</c> written as <c>#hh</c> (uppercase hexadecimal), and at most
/// <see cref="MaxLength"/> bytes before the escaping (spec 27 FR-PDF-031, ISO 32000-2 Annex C.2).
/// </summary>
/// <remarks>A name that is not already bytes is the UTF-8 encoding of the text (ISO 32000-2 section 7.3.5). The empty name <c>/</c> is valid. A zero byte is not allowed in a name.</remarks>
internal static class PdfName
{
    /// <summary>The largest number of bytes of a name before the escaping is applied (ISO 32000-2 Table C.1).</summary>
    public const int MaxLength = 127;

    /// <summary>The most bytes that <see cref="Write(IBufferWriter{byte}, ReadOnlySpan{byte})"/> writes for one name: the solidus and three bytes per name byte.</summary>
    public const int MaxEncodedLength = 1 + (3 * MaxLength);

    private const string HexDigits = "0123456789ABCDEF";

    /// <summary>Writes a name from text; the text is encoded as UTF-8 first.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="name">The text of the name, without the solidus; at most <see cref="MaxLength"/> UTF-8 bytes.</param>
    /// <exception cref="ArgumentException">The text is not valid UTF-16, contains U+0000, or is longer than <see cref="MaxLength"/> bytes in UTF-8.</exception>
    public static void Write(IBufferWriter<byte> output, ReadOnlySpan<char> name)
    {
        ArgumentNullException.ThrowIfNull(output);
        Span<byte> utf8 = stackalloc byte[MaxLength];
        int length = Encode(name, utf8);
        Write(output, utf8[..length]);
    }

    /// <summary>Writes a name from its bytes.</summary>
    /// <param name="output">The destination.</param>
    /// <param name="name">The bytes of the name, without the solidus; at most <see cref="MaxLength"/> bytes and no zero byte.</param>
    /// <exception cref="ArgumentException">The name is longer than <see cref="MaxLength"/> bytes or contains a zero byte.</exception>
    public static void Write(IBufferWriter<byte> output, ReadOnlySpan<byte> name)
    {
        ArgumentNullException.ThrowIfNull(output);
        Validate(name);
        Span<byte> destination = output.GetSpan(1 + (3 * name.Length));
        int written = EncodeUnchecked(name, destination);
        output.Advance(written);
    }

    /// <summary>Gets the number of bytes that <see cref="Write(IBufferWriter{byte}, ReadOnlySpan{byte})"/> writes for a name.</summary>
    /// <param name="name">The bytes of the name, without the solidus.</param>
    /// <returns>The length including the solidus and the <c>#hh</c> escapes.</returns>
    /// <exception cref="ArgumentException">The name is longer than <see cref="MaxLength"/> bytes or contains a zero byte.</exception>
    public static int EncodedLength(ReadOnlySpan<byte> name)
    {
        Validate(name);
        int length = 1;
        foreach (byte value in name)
        {
            length += NeedsEscape(value) ? 3 : 1;
        }

        return length;
    }

    /// <summary>Gets the UTF-8 bytes of a name given as text, the form that <see cref="Write(IBufferWriter{byte}, ReadOnlySpan{char})"/> escapes.</summary>
    /// <param name="name">The text of the name.</param>
    /// <param name="utf8">Receives the bytes; at least <see cref="MaxLength"/> bytes long.</param>
    /// <returns>The number of bytes written.</returns>
    /// <exception cref="ArgumentException">The text is not valid UTF-16, contains U+0000, is longer than <see cref="MaxLength"/> bytes in UTF-8, or <paramref name="utf8"/> is too short.</exception>
    public static int Encode(ReadOnlySpan<char> name, Span<byte> utf8)
    {
        if (utf8.Length < MaxLength)
        {
            throw new ArgumentException("The destination must hold at least 127 bytes.", nameof(utf8));
        }

        // A name of more than 127 bytes needs more than 127 bytes of room even when UTF-8 stops at the destination end, so one more byte is
        // encoded to tell "exactly 127" from "too long" without allocating.
        Span<byte> probe = stackalloc byte[MaxLength + 4];
        OperationStatus status = Utf8.FromUtf16(name, probe, out int read, out int written, replaceInvalidSequences: false, isFinalBlock: true);
        if (status == OperationStatus.InvalidData)
        {
            throw new ArgumentException("A PDF name must be valid Unicode text.", nameof(name));
        }

        if (status == OperationStatus.DestinationTooSmall || written > MaxLength || read != name.Length)
        {
            throw new ArgumentException("A PDF name must not exceed 127 bytes in UTF-8.", nameof(name));
        }

        probe[..written].CopyTo(utf8);
        Validate(utf8[..written]);
        return written;
    }

    private static void Validate(ReadOnlySpan<byte> name)
    {
        if (name.Length > MaxLength)
        {
            throw new ArgumentException("A PDF name must not exceed 127 bytes.", nameof(name));
        }

        if (name.Contains((byte)0))
        {
            throw new ArgumentException("A PDF name must not contain a zero byte.", nameof(name));
        }
    }

    private static int EncodeUnchecked(ReadOnlySpan<byte> name, Span<byte> destination)
    {
        int position = 0;
        destination[position++] = (byte)'/';
        foreach (byte value in name)
        {
            if (NeedsEscape(value))
            {
                destination[position++] = (byte)'#';
                destination[position++] = (byte)HexDigits[value >> 4];
                destination[position++] = (byte)HexDigits[value & 0xF];
            }
            else
            {
                destination[position++] = value;
            }
        }

        return position;
    }

    private static bool NeedsEscape(byte value)
    {
        if (value is < 0x21 or > 0x7E)
        {
            return true;
        }

        return value is (byte)'#' or (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    }
}
