// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Functions;

/// <summary>The comparison of a criterion (spec 16 section 6.11.6, rule 2).</summary>
internal enum CriteriaOperator : byte
{
    /// <summary><c>=</c>, or no prefix.</summary>
    Equal = 0,

    /// <summary><c>&lt;&gt;</c>.</summary>
    NotEqual,

    /// <summary><c>&lt;</c>.</summary>
    Less,

    /// <summary><c>&lt;=</c>.</summary>
    LessOrEqual,

    /// <summary><c>&gt;</c>.</summary>
    Greater,

    /// <summary><c>&gt;=</c>.</summary>
    GreaterOrEqual,
}

/// <summary>
/// A criterion of SUMIF, SUMIFS, COUNTIF, COUNTIFS, AVERAGEIF, AVERAGEIFS, MAXIFS and MINIFS, compiled from its value by the rules of spec 16 section
/// 6.11.6 (FR-CHM-306): <see cref="Create"/> reads the criterion once and <see cref="IsMatch"/> tests the cells.
/// </summary>
/// <remarks>
/// <para>
/// The rules, in the numbering of the section. (1) A number or Boolean criterion matches the cells equal to it, numbers by the 15-significant-digit
/// equality of section 6.11.4; an error criterion matches the cells that hold the same error. (2) A text criterion is split into an operator prefix
/// (<c>=</c>, <c>&lt;&gt;</c>, <c>&lt;=</c>, <c>&gt;=</c>, <c>&lt;</c>, <c>&gt;</c>, tried in that order) and an operand. (3) An operand that converts to a
/// number by section 6.11.7, dates and times included, compares numerically with the numeric cells, and the text cells whose content converts to that
/// number also match <c>=</c>; <c>&lt;&gt;</c> matches every cell that does not match <c>=</c>. (4) Any other operand compares as text without regard to case:
/// with <c>=</c> or no prefix <c>*</c> matches any sequence, <c>?</c> one character and <c>~</c> makes the next character literal; with <c>&lt;</c>,
/// <c>&lt;=</c>, <c>&gt;</c> and <c>&gt;=</c> the text cells are ordered by <see cref="ValueComparer.CompareText"/>. (5) <c>""</c> matches empty cells and empty
/// text, <c>"="</c> matches empty cells only and <c>"&lt;&gt;"</c> matches every cell that is not empty.
/// </para>
/// <para>
/// Decisions where the section is silent. A criterion that is an empty value (a blank cell or a missing argument) is the number 0, as in Excel. An
/// operand that is <c>TRUE</c> or <c>FALSE</c> in any case matches the Boolean cells of that value, and an operand that is an error literal
/// (<c>#N/A</c>) matches the cells that hold that error, for <c>=</c>, no prefix and <c>&lt;&gt;</c>; both are observed Excel behaviour that rule 4
/// would otherwise give no way to reach. An ordering comparison (<c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c>) matches only cells of the operand's
/// type: numbers for a numeric operand and text for a text operand. A number criterion (rule 1) matches numeric cells only, not text that looks
/// like the number. A trailing <c>~</c> with nothing after it is a literal <c>~</c>.
/// </para>
/// </remarks>
internal sealed class Criteria
{
    private enum Mode : byte
    {
        Number,
        Boolean,
        Error,
        Text,
        EmptyText,
        EmptyCell,
    }

    private readonly Mode _mode;
    private readonly CriteriaOperator _operator;
    private readonly double _number;
    private readonly bool _boolean;
    private readonly CellError _error;
    private readonly string _text;
    private readonly bool _hasWildcard;
    private readonly bool _matchesNumericText;
    private readonly NumberFormatCulture _culture;
    private readonly DateSystem _system;

    private Criteria(Mode mode, CriteriaOperator op, double number, bool boolean, CellError error, string text, bool matchesNumericText, NumberFormatCulture culture, DateSystem system)
    {
        _mode = mode;
        _operator = op;
        _number = number;
        _boolean = boolean;
        _error = error;
        _text = text;
        _hasWildcard = mode == Mode.Text && (op is CriteriaOperator.Equal or CriteriaOperator.NotEqual) && HasWildcard(text);
        _matchesNumericText = matchesNumericText;
        _culture = culture;
        _system = system;
    }

