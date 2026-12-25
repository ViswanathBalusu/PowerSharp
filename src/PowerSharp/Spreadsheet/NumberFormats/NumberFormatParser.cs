// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;

namespace PowerSharp.Spreadsheet;

/// <summary>
/// The parser of number-format codes (spec 16 section 6.13.1, FR-CHM-360, FR-CHM-361, FR-CHM-909). It scans the code once to
/// find the sections, once per section to find the tokens, and once more to resolve the tokens whose meaning depends on their
/// neighbors (<c>m</c>, <c>.</c>, <c>,</c> and <c>/</c>). It uses no recursion, and every loop is bounded by the code length,
/// which is capped at 255 characters.
/// </summary>
internal static class NumberFormatParser
{
    /// <summary>The longest code that is parsed. A longer code is invalid (FR-CHM-909).</summary>
    internal const int MaxCodeLength = 255;

    /// <summary>The largest number of sections of a code.</summary>
    internal const int MaxSections = 4;

    /// <summary>The number of parsed codes that the cache holds. The cache is emptied when it is full.</summary>
    internal const int MaxCacheEntries = 1024;

    // The most fractional-second digits and the most digits of a fixed denominator that are read.
    private const int MaxFractionalSecondDigits = 9;
    private const int MaxDenominatorDigits = 9;

    // Palette numbers 1 to 8 (section 6.13.10).
    private static readonly string[] s_colorNames = ["Black", "White", "Red", "Green", "Blue", "Yellow", "Magenta", "Cyan"];

    private static readonly ConcurrentDictionary<string, NumberFormatCode> s_cache = new(StringComparer.Ordinal);

    /// <summary>Gets the number of codes in the cache.</summary>
    internal static int CacheCount => s_cache.Count;

    /// <summary>Parses a code through the cache. It never throws.</summary>
    /// <param name="code">The code; <see langword="null"/> is the empty code.</param>
    /// <returns>The parsed code.</returns>
    internal static NumberFormatCode Parse(string? code)
    {
        code ??= string.Empty;
        if (code.Length > MaxCodeLength)
        {
            // Not cached: the key would keep an arbitrarily long string alive.
            return CreateInvalid(code, "The code is longer than 255 characters.");
        }

        if (s_cache.TryGetValue(code, out NumberFormatCode? cached))
        {
            return cached;
        }

        NumberFormatCode parsed = ParseUncached(code);
        if (s_cache.Count >= MaxCacheEntries)
        {
            s_cache.Clear();
        }

        return s_cache.GetOrAdd(code, parsed);
    }

    /// <summary>Parses a code without the cache. It never throws.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The parsed code.</returns>
    internal static NumberFormatCode ParseUncached(string code)
    {
        if (code.Length > MaxCodeLength)
        {
            return CreateInvalid(code, "The code is longer than 255 characters.");
        }

        if (code.Length == 0)
        {
            return new NumberFormatCode(code, [NumberFormatSection.General], Array.Empty<string>());
        }

        var errors = new List<string>();
        var ranges = new List<(int Start, int End)>(MaxSections);
        if (!TrySplit(code, ranges, errors))
        {
            return CreateInvalid(code, errors);
        }

        var sections = new NumberFormatSection[ranges.Count];
        for (int i = 0; i < sections.Length; i++)
        {
            sections[i] = ParseSection(code, ranges[i].Start, ranges[i].End, i, errors);
        }

        return errors.Count > 0 ? CreateInvalid(code, errors) : new NumberFormatCode(code, sections, Array.Empty<string>());
    }

    private static NumberFormatCode CreateInvalid(string code, string error)
    {
        return CreateInvalid(code, [error]);
    }

    private static NumberFormatCode CreateInvalid(string code, List<string> errors)
    {
        return new NumberFormatCode(code, [NumberFormatSection.General], errors.ToArray());
    }

    // ---- Step 1: sections ----

