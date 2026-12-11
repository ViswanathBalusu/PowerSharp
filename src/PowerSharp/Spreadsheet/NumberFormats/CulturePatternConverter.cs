// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The conversions of <see cref="NumberFormatCulture.FromCultureInfo"/> (spec 16 section 6.13.12): .NET date and time patterns to
/// format tokens, and .NET currency patterns to the built-in codes 5 to 8 and 41 to 44. The type reads no <c>CultureInfo</c> and no
/// host state; it is pure.
/// </summary>
internal static class CulturePatternConverter
{
    // The currency patterns of NumberFormatInfo, documented for CurrencyPositivePattern and CurrencyNegativePattern.
    // "$" stands for the symbol and "n" for the number.
    private static readonly string[] s_positivePatterns = ["$n", "n$", "$ n", "n $"];

    private static readonly string[] s_negativePatterns =
    [
        "($n)", "-$n", "$-n", "$n-", "(n$)", "-n$", "n-$", "n$-", "-n $", "-$ n", "n $-", "$ n-", "$ -n", "n- $", "($ n)", "(n $)",
    ];

    /// <summary>Gets a value indicating whether an ID is one of the built-in IDs that a culture defines (5 to 8, 14, 22, 27 to 36, 41 to 44 and 50 to 81).</summary>
    public static bool IsCultureCodeId(int id)
    {
        return (id >= 5 && id <= 8) || id == 14 || id == 22 || (id >= 27 && id <= 36) || (id >= 41 && id <= 44) || (id >= 50 && id <= 81);
    }

    /// <summary>Gets a value indicating whether an ID is one of the currency IDs that <see cref="CurrencyCode"/> builds (5 to 8 and 41 to 44).</summary>
    public static bool IsCurrencyId(int id)
    {
        return (id >= 5 && id <= 8) || (id >= 41 && id <= 44);
    }

    /// <summary>Builds the code of a currency ID from the .NET currency patterns of a culture.</summary>
    /// <param name="id">The ID, 5 to 8 or 41 to 44.</param>
    /// <param name="symbol">The currency symbol.</param>
    /// <param name="positivePattern">The <c>CurrencyPositivePattern</c>, 0 to 3. Another value is read as 0.</param>
    /// <param name="negativePattern">The <c>CurrencyNegativePattern</c>, 0 to 15. Another value is read as 0.</param>
    /// <returns>The format code.</returns>
    public static string CurrencyCode(int id, string symbol, int positivePattern, int negativePattern)
    {
        string positive = s_positivePatterns[(uint)positivePattern < (uint)s_positivePatterns.Length ? positivePattern : 0];
        string negative = s_negativePatterns[(uint)negativePattern < (uint)s_negativePatterns.Length ? negativePattern : 0];
        string symbolCode = SymbolCode(symbol);
        bool parentheses = negative.Contains('(', StringComparison.Ordinal);
        if (id >= 5 && id <= 8)
        {
            string number = id >= 7 ? "#,##0.00" : "#,##0";
            string positiveSection = Render(positive, symbolCode, number) + (parentheses ? "_)" : string.Empty);
            string negativeSection = (id == 6 || id == 8 ? "[Red]" : string.Empty) + Render(negative, symbolCode, number);
            return positiveSection + ";" + negativeSection;
        }

        if (id < 41 || id > 44)
        {
            throw new ArgumentOutOfRangeException(nameof(id), id, "The ID is not a currency ID.");
        }

        return AccountingCode(id >= 43, id == 42 || id == 44 ? symbolCode : string.Empty, positive, parentheses);
    }

    /// <summary>Builds the code of a currency ID for a culture that writes the symbol before the number and negative numbers in parentheses (the en-US conventions of spec 16 section 6.13.11).</summary>
    public static string DefaultCurrencyCode(int id, string symbol)
    {
        return CurrencyCode(id, symbol, 0, 0);
    }

