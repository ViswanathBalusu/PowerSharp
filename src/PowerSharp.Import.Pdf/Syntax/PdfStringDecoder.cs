// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// Decodes the content of literal strings, hexadecimal strings and names that <see cref="PdfLexer"/> returns undecoded (ISO 32000-2 sections 7.3.4.2,
/// 7.3.4.3 and 7.3.5, spec 31 FR-IMP-022 to FR-IMP-024).
/// </summary>
/// <remarks>
/// <para>
/// Each decoder has the same shape: it reads the content bytes of a token (<see cref="PdfLexer.GetContent(in PdfToken)"/>), writes as many decoded bytes as fit
/// in the destination span, and returns the length that the whole decoding has. A call with an empty destination therefore measures the string, so a caller
/// checks <see cref="PdfImportLimits.MaxStringBytes"/> and allocates exactly once; the overloads that take a <see cref="PdfImportLimits"/> and a
/// <see cref="LimitGuard"/> do that and return the bytes. The decoded form is never longer than the content, so nothing here allocates more than the
/// content is long. Damaged input is tolerated and never read past its end.
/// </para>
/// <para>
/// Literal strings: the escapes <c>\n \r \t \b \f \( \) \\</c>, one to three octal digits (the value is taken modulo 256), a backslash before an end of line
/// as a line continuation that produces nothing, a backslash before any other byte as that byte alone (section 7.3.4.2 says the backslash is ignored; a
/// backslash at the very end is ignored too), and an unescaped CR LF or CR as LF. Hexadecimal strings: white space is ignored and an odd final digit is read
/// as followed by 0; a byte that is neither a digit nor white space is skipped and reported as PS3104. Names: <c>#xx</c> is the byte with that hexadecimal
/// value; a <c>#</c> that is not followed by two hexadecimal digits stays a literal <c>#</c> and is reported as PS3104, and so is <c>#00</c>, which section
/// 7.3.5 forbids but which decodes to a zero byte.
/// </para>
/// </remarks>
internal static class PdfStringDecoder
{
    /// <summary>Decodes the content of a literal string (section 7.3.4.2).</summary>
    /// <param name="content">The bytes between the outer parentheses, escapes included.</param>
    /// <param name="destination">Receives the decoded bytes; a span that is too short receives the first bytes only. It may be empty, to measure.</param>
    /// <returns>The number of bytes of the whole decoded string, which can be more than <paramref name="destination"/> holds.</returns>
    public static int DecodeLiteral(ReadOnlySpan<byte> content, Span<byte> destination)
    {
        int total = 0;
        while (!content.IsEmpty)
        {
            // Everything up to the next backslash or carriage return is ordinary, including a lone line feed.
            int run = content.IndexOfAny((byte)'\\', (byte)'\r');
            if (run < 0)
            {
                run = content.Length;
            }

            total = Append(content.Slice(0, run), destination, total);
            content = content.Slice(run);
            if (content.IsEmpty)
            {
                break;
            }

            if (content[0] == (byte)'\r')
            {
                // An unescaped CR LF or CR is read as LF.
                content = content.Slice(content.Length > 1 && content[1] == (byte)'\n' ? 2 : 1);
                total = Append((byte)'\n', destination, total);
                continue;
            }

            // A backslash. At the very end of the content there is nothing to escape; the backslash is ignored.
            if (content.Length == 1)
            {
                break;
            }

            byte escaped = content[1];
            int consumed = 2;
            byte value;
            switch (escaped)
            {
                case (byte)'n':
                    value = (byte)'\n';
                    break;
                case (byte)'r':
                    value = (byte)'\r';
                    break;
                case (byte)'t':
                    value = (byte)'\t';
                    break;
                case (byte)'b':
                    value = (byte)'\b';
                    break;
                case (byte)'f':
                    value = (byte)'\f';
                    break;
                case (byte)'\r':
                    // A line continuation: the end of line (CR, LF or CR LF) is not part of the string.
                    content = content.Slice(content.Length > 2 && content[2] == (byte)'\n' ? 3 : 2);
                    continue;
                case (byte)'\n':
                    content = content.Slice(2);
                    continue;
                case >= (byte)'0' and <= (byte)'7':
                    int octal = escaped - (byte)'0';
                    while (consumed < 4 && consumed < content.Length && content[consumed] is >= (byte)'0' and <= (byte)'7')
                    {
                        octal = (octal * 8) + (content[consumed] - (byte)'0');
                        consumed++;
                    }

                    value = (byte)(octal & 0xFF);
                    break;
                default:
                    // The parentheses and the backslash, and any other byte: the byte itself.
                    value = escaped;
                    break;
            }

            total = Append(value, destination, total);
            content = content.Slice(consumed);
        }

        return total;
    }