    /// <summary>Gets the comparison of the criterion.</summary>
    internal CriteriaOperator Operator => _operator;

    /// <summary>Gets a value that tells whether a cell that holds nothing meets the criterion, which decides whether the cells of an area beyond the used range count.</summary>
    internal bool MatchesEmptyCell => IsMatch(CellValue.Empty);

    /// <summary>Compiles a criterion.</summary>
    /// <param name="criterion">The value of the criteria argument: a number, a Boolean, an error, text, or empty.</param>
    /// <param name="culture">The culture that an operand converts to a number with (<see cref="ChartWorkbookOptions.FormatCulture"/>).</param>
    /// <param name="system">The date system that a date in an operand converts to.</param>
    /// <returns>The compiled criterion.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="culture"/> is <see langword="null"/>.</exception>
    internal static Criteria Create(CellValue criterion, NumberFormatCulture culture, DateSystem system)
    {
        ArgumentNullException.ThrowIfNull(culture);
        switch (criterion.Kind)
        {
            case CellValueKind.Number:
                return new Criteria(Mode.Number, CriteriaOperator.Equal, criterion.Number, false, CellError.Null, string.Empty, false, culture, system);
            case CellValueKind.Boolean:
                return new Criteria(Mode.Boolean, CriteriaOperator.Equal, 0d, criterion.Boolean, CellError.Null, string.Empty, false, culture, system);
            case CellValueKind.Error:
                return new Criteria(Mode.Error, CriteriaOperator.Equal, 0d, false, criterion.Error, string.Empty, false, culture, system);
            case CellValueKind.Text:
                return FromText(criterion.Text!, culture, system);
            default:
                return new Criteria(Mode.Number, CriteriaOperator.Equal, 0d, false, CellError.Null, string.Empty, false, culture, system);
        }
    }

    /// <summary>Splits the text of a criterion into its operator prefix and its operand (rule 2).</summary>
    /// <param name="text">The criterion text.</param>
    /// <param name="op">The operator; <see cref="CriteriaOperator.Equal"/> when there is no prefix.</param>
    /// <returns>The operand, which is the text after the prefix.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static string SplitOperator(string text, out CriteriaOperator op)
    {
        ArgumentNullException.ThrowIfNull(text);
        op = CriteriaOperator.Equal;
        if (text.StartsWith("<=", StringComparison.Ordinal))
        {
            op = CriteriaOperator.LessOrEqual;
            return text[2..];
        }

        if (text.StartsWith(">=", StringComparison.Ordinal))
        {
            op = CriteriaOperator.GreaterOrEqual;
            return text[2..];
        }

        if (text.StartsWith("<>", StringComparison.Ordinal))
        {
            op = CriteriaOperator.NotEqual;
            return text[2..];
        }

        if (text.StartsWith('='))
        {
            return text[1..];
        }

        if (text.StartsWith('<'))
        {
            op = CriteriaOperator.Less;
            return text[1..];
        }

        if (text.StartsWith('>'))
        {
            op = CriteriaOperator.Greater;
            return text[1..];
        }

        return text;
    }

    /// <summary>Tells whether a cell value meets the criterion.</summary>
    /// <param name="cell">The value of the cell; <see cref="CellValue.Empty"/> for a cell that holds nothing.</param>
    /// <returns><see langword="true"/> when the cell meets the criterion.</returns>
    internal bool IsMatch(CellValue cell)
    {
        switch (_mode)
        {
            case Mode.EmptyText:
                return cell.IsEmpty || (cell.Kind == CellValueKind.Text && cell.Text!.Length == 0);
            case Mode.EmptyCell:
                return _operator == CriteriaOperator.Equal ? cell.IsEmpty : !cell.IsEmpty;
            case Mode.Number:
                return MatchesNumber(cell);
            case Mode.Boolean:
                return (cell.Kind == CellValueKind.Boolean && cell.Boolean == _boolean) == (_operator == CriteriaOperator.Equal);
            case Mode.Error:
                return (cell.Kind == CellValueKind.Error && cell.Error == _error) == (_operator == CriteriaOperator.Equal);
            default:
                return MatchesText(cell);
        }
    }