    /// <summary>
    /// Converts a .NET date or time pattern to a format code (spec 16 section 6.13.12). <c>/</c> and <c>:</c> stand for the culture's
    /// separators. Literals are quoted. Time-zone and era designators have no format token and are dropped.
    /// </summary>
    /// <param name="pattern">The .NET pattern.</param>
    /// <param name="dateSeparator">The text of the <c>/</c> of the pattern.</param>
    /// <param name="timeSeparator">The text of the <c>:</c> of the pattern.</param>
    /// <returns>The format code.</returns>
    public static string ConvertDatePattern(string pattern, string dateSeparator, string timeSeparator)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(dateSeparator);
        ArgumentNullException.ThrowIfNull(timeSeparator);
        var output = new StringBuilder(pattern.Length + 8);
        var literal = new StringBuilder();
        bool twelveHour = false;
        bool meridiem = false;
        int i = 0;
        while (i < pattern.Length)
        {
            char c = pattern[i];
            int run = c is 'y' or 'M' or 'd' or 'H' or 'h' or 'm' or 's' or 'f' or 'F' or 't' or 'g' or 'z' or 'K' ? RunLength(pattern, i) : 1;
            switch (c)
            {
                case 'y':
                    FlushLiteral(output, literal);
                    output.Append(run >= 3 ? "yyyy" : "yy");
                    break;
                case 'M':
                    FlushLiteral(output, literal);
                    output.Append('m', Math.Min(run, 4));
                    break;
                case 'd':
                    FlushLiteral(output, literal);
                    output.Append('d', Math.Min(run, 4));
                    break;
                case 'H':
                case 'h':
                    FlushLiteral(output, literal);
                    output.Append('h', Math.Min(run, 2));
                    twelveHour |= c == 'h';
                    break;
                case 'm':
                    FlushLiteral(output, literal);
                    output.Append('m', Math.Min(run, 2));
                    break;
                case 's':
                    FlushLiteral(output, literal);
                    output.Append('s', Math.Min(run, 2));
                    break;
                case 'f':
                case 'F':
                    // Fractions of a second need the decimal point of the format code in front of them.
                    if (literal.Length > 0 && literal[^1] == '.')
                    {
                        literal.Length--;
                        FlushLiteral(output, literal);
                        output.Append('.');
                        output.Append('0', Math.Min(run, 3));
                    }

                    break;
                case 't':
                    FlushLiteral(output, literal);
                    output.Append(run >= 2 ? "AM/PM" : "A/P");
                    meridiem = true;
                    break;
                case 'g':
                case 'z':
                case 'K':
                    break;
                case '/':
                    literal.Append(dateSeparator);
                    break;
                case ':':
                    literal.Append(timeSeparator);
                    break;
                case '\'':
                case '"':
                    i = AppendQuoted(pattern, i, literal);
                    continue;
                case '\\':
                    if (i + 1 < pattern.Length)
                    {
                        literal.Append(pattern[i + 1]);
                    }

                    i += 2;
                    continue;
                case '%':
                    break;
                default:
                    literal.Append(c);
                    break;
            }

            i += run;
        }

        FlushLiteral(output, literal);
        if (twelveHour && !meridiem)
        {
            output.Append(" AM/PM");
        }

        return output.ToString();
    }

    private static string AccountingCode(bool hundredths, string symbolCode, string positivePattern, bool parentheses)
    {
        string number = hundredths ? "#,##0.00" : "#,##0";
        string zeroFill = hundredths ? "??" : string.Empty;
        bool symbolAfter = positivePattern[0] == 'n';
        string before = symbolAfter ? string.Empty : symbolCode;
        string after = symbolAfter && symbolCode.Length > 0 ? (positivePattern.Contains(' ', StringComparison.Ordinal) ? " " : string.Empty) + symbolCode : string.Empty;
        if (parentheses)
        {
            return "_(" + before + "* " + number + after + "_);"
                + "_(" + before + "* (" + number + after + ");"
                + "_(" + before + "* \"-\"" + zeroFill + after + "_);"
                + "_(@_)";
        }

        return "_-" + before + "* " + number + after + "_-;"
            + "-" + before + "* " + number + after + "_-;"
            + "_-" + before + "* \"-\"" + zeroFill + after + "_-;"
            + "_-@_-";
    }

    private static string Render(string template, string symbolCode, string number)
    {
        var builder = new StringBuilder(template.Length + number.Length + symbolCode.Length);
        foreach (char c in template)
        {
            switch (c)
            {
                case 'n':
                    builder.Append(number);
                    break;
                case '$':
                    builder.Append(symbolCode);
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>The currency symbol as a part of a format code: <c>$</c> stays, any other text is quoted.</summary>
    private static string SymbolCode(string symbol)
    {
        if (symbol.Length == 0 || symbol == "$")
        {
            return symbol;
        }

        var builder = new StringBuilder(symbol.Length + 2);
        AppendLiteralText(builder, symbol);
        return builder.ToString();
    }

    private static int RunLength(string pattern, int start)
    {
        int end = start + 1;
        while (end < pattern.Length && pattern[end] == pattern[start])
        {
            end++;
        }

        return end - start;
    }

    /// <summary>Reads a quoted literal of a .NET pattern, starting at the quote, and returns the index after the closing quote.</summary>
    private static int AppendQuoted(string pattern, int start, StringBuilder literal)
    {
        char quote = pattern[start];
        int i = start + 1;
        while (i < pattern.Length && pattern[i] != quote)
        {
            if (pattern[i] == '\\' && i + 1 < pattern.Length)
            {
                i++;
            }

            literal.Append(pattern[i]);
            i++;
        }

        return i + 1;
    }

    private static void FlushLiteral(StringBuilder output, StringBuilder literal)
    {
        if (literal.Length == 0)
        {
            return;
        }

        AppendLiteralText(output, literal.ToString());
        literal.Clear();
    }

    /// <summary>
    /// Appends text as a literal of a format code. Spaces, commas, hyphens, slashes and colons stand for themselves; any other text is
    /// quoted. A double quote cannot be written inside quotes, so text that has one is escaped character by character.
    /// </summary>
    private static void AppendLiteralText(StringBuilder output, string text)
    {
        bool plain = true;
        bool hasQuote = false;
        foreach (char c in text)
        {
            plain &= c is ' ' or '-' or '/' or ':' or ',';
            hasQuote |= c == '"';
        }

        if (plain)
        {
            output.Append(text);
        }
        else if (hasQuote)
        {
            foreach (char c in text)
            {
                output.Append('\\').Append(c);
            }
        }
        else
        {
            output.Append('"').Append(text).Append('"');
        }
    }
}
