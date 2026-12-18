// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;

namespace PowerSharp.Import.Pdf.Syntax;

/// <summary>
/// The byte lexer of PDF syntax (ISO 32000-2 section 7.2, spec 31 FR-IMP-020, FR-IMP-021): it splits a <see cref="ReadOnlySpan{T}"/> of bytes into
/// <see cref="PdfToken"/> values without allocating for any of them.
/// </summary>
/// <remarks>
/// <para>
/// The lexer knows the six white-space characters (NUL, HT, LF, FF, CR, SP), the ten delimiters (<c>( ) &lt; &gt; [ ] { } / %</c>), comments that run to the
/// end of the line (CR, LF or CR LF) and the regular characters. It returns numbers with their values, keywords, and the extent of names and of literal and
/// hexadecimal strings; the decoding of those three is the business of the string and name decoders (T31.02.02), which read
/// <see cref="GetContent(in PdfToken)"/>. It never reads outside the span it was given and every token consumes at least one byte, so a loop of
/// <see cref="Next"/> ends at the end of any input, however damaged.
/// </para>
/// <para>
/// Numbers follow section 7.3.3: an optional sign, digits and at most one period. Beyond that the lexer tolerates (FR-IMP-021): repeated signs (the first
/// sign counts, so <c>--5</c> is -5), an exponent (<c>1.5e3</c>), a sign or period without digits (read as 0), an integer that does not fit a
/// <see cref="long"/> (read as a real), and characters that follow a number without a separator (<c>5-3</c> is the numbers 5 and -3, <c>1.2.3</c> is 1.2
/// and .3). Each such token is reported once as PS3104 (<c>PdfSyntaxRecovered</c>) to the aggregator and counted in <see cref="RecoveredCount"/>. A leading
/// plus and a leading or trailing period are conforming and are not reported. A string that is not closed before the end of the input extends to the end
/// and is reported too, and so is a stray <c>)</c> or <c>&gt;</c> (<see cref="PdfTokenKind.Invalid"/>).
/// </para>
/// </remarks>
internal ref struct PdfLexer
{
    private readonly ReadOnlySpan<byte> _data;
    private readonly ImportDiagnosticAggregator? _diagnostics;
    private readonly bool _emitComments;
    private int _position;
    private int _recoveredCount;

    /// <summary>Initializes a lexer at the start of a span.</summary>
    /// <param name="data">The bytes to read; they must stay valid while the lexer is used.</param>
    /// <param name="diagnostics">The aggregator that receives PS3104 for each token that needed recovery, or <see langword="null"/> to only count them.</param>
    /// <param name="emitComments"><see langword="true"/> to return comments as <see cref="PdfTokenKind.Comment"/> tokens; otherwise they are skipped like white space.</param>
    public PdfLexer(ReadOnlySpan<byte> data, ImportDiagnosticAggregator? diagnostics = null, bool emitComments = false)
    {
        _data = data;
        _diagnostics = diagnostics;
        _emitComments = emitComments;
    }

    /// <summary>Gets the offset of the next byte to read.</summary>
    public readonly int Position => _position;

    /// <summary>Gets the length of the input.</summary>
    public readonly int Length => _data.Length;

    /// <summary>Gets a value that tells whether the lexer is at the end of the input.</summary>
    public readonly bool IsAtEnd => _position >= _data.Length;

    /// <summary>Gets the number of tokens that were reported as PS3104 so far, whether or not an aggregator was given.</summary>
    public readonly int RecoveredCount => _recoveredCount;

    /// <summary>Tells whether a byte is white space (section 7.2.3): NUL, HT, LF, FF, CR or SP.</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> for white space.</returns>
    public static bool IsWhiteSpace(byte value)
    {
        return value is 0 or 9 or 10 or 12 or 13 or 32;
    }

    /// <summary>Tells whether a byte is one of the ten delimiters (section 7.2.3): <c>( ) &lt; &gt; [ ] { } / %</c>.</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> for a delimiter.</returns>
    public static bool IsDelimiter(byte value)
    {
        return value is (byte)'(' or (byte)')' or (byte)'<' or (byte)'>' or (byte)'[' or (byte)']' or (byte)'{' or (byte)'}' or (byte)'/' or (byte)'%';
    }

    /// <summary>Tells whether a byte is a regular character (section 7.2.3): neither white space nor a delimiter.</summary>
    /// <param name="value">The byte.</param>
    /// <returns><see langword="true"/> for a regular character.</returns>
    public static bool IsRegular(byte value)
    {
        return !IsWhiteSpace(value) && !IsDelimiter(value);
    }

    /// <summary>Moves to an offset of the input, for example to the data of a stream or to a token that was peeked at.</summary>
    /// <param name="position">The offset, from 0 to the length of the input.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="position"/> is negative or greater than the length of the input.</exception>
    public void Seek(int position)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(position);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(position, _data.Length);
        _position = position;
    }

    /// <summary>Gets the bytes of a token that this lexer returned: the content, which for names and strings is what the decoders read.</summary>
    /// <param name="token">A token of this lexer.</param>
    /// <returns>The content bytes, a slice of the input.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The token does not lie inside the input, because it is from another lexer.</exception>
    public readonly ReadOnlySpan<byte> GetContent(in PdfToken token)
    {
        return _data.Slice(token.ContentStart, token.ContentLength);
    }

    /// <summary>Gets all bytes of a token that this lexer returned, delimiters included.</summary>
    /// <param name="token">A token of this lexer.</param>
    /// <returns>The lexeme, a slice of the input.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The token does not lie inside the input, because it is from another lexer.</exception>
    public readonly ReadOnlySpan<byte> GetLexeme(in PdfToken token)
    {
        return _data.Slice(token.Start, token.Length);
    }

    /// <summary>
    /// Skips one end-of-line marker at the current position: CR LF, CR or LF (section 7.2.3).
    /// </summary>
    /// <returns><see langword="true"/> when a marker was skipped; <see langword="false"/> when the next byte is not CR or LF.</returns>
    public bool TrySkipEndOfLine()
    {
        ReadOnlySpan<byte> data = _data;
        int position = _position;
        if (position >= data.Length)
        {
            return false;
        }

        if (data[position] == (byte)'\r')
        {
            position++;
            if (position < data.Length && data[position] == (byte)'\n')
            {
                position++;
            }
        }
        else if (data[position] == (byte)'\n')
        {
            position++;
        }
        else
        {
            return false;
        }

        _position = position;
        return true;
    }

    /// <summary>Reads the next token, skipping white space and, unless comments are asked for, comments. At the end of the input it returns a token of kind <see cref="PdfTokenKind.EndOfInput"/> again and again.</summary>
    /// <returns>The token.</returns>
    public PdfToken Next()
    {
        PdfToken token = Lex(out int end);
        _position = end;
        if (token.IsRecovered)
        {
            _recoveredCount++;
            _diagnostics?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
        }

        return token;
    }

    /// <summary>
    /// Reads the next token without moving and without reporting, so that a caller that looks ahead and then reads the token with <see cref="Next"/> reports
    /// a malformed number once.
    /// </summary>
    /// <returns>The token that <see cref="Next"/> would return.</returns>
    public readonly PdfToken Peek()
    {
        return Lex(out _);
    }

    private readonly PdfToken Lex(out int end)
    {
        ReadOnlySpan<byte> data = _data;
        int position = _position;
        while (true)
        {
            while (position < data.Length && IsWhiteSpace(data[position]))
            {
                position++;
            }

            if (position >= data.Length)
            {
                end = data.Length;
                return new PdfToken(PdfTokenKind.EndOfInput, data.Length, 0, data.Length, 0);
            }

            if (data[position] != (byte)'%')
            {
                break;
            }

            // A comment runs to the end of the line; the marker itself is white space.
            int lineEnd = data.Slice(position + 1).IndexOfAny((byte)'\r', (byte)'\n');
            int commentEnd = lineEnd < 0 ? data.Length : position + 1 + lineEnd;
            if (_emitComments)
            {
                end = commentEnd;
                return new PdfToken(PdfTokenKind.Comment, position, commentEnd - position, position + 1, commentEnd - position - 1);
            }

            position = commentEnd;
        }

        int start = position;
        byte first = data[start];
        switch (first)
        {
            case (byte)'(':
                return LexLiteralString(data, start, out end);
            case (byte)'<':
                if (start + 1 < data.Length && data[start + 1] == (byte)'<')
                {
                    end = start + 2;
                    return new PdfToken(PdfTokenKind.DictionaryStart, start, 2, start, 2);
                }

                return LexHexString(data, start, out end);
            case (byte)'>':
                if (start + 1 < data.Length && data[start + 1] == (byte)'>')
                {
                    end = start + 2;
                    return new PdfToken(PdfTokenKind.DictionaryEnd, start, 2, start, 2);
                }

                end = start + 1;
                return new PdfToken(PdfTokenKind.Invalid, start, 1, start, 1, isRecovered: true);
            case (byte)')':
                end = start + 1;
                return new PdfToken(PdfTokenKind.Invalid, start, 1, start, 1, isRecovered: true);
            case (byte)'[':
                end = start + 1;
                return new PdfToken(PdfTokenKind.ArrayStart, start, 1, start, 1);
            case (byte)']':
                end = start + 1;
                return new PdfToken(PdfTokenKind.ArrayEnd, start, 1, start, 1);
            case (byte)'{':
                end = start + 1;
                return new PdfToken(PdfTokenKind.BraceOpen, start, 1, start, 1);
            case (byte)'}':
                end = start + 1;
                return new PdfToken(PdfTokenKind.BraceClose, start, 1, start, 1);
            case (byte)'/':
                end = SkipRegular(data, start + 1);
                return new PdfToken(PdfTokenKind.Name, start, end - start, start + 1, end - start - 1);
            case (byte)'+' or (byte)'-' or (byte)'.' or (>= (byte)'0' and <= (byte)'9'):
                return LexNumber(data, start, out end);
            default:
                end = SkipRegular(data, start + 1);
                return new PdfToken(PdfTokenKind.Keyword, start, end - start, start, end - start);
        }
    }

    private static int SkipRegular(ReadOnlySpan<byte> data, int position)
    {
        while (position < data.Length && IsRegular(data[position]))
        {
            position++;
        }

        return position;
    }

    // Section 7.3.4.2: parentheses nest, and a backslash makes the next byte ordinary. The content is returned undecoded.
    private static PdfToken LexLiteralString(ReadOnlySpan<byte> data, int start, out int end)
    {
        int position = start + 1;
        int depth = 1;
        while (position < data.Length)
        {
            int found = data.Slice(position).IndexOfAny((byte)'(', (byte)')', (byte)'\\');
            if (found < 0)
            {
                break;
            }

            position += found;
            byte value = data[position];
            if (value == (byte)'\\')
            {
                position += 2;
                continue;
            }

            if (value == (byte)'(')
            {
                depth++;
            }
            else if (--depth == 0)
            {
                end = position + 1;
                return new PdfToken(PdfTokenKind.LiteralString, start, end - start, start + 1, position - start - 1);
            }

            position++;
        }

        // Not closed: the string runs to the end of the input.
        end = data.Length;
        return new PdfToken(PdfTokenKind.LiteralString, start, end - start, start + 1, end - start - 1, isRecovered: true);
    }

    // Section 7.3.4.3: everything up to the next greater-than sign belongs to the string; the digits are checked by the decoder.
    private static PdfToken LexHexString(ReadOnlySpan<byte> data, int start, out int end)
    {
        int close = data.Slice(start + 1).IndexOf((byte)'>');
        if (close < 0)
        {
            end = data.Length;
            return new PdfToken(PdfTokenKind.HexString, start, end - start, start + 1, end - start - 1, isRecovered: true);
        }

        end = start + 1 + close + 1;
        return new PdfToken(PdfTokenKind.HexString, start, end - start, start + 1, close);
    }

    // Section 7.3.3 and FR-IMP-021. The token is the longest prefix that reads as a number; what follows without a separator is the next token.
    private static PdfToken LexNumber(ReadOnlySpan<byte> data, int start, out int end)
    {
        int position = start;
        bool recovered = false;

        // Repeated signs: the first one counts.
        bool negative = false;
        int signs = 0;
        while (position < data.Length && data[position] is (byte)'+' or (byte)'-')
        {
            if (signs == 0)
            {
                negative = data[position] == (byte)'-';
            }

            signs++;
            position++;
        }

        recovered |= signs > 1;

        int digitsStart = position;
        ulong magnitude = 0;
        bool overflow = false;
        while (position < data.Length && data[position] is >= (byte)'0' and <= (byte)'9')
        {
            if (magnitude > (ulong.MaxValue - 9) / 10)
            {
                overflow = true;
            }
            else
            {
                magnitude = (magnitude * 10) + (uint)(data[position] - (byte)'0');
            }

            position++;
        }

        int integerDigits = position - digitsStart;
        bool hasPoint = false;
        int fractionDigits = 0;
        if (position < data.Length && data[position] == (byte)'.')
        {
            hasPoint = true;
            position++;
            int fractionStart = position;
            while (position < data.Length && data[position] is >= (byte)'0' and <= (byte)'9')
            {
                position++;
            }

            fractionDigits = position - fractionStart;
        }

        if (integerDigits + fractionDigits == 0)
        {
            // A sign or a period alone has no value; it reads as 0 and the bytes are consumed so that the lexer makes progress.
            end = position;
            return new PdfToken(PdfTokenKind.Integer, start, end - start, start, end - start, isRecovered: true);
        }

        // An exponent is not PDF syntax but producers write it; it counts only when it has digits.
        bool hasExponent = false;
        if (position < data.Length && data[position] is (byte)'e' or (byte)'E')
        {
            int probe = position + 1;
            if (probe < data.Length && data[probe] is (byte)'+' or (byte)'-')
            {
                probe++;
            }

            if (probe < data.Length && data[probe] is >= (byte)'0' and <= (byte)'9')
            {
                while (probe < data.Length && data[probe] is >= (byte)'0' and <= (byte)'9')
                {
                    probe++;
                }

                position = probe;
                hasExponent = true;
                recovered = true;
            }
        }

        // A regular character right after the number is not part of it; the number is read up to there and the rest is the next token.
        if (position < data.Length && IsRegular(data[position]))
        {
            recovered = true;
        }

        end = position;
        int length = position - start;
        if (!hasPoint && !hasExponent)
        {
            ulong limit = negative ? (ulong)long.MaxValue + 1 : long.MaxValue;
            if (!overflow && magnitude <= limit)
            {
                long value = negative ? (long)(0UL - magnitude) : (long)magnitude;
                return new PdfToken(PdfTokenKind.Integer, start, length, start, length, integerValue: value, isRecovered: recovered);
            }

            // Too many digits for a long: keep the magnitude as a real.
            recovered = true;
        }

        double real = ParseReal(data.Slice(digitsStart, position - digitsStart), negative, ref recovered);
        return new PdfToken(PdfTokenKind.Real, start, length, start, length, realValue: real, isRecovered: recovered);
    }

    private static double ParseReal(ReadOnlySpan<byte> digits, bool negative, ref bool recovered)
    {
        double value;
        if (!double.TryParse(digits, NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value))
        {
            recovered = true;
            return 0;
        }

        if (double.IsInfinity(value))
        {
            // An exponent beyond the range of a double: keep the sign and the largest value, never an infinity.
            recovered = true;
            value = double.MaxValue;
        }

        return negative ? -value : value;
    }
}
