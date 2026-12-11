// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Diagnostics.CodeAnalysis;

namespace PowerSharp.Primitives.Diagnostics;

/// <summary>
/// A registered code of the <c>PSNNxx</c> scheme (spec 05 section 3.2, FR-DIA-002): <c>PS</c> (diagnostic),
/// <c>PSA</c> (operation error) or <c>PSL</c> (lint rule), followed by four ASCII digits.
/// </summary>
/// <remarks>
/// <para>
/// The first two digits are the block <c>NN</c>: the owning chapter (00 to 41) or an overflow block (42 to 99). The last
/// two digits are the number <c>xx</c>, 01 to 99; <c>xx = 00</c> is never used, so <c>PS0400</c> is not a code. Parsing
/// is case-sensitive and accepts nothing else: no spaces, no lowercase, no other digits than ASCII.
/// </para>
/// <para>
/// Whether a well-formed code is also registered is a question for the registry (<c>eng/diagnostics/registry.json</c>),
/// not for this type. Codes order by their text, which groups <c>PS</c>, then <c>PSA</c>, then <c>PSL</c>, and orders
/// each group by block and number; the registry is sorted the same way. <c>default(DiagnosticCode)</c> is the empty
/// code: <see cref="IsDefault"/> is <see langword="true"/> and <see cref="Value"/> is empty.
/// </para>
/// </remarks>
public readonly record struct DiagnosticCode : IComparable<DiagnosticCode>, ISpanParsable<DiagnosticCode>
{
    private const string KindDiagnosticPrefix = "PS";
    private const string KindOperationErrorPrefix = "PSA";
    private const string KindLintRulePrefix = "PSL";

    private readonly string? _value;

    private DiagnosticCode(string value)
    {
        _value = value;
    }

    /// <summary>Gets the text of the code, for example <c>PS0411</c>, <c>PSA0401</c> or <c>PSL3801</c>; empty for <c>default</c>.</summary>
    public string Value => _value ?? string.Empty;

    /// <summary>Gets a value that tells whether this is <c>default(DiagnosticCode)</c>, which holds no code.</summary>
    public bool IsDefault => _value is null;

    /// <summary>Gets the kind of the code: diagnostic (<c>PS</c>), operation error (<c>PSA</c>) or lint rule (<c>PSL</c>).</summary>
    public DiagnosticCodeKind Kind
    {
        get
        {
            string value = Value;
            if (value.Length == 7)
            {
                return value[2] == 'A' ? DiagnosticCodeKind.OperationError : DiagnosticCodeKind.LintRule;
            }

            return DiagnosticCodeKind.Diagnostic;
        }
    }

    /// <summary>Gets the block <c>NN</c> (00 to 99): the owning chapter, or an overflow block from 42 on. 0 for <c>default</c>.</summary>
    public int Block
    {
        get
        {
            string? value = _value;
            if (value is null)
            {
                return 0;
            }

            int first = value.Length - 4;
            return ((value[first] - '0') * 10) + (value[first + 1] - '0');
        }
    }

    /// <summary>Gets the number <c>xx</c> inside the block (01 to 99). 0 for <c>default</c>.</summary>
    public int Number
    {
        get
        {
            string? value = _value;
            if (value is null)
            {
                return 0;
            }

            int first = value.Length - 2;
            return ((value[first] - '0') * 10) + (value[first + 1] - '0');
        }
    }

    /// <summary>Parses a code.</summary>
    /// <param name="value">The text, for example <c>PS0411</c>.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="value"/> is not a well-formed code.</exception>
    public static DiagnosticCode Parse(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return ParseCore(value.AsSpan());
    }

    /// <summary>Tries to parse a code.</summary>
    /// <param name="value">The text, for example <c>PSA0401</c>.</param>
    /// <param name="code">The code, or <c>default</c> when the text is not a well-formed code.</param>
    /// <returns><see langword="true"/> when <paramref name="value"/> is a well-formed code.</returns>
    public static bool TryParse(ReadOnlySpan<char> value, out DiagnosticCode code)
    {
        int digitsAt;
        if (value.Length == 6 && value.StartsWith(KindDiagnosticPrefix, StringComparison.Ordinal) && IsAsciiDigit(value[2]))
        {
            digitsAt = 2;
        }
        else if (value.Length == 7 && (value.StartsWith(KindOperationErrorPrefix, StringComparison.Ordinal) || value.StartsWith(KindLintRulePrefix, StringComparison.Ordinal)))
        {
            digitsAt = 3;
        }
        else
        {
            code = default;
            return false;
        }

        for (int i = digitsAt; i < value.Length; i++)
        {
            if (!IsAsciiDigit(value[i]))
            {
                code = default;
                return false;
            }
        }

        if (value[^1] == '0' && value[^2] == '0')
        {
            code = default;
            return false;
        }

        code = new DiagnosticCode(new string(value));
        return true;
    }

    /// <summary>Parses a code.</summary>
    /// <param name="s">The text, for example <c>PS0411</c>.</param>
    /// <param name="provider">Ignored; codes have one invariant form.</param>
    /// <returns>The code.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="s"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormatException"><paramref name="s"/> is not a well-formed code.</exception>
    public static DiagnosticCode Parse(string s, IFormatProvider? provider)
    {
        ArgumentNullException.ThrowIfNull(s);
        return ParseCore(s.AsSpan());
    }

    /// <summary>Parses a code from a span.</summary>
    /// <param name="s">The text, for example <c>PS0411</c>.</param>
    /// <param name="provider">Ignored; codes have one invariant form.</param>
    /// <returns>The code.</returns>
    /// <exception cref="FormatException"><paramref name="s"/> is not a well-formed code.</exception>
    public static DiagnosticCode Parse(ReadOnlySpan<char> s, IFormatProvider? provider)
    {
        return ParseCore(s);
    }

    /// <summary>Tries to parse a code from a string.</summary>
    /// <param name="s">The text, or <see langword="null"/>.</param>
    /// <param name="provider">Ignored; codes have one invariant form.</param>
    /// <param name="result">The code, or <c>default</c> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a well-formed code.</returns>
    public static bool TryParse([NotNullWhen(true)] string? s, IFormatProvider? provider, out DiagnosticCode result)
    {
        return TryParse(s.AsSpan(), out result);
    }

    /// <summary>Tries to parse a code from a span.</summary>
    /// <param name="s">The text.</param>
    /// <param name="provider">Ignored; codes have one invariant form.</param>
    /// <param name="result">The code, or <c>default</c> when parsing fails.</param>
    /// <returns><see langword="true"/> when <paramref name="s"/> is a well-formed code.</returns>
    public static bool TryParse(ReadOnlySpan<char> s, IFormatProvider? provider, out DiagnosticCode result)
    {
        return TryParse(s, out result);
    }

    /// <summary>Orders two codes by their text, ordinal (<c>PS</c> codes, then <c>PSA</c>, then <c>PSL</c>; each by block and number).</summary>
    /// <param name="other">The code to compare with.</param>
    /// <returns>A negative number, zero or a positive number.</returns>
    public int CompareTo(DiagnosticCode other)
    {
        return string.CompareOrdinal(Value, other.Value);
    }

    /// <summary>Tells whether the left code orders before the right code.</summary>
    /// <param name="left">The left code.</param>
    /// <param name="right">The right code.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is smaller.</returns>
    public static bool operator <(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) < 0;
    }

    /// <summary>Tells whether the left code orders before or equal to the right code.</summary>
    /// <param name="left">The left code.</param>
    /// <param name="right">The right code.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is smaller or equal.</returns>
    public static bool operator <=(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) <= 0;
    }

    /// <summary>Tells whether the left code orders after the right code.</summary>
    /// <param name="left">The left code.</param>
    /// <param name="right">The right code.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater.</returns>
    public static bool operator >(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) > 0;
    }

    /// <summary>Tells whether the left code orders after or equal to the right code.</summary>
    /// <param name="left">The left code.</param>
    /// <param name="right">The right code.</param>
    /// <returns><see langword="true"/> when <paramref name="left"/> is greater or equal.</returns>
    public static bool operator >=(DiagnosticCode left, DiagnosticCode right)
    {
        return left.CompareTo(right) >= 0;
    }

    /// <summary>Returns the text of the code.</summary>
    /// <returns><see cref="Value"/>.</returns>
    public override string ToString()
    {
        return Value;
    }

    private static DiagnosticCode ParseCore(ReadOnlySpan<char> value)
    {
        if (!TryParse(value, out DiagnosticCode code))
        {
            throw new FormatException(
                "The text '" + MessageText.Sanitize(value) + "' is not a diagnostic code: expected PS, PSA or PSL followed by four digits whose last two are not 00, for example PS0411.");
        }

        return code;
    }

    private static bool IsAsciiDigit(char c)
    {
        return c is >= '0' and <= '9';
    }
}
