// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Threading;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Progress;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>Where formula text comes from, which decides the comma rule of spec 16 section 6.11.2.</summary>
internal enum FormulaParseContext : byte
{
    /// <summary>A cell formula: a comma at the top level is a syntax error.</summary>
    CellFormula = 0,

    /// <summary>The formula of a defined name: a comma at the top level is the union operator.</summary>
    DefinedName,

    /// <summary>A chart reference (<c>c:f</c>, <c>cx:f</c>): a comma at the top level is the union operator.</summary>
    ChartReference,
}

/// <summary>
/// Builds the immutable <see cref="FormulaExpression"/> tree of formula text by the grammar and the precedence table of spec 16 section 6.11.2
/// (FR-CHM-300, FR-CHM-303, FR-CHM-901), from the tokens of <see cref="FormulaTokenizer"/>.
/// </summary>
/// <remarks>
/// <para>
/// Precedence, from the tightest: <c>:</c>, the intersection space, the union comma, prefix <c>-</c> <c>+</c> <c>@</c>, postfix <c>%</c>,
/// <c>^</c>, <c>*</c> <c>/</c>, <c>+</c> <c>-</c>, <c>&amp;</c>, the comparisons. Every binary operator is left-associative and a prefix sign binds
/// tighter than <c>^</c>, so <c>-2^2</c> is <c>(-2)^2</c> and <c>2^3^2</c> is <c>(2^3)^2</c>. The comma rule: inside a function's argument list a
/// comma separates arguments; inside other parentheses, and at the top level of a defined name or a chart reference, it is the union operator; at
/// the top level of a cell formula it is a syntax error. A space is the intersection operator when it stands between the end of an operand and the
/// start of another; elsewhere white space is ignored.
/// </para>
/// <para>
/// Bounds. The parser does not recurse: it is an operator-precedence parser over explicit stacks, so no text can exhaust the call stack. Nesting
/// counts open parentheses, open calls and pending prefix operators (so <c>----…1</c> nests one level per sign); it may not exceed
/// <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/> (a <see cref="FormulaSyntaxException"/>) or <c>ResourceLimits.MaxFormulaDepth</c> of the
/// budget (PS0511). Calls nest at most <see cref="MaxFunctionNesting"/> levels deep and take at most <see cref="MaxArguments"/> arguments
/// (FR-CHM-901), and the length of the text is checked by the tokenizer before anything is allocated. The tokenizer runs first, so a problem
/// that it finds is the one reported even when the grammar would fail earlier in the text.
/// </para>
/// <para>
/// Choices beyond the text of the spec: a cell, <c>:</c> and a cell without a worksheet prefix and with nothing between them become one
/// <see cref="FormulaAreaExpression"/>; a worksheet prefix may precede a cell, a column or row range, a name or <c>#REF!</c>, and a workbook-only
/// prefix (<c>[1]!</c>) may precede a name or a function; a cell or a range needs a worksheet name in its prefix; <c>F()</c> and <c>F( )</c> have
/// no argument while <c>F(,)</c> has two missing ones; <c>@</c> may follow signs but not precede one; <c>:</c> may not follow a spill <c>#</c>.
/// An unclosed parenthesis is reported at its offset.
/// </para>
/// </remarks>
internal static class FormulaParser
{
    /// <summary>The most arguments of one call, as in Excel (FR-CHM-300, FR-CHM-901).</summary>
    internal const int MaxArguments = 255;

    /// <summary>The deepest nesting of function calls, as in Excel (FR-CHM-901).</summary>
    internal const int MaxFunctionNesting = 64;

    /// <summary>Parses formula text and throws for the first problem.</summary>
    /// <param name="text">The formula without the leading <c>=</c>.</param>
    /// <param name="context">Where the text comes from, for the comma rule.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="budget">The budget of the operation (<c>MaxFormulaDepth</c>, the reporter, the cancellation), or <see langword="null"/> for none.</param>
    /// <param name="cellReference">The cell that holds the formula as A1 text with its worksheet, for the exception, or <see langword="null"/>.</param>
    /// <returns>The root of the tree.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="FormulaSyntaxException">The text is too long, nested too deeply, calls with too many arguments or breaks the grammar.</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting passes <c>MaxFormulaDepth</c> of the budget, or the time budget is spent.</exception>
    internal static FormulaExpression Parse(
        string text,
        FormulaParseContext context = FormulaParseContext.CellFormula,
        ChartWorkbookOptions? options = null,
        ResourceBudget? budget = null,
        string? cellReference = null)
    {
        if (!TryParse(text, context, options, budget, out FormulaExpression? expression, out int position, out string? reason))
        {
            ThrowSyntax(position, reason, cellReference, budget);
        }

        return expression;
    }