    private static Criteria FromText(string text, NumberFormatCulture culture, DateSystem system)
    {
        string operand = SplitOperator(text, out CriteriaOperator op);
        if (operand.Length == 0)
        {
            return op switch
            {
                CriteriaOperator.Equal when text.Length == 0 => new Criteria(Mode.EmptyText, op, 0d, false, CellError.Null, operand, false, culture, system),
                CriteriaOperator.Equal or CriteriaOperator.NotEqual => new Criteria(Mode.EmptyCell, op, 0d, false, CellError.Null, operand, false, culture, system),
                _ => new Criteria(Mode.Text, op, 0d, false, CellError.Null, operand, false, culture, system),
            };
        }

        if (TextToNumber.TryConvert(operand, culture, system, out double number))
        {
            return new Criteria(Mode.Number, op, number, false, CellError.Null, operand, true, culture, system);
        }

        if (op is CriteriaOperator.Equal or CriteriaOperator.NotEqual)
        {
            if (TryParseBoolean(operand, out bool boolean))
            {
                return new Criteria(Mode.Boolean, op, 0d, boolean, CellError.Null, operand, false, culture, system);
            }

            if (TryParseError(operand, out CellError error))
            {
                return new Criteria(Mode.Error, op, 0d, false, error, operand, false, culture, system);
            }
        }

        return new Criteria(Mode.Text, op, 0d, false, CellError.Null, operand, false, culture, system);
    }

    private bool MatchesNumber(CellValue cell)
    {
        if (_operator is CriteriaOperator.Equal or CriteriaOperator.NotEqual)
        {
            bool equal = cell.Kind switch
            {
                CellValueKind.Number => ValueComparer.CompareNumbers(cell.Number, _number) == 0,
                CellValueKind.Text => _matchesNumericText
                    && TextToNumber.TryConvert(cell.Text!, _culture, _system, out double parsed)
                    && ValueComparer.CompareNumbers(parsed, _number) == 0,
                _ => false,
            };
            return equal == (_operator == CriteriaOperator.Equal);
        }

        if (cell.Kind != CellValueKind.Number)
        {
            return false;
        }

        int order = ValueComparer.CompareNumbers(cell.Number, _number);
        return _operator switch
        {
            CriteriaOperator.Less => order < 0,
            CriteriaOperator.LessOrEqual => order <= 0,
            CriteriaOperator.Greater => order > 0,
            _ => order >= 0,
        };
    }

    private bool MatchesText(CellValue cell)
    {
        if (_operator is CriteriaOperator.Equal or CriteriaOperator.NotEqual)
        {
            bool equal = cell.Kind == CellValueKind.Text && (_hasWildcard ? WildcardMatch(_text, cell.Text!) : ValueComparer.CompareText(cell.Text!, _text) == 0);
            return equal == (_operator == CriteriaOperator.Equal);
        }

        if (cell.Kind != CellValueKind.Text)
        {
            return false;
        }

        int order = ValueComparer.CompareText(cell.Text!, _text);
        return _operator switch
        {
            CriteriaOperator.Less => order < 0,
            CriteriaOperator.LessOrEqual => order <= 0,
            CriteriaOperator.Greater => order > 0,
            _ => order >= 0,
        };
    }

    private static bool HasWildcard(string text)
    {
        return text.AsSpan().IndexOfAny('*', '?', '~') >= 0;
    }

