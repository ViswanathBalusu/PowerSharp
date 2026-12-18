// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>
/// The 13 P1 text functions of spec 16 section 6.11.8 (FR-CHM-308): <c>TEXT</c>, <c>VALUE</c>, <c>LEFT</c>, <c>RIGHT</c>, <c>MID</c>, <c>LEN</c>,
/// <c>FIND</c>, <c>SEARCH</c>, <c>UPPER</c>, <c>LOWER</c>, <c>TRIM</c>, <c>SUBSTITUTE</c> and <c>REPT</c>. <see cref="Register"/> binds them to
/// <see cref="FunctionBindings"/>.
/// </summary>
/// <remarks>
/// <para>
/// Lengths and positions count UTF-16 code units, so a function can cut a surrogate pair, as Excel cuts one. Case is mapped by the invariant
/// culture (<see cref="string.ToUpperInvariant"/>, <see cref="char.ToUpperInvariant(char)"/>), never by the culture of the host. A text result longer
/// than <see cref="Coercion.MaxTextLength"/> code units is <c>#VALUE!</c>, and no result is built before its length is known to fit. A number or a
/// Boolean that a text argument receives is coerced by the table of section 6.11.3 (<see cref="Coercion.ToText(CellValue)"/>), and an error argument
/// is the result, the first one in argument order.
/// </para>
/// <para>
/// <c>TEXT</c> formats a number through <see cref="NumberFormatter"/> in <see cref="GeneralFormatMode.Cell"/> mode with the workbook's
/// <see cref="ChartWorkbookOptions.FormatCulture"/> and its date system; <c>format_text</c> is read with the invariant token set, which is what
/// <see cref="NumberFormatCode.Parse(string)"/> reads. <c>VALUE</c> converts by section 6.11.7 (<see cref="TextToNumber"/>).
/// </para>
/// <para>
/// Decisions where the spec is silent. <c>TEXT</c> gives <c>#VALUE!</c> for a <c>format_text</c> that breaks the grammar of section 6.13.1 (the
/// parsed code would be <c>General</c> and Excel refuses such a code), and empty text for an empty <c>format_text</c>, as Excel does. <c>TEXT</c> of a
/// text value that converts to a number by section 6.11.7 formats that number (<c>TEXT("12","0.00")</c> is <c>12.00</c>), and of any other text
/// applies the text section of the code; of a Boolean gives <c>TRUE</c> or <c>FALSE</c>; of an empty value formats 0. <c>VALUE</c> of an empty cell
/// is 0 and of a Boolean is <c>#VALUE!</c>. <c>LEFT</c>, <c>RIGHT</c>, <c>MID</c> and <c>REPT</c> give <c>#VALUE!</c> for a count below 0 before it is
/// truncated (<c>-0.5</c> is negative), and an empty count (<c>LEFT("abc",)</c>) is 0. <c>FIND</c> and <c>SEARCH</c> give <c>#VALUE!</c> for a
/// <c>start_num</c> below 1 or beyond the length of <c>within_text</c>, and for an empty <c>find_text</c> give <c>start_num</c>. <c>SEARCH</c> reads
/// at most <c>20,000,000</c> pattern steps and gives <c>#VALUE!</c> beyond them, so that a pattern of many <c>*</c> over a long text ends.
/// <c>SUBSTITUTE</c> finds occurrences from the left without overlap. <c>SUBSTITUTE</c> with an empty <c>instance_num</c> argument has instance 0 and
/// so gives <c>#VALUE!</c>.
/// </para>
/// </remarks>
internal static class TextFunctions
{
    private const long MaxSearchSteps = 20_000_000;

    private enum TokenKind : byte
    {
        Literal,
        Any,
        Star,
    }

    private readonly record struct Token(TokenKind Kind, char Value);