    /// <summary>Parses formula text without throwing for any text.</summary>
    /// <param name="text">The formula without the leading <c>=</c>.</param>
    /// <param name="context">Where the text comes from, for the comma rule.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="budget">The budget of the operation, or <see langword="null"/> for none.</param>
    /// <param name="expression">The root of the tree, when the text is valid.</param>
    /// <param name="errorPosition">The zero-based offset of the first offending character, when the text is not valid.</param>
    /// <param name="errorReason">What is wrong, on one line and free of unsanitized formula text, when the text is not valid.</param>
    /// <returns><see langword="true"/> when the text is a valid formula.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting passes <c>MaxFormulaDepth</c> of the budget, or the time budget is spent.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static bool TryParse(
        string text,
        FormulaParseContext context,
        ChartWorkbookOptions? options,
        ResourceBudget? budget,
        [NotNullWhen(true)] out FormulaExpression? expression,
        out int errorPosition,
        [NotNullWhen(false)] out string? errorReason)
    {
        expression = null;
        if (!FormulaTokenizer.TryTokenize(text, options, budget, out FormulaToken[]? tokens, out errorPosition, out errorReason))
        {
            return false;
        }

        var parser = new Parser(tokens, context, options ?? ChartWorkbookOptions.Default, budget);
        if (!parser.Run())
        {
            errorPosition = parser.ErrorPosition;
            errorReason = parser.ErrorReason ?? "the formula is not valid";
            return false;
        }

        expression = parser.Result!;
        return true;
    }

    /// <summary>
    /// Parses the formula of a cell that was read from a file, when evaluation or reference rewriting needs its tree (FR-CHM-273). Text that does
    /// not parse is reported with PS1620 naming the cell, once per cell and operation, and the caller treats the formula as unsupported: the cell
    /// keeps its text and its cached value.
    /// </summary>
    /// <param name="text">The stored formula text.</param>
    /// <param name="cellReference">The cell as A1 text with its worksheet, such as <c>Sheet1!B2</c>.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="budget">The budget of the operation, whose reporter receives PS1620, or <see langword="null"/> to report nothing.</param>
    /// <param name="expression">The root of the tree, when the text parses.</param>
    /// <returns><see langword="true"/> when the text parses.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="cellReference"/> is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The nesting passes <c>MaxFormulaDepth</c> of the budget, or the time budget is spent.</exception>
    internal static bool TryParseStored(
        string text,
        string cellReference,
        ChartWorkbookOptions? options,
        ResourceBudget? budget,
        [NotNullWhen(true)] out FormulaExpression? expression)
    {
        ArgumentNullException.ThrowIfNull(cellReference);
        if (TryParse(text, FormulaParseContext.CellFormula, options, budget, out expression, out int position, out string? reason))
        {
            return true;
        }

        ReportParseFailure(budget?.Diagnostics, cellReference, position, reason);
        return false;
    }

    /// <summary>
    /// Parses the formula of a cell that was read from a file, as the overload with a budget does, for a caller that has a reporter and no budget,
    /// as the recalculation has: text that does not parse is reported with PS1620 naming the cell, once per cell and reporter.
    /// </summary>
    /// <param name="text">The stored formula text.</param>
    /// <param name="cellReference">The cell as A1 text with its worksheet, such as <c>Sheet1!B2</c>.</param>
    /// <param name="options">The limits of the workbook, or <see langword="null"/> for the defaults.</param>
    /// <param name="diagnostics">Receives PS1620, or <see langword="null"/> to report nothing.</param>
    /// <param name="expression">The root of the tree, when the text parses.</param>
    /// <param name="location">The place of the cell in its file, for PS1620, or <see langword="null"/>.</param>
    /// <returns><see langword="true"/> when the text parses.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> or <paramref name="cellReference"/> is <see langword="null"/>.</exception>
    internal static bool TryParseStored(
        string text,
        string cellReference,
        ChartWorkbookOptions? options,
        DiagnosticsReporter? diagnostics,
        [NotNullWhen(true)] out FormulaExpression? expression,
        DiagnosticLocation? location = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(cellReference);
        if (TryParse(text, FormulaParseContext.CellFormula, options, null, out expression, out int position, out string? reason))
        {
            return true;
        }

        ReportParseFailure(diagnostics, cellReference, position, reason, location);
        return false;
    }

    private static void ReportParseFailure(DiagnosticsReporter? diagnostics, string cellReference, int position, string reason, DiagnosticLocation? location = null)
    {
        string cell = MessageText.Sanitize(cellReference);
        diagnostics?.Report(
            SpreadsheetDiagnostics.FormulaParseFailedOnLoad,
            location,
            [
                new KeyValuePair<string, string>("cell", cell),
                new KeyValuePair<string, string>("position", position.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("reason", reason),
            ],
            deduplicationKey: cell);
    }

    /// <summary>Reports and throws the <see cref="FormulaSyntaxException"/> for a problem at an offset of formula text; the conversion of R1C1 text uses it too.</summary>
    [DoesNotReturn]
    internal static void ThrowSyntax(int position, string reason, string? cellReference, ResourceBudget? budget)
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

    private enum PendingKind : byte
    {
        Binary,
        Prefix,
        Frame,
    }

    /// <summary>An entry of the operator stack: a binary or prefix operator waiting for its operands, or the barrier of an open parenthesis.</summary>
    private readonly record struct Pending(PendingKind Kind, byte Operator, int Precedence, int Position);

    /// <summary>An open parenthesis or call.</summary>
    private sealed class Frame
    {
        internal bool IsCall { get; init; }

        internal int Start { get; init; }

        internal int OpenPosition { get; init; }

        internal FormulaSheetPrefix? Workbook { get; init; }

        internal FormulaPrefix Prefix { get; init; }

        internal string? Name { get; init; }

        internal List<FormulaExpression>? Arguments { get; init; }

        internal int OperandBase { get; init; }

        internal bool SawComma { get; set; }
    }

    /// <summary>One pass over the tokens with an operand stack, an operator stack and a stack of open parentheses.</summary>
    private sealed class Parser
    {
        // Levels of spec 16 section 6.11.2; a smaller number binds tighter.
        private const int RangeLevel = 1;
        private const int IntersectionLevel = 2;
        private const int UnionLevel = 3;
        private const int PrefixLevel = 4;
        private const int PercentLevel = 5;
        private const int PowerLevel = 6;
        private const int MultiplyLevel = 7;
        private const int AddLevel = 8;
        private const int ConcatenateLevel = 9;
        private const int CompareLevel = 10;

        private readonly FormulaToken[] _tokens;
        private readonly FormulaParseContext _context;
        private readonly int _maxDepth;
        private readonly int _resourceDepth;
        private readonly ResourceBudget? _budget;
        private readonly List<FormulaExpression> _operands = [];
        private readonly List<Pending> _operators = [];
        private readonly List<Frame> _frames = [];
        private CancellationCheckpoint _checkpoint;
        private int _index;
        private int _depth;
        private int _calls;
        private bool _argumentStart;
        private bool _afterAt;
        private bool _afterSpill;

        internal Parser(FormulaToken[] tokens, FormulaParseContext context, ChartWorkbookOptions options, ResourceBudget? budget)
        {
            _tokens = tokens;
            _context = context;
            _maxDepth = options.MaxEvaluationDepth;
            _budget = budget;
            _resourceDepth = budget?.Limits.MaxFormulaDepth ?? int.MaxValue;
            _checkpoint = budget is null ? new CancellationCheckpoint(CancellationToken.None) : budget.CreateCheckpoint();
        }

        internal FormulaExpression? Result { get; private set; }

        internal int ErrorPosition { get; private set; }

        internal string? ErrorReason { get; private set; }

        internal bool Run()
        {
            bool expectOperand = true;
            while (true)
            {
                _checkpoint.Tick();
                FormulaToken token = _tokens[_index];
                if (expectOperand)
                {
                    if (!Operand(token, out expectOperand))
                    {
                        return false;
                    }
                }
                else if (token.Kind == FormulaTokenKind.End)
                {
                    return Finish();
                }
                else if (!Operator(token, out expectOperand))
                {
                    return false;
                }
            }
        }

        // ------------------------------------------------------------------ operand position

        // Reads what may stand where an operand is expected; returns false on an error, with next set to whether an operand is still expected.
        private bool Operand(FormulaToken token, out bool next)
        {
            next = true;
            if (token.Kind == FormulaTokenKind.Whitespace)
            {
                _index++;
                return true;
            }

            if (_afterAt && token.Kind is FormulaTokenKind.Plus or FormulaTokenKind.Minus or FormulaTokenKind.At)
            {
                return Fail(token.Start, "an operand must follow '@'");
            }

            bool argumentStart = _argumentStart;
            _argumentStart = false;
            _afterAt = false;
            switch (token.Kind)
            {
                case FormulaTokenKind.Plus:
                    return PushPrefix(FormulaUnaryOperator.Plus, token);
                case FormulaTokenKind.Minus:
                    return PushPrefix(FormulaUnaryOperator.Negate, token);
                case FormulaTokenKind.At:
                    _afterAt = true;
                    return PushPrefix(FormulaUnaryOperator.ImplicitIntersection, token);
                case FormulaTokenKind.LeftParenthesis:
                    if (!Enter(token.Start))
                    {
                        return false;
                    }

                    _frames.Add(new Frame { Start = token.Start, OpenPosition = token.Start, OperandBase = _operands.Count });
                    _operators.Add(new Pending(PendingKind.Frame, 0, int.MaxValue, token.Start));
                    _index++;
                    return true;
                case FormulaTokenKind.Function:
                    return OpenCall(token, token.Start, null);
                case FormulaTokenKind.Comma or FormulaTokenKind.RightParenthesis when argumentStart:
                    return MissingArgument(token, out next);
                case FormulaTokenKind.SheetPrefix:
                    return PrefixedOperand(token, out next);
                case FormulaTokenKind.End:
                    if (_frames.Count > 0)
                    {
                        return Fail(_frames[0].OpenPosition, "a parenthesis is not closed");
                    }

                    return Fail(token.Start, _operands.Count == 0 && _operators.Count == 0 ? "the formula is empty" : "an operand is missing at the end of the formula");
                default:
                    if (!Leaf(token, null, token.Start))
                    {
                        return Fail(token.Start, "an operand is expected here");
                    }

                    next = false;
                    return true;
            }
        }

        // A primary that is one token (or a cell, ':' and a cell): pushed as a leaf. Returns false, without an error, for a token that is no leaf.
        private bool Leaf(FormulaToken token, FormulaSheetPrefix? sheet, int start)
        {
            FormulaExpression leaf;
            switch (token.Kind)
            {
                case FormulaTokenKind.Number:
                    leaf = new FormulaNumberExpression(start, token.End - start, token.Number);
                    break;
                case FormulaTokenKind.String:
                    leaf = new FormulaTextExpression(start, token.End - start, token.Text!);
                    break;
                case FormulaTokenKind.Boolean:
                    leaf = new FormulaBooleanExpression(start, token.End - start, token.Boolean);
                    break;
                case FormulaTokenKind.Error:
                    leaf = new FormulaErrorExpression(start, token.End - start, token.Error, sheet);
                    break;
                case FormulaTokenKind.ArrayConstant:
                    leaf = new FormulaArrayExpression(start, token.End - start, token.Array!);
                    break;
                case FormulaTokenKind.Cell:
                    leaf = CellOrArea(token, sheet, start);
                    break;
                case FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange:
                    leaf = new FormulaLineRangeExpression(
                        start,
                        token.End - start,
                        sheet,
                        token.Kind == FormulaTokenKind.ColumnRange,
                        token.RangeStart,
                        token.RangeEnd,
                        token.RangeStartAbsolute,
                        token.RangeEndAbsolute);
                    break;
                case FormulaTokenKind.Name:
                    leaf = new FormulaNameExpression(start, token.End - start, sheet, token.Prefix, token.Text!);
                    break;
                case FormulaTokenKind.StructuredReference:
                    leaf = new FormulaStructuredReferenceExpression(start, token.End - start, token.StructuredReference!);
                    break;
                default:
                    return false;
            }

            _operands.Add(leaf);
            _afterSpill = false;
            _index++;
            return true;
        }

        // A cell, or a cell, ':' and a cell that touch each other: one area.
        private FormulaExpression CellOrArea(FormulaToken token, FormulaSheetPrefix? sheet, int start)
        {
            var first = new FormulaCellAddress(token.Row, token.Column, token.RowAbsolute, token.ColumnAbsolute);
            FormulaToken colon = _tokens[_index + 1];
            if (colon.Kind == FormulaTokenKind.Colon && colon.Start == token.End)
            {
                FormulaToken second = _tokens[_index + 2];
                if (second.Kind == FormulaTokenKind.Cell && second.Start == colon.End)
                {
                    _index += 2;
                    var last = new FormulaCellAddress(second.Row, second.Column, second.RowAbsolute, second.ColumnAbsolute);
                    return new FormulaAreaExpression(start, second.End - start, sheet, first, last);
                }
            }

            return new FormulaCellExpression(start, token.End - start, sheet, first);
        }

        // A worksheet prefix and what it qualifies, which follows it without a gap.
        private bool PrefixedOperand(FormulaToken prefixToken, out bool next)
        {
            next = true;
            FormulaSheetPrefix sheet = prefixToken.SheetPrefix!;
            FormulaToken target = _tokens[_index + 1];
            switch (target.Kind)
            {
                case FormulaTokenKind.Cell or FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange when sheet.FirstSheet is null:
                    return Fail(target.Start, "a cell reference after a workbook index needs a worksheet name, as in [1]Sheet1!A1");
                case FormulaTokenKind.Cell or FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange or FormulaTokenKind.Name:
                case FormulaTokenKind.Error when target.Error == CellError.Ref:
                    _index++;
                    _ = Leaf(target, sheet, prefixToken.Start);
                    next = false;
                    return true;
                case FormulaTokenKind.Function when sheet.FirstSheet is null && sheet.WorkbookIndex is not null:
                    _index++;
                    return OpenCall(target, prefixToken.Start, sheet);
                default:
                    return Fail(target.Start, "a worksheet prefix must be followed by a cell, a range, a name or #REF!");
            }
        }

        private bool PushPrefix(FormulaUnaryOperator op, FormulaToken token)
        {
            if (!Enter(token.Start))
            {
                return false;
            }

            _operators.Add(new Pending(PendingKind.Prefix, (byte)op, PrefixLevel, token.Start));
            _index++;
            return true;
        }

        // A function name and its '(', which the tokenizer guarantees follows the name.
        private bool OpenCall(FormulaToken function, int start, FormulaSheetPrefix? workbook)
        {
            if (_calls == MaxFunctionNesting)
            {
                return Fail(function.Start, string.Create(CultureInfo.InvariantCulture, $"function calls nest at most {MaxFunctionNesting} levels deep"));
            }

            FormulaToken open = _tokens[_index + 1];
            if (!Enter(open.Start))
            {
                return false;
            }

            _calls++;
            _frames.Add(new Frame
            {
                IsCall = true,
                Start = start,
                OpenPosition = open.Start,
                Workbook = workbook,
                Prefix = function.Prefix,
                Name = function.Text,
                Arguments = [],
                OperandBase = _operands.Count,
            });
            _operators.Add(new Pending(PendingKind.Frame, 0, int.MaxValue, open.Start));
            _index += 2;
            _argumentStart = true;
            return true;
        }

        // ',' or ')' where an argument starts: an empty argument, or no argument at all for F().
        private bool MissingArgument(FormulaToken token, out bool next)
        {
            Frame frame = _frames[^1];
            next = false;
            if (token.Kind == FormulaTokenKind.RightParenthesis && !frame.SawComma)
            {
                // F() and F( ): the call has no argument. The operator position closes it.
                return true;
            }

            _operands.Add(new FormulaMissingArgumentExpression(token.Start));
            _afterSpill = false;
            return true;
        }

        // ------------------------------------------------------------------ operator position

        private bool Operator(FormulaToken token, out bool next)
        {
            next = true;
            switch (token.Kind)
            {
                case FormulaTokenKind.Whitespace:
                    _index++;
                    if (StartsOperand(_tokens[_index].Kind))
                    {
                        PushBinary(FormulaBinaryOperator.Intersection, IntersectionLevel, token.Start);
                        return true;
                    }

                    next = false;
                    return true;
                case FormulaTokenKind.Colon:
                    if (_afterSpill)
                    {
                        return Fail(token.Start, "':' may not follow the spill operator '#'");
                    }

                    return Binary(FormulaBinaryOperator.Range, RangeLevel, token);
                case FormulaTokenKind.Comma:
                    return Comma(token);
                case FormulaTokenKind.Power:
                    return Binary(FormulaBinaryOperator.Power, PowerLevel, token);
                case FormulaTokenKind.Multiply:
                    return Binary(FormulaBinaryOperator.Multiply, MultiplyLevel, token);
                case FormulaTokenKind.Divide:
                    return Binary(FormulaBinaryOperator.Divide, MultiplyLevel, token);
                case FormulaTokenKind.Plus:
                    return Binary(FormulaBinaryOperator.Add, AddLevel, token);
                case FormulaTokenKind.Minus:
                    return Binary(FormulaBinaryOperator.Subtract, AddLevel, token);
                case FormulaTokenKind.Concatenate:
                    return Binary(FormulaBinaryOperator.Concatenate, ConcatenateLevel, token);
                case FormulaTokenKind.Equal:
                    return Binary(FormulaBinaryOperator.Equal, CompareLevel, token);
                case FormulaTokenKind.NotEqual:
                    return Binary(FormulaBinaryOperator.NotEqual, CompareLevel, token);
                case FormulaTokenKind.Less:
                    return Binary(FormulaBinaryOperator.Less, CompareLevel, token);
                case FormulaTokenKind.LessOrEqual:
                    return Binary(FormulaBinaryOperator.LessOrEqual, CompareLevel, token);
                case FormulaTokenKind.Greater:
                    return Binary(FormulaBinaryOperator.Greater, CompareLevel, token);
                case FormulaTokenKind.GreaterOrEqual:
                    return Binary(FormulaBinaryOperator.GreaterOrEqual, CompareLevel, token);
                case FormulaTokenKind.Percent:
                    next = false;
                    Postfix(FormulaUnaryOperator.Percent, PercentLevel - 1, token);
                    return true;
                case FormulaTokenKind.Spill:
                    next = false;
                    Postfix(FormulaUnaryOperator.Spill, RangeLevel, token);
                    _afterSpill = true;
                    return true;
                case FormulaTokenKind.RightParenthesis:
                    next = false;
                    return Close(token);
                default:
                    return Fail(token.Start, "an operator is expected here");
            }
        }

        private static bool StartsOperand(FormulaTokenKind kind)
        {
            return kind is FormulaTokenKind.Number or FormulaTokenKind.String or FormulaTokenKind.Boolean or FormulaTokenKind.Error
                or FormulaTokenKind.ArrayConstant or FormulaTokenKind.Cell or FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange
                or FormulaTokenKind.SheetPrefix or FormulaTokenKind.Name or FormulaTokenKind.Function or FormulaTokenKind.StructuredReference
                or FormulaTokenKind.LeftParenthesis;
        }

        private bool Binary(FormulaBinaryOperator op, int level, FormulaToken token)
        {
            _index++;
            PushBinary(op, level, token.Start);
            return true;
        }

        // Left associativity: every pending operator at the same level or tighter is applied first.
        private void PushBinary(FormulaBinaryOperator op, int level, int position)
        {
            Reduce(level);
            _operators.Add(new Pending(PendingKind.Binary, (byte)op, level, position));
        }

        // A postfix operator applies at once to the operand before it, after the pending operators that bind at least as tight as maxLevel.
        private void Postfix(FormulaUnaryOperator op, int maxLevel, FormulaToken token)
        {
            Reduce(maxLevel);
            FormulaExpression operand = PopOperand();
            _operands.Add(new FormulaUnaryExpression(operand.Start, token.End - operand.Start, op, operand, token.Start));
            _index++;
        }

        private bool Comma(FormulaToken token)
        {
            if (_frames.Count > 0 && _frames[^1].IsCall)
            {
                Frame frame = _frames[^1];
                Reduce(int.MaxValue - 1);
                frame.Arguments!.Add(PopOperand());
                frame.SawComma = true;
                if (frame.Arguments.Count == MaxArguments)
                {
                    return Fail(token.Start, string.Create(CultureInfo.InvariantCulture, $"a function takes at most {MaxArguments} arguments"));
                }

                _index++;
                _argumentStart = true;
                return true;
            }

            if (_frames.Count == 0 && _context == FormulaParseContext.CellFormula)
            {
                return Fail(token.Start, "a comma at the top level of a cell formula is not allowed; a union must be in parentheses");
            }

            return Binary(FormulaBinaryOperator.Union, UnionLevel, token);
        }

        private bool Close(FormulaToken token)
        {
            if (_frames.Count == 0)
            {
                return Fail(token.Start, "')' has no matching '('");
            }

            Reduce(int.MaxValue - 1);
            Frame frame = _frames[^1];
            _frames.RemoveAt(_frames.Count - 1);
            _operators.RemoveAt(_operators.Count - 1);
            _depth--;
            _index++;
            _afterSpill = false;
            int length = token.End - frame.Start;
            if (!frame.IsCall)
            {
                _operands.Add(new FormulaParenthesesExpression(frame.Start, length, PopOperand()));
                return true;
            }

            _calls--;
            List<FormulaExpression> arguments = frame.Arguments!;
            if (_operands.Count > frame.OperandBase)
            {
                arguments.Add(PopOperand());
            }

            _operands.Add(new FormulaFunctionCallExpression(frame.Start, length, frame.Workbook, frame.Prefix, frame.Name!, [.. arguments]));
            return true;
        }

        private bool Finish()
        {
            if (_frames.Count > 0)
            {
                return Fail(_frames[0].OpenPosition, "a parenthesis is not closed");
            }

            Reduce(int.MaxValue - 1);
            Result = PopOperand();
            return true;
        }

        // Applies the pending operators above the innermost barrier whose level is at most the given one.
        private void Reduce(int level)
        {
            while (_operators.Count > 0)
            {
                Pending top = _operators[^1];
                if (top.Kind == PendingKind.Frame || top.Precedence > level)
                {
                    return;
                }

                _operators.RemoveAt(_operators.Count - 1);
                if (top.Kind == PendingKind.Prefix)
                {
                    FormulaExpression operand = PopOperand();
                    _operands.Add(new FormulaUnaryExpression(top.Position, operand.End - top.Position, (FormulaUnaryOperator)top.Operator, operand, top.Position));
                    _depth--;
                }
                else
                {
                    FormulaExpression right = PopOperand();
                    FormulaExpression left = PopOperand();
                    _operands.Add(new FormulaBinaryExpression((FormulaBinaryOperator)top.Operator, left, right, top.Position));
                }
            }
        }

        private FormulaExpression PopOperand()
        {
            FormulaExpression operand = _operands[^1];
            _operands.RemoveAt(_operands.Count - 1);
            return operand;
        }

        // One more level of nesting: a parenthesis, a call or a prefix operator.
        private bool Enter(int position)
        {
            _depth++;
            if (_depth > _maxDepth)
            {
                return Fail(position, string.Create(CultureInfo.InvariantCulture, $"the formula is nested deeper than {_maxDepth} levels (ChartWorkbookOptions.MaxEvaluationDepth)"));
            }

            if (_depth > _resourceDepth)
            {
                _budget!.Diagnostics.ThrowLimitExceeded(LimitIds.MaxFormulaDepth, _resourceDepth, _depth);
            }

            return true;
        }

        private bool Fail(int position, string reason)
        {
            ErrorPosition = position;
            ErrorReason = reason;
            return false;
        }
    }
}
