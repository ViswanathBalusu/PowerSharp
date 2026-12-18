// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>
/// Splits formula text into tokens (spec 16 section 6.11.1, FR-CHM-300, FR-CHM-301): numbers, strings, Booleans, the ten error constants, array
/// constants, cells, column and row ranges, worksheet prefixes (including <c>Sheet1:Sheet3!</c> and <c>[n]Sheet1!</c>), names, function calls with
/// their <c>_xlfn.</c>, <c>_xlfn._xlws.</c> and <c>_xlpm.</c> prefixes, structured references, the spill operator, <c>@</c>, white space and the
/// operators. The grammar of section 6.11.2 is the parser's (T16.20.02).
/// </summary>
/// <remarks>
/// <para>
/// The text is the formula without the leading <c>=</c>, in the file format's notation: <c>.</c> is the decimal point and <c>,</c> separates
/// arguments, whatever the culture of the thread; no call here reads a culture. The tokens cover the text without a gap, ending with
/// <see cref="FormulaTokenKind.End"/>, and the first problem found is reported with the zero-based offset of its first offending character.
/// For a construct that is not closed (a string, a quoted worksheet name, an array constant, a structured reference) that is the offset of its
/// opening character.
/// </para>
/// <para>
/// Bounds. The scan is one pass over the text and never reads past it. The text may not be longer than
/// <see cref="ChartWorkbookOptions.MaxFormulaLength"/>, which is checked before anything is allocated, and every token has at least one character,
/// so a text of <c>n</c> characters has at most <c>n + 1</c> tokens. Parentheses may not nest deeper than
/// <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/> (a <see cref="FormulaSyntaxException"/>) or than <c>ResourceLimits.MaxFormulaDepth</c>
/// of the budget (a <c>ResourceLimitExceededException</c>, PS0511), and the scan watches the cancellation and the time budget of the operation.
/// A string has at most 255 characters and a name at most 255.
/// </para>
/// <para>
/// Choices beyond the text of the spec: a number may end in <c>.</c> (<c>1.</c>) or start with it (<c>.5</c>); a worksheet name is read unquoted
/// when it consists of letters, digits, <c>_</c> and <c>.</c> and starts with a letter or <c>_</c>, whatever it looks like; the spill operator
/// follows a cell, a name, a structured reference or <c>)</c>; a column or row range that lies outside the grid is read as two operands and a
/// colon (names or numbers), or is an error when it has a <c>$</c>, as a cell outside the grid is.
/// </para>
/// </remarks>
internal static class FormulaTokenizer
{
    /// <summary>The most characters of a string constant, as in Excel.</summary>
    internal const int MaxStringLength = 255;

    private const int MaxStructuredDepth = 2;
    private const string OutsideGrid = "the reference is outside the grid A1:XFD1048576";
    private const string UnequalRows = "the rows of an array constant must have the same length";

    // The index of each literal is the value of its CellError.
    private static readonly string[] s_errorLiterals =
    [
        "#NULL!",
        "#DIV/0!",
        "#VALUE!",
        "#REF!",
        "#NAME?",
        "#NUM!",
        "#N/A",
        "#GETTING_DATA",
        "#SPILL!",
        "#CALC!",
    ];

    /// <summary>Tokenizes formula text and throws for the first problem.</summary>
    /// <param name="text">The formula without the leading <c>=</c>; may be empty.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="budget">The budget of the operation, which gives <c>MaxFormulaDepth</c>, the reporter and the cancellation, or <see langword="null"/> for none.</param>
    /// <param name="cellReference">The cell that holds the formula as A1 text with its worksheet, for the message, or <see langword="null"/>.</param>
    /// <returns>The tokens, ending with <see cref="FormulaTokenKind.End"/>.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormulaSyntaxException">The text is too long, too deeply nested or not made of valid tokens.</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting passes <c>MaxFormulaDepth</c> of the budget, or the time budget is spent.</exception>
    internal static FormulaToken[] Tokenize(string text, ChartWorkbookOptions? options = null, ResourceBudget? budget = null, string? cellReference = null)
    {
        if (!TryTokenize(text, options, budget, out FormulaToken[]? tokens, out int position, out string? reason))
        {
            ThrowSyntax(position, reason, cellReference, budget);
        }

        return tokens;
    }