    /// <summary>
    /// Finds the sections: the ranges between semicolons that are outside quotes, brackets and escapes. Fails for more than
    /// four sections and for an unclosed quote or bracket.
    /// </summary>
    private static bool TrySplit(string code, List<(int Start, int End)> ranges, List<string> errors)
    {
        int start = 0;
        int i = 0;
        while (i < code.Length)
        {
            switch (code[i])
            {
                case '"':
                    int closeQuote = code.IndexOf('"', i + 1);
                    if (closeQuote < 0)
                    {
                        errors.Add("A quote is not closed.");
                        return false;
                    }

                    i = closeQuote + 1;
                    break;
                case '[':
                    int closeBracket = code.IndexOf(']', i + 1);
                    if (closeBracket < 0)
                    {
                        errors.Add("A bracket is not closed.");
                        return false;
                    }

                    i = closeBracket + 1;
                    break;
                case '\\':
                case '_':
                case '*':
                    // The next character belongs to the escape, a semicolon included.
                    i += 2;
                    break;
                case ';':
                    if (ranges.Count == MaxSections - 1)
                    {
                        errors.Add("The code has more than four sections.");
                        return false;
                    }

                    ranges.Add((start, i));
                    i++;
                    start = i;
                    break;
                default:
                    i++;
                    break;
            }
        }

        ranges.Add((start, code.Length));
        return true;
    }

    // ---- Step 2: tokens of a section ----

    private static NumberFormatSection ParseSection(string code, int start, int end, int index, List<string> errors)
    {
        var scan = new SectionScan();
        string where = "Section " + (index + 1).ToString(CultureInfo.InvariantCulture) + ": ";
        Tokenize(code, start, end, scan, where, errors);

        if (index == 3 && scan.Condition.HasValue)
        {
            errors.Add(where + "the text section cannot have a condition.");
        }

        if (index == 2)
        {
            // The third section already applies to every value the first two do not match, so its condition is ignored.
            scan.Condition = null;
        }

        Resolve(scan, where, errors);
        return new NumberFormatSection(code.Substring(start, end - start), scan.Tokens.ToArray(), scan.Color, scan.Condition);
    }