    /// <summary>Binds the text functions.</summary>
    /// <param name="bindings">The bindings to add them to.</param>
    /// <exception cref="ArgumentNullException"><paramref name="bindings"/> is <see langword="null"/>.</exception>
    internal static void Register(FunctionBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(bindings);
        bindings.Set(FormulaFunctionId.Text, Text);
        bindings.Set(FormulaFunctionId.Value, Value);
        bindings.Set(FormulaFunctionId.Left, static call => Edge(call, true));
        bindings.Set(FormulaFunctionId.Right, static call => Edge(call, false));
        bindings.Set(FormulaFunctionId.Mid, Mid);
        bindings.Set(FormulaFunctionId.Len, Len);
        bindings.Set(FormulaFunctionId.Find, static call => Find(call, false));
        bindings.Set(FormulaFunctionId.Search, static call => Find(call, true));
        bindings.Set(FormulaFunctionId.Upper, static call => Case(call, true));
        bindings.Set(FormulaFunctionId.Lower, static call => Case(call, false));
        bindings.Set(FormulaFunctionId.Trim, Trim);
        bindings.Set(FormulaFunctionId.Substitute, Substitute);
        bindings.Set(FormulaFunctionId.Rept, Rept);
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Results and arguments.

    private static FormulaValue FromError(CellError error)
    {
        return FormulaValue.FromError(error);
    }

    private static FormulaValue FromNumber(double number)
    {
        return FormulaValue.FromScalar(Coercion.NumberResult(number));
    }

    // A text result; one over the limit of a text value is #VALUE!.
    private static FormulaValue FromText(string text)
    {
        return text.Length > Coercion.MaxTextLength ? FromError(CellError.Value) : FormulaValue.FromScalar(CellValue.FromText(text));
    }

    private static bool TryText(FunctionCall call, int index, out string text, out FormulaValue error)
    {
        CellValue value = call.Text(index);
        if (value.Kind == CellValueKind.Error)
        {
            text = string.Empty;
            error = FormulaValue.FromScalar(value);
            return false;
        }

        text = value.Text!;
        error = default;
        return true;
    }

    private static bool TryNumber(FunctionCall call, int index, out double number, out FormulaValue error)
    {
        CellValue value = call.Number(index);
        if (value.Kind == CellValueKind.Error)
        {
            number = 0d;
            error = FormulaValue.FromScalar(value);
            return false;
        }

        number = value.Number;
        error = default;
        return true;
    }

    // A count of code units from a number that is not negative: its integer part, at most int.MaxValue.
    private static int ToCount(double number)
    {
        double truncated = Math.Truncate(number);
        return truncated >= int.MaxValue ? int.MaxValue : (int)truncated;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Conversion.

    private static FormulaValue Text(FunctionCall call)
    {
        CellValue value = call.Scalar(0);
        if (value.Kind == CellValueKind.Error)
        {
            return FormulaValue.FromScalar(value);
        }

        if (!TryText(call, 1, out string formatText, out FormulaValue error))
        {
            return error;
        }

        if (formatText.Length == 0)
        {
            return FromText(string.Empty);
        }

        var code = NumberFormatCode.Parse(formatText);
        if (code.Errors.Count > 0)
        {
            return FromError(CellError.Value);
        }

        var context = new NumberFormatContext(call.Evaluator.Culture, call.Evaluator.DateSystem, GeneralFormatMode.Cell);
        switch (value.Kind)
        {
            case CellValueKind.Boolean:
                return FromText(value.Boolean ? "TRUE" : "FALSE");
            case CellValueKind.Text:
                return TextToNumber.TryConvert(value.Text!, call.Evaluator.Culture, call.Evaluator.DateSystem, out double converted)
                    ? FromText(NumberFormatter.Format(converted, code, context).Text)
                    : FromText(NumberFormatter.FormatText(value.Text, code, context).Text);
            case CellValueKind.Number:
                return FromText(NumberFormatter.Format(value.Number, code, context).Text);
            default:
                return FromText(NumberFormatter.Format(0d, code, context).Text);
        }
    }

    private static FormulaValue Value(FunctionCall call)
    {
        CellValue value = call.Scalar(0);
        switch (value.Kind)
        {
            case CellValueKind.Number:
            case CellValueKind.Error:
                return FormulaValue.FromScalar(value);
            case CellValueKind.Text:
                return TextToNumber.TryConvert(value.Text!, call.Evaluator.Culture, call.Evaluator.DateSystem, out double number)
                    ? FromNumber(number)
                    : FromError(CellError.Value);
            case CellValueKind.Boolean:
                return FromError(CellError.Value);
            default:
                return FromNumber(0d);
        }
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Pieces of a text.

    private static FormulaValue Edge(FunctionCall call, bool left)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error))
        {
            return error;
        }

        int count = 1;
        if (call.ArgumentCount > 1)
        {
            if (!TryNumber(call, 1, out double requested, out error))
            {
                return error;
            }

            if (requested < 0d)
            {
                return FromError(CellError.Value);
            }

            count = ToCount(requested);
        }

        if (count >= text.Length)
        {
            return FromText(text);
        }

        return FromText(left ? text[..count] : text[^count..]);
    }