    /// <summary>Tokenizes formula text without throwing for any text.</summary>
    /// <param name="text">The formula without the leading <c>=</c>; may be empty.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="budget">The budget of the operation, which gives <c>MaxFormulaDepth</c> and the cancellation, or <see langword="null"/> for none.</param>
    /// <param name="tokens">The tokens, ending with <see cref="FormulaTokenKind.End"/>, when the text is valid.</param>
    /// <param name="errorPosition">The zero-based offset of the first offending character, when the text is not valid.</param>
    /// <param name="errorReason">What is wrong, on one line and free of formula text that is not sanitized, when the text is not valid.</param>
    /// <returns><see langword="true"/> when the text is made of valid tokens.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting passes <c>MaxFormulaDepth</c> of the budget, or the time budget is spent.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static bool TryTokenize(
        string text,
        ChartWorkbookOptions? options,
        ResourceBudget? budget,
        [NotNullWhen(true)] out FormulaToken[]? tokens,
        out int errorPosition,
        [NotNullWhen(false)] out string? errorReason)
    {
        ArgumentNullException.ThrowIfNull(text);
        options ??= ChartWorkbookOptions.Default;
        tokens = null;
        errorPosition = 0;
        errorReason = null;
        if (text.Length > options.MaxFormulaLength)
        {
            errorPosition = options.MaxFormulaLength;
            errorReason = string.Create(CultureInfo.InvariantCulture, $"the formula is longer than {options.MaxFormulaLength} characters (ChartWorkbookOptions.MaxFormulaLength)");
            return false;
        }

        var scanner = new Scanner(text, options.MaxEvaluationDepth, budget);
        if (!scanner.Run())
        {
            errorPosition = scanner.ErrorPosition;
            errorReason = scanner.ErrorReason ?? "the formula is not valid";
            return false;
        }

        tokens = scanner.Tokens.ToArray();
        return true;
    }

    [DoesNotReturn]
    private static void ThrowSyntax(int position, string reason, string? cellReference, ResourceBudget? budget)
    {
        var exception = new FormulaSyntaxException(position, reason, cellReference);
        var diagnostic = new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
        };
        (budget?.Diagnostics ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(diagnostic, exception);
    }

    private static bool IsSheetStart(char c)
    {
        return char.IsLetter(c) || c == '_';
    }

    private static bool IsSheetPart(char c)
    {
        return char.IsLetter(c) || char.IsAsciiDigit(c) || c == '_' || c == '.';
    }

    private enum ScanResult
    {
        No,
        Done,
        Failed,
    }

    /// <summary>One pass over the text. It records the first problem and never throws for the text, only for a limit of the operation.</summary>
    private sealed class Scanner
    {
        private readonly string _text;
        private readonly int _maxDepth;
        private readonly int _resourceDepth;
        private readonly ResourceBudget? _budget;
        private CancellationCheckpoint _checkpoint;
        private int _pos;
        private int _depth;

        internal Scanner(string text, int maxDepth, ResourceBudget? budget)
        {
            _text = text;
            _maxDepth = maxDepth;
            _budget = budget;
            _resourceDepth = budget?.Limits.MaxFormulaDepth ?? int.MaxValue;
            _checkpoint = budget is null ? new CancellationCheckpoint(CancellationToken.None) : budget.CreateCheckpoint();
            Tokens = new List<FormulaToken>(Math.Min((text.Length / 2) + 2, 4_096));
        }

        internal List<FormulaToken> Tokens { get; }

        internal int ErrorPosition { get; private set; }

        internal string? ErrorReason { get; private set; }

        internal bool Run()
        {
            while (_pos < _text.Length)
            {
                _checkpoint.Tick();
                if (!ScanToken())
                {
                    return false;
                }
            }

            Tokens.Add(FormulaToken.Simple(FormulaTokenKind.End, _text.Length, 0));
            return true;
        }

        private bool ScanToken()
        {
            char c = _text[_pos];
            switch (c)
            {
                case ' ' or '\r' or '\n':
                    return ScanWhitespace();
                case '"':
                    return ScanString();
                case '\'':
                    return ScanQuotedPrefix();
                case '[':
                    return ScanBracket();
                case '#':
                    return ScanHash();
                case '{':
                    return ScanArray();
                case '$':
                    return ScanDollar();
                case '(':
                    return ScanOpen();
                case ')':
                    if (_depth > 0)
                    {
                        _depth--;
                    }

                    return Emit(FormulaTokenKind.RightParenthesis, 1);
                case '@':
                    return Emit(FormulaTokenKind.At, 1);
                case '+':
                    return Emit(FormulaTokenKind.Plus, 1);
                case '-':
                    return Emit(FormulaTokenKind.Minus, 1);
                case '*':
                    return Emit(FormulaTokenKind.Multiply, 1);
                case '/':
                    return Emit(FormulaTokenKind.Divide, 1);
                case '^':
                    return Emit(FormulaTokenKind.Power, 1);
                case '&':
                    return Emit(FormulaTokenKind.Concatenate, 1);
                case '%':
                    return Emit(FormulaTokenKind.Percent, 1);
                case '=':
                    return Emit(FormulaTokenKind.Equal, 1);
                case ':':
                    return Emit(FormulaTokenKind.Colon, 1);
                case ',':
                    return Emit(FormulaTokenKind.Comma, 1);
                case '<':
                    if (PeekIs(1, '>'))
                    {
                        return Emit(FormulaTokenKind.NotEqual, 2);
                    }

                    return PeekIs(1, '=') ? Emit(FormulaTokenKind.LessOrEqual, 2) : Emit(FormulaTokenKind.Less, 1);
                case '>':
                    return PeekIs(1, '=') ? Emit(FormulaTokenKind.GreaterOrEqual, 2) : Emit(FormulaTokenKind.Greater, 1);
                case ';':
                    return Fail(_pos, "';' separates the rows of an array constant only");
                default:
                    if (char.IsAsciiDigit(c) || (c == '.' && _pos + 1 < _text.Length && char.IsAsciiDigit(_text[_pos + 1])))
                    {
                        return ScanNumberOrRows();
                    }

                    return CellReferenceReader.IsNameStart(c) ? ScanWord() : FailUnexpected(_pos);
            }
        }

        // ------------------------------------------------------------------ simple tokens

        private bool Emit(FormulaTokenKind kind, int length)
        {
            Tokens.Add(FormulaToken.Simple(kind, _pos, length));
            _pos += length;
            return true;
        }

        private bool PeekIs(int offset, char expected)
        {
            int index = _pos + offset;
            return index < _text.Length && _text[index] == expected;
        }

        private bool ScanWhitespace()
        {
            int end = _pos + 1;
            while (end < _text.Length && _text[end] is ' ' or '\r' or '\n')
            {
                end++;
            }

            return Emit(FormulaTokenKind.Whitespace, end - _pos);
        }

        private bool ScanOpen()
        {
            _depth++;
            if (_depth > _maxDepth)
            {
                return Fail(_pos, string.Create(CultureInfo.InvariantCulture, $"the formula is nested deeper than {_maxDepth} levels (ChartWorkbookOptions.MaxEvaluationDepth)"));
            }

            if (_depth > _resourceDepth)
            {
                _budget!.Diagnostics.ThrowLimitExceeded(LimitIds.MaxFormulaDepth, _resourceDepth, _depth);
            }

            return Emit(FormulaTokenKind.LeftParenthesis, 1);
        }

        // ------------------------------------------------------------------ strings, numbers, errors

        private bool ScanString()
        {
            if (!TryReadString(_pos, out int end, out string? value))
            {
                return false;
            }

            Tokens.Add(FormulaToken.ForString(_pos, end - _pos, value));
            _pos = end;
            return true;
        }

        // Reads a string that starts with a quote at the index: at most 255 characters, with "" for one quote.
        private bool TryReadString(int start, out int end, [NotNullWhen(true)] out string? value)
        {
            end = start;
            value = null;
            int i = start + 1;
            int segment = i;
            int count = 0;
            StringBuilder? builder = null;
            while (true)
            {
                if (i >= _text.Length)
                {
                    return Fail(start, "a string is not closed");
                }

                if (_text[i] == '"')
                {
                    if (i + 1 < _text.Length && _text[i + 1] == '"')
                    {
                        if (count == MaxStringLength)
                        {
                            return Fail(i, "a string has at most 255 characters");
                        }

                        builder ??= new StringBuilder();
                        builder.Append(_text, segment, i + 1 - segment);
                        i += 2;
                        segment = i;
                        count++;
                        continue;
                    }

                    break;
                }

                if (count == MaxStringLength)
                {
                    return Fail(i, "a string has at most 255 characters");
                }

                count++;
                i++;
            }

            value = builder is null
                ? _text.Substring(segment, i - segment)
                : builder.Append(_text, segment, i - segment).ToString();
            end = i + 1;
            return true;
        }

        private bool ScanNumberOrRows()
        {
            if (char.IsAsciiDigit(_text[_pos]))
            {
                ScanResult rows = TryScanLineRange(columns: false);
                if (rows != ScanResult.No)
                {
                    return rows == ScanResult.Done;
                }
            }

            if (!TryReadNumber(_pos, out int end, out double value))
            {
                return false;
            }

            Tokens.Add(FormulaToken.ForNumber(_pos, end - _pos, value));
            _pos = end;
            return true;
        }

        // Digits, an optional '.' and digits, and an optional exponent; the text at the index starts with a digit, or with '.' and a digit.
        private bool TryReadNumber(int start, out int end, out double value)
        {
            int i = start;
            value = 0d;
            end = start;
            while (i < _text.Length && char.IsAsciiDigit(_text[i]))
            {
                i++;
            }

            if (i < _text.Length && _text[i] == '.')
            {
                i++;
                while (i < _text.Length && char.IsAsciiDigit(_text[i]))
                {
                    i++;
                }
            }

            if (i < _text.Length && (_text[i] | 0x20) == 'e')
            {
                int j = i + 1;
                if (j < _text.Length && _text[j] is '+' or '-')
                {
                    j++;
                }

                if (j < _text.Length && char.IsAsciiDigit(_text[j]))
                {
                    while (j < _text.Length && char.IsAsciiDigit(_text[j]))
                    {
                        j++;
                    }

                    i = j;
                }
            }

            if (!double.TryParse(_text.AsSpan(start, i - start), NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent, CultureInfo.InvariantCulture, out value)
                || !double.IsFinite(value))
            {
                return Fail(start, "the number is too large");
            }

            end = i;
            return true;
        }

        private bool TryMatchError(int start, out int length, out CellError error)
        {
            for (int k = 0; k < s_errorLiterals.Length; k++)
            {
                string literal = s_errorLiterals[k];
                if (string.Compare(_text, start, literal, 0, literal.Length, StringComparison.OrdinalIgnoreCase) == 0)
                {
                    length = literal.Length;
                    error = (CellError)k;
                    return true;
                }
            }

            length = 0;
            error = CellError.Null;
            return false;
        }

        private bool ScanHash()
        {
            if (TryMatchError(_pos, out int length, out CellError error))
            {
                Tokens.Add(FormulaToken.ForError(_pos, length, error));
                _pos += length;
                return true;
            }

            if (Tokens.Count > 0 && Tokens[^1].Kind is FormulaTokenKind.Cell or FormulaTokenKind.Name or FormulaTokenKind.RightParenthesis or FormulaTokenKind.StructuredReference)
            {
                return Emit(FormulaTokenKind.Spill, 1);
            }

            return Fail(_pos, "'#' is neither an error constant nor the spill operator after a reference");
        }

        // ------------------------------------------------------------------ cells and ranges

        private bool ScanDollar()
        {
            char next = _pos + 1 < _text.Length ? _text[_pos + 1] : '\0';
            if (!char.IsAsciiLetterOrDigit(next))
            {
                return FailUnexpected(_pos);
            }

            ScanResult range = TryScanLineRange(columns: !char.IsAsciiDigit(next));
            if (range != ScanResult.No)
            {
                return range == ScanResult.Done;
            }

            ScanResult cell = TryScanCell();
            return cell == ScanResult.No ? FailUnexpected(_pos) : cell == ScanResult.Done;
        }

        // $?letters:$?letters or $?digits:$?digits at the position, inside the grid.
        private ScanResult TryScanLineRange(bool columns)
        {
            int start = _pos;
            int i = start;
            bool firstAbsolute = i < _text.Length && _text[i] == '$';
            if (firstAbsolute)
            {
                i++;
            }

            if (!ReadLine(ref i, columns, out int first, out bool firstInGrid) || i >= _text.Length || _text[i] != ':')
            {
                return ScanResult.No;
            }

            i++;
            bool secondAbsolute = i < _text.Length && _text[i] == '$';
            if (secondAbsolute)
            {
                i++;
            }

            if (!ReadLine(ref i, columns, out int second, out bool secondInGrid) || !IsReferenceBoundary(i))
            {
                return ScanResult.No;
            }

            if (!firstInGrid || !secondInGrid)
            {
                if (firstAbsolute || secondAbsolute)
                {
                    Fail(start, OutsideGrid);
                    return ScanResult.Failed;
                }

                return ScanResult.No;
            }

            FormulaTokenKind kind = columns ? FormulaTokenKind.ColumnRange : FormulaTokenKind.RowRange;
            Tokens.Add(FormulaToken.ForRange(kind, start, i - start, first, second, firstAbsolute, secondAbsolute));
            _pos = i;
            return ScanResult.Done;
        }

        // One to three letters (a column) or digits (a row); the index is zero-based and 0 when the line is outside the grid.
        private bool ReadLine(ref int i, bool columns, out int index, out bool inGrid)
        {
            index = 0;
            inGrid = false;
            int begin = i;
            long value = 0;
            if (columns)
            {
                while (i < _text.Length && i - begin < 4 && char.IsAsciiLetter(_text[i]))
                {
                    value = (value * 26) + ((_text[i] | 0x20) - 'a' + 1);
                    i++;
                }

                if (i == begin || i - begin > 3)
                {
                    return false;
                }

                inGrid = value <= SpreadsheetGrid.MaxColumns;
            }
            else
            {
                while (i < _text.Length && char.IsAsciiDigit(_text[i]))
                {
                    value = Math.Min((value * 10) + (_text[i] - '0'), 100_000_000);
                    i++;
                }

                if (i == begin)
                {
                    return false;
                }

                inGrid = value >= 1 && value <= SpreadsheetGrid.MaxRows;
            }

            index = inGrid ? (int)value - 1 : 0;
            return true;
        }

        // $?letters$?digits at the position: a cell inside the grid; outside it, a name unless a $ is written.
        private ScanResult TryScanCell()
        {
            int start = _pos;
            int i = start;
            bool columnAbsolute = i < _text.Length && _text[i] == '$';
            if (columnAbsolute)
            {
                i++;
            }

            int lettersStart = i;
            long column = 0;
            while (i < _text.Length && i - lettersStart < 4 && char.IsAsciiLetter(_text[i]))
            {
                column = (column * 26) + ((_text[i] | 0x20) - 'a' + 1);
                i++;
            }

            if (i == lettersStart || i - lettersStart > 3)
            {
                return ScanResult.No;
            }

            bool rowAbsolute = i < _text.Length && _text[i] == '$';
            if (rowAbsolute)
            {
                i++;
            }

            int digitsStart = i;
            long row = 0;
            while (i < _text.Length && char.IsAsciiDigit(_text[i]))
            {
                row = Math.Min((row * 10) + (_text[i] - '0'), 100_000_000);
                i++;
            }

            if (i == digitsStart || !IsReferenceBoundary(i))
            {
                return ScanResult.No;
            }

            if (column > SpreadsheetGrid.MaxColumns || row < 1 || row > SpreadsheetGrid.MaxRows)
            {
                if (columnAbsolute || rowAbsolute)
                {
                    Fail(start, OutsideGrid);
                    return ScanResult.Failed;
                }

                return ScanResult.No;
            }

            Tokens.Add(FormulaToken.ForCell(start, i - start, (int)row - 1, (int)column - 1, rowAbsolute, columnAbsolute));
            _pos = i;
            return ScanResult.Done;
        }

        // After a reference: the end, or a character that cannot continue a name, open a call or close a worksheet name.
        private bool IsReferenceBoundary(int index)
        {
            return index >= _text.Length || !(CellReferenceReader.IsNamePart(_text[index]) || _text[index] is '(' or '!');
        }

        // ------------------------------------------------------------------ names, functions, worksheet prefixes

        private bool ScanWord()
        {
            int start = _pos;
            if (TryReadSheetNames(start, out int prefixEnd, out string? first, out string? last))
            {
                Tokens.Add(FormulaToken.ForSheetPrefix(start, prefixEnd - start, new FormulaSheetPrefix(null, first, last)));
                _pos = prefixEnd;
                return true;
            }

            ScanResult range = TryScanLineRange(columns: true);
            if (range == ScanResult.No)
            {
                range = TryScanCell();
            }

            if (range != ScanResult.No)
            {
                return range == ScanResult.Done;
            }

            int end = start + 1;
            while (end < _text.Length && CellReferenceReader.IsNamePart(_text[end]))
            {
                end++;
            }

            if (end - start > CellReferenceReader.MaxNameLength)
            {
                return Fail(start + CellReferenceReader.MaxNameLength, "a name has at most 255 characters");
            }

            ReadOnlySpan<char> word = _text.AsSpan(start, end - start);
            FormulaPrefix prefix = DetectPrefix(word, out int prefixLength);
            ReadOnlySpan<char> name = word[prefixLength..];
            if (CellReferenceReader.IsR1C1Reference(name))
            {
                return Fail(start, "'R', 'C' and R1C1 references are not names");
            }

            if (end < _text.Length && _text[end] == '(')
            {
                Tokens.Add(FormulaToken.ForName(FormulaTokenKind.Function, start, end - start, prefix, name.ToString()));
            }
            else if (prefix == FormulaPrefix.None && (name.Equals("TRUE", StringComparison.OrdinalIgnoreCase) || name.Equals("FALSE", StringComparison.OrdinalIgnoreCase)))
            {
                Tokens.Add(FormulaToken.ForBoolean(start, end - start, name.Length == 4));
            }
            else if (prefix == FormulaPrefix.None && end < _text.Length && _text[end] == '[')
            {
                _pos = end;
                return ScanStructured(start, end, name.ToString());
            }
            else
            {
                Tokens.Add(FormulaToken.ForName(FormulaTokenKind.Name, start, end - start, prefix, name.ToString()));
            }

            _pos = end;
            return true;
        }

        // The prefix is read in any case and only when a name follows it.
        private static FormulaPrefix DetectPrefix(ReadOnlySpan<char> word, out int length)
        {
            const string FutureWorksheet = "_xlfn._xlws.";
            const string Future = "_xlfn.";
            const string Parameter = "_xlpm.";
            length = 0;
            if (word.StartsWith(FutureWorksheet, StringComparison.OrdinalIgnoreCase) && StartsName(word, FutureWorksheet.Length))
            {
                length = FutureWorksheet.Length;
                return FormulaPrefix.FutureWorksheet;
            }

            if (word.StartsWith(Future, StringComparison.OrdinalIgnoreCase) && StartsName(word, Future.Length))
            {
                length = Future.Length;
                return FormulaPrefix.Future;
            }

            if (word.StartsWith(Parameter, StringComparison.OrdinalIgnoreCase) && StartsName(word, Parameter.Length))
            {
                length = Parameter.Length;
                return FormulaPrefix.Parameter;
            }

            return FormulaPrefix.None;
        }

        private static bool StartsName(ReadOnlySpan<char> word, int index)
        {
            return index < word.Length && CellReferenceReader.IsNameStart(word[index]);
        }

        // Name! or Name:Name! at the index, written without quotes; one or two names of letters, digits, '_' and '.' (the first starts with a letter or '_').
        private bool TryReadSheetNames(int start, out int end, out string? first, out string? last)
        {
            end = start;
            first = null;
            last = null;
            if (start >= _text.Length || !IsSheetStart(_text[start]))
            {
                return false;
            }

            int i = start + 1;
            while (i < _text.Length && IsSheetPart(_text[i]))
            {
                i++;
            }

            if (i >= _text.Length)
            {
                return false;
            }

            if (_text[i] == '!')
            {
                first = _text.Substring(start, i - start);
                end = i + 1;
                return true;
            }

            if (_text[i] != ':')
            {
                return false;
            }

            int second = i + 1;
            int j = second;
            while (j < _text.Length && IsSheetPart(_text[j]))
            {
                j++;
            }

            if (j == second || j >= _text.Length || _text[j] != '!')
            {
                return false;
            }

            first = _text.Substring(start, i - start);
            last = _text.Substring(second, j - second);
            end = j + 1;
            return true;
        }

        private bool ScanQuotedPrefix()
        {
            int start = _pos;
            int i = start + 1;
            int segment = i;
            StringBuilder? builder = null;
            while (true)
            {
                if (i >= _text.Length)
                {
                    return Fail(start, "a quoted worksheet name is not closed");
                }

                if (_text[i] == '\'')
                {
                    if (i + 1 < _text.Length && _text[i + 1] == '\'')
                    {
                        builder ??= new StringBuilder();
                        builder.Append(_text, segment, i + 1 - segment);
                        i += 2;
                        segment = i;
                        continue;
                    }

                    break;
                }

                i++;
            }

            string name = builder is null
                ? _text.Substring(segment, i - segment)
                : builder.Append(_text, segment, i - segment).ToString();
            int after = i + 1;
            if (name.Length == 0)
            {
                return Fail(start, "the worksheet name is empty");
            }

            if (after >= _text.Length || _text[after] != '!')
            {
                return Fail(after, "a quoted worksheet name must be followed by '!'");
            }

            if (!TryParseQuotedSheets(name, out FormulaSheetPrefix? prefix, out string? reason))
            {
                return Fail(start, reason);
            }

            Tokens.Add(FormulaToken.ForSheetPrefix(start, after + 1 - start, prefix));
            _pos = after + 1;
            return true;
        }

        // The unquoted text of a quoted worksheet name: [n]Sheet1, Sheet1:Sheet3 or [n]Sheet1:Sheet3.
        private static bool TryParseQuotedSheets(string name, [NotNullWhen(true)] out FormulaSheetPrefix? prefix, [NotNullWhen(false)] out string? reason)
        {
            prefix = null;
            reason = null;
            int? workbook = null;
            string rest = name;
            if (name[0] == '[')
            {
                int close = name.IndexOf(']', StringComparison.Ordinal);
                if (close < 2 || close > 10 || !TryParseIndex(name.AsSpan(1, close - 1), out int index))
                {
                    reason = "the index of an external workbook must be a number in brackets";
                    return false;
                }

                workbook = index;
                rest = name[(close + 1)..];
            }

            if (rest.Length == 0)
            {
                prefix = new FormulaSheetPrefix(workbook, null, null);
                return true;
            }

            int colon = rest.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                prefix = new FormulaSheetPrefix(workbook, rest, null);
                return true;
            }

            string first = rest[..colon];
            string last = rest[(colon + 1)..];
            if (first.Length == 0 || last.Length == 0 || last.Contains(':', StringComparison.Ordinal))
            {
                reason = "a reference over several worksheets names two, as in Sheet1:Sheet3";
                return false;
            }

            prefix = new FormulaSheetPrefix(workbook, first, last);
            return true;
        }

        private static bool TryParseIndex(ReadOnlySpan<char> digits, out int index)
        {
            index = 0;
            if (digits.Length is 0 or > 9)
            {
                return false;
            }

            foreach (char c in digits)
            {
                if (!char.IsAsciiDigit(c))
                {
                    return false;
                }

                index = (index * 10) + (c - '0');
            }

            return true;
        }

        // '[' starts either the external workbook index of a worksheet prefix ([1]Sheet1!, [1]!Name) or a structured reference without a table name.
        private bool ScanBracket()
        {
            int start = _pos;
            int i = start + 1;
            while (i < _text.Length && char.IsAsciiDigit(_text[i]))
            {
                i++;
            }

            if (i > start + 1 && i < _text.Length && _text[i] == ']' && TryParseIndex(_text.AsSpan(start + 1, i - start - 1), out int index))
            {
                int after = i + 1;
                if (after < _text.Length && _text[after] == '!')
                {
                    Tokens.Add(FormulaToken.ForSheetPrefix(start, after + 1 - start, new FormulaSheetPrefix(index, null, null)));
                    _pos = after + 1;
                    return true;
                }

                if (after < _text.Length && IsSheetStart(_text[after]))
                {
                    if (!TryReadSheetNames(after, out int end, out string? first, out string? last))
                    {
                        return Fail(start, "the index of an external workbook must be followed by a worksheet name and '!'");
                    }

                    Tokens.Add(FormulaToken.ForSheetPrefix(start, end - start, new FormulaSheetPrefix(index, first, last)));
                    _pos = end;
                    return true;
                }
            }

            return ScanStructured(start, start, null);
        }

        // From the '[' at the index to its closing ']': a name of a column or a specifier; ' escapes the next character.
        private bool ScanStructured(int tokenStart, int bracketStart, string? tableName)
        {
            int i = bracketStart;
            int depth = 0;
            while (i < _text.Length)
            {
                char c = _text[i];
                if (c == '\'')
                {
                    i += 2;
                    continue;
                }

                if (c == '[')
                {
                    depth++;
                    if (depth > MaxStructuredDepth)
                    {
                        return Fail(i, "the brackets of a structured reference nest at most 2 levels deep");
                    }
                }
                else if (c == ']')
                {
                    depth--;
                    if (depth == 0)
                    {
                        i++;
                        string specifier = _text.Substring(bracketStart, i - bracketStart);
                        Tokens.Add(FormulaToken.ForStructuredReference(tokenStart, i - tokenStart, new FormulaStructuredReference(tableName, specifier)));
                        _pos = i;
                        return true;
                    }
                }

                i++;
            }

            return Fail(bracketStart, "a structured reference is not closed");
        }

        // ------------------------------------------------------------------ array constants

        private bool ScanArray()
        {
            int start = _pos;
            int i = start + 1;
            var values = new List<CellValue>();
            int rows = 0;
            int columns = -1;
            int column = 0;
            while (true)
            {
                i = SkipWhitespace(i);
                if (i >= _text.Length)
                {
                    return Fail(start, "an array constant is not closed");
                }

                if (columns >= 0 && column >= columns)
                {
                    return Fail(i, UnequalRows);
                }

                if (!ReadArrayElement(ref i, out CellValue value))
                {
                    return false;
                }

                values.Add(value);
                column++;
                i = SkipWhitespace(i);
                if (i >= _text.Length)
                {
                    return Fail(start, "an array constant is not closed");
                }

                char c = _text[i];
                if (c == ',')
                {
                    i++;
                    continue;
                }

                if (c is not (';' or '}'))
                {
                    return Fail(i, "the values of an array constant are separated with ',' and its rows with ';'");
                }

                if (columns < 0)
                {
                    columns = column;
                }
                else if (column != columns)
                {
                    return Fail(i, UnequalRows);
                }

                rows++;
                column = 0;
                i++;
                if (c == '}')
                {
                    break;
                }
            }

            Tokens.Add(FormulaToken.ForArray(start, i - start, new FormulaArrayConstant(rows, columns, values.ToArray())));
            _pos = i;
            return true;
        }

        private int SkipWhitespace(int i)
        {
            while (i < _text.Length && _text[i] is ' ' or '\r' or '\n')
            {
                i++;
            }

            return i;
        }

        private bool ReadArrayElement(ref int i, out CellValue value)
        {
            value = default;
            char c = _text[i];
            if (c == '"')
            {
                if (!TryReadString(i, out int stringEnd, out string? text))
                {
                    return false;
                }

                value = CellValue.FromText(text);
                i = stringEnd;
                return true;
            }

            if (c == '#')
            {
                if (!TryMatchError(i, out int length, out CellError error))
                {
                    return Fail(i, "'#' does not start an error constant");
                }

                value = CellValue.FromError(error);
                i += length;
                return true;
            }

            bool negative = c == '-';
            int numberStart = negative ? i + 1 : i;
            if (numberStart < _text.Length && (char.IsAsciiDigit(_text[numberStart]) || (_text[numberStart] == '.' && numberStart + 1 < _text.Length && char.IsAsciiDigit(_text[numberStart + 1]))))
            {
                if (!TryReadNumber(numberStart, out int numberEnd, out double number))
                {
                    return false;
                }

                value = CellValue.FromNumber(negative ? -number : number);
                i = numberEnd;
                return true;
            }

            if (char.IsAsciiLetter(c))
            {
                int end = i + 1;
                while (end < _text.Length && CellReferenceReader.IsNamePart(_text[end]))
                {
                    end++;
                }

                ReadOnlySpan<char> word = _text.AsSpan(i, end - i);
                bool call = end < _text.Length && _text[end] == '(';
                if (!call && word.Equals("TRUE", StringComparison.OrdinalIgnoreCase))
                {
                    value = CellValue.FromBoolean(true);
                    i = end;
                    return true;
                }

                if (!call && word.Equals("FALSE", StringComparison.OrdinalIgnoreCase))
                {
                    value = CellValue.FromBoolean(false);
                    i = end;
                    return true;
                }
            }

            if (c is ',' or ';' or '}')
            {
                return Fail(i, "a value of an array constant is missing");
            }

            if (c == '{')
            {
                return Fail(i, "array constants do not nest");
            }

            return Fail(i, "an array constant holds numbers, strings, TRUE, FALSE and errors only");
        }

        // ------------------------------------------------------------------ failures

        private bool Fail(int position, string reason)
        {
            if (ErrorReason is null)
            {
                ErrorPosition = position;
                ErrorReason = reason;
            }

            return false;
        }

        private bool FailUnexpected(int position)
        {
            int length = char.IsHighSurrogate(_text[position]) && position + 1 < _text.Length && char.IsLowSurrogate(_text[position + 1]) ? 2 : 1;
            return Fail(position, "unexpected character '" + MessageText.Sanitize(_text.AsSpan(position, length)) + "'");
        }
    }
}