    /// <summary>Decodes the content of a hexadecimal string (section 7.3.4.3).</summary>
    /// <param name="content">The bytes between the angle brackets.</param>
    /// <param name="destination">Receives the decoded bytes; a span that is too short receives the first bytes only. It may be empty, to measure.</param>
    /// <param name="recovered"><see langword="true"/> when the content had a byte that is neither a hexadecimal digit nor white space, which was skipped.</param>
    /// <returns>The number of bytes of the whole decoded string, which can be more than <paramref name="destination"/> holds.</returns>
    public static int DecodeHex(ReadOnlySpan<byte> content, Span<byte> destination, out bool recovered)
    {
        recovered = false;
        int total = 0;
        int high = -1;
        for (int i = 0; i < content.Length; i++)
        {
            byte current = content[i];
            int digit = HexValue(current);
            if (digit < 0)
            {
                if (!PdfLexer.IsWhiteSpace(current))
                {
                    recovered = true;
                }

                continue;
            }

            if (high < 0)
            {
                high = digit;
            }
            else
            {
                total = Append((byte)((high << 4) | digit), destination, total);
                high = -1;
            }
        }

        if (high >= 0)
        {
            // An odd number of digits: the last one is followed by 0.
            total = Append((byte)(high << 4), destination, total);
        }

        return total;
    }

    /// <summary>Decodes the content of a name (section 7.3.5), that is the bytes after the solidus.</summary>
    /// <param name="content">The content of a name token.</param>
    /// <param name="destination">Receives the decoded bytes; a span that is too short receives the first bytes only. It may be empty, to measure.</param>
    /// <param name="recovered"><see langword="true"/> when the content had a <c>#</c> without two hexadecimal digits after it, or the escape <c>#00</c>.</param>
    /// <returns>The number of bytes of the whole decoded name, which can be more than <paramref name="destination"/> holds.</returns>
    public static int DecodeName(ReadOnlySpan<byte> content, Span<byte> destination, out bool recovered)
    {
        recovered = false;
        int total = 0;
        while (!content.IsEmpty)
        {
            int run = content.IndexOf((byte)'#');
            if (run < 0)
            {
                run = content.Length;
            }

            total = Append(content.Slice(0, run), destination, total);
            content = content.Slice(run);
            if (content.IsEmpty)
            {
                break;
            }

            int high = content.Length > 2 ? HexValue(content[1]) : -1;
            int low = high >= 0 ? HexValue(content[2]) : -1;
            if (low < 0)
            {
                // A number sign that does not start an escape stays what it is.
                recovered = true;
                total = Append((byte)'#', destination, total);
                content = content.Slice(1);
                continue;
            }

            byte value = (byte)((high << 4) | low);
            recovered |= value == 0;
            total = Append(value, destination, total);
            content = content.Slice(3);
        }

        return total;
    }

    /// <summary>
    /// Decodes the content of a literal string into a new array, within <see cref="PdfImportLimits.MaxStringBytes"/>: a longer string is cut to the limit
    /// and PS3119 is reported through <paramref name="guard"/>.
    /// </summary>
    /// <param name="content">The bytes between the outer parentheses, escapes included.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="guard">The guard that checks the limit and receives the diagnostic.</param>
    /// <returns>The decoded bytes.</returns>
    public static byte[] DecodeLiteral(ReadOnlySpan<byte> content, PdfImportLimits limits, LimitGuard guard)
    {
        int length = LimitedLength(DecodeLiteral(content, default), limits, guard);
        if (length == 0)
        {
            return [];
        }

        byte[] bytes = new byte[length];
        DecodeLiteral(content, bytes);
        return bytes;
    }

    /// <summary>
    /// Decodes the content of a hexadecimal string into a new array, within <see cref="PdfImportLimits.MaxStringBytes"/>: a longer string is cut to the limit
    /// and PS3119 is reported through <paramref name="guard"/>. A byte that is not a digit is reported as PS3104 to the aggregator of the guard.
    /// </summary>
    /// <param name="content">The bytes between the angle brackets.</param>
    /// <param name="limits">The limits of the import.</param>
    /// <param name="guard">The guard that checks the limit and receives the diagnostic.</param>
    /// <returns>The decoded bytes.</returns>
    public static byte[] DecodeHex(ReadOnlySpan<byte> content, PdfImportLimits limits, LimitGuard guard)
    {
        int length = LimitedLength(DecodeHex(content, default, out bool recovered), limits, guard);
        if (recovered)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        if (length == 0)
        {
            return [];
        }

        byte[] bytes = new byte[length];
        DecodeHex(content, bytes, out _);
        return bytes;
    }

    // Checks the measured length against MaxStringBytes before anything is allocated (FR-IMP-003); a longer string is cut to the limit.
    private static int LimitedLength(int length, PdfImportLimits limits, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(limits);
        ArgumentNullException.ThrowIfNull(guard);
        if (guard.Check(limits[PdfLimitKind.MaxStringBytes], length) == LimitDecision.Clamp)
        {
            return (int)Math.Min(limits.MaxStringBytes, length);
        }

        return length;
    }

    private static int Append(ReadOnlySpan<byte> run, Span<byte> destination, int total)
    {
        int room = destination.Length - total;
        if (room > 0 && !run.IsEmpty)
        {
            run.Slice(0, Math.Min(room, run.Length)).CopyTo(destination.Slice(total));
        }

        return total + run.Length;
    }

    private static int Append(byte value, Span<byte> destination, int total)
    {
        if (total < destination.Length)
        {
            destination[total] = value;
        }

        return total + 1;
    }

    private static int HexValue(byte value)
    {
        return value switch
        {
            >= (byte)'0' and <= (byte)'9' => value - (byte)'0',
            >= (byte)'A' and <= (byte)'F' => value - (byte)'A' + 10,
            >= (byte)'a' and <= (byte)'f' => value - (byte)'a' + 10,
            _ => -1,
        };
    }
}