    private static FormulaValue Mid(FunctionCall call)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error) || !TryNumber(call, 1, out double start, out error) || !TryNumber(call, 2, out double length, out error))
        {
            return error;
        }

        start = Math.Truncate(start);
        if (start < 1d || length < 0d)
        {
            return FromError(CellError.Value);
        }

        if (start > text.Length)
        {
            return FromText(string.Empty);
        }

        int first = (int)start - 1;
        int available = text.Length - first;
        int count = ToCount(length);
        return FromText(text.Substring(first, count >= available ? available : count));
    }

    private static FormulaValue Len(FunctionCall call)
    {
        return TryText(call, 0, out string text, out FormulaValue error) ? FromNumber(text.Length) : error;
    }

    // FIND (case-sensitive, literal) and SEARCH (case-insensitive, with the wildcards * ? and ~).
    private static FormulaValue Find(FunctionCall call, bool search)
    {
        if (!TryText(call, 0, out string find, out FormulaValue error) || !TryText(call, 1, out string within, out error))
        {
            return error;
        }

        double start = 1d;
        if (call.ArgumentCount > 2 && !TryNumber(call, 2, out start, out error))
        {
            return error;
        }

        start = Math.Truncate(start);
        if (start < 1d || start > within.Length)
        {
            return FromError(CellError.Value);
        }

        int from = (int)start - 1;
        if (find.Length == 0)
        {
            return FromNumber(start);
        }

        int index;
        if (search)
        {
            index = SearchIndex(find, within, from);
            if (index == int.MinValue)
            {
                // The step budget ran out.
                return FromError(CellError.Value);
            }
        }
        else
        {
            index = within.IndexOf(find, from, StringComparison.Ordinal);
        }

        return index < 0 ? FromError(CellError.Value) : FromNumber(index + 1);
    }

    // The index of the first position at or after from where the pattern matches a prefix of the rest of the text; -1 when there is none, int.MinValue when the budget ends.
    private static int SearchIndex(string pattern, string text, int from)
    {
        Token[] tokens = Tokenize(pattern);
        long steps = 0;

        // A leading * matches wherever a later position would, so the first position is the only one to try.
        int last = tokens[0].Kind == TokenKind.Star ? from : text.Length - 1;
        for (int position = from; position <= last; position++)
        {
            if (MatchesPrefix(tokens, text, position, ref steps))
            {
                return position;
            }

            if (steps > MaxSearchSteps)
            {
                return int.MinValue;
            }
        }

        return steps > MaxSearchSteps ? int.MinValue : -1;
    }

    private static Token[] Tokenize(string pattern)
    {
        var tokens = new List<Token>(pattern.Length);
        for (int i = 0; i < pattern.Length; i++)
        {
            char c = pattern[i];
            if (c == '*')
            {
                tokens.Add(new Token(TokenKind.Star, c));
            }
            else if (c == '?')
            {
                tokens.Add(new Token(TokenKind.Any, c));
            }
            else if (c == '~' && i + 1 < pattern.Length)
            {
                i++;
                tokens.Add(new Token(TokenKind.Literal, char.ToUpperInvariant(pattern[i])));
            }
            else
            {
                tokens.Add(new Token(TokenKind.Literal, char.ToUpperInvariant(c)));
            }
        }

        return [.. tokens];
    }

    // Whether the tokens match some prefix of the text from a position: the text need not be used up.
    private static bool MatchesPrefix(Token[] tokens, string text, int position, ref long steps)
    {
        int token = 0;
        int index = position;
        int starToken = -1;
        int starIndex = 0;
        while (token < tokens.Length)
        {
            if (++steps > MaxSearchSteps)
            {
                return false;
            }

            Token current = tokens[token];
            if (current.Kind == TokenKind.Star)
            {
                starToken = token++;
                starIndex = index;
                continue;
            }

            if (index < text.Length && (current.Kind == TokenKind.Any || char.ToUpperInvariant(text[index]) == current.Value))
            {
                token++;
                index++;
                continue;
            }

            if (starToken < 0 || starIndex >= text.Length)
            {
                return false;
            }

            token = starToken + 1;
            index = ++starIndex;
        }

        return true;
    }

    // ---------------------------------------------------------------------------------------------------------------------------------
    // Rewriting a text.

    private static FormulaValue Case(FunctionCall call, bool upper)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error))
        {
            return error;
        }

        return FromText(upper ? text.ToUpperInvariant() : text.ToLowerInvariant());
    }

    // Removes the leading and trailing U+0020 and reduces the runs of U+0020 inside to one; other white space stays.
    private static FormulaValue Trim(FunctionCall call)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error))
        {
            return error;
        }

        var builder = new StringBuilder(text.Length);
        bool pendingSpace = false;
        foreach (char c in text)
        {
            if (c == ' ')
            {
                pendingSpace = builder.Length > 0;
                continue;
            }

            if (pendingSpace)
            {
                builder.Append(' ');
                pendingSpace = false;
            }

            builder.Append(c);
        }

        return FromText(builder.ToString());
    }

    private static FormulaValue Substitute(FunctionCall call)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error)
            || !TryText(call, 1, out string oldText, out error)
            || !TryText(call, 2, out string newText, out error))
        {
            return error;
        }

        double instance = 0d;
        bool single = call.ArgumentCount > 3;
        if (single)
        {
            if (!TryNumber(call, 3, out instance, out error))
            {
                return error;
            }

            instance = Math.Truncate(instance);
            if (instance < 1d)
            {
                return FromError(CellError.Value);
            }
        }

        if (oldText.Length == 0)
        {
            return FromText(text);
        }

        var builder = new StringBuilder();
        int position = 0;
        long found = 0;
        while (true)
        {
            int index = text.IndexOf(oldText, position, StringComparison.Ordinal);
            if (index < 0)
            {
                break;
            }

            found++;
            builder.Append(text, position, index - position);
            position = index + oldText.Length;
            if (!single || found == instance)
            {
                builder.Append(newText);
                if (builder.Length > Coercion.MaxTextLength)
                {
                    return FromError(CellError.Value);
                }

                if (single)
                {
                    break;
                }
            }
            else
            {
                builder.Append(oldText);
            }
        }

        builder.Append(text, position, text.Length - position);
        return FromText(builder.ToString());
    }

    private static FormulaValue Rept(FunctionCall call)
    {
        if (!TryText(call, 0, out string text, out FormulaValue error) || !TryNumber(call, 1, out double times, out error))
        {
            return error;
        }

        if (times < 0d)
        {
            return FromError(CellError.Value);
        }

        times = Math.Truncate(times);
        if (text.Length == 0 || times == 0d)
        {
            return FromText(string.Empty);
        }

        if (times > Coercion.MaxTextLength / text.Length)
        {
            return FromError(CellError.Value);
        }

        return FromText(new StringBuilder(text.Length * (int)times).Insert(0, text, (int)times).ToString());
    }
}