    private static bool TryParseBoolean(string operand, out bool value)
    {
        value = false;
        if (string.Equals(operand, "TRUE", StringComparison.OrdinalIgnoreCase))
        {
            value = true;
            return true;
        }

        return string.Equals(operand, "FALSE", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryParseError(string operand, out CellError error)
    {
        error = CellError.Null;
        if (operand.Length < 2 || operand[0] != '#')
        {
            return false;
        }

        CellError? found = operand.ToUpperInvariant() switch
        {
            "#NULL!" => CellError.Null,
            "#DIV/0!" => CellError.Div0,
            "#VALUE!" => CellError.Value,
            "#REF!" => CellError.Ref,
            "#NAME?" => CellError.Name,
            "#NUM!" => CellError.Num,
            "#N/A" => CellError.NA,
            "#GETTING_DATA" => CellError.GettingData,
            "#SPILL!" => CellError.Spill,
            "#CALC!" => CellError.Calc,
            _ => null,
        };
        if (found is null)
        {
            return false;
        }

        error = found.Value;
        return true;
    }

    /// <summary>
    /// Matches a text against a pattern whose <c>*</c> matches any sequence, <c>?</c> one UTF-16 code unit and <c>~</c> makes the next character literal,
    /// without regard to case (each code unit is compared after the invariant upper-casing of section 6.11.4). Only the last <c>*</c> is retried, so the
    /// time is at most the product of the two lengths.
    /// </summary>
    /// <param name="pattern">The pattern.</param>
    /// <param name="text">The text.</param>
    /// <returns><see langword="true"/> when the whole text matches.</returns>
    internal static bool WildcardMatch(string pattern, string text)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(text);
        int p = 0;
        int t = 0;
        int starPattern = -1;
        int starText = 0;
        while (t < text.Length)
        {
            if (p < pattern.Length)
            {
                char token = pattern[p];
                if (token == '*')
                {
                    starPattern = p++;
                    starText = t;
                    continue;
                }

                bool any = token == '?';
                int width = 1;
                char wanted = token;
                if (token == '~' && p + 1 < pattern.Length)
                {
                    wanted = pattern[p + 1];
                    width = 2;
                    any = false;
                }

                if (any || char.ToUpperInvariant(wanted) == char.ToUpperInvariant(text[t]))
                {
                    p += width;
                    t++;
                    continue;
                }
            }

            if (starPattern < 0)
            {
                return false;
            }

            p = starPattern + 1;
            t = ++starText;
        }

        while (p < pattern.Length && pattern[p] == '*')
        {
            p++;
        }

        return p == pattern.Length;
    }
}

/// <summary>
/// One rectangle that a criteria function reads: a criteria range, a sum range or an average range (spec 16 section 6.11.6 rule 6, FR-CHM-306). Ranges
/// are aligned by position from their top-left cells, so a position is a row and a column relative to the top-left cell.
/// </summary>
/// <remarks>
/// The size is the size of the reference as written, whole columns and whole rows included, so that <c>SUMIFS(B:B,A:A,"x")</c> compares equal shapes;
/// <see cref="UsedRows"/> and <see cref="UsedColumns"/> tell how much of it can hold something, and the positions beyond are empty cells. A reference
/// that is not exactly one area (a union, a three-dimensional reference), an array, a scalar and an unresolved reference into another workbook are not
/// ranges: <see cref="TryCreate"/> reports <c>#VALUE!</c> for the first three and <c>#NAME?</c> for the last.
/// </remarks>
internal sealed class CriteriaRange
{
    private readonly FormulaEvaluator _evaluator;

    private CriteriaRange(FormulaEvaluator evaluator, Worksheet sheet, int firstRow, int firstColumn, int rows, int columns)
    {
        _evaluator = evaluator;
        Sheet = sheet;
        FirstRow = firstRow;
        FirstColumn = firstColumn;
        Rows = rows;
        Columns = columns;
        UsedRows = 0;
        UsedColumns = 0;
        if (sheet.Store.TryGetBounds(out _, out _, out int boundsLastRow, out int boundsLastColumn)
            && boundsLastRow >= firstRow
            && boundsLastColumn >= firstColumn)
        {
            // The range holds stored cells only up to the last stored row and column of its worksheet.
            UsedRows = Math.Min(rows, boundsLastRow - firstRow + 1);
            UsedColumns = Math.Min(columns, boundsLastColumn - firstColumn + 1);
        }

    }

    /// <summary>Gets the worksheet.</summary>
    internal Worksheet Sheet { get; }