    private static void Tokenize(string code, int start, int end, SectionScan scan, string where, List<string> errors)
    {
        List<NumberFormatToken> tokens = scan.Tokens;
        int i = start;
        while (i < end)
        {
            char c = code[i];
            switch (c)
            {
                case '"':
                    int close = code.IndexOf('"', i + 1);
                    AddLiteral(tokens, code.Substring(i + 1, close - i - 1));
                    i = close + 1;
                    break;
                case '\\':
                    if (i + 1 < end)
                    {
                        AddLiteral(tokens, code[i + 1]);
                    }

                    i += 2;
                    break;
                case '_':
                    // Excel reserves the width of the next character. Plain text output uses one space.
                    AddLiteral(tokens, ' ');
                    i += 2;
                    break;
                case '*':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Fill, Char: i + 1 < end ? code[i + 1] : '\0'));
                    i += 2;
                    break;
                case '[':
                    int closeBracket = code.IndexOf(']', i + 1);
                    ParseBracket(code.Substring(i + 1, closeBracket - i - 1), scan, where, errors);
                    i = closeBracket + 1;
                    break;
                case '@':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.TextValue));
                    i++;
                    break;
                case '0':
                case '#':
                case '?':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Digit, Char: c));
                    i++;
                    break;
                case '1':
                case '2':
                case '3':
                case '4':
                case '5':
                case '6':
                case '7':
                case '8':
                case '9':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.RawDigit, Char: c));
                    i++;
                    break;
                case '.':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.RawDot));
                    i++;
                    break;
                case ',':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.RawComma));
                    i++;
                    break;
                case '/':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.RawSlash));
                    i++;
                    break;
                case '%':
                    tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Percent));
                    i++;
                    break;
                case 'E':
                case 'e':
                    i = TokenizeE(code, i, end, tokens, where, errors);
                    break;
                case 'y':
                case 'Y':
                    i = AddRun(code, i, end, 'y', NumberFormatTokenKind.Year, tokens);
                    break;
                case 'm':
                case 'M':
                    i = AddRun(code, i, end, 'm', NumberFormatTokenKind.RawMonthOrMinute, tokens);
                    break;
                case 'd':
                case 'D':
                    i = AddRun(code, i, end, 'd', NumberFormatTokenKind.Day, tokens);
                    break;
                case 'h':
                case 'H':
                    i = AddRun(code, i, end, 'h', NumberFormatTokenKind.Hour, tokens);
                    break;
                case 's':
                case 'S':
                    i = AddRun(code, i, end, 's', NumberFormatTokenKind.Second, tokens);
                    break;
                case 'a':
                case 'A':
                    i = TokenizeA(code, i, end, tokens);
                    break;
                case 'g':
                case 'G':
                    if (Matches(code, i, end, "General"))
                    {
                        tokens.Add(new NumberFormatToken(NumberFormatTokenKind.General));
                        i += "General".Length;
                    }
                    else
                    {
                        i = AddRun(code, i, end, 'g', NumberFormatTokenKind.EraName, tokens);
                    }

                    break;
                case 'b':
                case 'B':
                    if (i + 1 < end && (code[i + 1] == '1' || code[i + 1] == '2'))
                    {
                        // B1 and B2 select the Gregorian or the Hijri calendar. The Gregorian calendar is always used.
                        tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Ignored, Char: code[i + 1] == '2' ? NumberFormatToken.Approximated : '\0'));
                        i += 2;
                    }
                    else
                    {
                        AddLiteral(tokens, c);
                        i++;
                    }

                    break;
                default:
                    // Characters that need no escape, and ASCII letters without a token meaning (accepted leniently).
                    AddLiteral(tokens, c);
                    i++;
                    break;
            }
        }
    }

    /// <summary><c>E+</c> and <c>E-</c> start scientific notation. A bare <c>e</c> or <c>E</c> is the era year, shown as a four-digit year.</summary>
    private static int TokenizeE(string code, int i, int end, List<NumberFormatToken> tokens, string where, List<string> errors)
    {
        if (i + 1 < end && (code[i + 1] == '+' || code[i + 1] == '-'))
        {
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Exponent, code[i + 1] == '+' ? 1 : 0, Char: code[i]));
            i += 2;
            int digits = 0;
            while (i < end && (code[i] == '0' || code[i] == '#' || code[i] == '?'))
            {
                tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Digit, Char: code[i], Part: NumberFormatDigitPart.Exponent));
                digits++;
                i++;
            }

            if (digits == 0)
            {
                errors.Add(where + "an exponent sign is not followed by a digit placeholder.");
            }

            return i;
        }

        int run = RunLength(code, i, end, 'e');
        tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Year, 4, Char: NumberFormatToken.Approximated));
        return i + run;
    }

    /// <summary><c>AM/PM</c>, <c>A/P</c> and the East Asian day names <c>aaa</c> and <c>aaaa</c>. Other runs of <c>a</c> are literals.</summary>
    private static int TokenizeA(string code, int i, int end, List<NumberFormatToken> tokens)
    {
        if (Matches(code, i, end, "AM/PM"))
        {
            bool lower = string.CompareOrdinal(code, i, "am/pm", 0, 5) == 0;
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.AmPm, 2, Char: lower ? 'a' : 'A'));
            return i + 5;
        }

        if (Matches(code, i, end, "A/P"))
        {
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.AmPm, 1, Char: code[i] == 'a' ? 'a' : 'A'));
            return i + 3;
        }

        int run = RunLength(code, i, end, 'a');
        if (run >= 3)
        {
            // Day names of the East Asian calendars: the culture's abbreviated (aaa) or full (aaaa) names.
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Day, run == 3 ? 3 : 4));
        }
        else
        {
            AddLiteral(tokens, code.Substring(i, run));
        }

        return i + run;
    }

    private static int AddRun(string code, int i, int end, char letter, NumberFormatTokenKind kind, List<NumberFormatToken> tokens)
    {
        int run = RunLength(code, i, end, letter);
        tokens.Add(new NumberFormatToken(kind, run));
        return i + run;
    }

    private static int RunLength(string code, int i, int end, char lowerLetter)
    {
        int j = i;
        while (j < end && (code[j] | 0x20) == lowerLetter)
        {
            j++;
        }

        return j - i;
    }

    private static bool Matches(string code, int i, int end, string word)
    {
        return i + word.Length <= end && string.Compare(code, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;
    }

    private static void AddLiteral(List<NumberFormatToken> tokens, char c)
    {
        AddLiteral(tokens, c.ToString());
    }

    private static void AddLiteral(List<NumberFormatToken> tokens, string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        int last = tokens.Count - 1;
        if (last >= 0 && tokens[last].Kind == NumberFormatTokenKind.Literal)
        {
            tokens[last] = new NumberFormatToken(NumberFormatTokenKind.Literal, Text: tokens[last].Text + text);
        }
        else
        {
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Literal, Text: text));
        }
    }

    // ---- Brackets ----

    private static void ParseBracket(string content, SectionScan scan, string where, List<string> errors)
    {
        if (content.Length > 0)
        {
            switch (content[0])
            {
                case '$':
                    ParseLocaleTag(content, scan.Tokens);
                    return;
                case '=':
                case '<':
                case '>':
                    if (TryParseCondition(content, out NumberFormatCondition condition))
                    {
                        scan.Condition ??= condition;
                    }
                    else
                    {
                        errors.Add(where + "the condition [" + content + "] is not valid.");
                    }

                    return;
                default:
                    break;
            }
        }

        if (TryParseElapsed(content, out char unit, out int letters))
        {
            scan.Tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Elapsed, letters, Char: unit));
        }
        else if (TryParseColor(content, out int color))
        {
            scan.Color ??= color;
        }
        else if (IsIgnoredTag(content))
        {
            // Numeral systems ([DBNum1] to [DBNum4], [NatNum..]) are replaced by Western digits.
            scan.Tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Ignored, Char: NumberFormatToken.Approximated));
        }
        else
        {
            errors.Add(where + "the bracket token [" + content + "] is not known.");
        }
    }

    /// <summary>
    /// <c>[$sym-LCID]</c>, <c>[$sym]</c>, <c>[$-LCID]</c> and the system tags <c>[$-F800]</c>, <c>[$-F400]</c>,
    /// <c>[$-x-sysdate]</c> and <c>[$-x-systime]</c>.
    /// </summary>
    private static void ParseLocaleTag(string content, List<NumberFormatToken> tokens)
    {
        string rest = content.Substring(1);
        if (string.Equals(rest, "-x-sysdate", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Locale, -1, string.Empty, LocaleTags.LongDateMarker));
            return;
        }

        if (string.Equals(rest, "-x-systime", StringComparison.OrdinalIgnoreCase))
        {
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Locale, -1, string.Empty, LocaleTags.LongTimeMarker));
            return;
        }

        int dash = rest.LastIndexOf('-');
        if (dash >= 0 && TryParseHex(rest, dash + 1, out int lcid))
        {
            char system = (lcid & 0xFFFF) == LocaleTags.SystemLongDate ? LocaleTags.LongDateMarker : (lcid & 0xFFFF) == LocaleTags.SystemLongTime ? LocaleTags.LongTimeMarker : '\0';
            tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Locale, lcid, rest.Substring(0, dash), system));
            return;
        }

        tokens.Add(new NumberFormatToken(NumberFormatTokenKind.Locale, -1, rest));
    }

    private static bool TryParseHex(string text, int start, out int value)
    {
        value = 0;
        int length = text.Length - start;
        if (length is < 1 or > 7)
        {
            return false;
        }

        for (int i = start; i < text.Length; i++)
        {
            char c = text[i];
            int digit = c is >= '0' and <= '9' ? c - '0'
                : c is >= 'a' and <= 'f' ? c - 'a' + 10
                : c is >= 'A' and <= 'F' ? c - 'A' + 10
                : -1;
            if (digit < 0)
            {
                return false;
            }

            value = (value << 4) | digit;
        }

        return true;
    }

    private static bool TryParseCondition(string content, out NumberFormatCondition condition)
    {
        condition = default;
        NumberFormatConditionOperator op;
        int length;
        if (content.StartsWith("<>", StringComparison.Ordinal))
        {
            op = NumberFormatConditionOperator.NotEqual;
            length = 2;
        }
        else if (content.StartsWith("<=", StringComparison.Ordinal))
        {
            op = NumberFormatConditionOperator.LessOrEqual;
            length = 2;
        }
        else if (content.StartsWith(">=", StringComparison.Ordinal))
        {
            op = NumberFormatConditionOperator.GreaterOrEqual;
            length = 2;
        }
        else
        {
            length = 1;
            switch (content[0])
            {
                case '=':
                    op = NumberFormatConditionOperator.Equal;
                    break;
                case '<':
                    op = NumberFormatConditionOperator.Less;
                    break;
                default:
                    op = NumberFormatConditionOperator.Greater;
                    break;
            }
        }

        string number = content.Substring(length).Trim(' ');
        const NumberStyles Styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent;
        if (number.Length == 0 || !double.TryParse(number, Styles, CultureInfo.InvariantCulture, out double operand) || !double.IsFinite(operand))
        {
            return false;
        }

        condition = new NumberFormatCondition(op, operand);
        return true;
    }

    /// <summary><c>[h]</c>, <c>[m]</c> and <c>[s]</c> with the letter repeated in any case.</summary>
    private static bool TryParseElapsed(string content, out char unit, out int letters)
    {
        unit = '\0';
        letters = 0;
        if (content.Length == 0)
        {
            return false;
        }

        char first = (char)(content[0] | 0x20);
        if (first is not ('h' or 'm' or 's'))
        {
            return false;
        }

        for (int i = 1; i < content.Length; i++)
        {
            if ((char)(content[i] | 0x20) != first)
            {
                return false;
            }
        }

        unit = first;
        letters = content.Length;
        return true;
    }

    /// <summary>The eight named colors and <c>[ColorN]</c> with N from 1 to 56 (an optional space before N is accepted).</summary>
    private static bool TryParseColor(string content, out int number)
    {
        number = 0;
        for (int i = 0; i < s_colorNames.Length; i++)
        {
            if (string.Equals(content, s_colorNames[i], StringComparison.OrdinalIgnoreCase))
            {
                number = i + 1;
                return true;
            }
        }

        if (!content.StartsWith("Color", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string digits = content.Substring(5).TrimStart(' ');
        if (digits.Length is < 1 or > 2)
        {
            return false;
        }

        int value = 0;
        foreach (char c in digits)
        {
            if (c is < '0' or > '9')
            {
                return false;
            }

            value = (value * 10) + (c - '0');
        }

        if (value is < 1 or > 56)
        {
            return false;
        }

        number = value;
        return true;
    }

    /// <summary><c>[DBNum1]</c> to <c>[DBNum4]</c> and <c>[NatNum</c> and digits<c>]</c>.</summary>
    private static bool IsIgnoredTag(string content)
    {
        if (content.Length == 6 && content.StartsWith("DBNum", StringComparison.OrdinalIgnoreCase))
        {
            return content[5] is >= '1' and <= '4';
        }

        if (content.StartsWith("NatNum", StringComparison.OrdinalIgnoreCase))
        {
            int digits = content.Length - 6;
            if (digits is < 1 or > 2)
            {
                return false;
            }

            for (int i = 6; i < content.Length; i++)
            {
                if (content[i] is < '0' or > '9')
                {
                    return false;
                }
            }

            return true;
        }

        return false;
    }

    // ---- Step 3: resolution ----

    private static void Resolve(SectionScan scan, string where, List<string> errors)
    {
        bool hasDate = false;
        bool hasDigit = false;
        bool hasText = false;
        foreach (NumberFormatToken token in scan.Tokens)
        {
            switch (token.Kind)
            {
                case NumberFormatTokenKind.Year:
                case NumberFormatTokenKind.RawMonthOrMinute:
                case NumberFormatTokenKind.Day:
                case NumberFormatTokenKind.Hour:
                case NumberFormatTokenKind.Second:
                case NumberFormatTokenKind.Elapsed:
                case NumberFormatTokenKind.AmPm:
                case NumberFormatTokenKind.EraName:
                    hasDate = true;
                    break;
                case NumberFormatTokenKind.Locale:
                    hasDate |= token.Char != '\0';
                    break;
                case NumberFormatTokenKind.Digit:
                    hasDigit |= token.Part != NumberFormatDigitPart.Exponent;
                    break;
                case NumberFormatTokenKind.TextValue:
                    hasText = true;
                    break;
                default:
                    break;
            }
        }

        if (hasText && (hasDigit || hasDate))
        {
            errors.Add(where + "'@' cannot be combined with digit placeholders or date and time tokens.");
        }

        List<NumberFormatToken> resolved = hasDate ? ResolveDateTime(scan.Tokens) : ResolveNumeric(scan.Tokens, hasDigit);
        scan.Tokens = MergeLiterals(resolved);
    }

    private static List<NumberFormatToken> ResolveDateTime(List<NumberFormatToken> raw)
    {
        // Pass 1: placeholders have no meaning in a date section. Only the digits after the decimal point that follows a
        // seconds token (fractional seconds) keep a meaning; everything else becomes a literal.
        var tokens = new List<NumberFormatToken>(raw.Count);
        for (int i = 0; i < raw.Count; i++)
        {
            NumberFormatToken token = raw[i];
            switch (token.Kind)
            {
                case NumberFormatTokenKind.RawDot:
                    if (tokens.Count > 0 && IsSeconds(tokens[tokens.Count - 1]) && i + 1 < raw.Count && IsZeroPlaceholder(raw[i + 1]))
                    {
                        int zeros = 0;
                        while (i + 1 < raw.Count && IsZeroPlaceholder(raw[i + 1]) && zeros < MaxFractionalSecondDigits)
                        {
                            zeros++;
                            i++;
                        }

                        tokens.Add(new NumberFormatToken(NumberFormatTokenKind.FractionalSeconds, zeros));
                    }
                    else
                    {
                        AddLiteral(tokens, ".");
                    }

                    break;
                case NumberFormatTokenKind.RawComma:
                    AddLiteral(tokens, ",");
                    break;
                case NumberFormatTokenKind.RawSlash:
                    AddLiteral(tokens, "/");
                    break;
                case NumberFormatTokenKind.RawDigit:
                case NumberFormatTokenKind.Digit:
                    AddLiteral(tokens, token.Char);
                    break;
                case NumberFormatTokenKind.Exponent:
                    AddLiteral(tokens, token.Char);
                    AddLiteral(tokens, token.Count == 1 ? '+' : '-');
                    break;
                default:
                    tokens.Add(token);
                    break;
            }
        }

        // Pass 2: m is a minute when the nearest date or time token before it is an hour, or the nearest one after it is a
        // seconds token (section 6.13.9). Three or more letters are always the month name.
        for (int i = 0; i < tokens.Count; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind != NumberFormatTokenKind.RawMonthOrMinute)
            {
                continue;
            }

            bool minute = false;
            if (token.Count <= 2)
            {
                int before = i - 1;
                while (before >= 0 && !IsDateTimeToken(tokens[before]))
                {
                    before--;
                }

                int after = i + 1;
                while (after < tokens.Count && !IsDateTimeToken(tokens[after]))
                {
                    after++;
                }

                minute = (before >= 0 && IsHour(tokens[before])) || (after < tokens.Count && IsSeconds(tokens[after]));
            }

            tokens[i] = new NumberFormatToken(minute ? NumberFormatTokenKind.Minute : NumberFormatTokenKind.Month, token.Count);
        }

        return tokens;
    }

    private static bool IsZeroPlaceholder(NumberFormatToken token)
    {
        return token.Kind == NumberFormatTokenKind.Digit && token.Char == '0' && token.Part != NumberFormatDigitPart.Exponent;
    }

    private static bool IsSeconds(NumberFormatToken token)
    {
        return token.Kind == NumberFormatTokenKind.Second || (token.Kind == NumberFormatTokenKind.Elapsed && token.Char == 's');
    }

    private static bool IsHour(NumberFormatToken token)
    {
        return token.Kind == NumberFormatTokenKind.Hour || (token.Kind == NumberFormatTokenKind.Elapsed && token.Char == 'h');
    }

    private static bool IsDateTimeToken(NumberFormatToken token)
    {
        return token.Kind is NumberFormatTokenKind.Year
            or NumberFormatTokenKind.Month
            or NumberFormatTokenKind.Minute
            or NumberFormatTokenKind.RawMonthOrMinute
            or NumberFormatTokenKind.Day
            or NumberFormatTokenKind.Hour
            or NumberFormatTokenKind.Second
            or NumberFormatTokenKind.Elapsed;
    }

    private static List<NumberFormatToken> ResolveNumeric(List<NumberFormatToken> raw, bool hasDigit)
    {
        var tokens = new List<NumberFormatToken>(raw);
        if (!hasDigit)
        {
            for (int i = 0; i < tokens.Count; i++)
            {
                tokens[i] = tokens[i].Kind switch
                {
                    NumberFormatTokenKind.RawDot => new NumberFormatToken(NumberFormatTokenKind.Literal, Text: "."),
                    NumberFormatTokenKind.RawComma => new NumberFormatToken(NumberFormatTokenKind.Literal, Text: ","),
                    NumberFormatTokenKind.RawSlash => new NumberFormatToken(NumberFormatTokenKind.Literal, Text: "/"),
                    NumberFormatTokenKind.RawDigit => new NumberFormatToken(NumberFormatTokenKind.Literal, Text: tokens[i].Char.ToString()),
                    _ => tokens[i],
                };
            }

            return tokens;
        }

        // The decimal point is the first dot of a section with digit placeholders; later dots are literals. Placeholders
        // before it are integer digits and after it fraction digits.
        bool seenDot = false;
        for (int i = 0; i < tokens.Count; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind == NumberFormatTokenKind.RawDot)
            {
                tokens[i] = seenDot
                    ? new NumberFormatToken(NumberFormatTokenKind.Literal, Text: ".")
                    : new NumberFormatToken(NumberFormatTokenKind.DecimalPoint);
                seenDot = true;
            }
            else if (token.Kind == NumberFormatTokenKind.Digit && token.Part == NumberFormatDigitPart.None)
            {
                tokens[i] = token with { Part = seenDot ? NumberFormatDigitPart.Fraction : NumberFormatDigitPart.Integer };
            }
        }

        ResolveFraction(tokens);
        ResolveCommas(tokens);

        for (int i = 0; i < tokens.Count; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind == NumberFormatTokenKind.RawSlash)
            {
                tokens[i] = new NumberFormatToken(NumberFormatTokenKind.Literal, Text: "/");
            }
            else if (token.Kind == NumberFormatTokenKind.RawDigit)
            {
                tokens[i] = new NumberFormatToken(NumberFormatTokenKind.Literal, Text: token.Char.ToString());
            }
        }

        return tokens;
    }

    /// <summary>
    /// The first fraction bar that follows an integer-part digit placeholder and is followed by a digit placeholder or a fixed
    /// denominator starts a fraction; the digit placeholders directly before it are the numerator (section 6.13.6).
    /// </summary>
    private static void ResolveFraction(List<NumberFormatToken> tokens)
    {
        for (int slash = 1; slash < tokens.Count - 1; slash++)
        {
            if (tokens[slash].Kind != NumberFormatTokenKind.RawSlash
                || tokens[slash - 1].Kind != NumberFormatTokenKind.Digit
                || tokens[slash - 1].Part != NumberFormatDigitPart.Integer)
            {
                continue;
            }

            NumberFormatToken next = tokens[slash + 1];
            bool fixedDenominator = next.Kind == NumberFormatTokenKind.RawDigit;
            bool variableDenominator = next.Kind == NumberFormatTokenKind.Digit && next.Part == NumberFormatDigitPart.Integer;
            if (!fixedDenominator && !variableDenominator)
            {
                continue;
            }

            for (int j = slash - 1; j >= 0 && tokens[j].Kind == NumberFormatTokenKind.Digit && tokens[j].Part == NumberFormatDigitPart.Integer; j--)
            {
                tokens[j] = tokens[j] with { Part = NumberFormatDigitPart.Numerator };
            }

            if (fixedDenominator)
            {
                int denominator = 0;
                int digits = 0;
                int end = slash + 1;
                while (end < tokens.Count
                    && digits < MaxDenominatorDigits
                    && (tokens[end].Kind == NumberFormatTokenKind.RawDigit || (tokens[end].Kind == NumberFormatTokenKind.Digit && tokens[end].Char == '0' && tokens[end].Part == NumberFormatDigitPart.Integer)))
                {
                    denominator = (denominator * 10) + (tokens[end].Char - '0');
                    digits++;
                    end++;
                }

                tokens.RemoveRange(slash + 1, end - slash - 1);
                tokens[slash] = new NumberFormatToken(NumberFormatTokenKind.FractionSlash, denominator);
            }
            else
            {
                for (int j = slash + 1; j < tokens.Count && tokens[j].Kind == NumberFormatTokenKind.Digit && tokens[j].Part == NumberFormatDigitPart.Integer; j++)
                {
                    tokens[j] = tokens[j] with { Part = NumberFormatDigitPart.Denominator };
                }

                tokens[slash] = new NumberFormatToken(NumberFormatTokenKind.FractionSlash);
            }

            return;
        }
    }

    /// <summary>
    /// A comma between integer placeholders groups thousands. A comma after the last digit placeholder, with no placeholder
    /// between it and the decimal point or the end of the numeric part, divides by 1,000. Any other comma is a literal.
    /// </summary>
    private static void ResolveCommas(List<NumberFormatToken> tokens)
    {
        int firstInteger = -1;
        int lastInteger = -1;
        int lastFraction = -1;
        int decimalPoint = -1;
        int exponent = tokens.Count;
        for (int i = 0; i < tokens.Count; i++)
        {
            NumberFormatToken token = tokens[i];
            if (token.Kind == NumberFormatTokenKind.Digit && token.Part == NumberFormatDigitPart.Integer)
            {
                firstInteger = firstInteger < 0 ? i : firstInteger;
                lastInteger = i;
            }
            else if (token.Kind == NumberFormatTokenKind.Digit && token.Part == NumberFormatDigitPart.Fraction)
            {
                lastFraction = i;
            }
            else if (token.Kind == NumberFormatTokenKind.DecimalPoint)
            {
                decimalPoint = i;
            }
            else if (token.Kind == NumberFormatTokenKind.Exponent && exponent == tokens.Count)
            {
                exponent = i;
            }
        }

        for (int i = 0; i < tokens.Count; i++)
        {
            if (tokens[i].Kind != NumberFormatTokenKind.RawComma)
            {
                continue;
            }

            NumberFormatTokenKind kind = NumberFormatTokenKind.Literal;
            if (i < exponent)
            {
                if (decimalPoint < 0 || i < decimalPoint)
                {
                    if (firstInteger >= 0 && firstInteger < i)
                    {
                        kind = lastInteger > i ? NumberFormatTokenKind.Grouping : NumberFormatTokenKind.Scaling;
                    }
                }
                else if (lastFraction >= 0 && lastFraction < i)
                {
                    kind = NumberFormatTokenKind.Scaling;
                }
                else if (lastFraction < 0 && firstInteger >= 0)
                {
                    // 0.,: nothing follows the decimal point but the comma.
                    kind = NumberFormatTokenKind.Scaling;
                }
            }

            tokens[i] = kind == NumberFormatTokenKind.Literal
                ? new NumberFormatToken(NumberFormatTokenKind.Literal, Text: ",")
                : new NumberFormatToken(kind);
        }
    }

    private static List<NumberFormatToken> MergeLiterals(List<NumberFormatToken> tokens)
    {
        var merged = new List<NumberFormatToken>(tokens.Count);
        foreach (NumberFormatToken token in tokens)
        {
            if (token.Kind == NumberFormatTokenKind.Literal)
            {
                AddLiteral(merged, token.Text ?? string.Empty);
            }
            else
            {
                merged.Add(token);
            }
        }

        return merged;
    }

    /// <summary>The state of a section while it is tokenized.</summary>
    private sealed class SectionScan
    {
        internal List<NumberFormatToken> Tokens { get; set; } = [];

        internal int? Color { get; set; }

        internal NumberFormatCondition? Condition { get; set; }
    }
}