    /// <summary>Gets the zero-based row of the top-left cell.</summary>
    internal int FirstRow { get; }

    /// <summary>Gets the zero-based column of the top-left cell.</summary>
    internal int FirstColumn { get; }

    /// <summary>Gets the number of rows.</summary>
    internal int Rows { get; }

    /// <summary>Gets the number of columns.</summary>
    internal int Columns { get; }

    /// <summary>Gets the number of leading rows that can hold a stored cell; the rows after them are empty.</summary>
    internal int UsedRows { get; }

    /// <summary>Gets the number of leading columns that can hold a stored cell; the columns after them are empty.</summary>
    internal int UsedColumns { get; }

    /// <summary>Gets the number of cells of the range.</summary>
    internal long CellCount => (long)Rows * Columns;

    /// <summary>Reads the value of an argument as a range.</summary>
    /// <param name="evaluator">The evaluator, which reads the cells.</param>
    /// <param name="argument">The value of the argument, not reduced.</param>
    /// <param name="range">The range, when the method returns <see langword="true"/>.</param>
    /// <param name="error">The error to return, when it returns <see langword="false"/>: the argument's own error, <c>#NAME?</c> for an unresolved reference into another workbook, otherwise <c>#VALUE!</c>.</param>
    /// <returns><see langword="true"/> when the argument is one area of one worksheet.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="evaluator"/> is <see langword="null"/>.</exception>
    internal static bool TryCreate(FormulaEvaluator evaluator, FormulaValue argument, out CriteriaRange? range, out CellError error)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        range = null;
        error = CellError.Value;
        if (argument.IsError)
        {
            error = argument.Error;
            return false;
        }

        if (argument.Kind != FormulaValueKind.Reference)
        {
            return false;
        }

        ReferenceValue reference = argument.Reference!;
        if (reference.Kind == ReferenceValueKind.External)
        {
            error = CellError.Name;
            return false;
        }

        if (reference.Blocks.Count != 1 || reference.Blocks[0].IsEmpty)
        {
            return false;
        }

        ReferenceBlock block = reference.Blocks[0];
        range = new CriteriaRange(evaluator, block.Sheet, block.FirstRow, block.FirstColumn, block.LastRow - block.FirstRow + 1, block.LastColumn - block.FirstColumn + 1);
        return true;
    }

    /// <summary>Makes the range with the same top-left cell and another size, as SUMIF and AVERAGEIF size their sum range to the criteria range. A size that reaches past the grid is cut at its edge.</summary>
    /// <param name="rows">The number of rows.</param>
    /// <param name="columns">The number of columns.</param>
    /// <returns>The range.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="rows"/> or <paramref name="columns"/> is less than 1.</exception>
    internal CriteriaRange Resize(int rows, int columns)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(rows, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(columns, 1);
        return new CriteriaRange(
            _evaluator,
            Sheet,
            FirstRow,
            FirstColumn,
            Math.Min(rows, SpreadsheetGrid.MaxRows - FirstRow),
            Math.Min(columns, SpreadsheetGrid.MaxColumns - FirstColumn));
    }

    /// <summary>Tells whether another range has the same number of rows and columns, as the <c>IFS</c> functions require of their ranges.</summary>
    /// <param name="other">The other range.</param>
    /// <returns><see langword="true"/> when the shapes are equal.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="other"/> is <see langword="null"/>.</exception>
    internal bool HasSameShape(CriteriaRange other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Rows == other.Rows && Columns == other.Columns;
    }

    /// <summary>Reads the value of the cell at a position.</summary>
    /// <param name="row">The zero-based row relative to the top-left cell.</param>
    /// <param name="column">The zero-based column relative to the top-left cell.</param>
    /// <returns>The value; empty for a cell that holds nothing.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The position is outside the range.</exception>
    internal CellValue Get(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)Rows);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)column, (uint)Columns);
        if (row >= UsedRows || column >= UsedColumns)
        {
            return CellValue.Empty;
        }

        return _evaluator.ReadCell(Sheet, FirstRow + row, FirstColumn + column);
    }
}
