// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>The kind of a node of a formula syntax tree (spec 16 section 6.11.2).</summary>
internal enum FormulaExpressionKind : byte
{
    /// <summary>A number constant: <see cref="FormulaNumberExpression"/>.</summary>
    Number = 0,

    /// <summary>A string constant: <see cref="FormulaTextExpression"/>.</summary>
    Text,

    /// <summary><c>TRUE</c> or <c>FALSE</c>: <see cref="FormulaBooleanExpression"/>.</summary>
    Boolean,

    /// <summary>An error constant, or <c>#REF!</c> after a worksheet prefix: <see cref="FormulaErrorExpression"/>.</summary>
    Error,

    /// <summary>An array constant: <see cref="FormulaArrayExpression"/>.</summary>
    Array,

    /// <summary>An empty argument of a function call: <see cref="FormulaMissingArgumentExpression"/>.</summary>
    MissingArgument,

    /// <summary>A cell reference: <see cref="FormulaCellExpression"/>.</summary>
    Cell,

    /// <summary>A rectangle written as two cells joined by <c>:</c> without anything between them: <see cref="FormulaAreaExpression"/>.</summary>
    Area,

    /// <summary>Whole columns or whole rows: <see cref="FormulaLineRangeExpression"/>.</summary>
    LineRange,

    /// <summary>A defined name or a <c>LET</c> parameter: <see cref="FormulaNameExpression"/>.</summary>
    Name,

    /// <summary>A structured reference: <see cref="FormulaStructuredReferenceExpression"/>.</summary>
    StructuredReference,

    /// <summary>A prefix or postfix operator: <see cref="FormulaUnaryExpression"/>.</summary>
    Unary,

    /// <summary>A binary operator: <see cref="FormulaBinaryExpression"/>.</summary>
    Binary,

    /// <summary>An expression between parentheses: <see cref="FormulaParenthesesExpression"/>.</summary>
    Parentheses,

    /// <summary>A function call: <see cref="FormulaFunctionCallExpression"/>.</summary>
    FunctionCall,
}

/// <summary>The prefix and postfix operators of spec 16 section 6.11.2.</summary>
internal enum FormulaUnaryOperator : byte
{
    /// <summary>Prefix <c>-</c>: negation (level 4).</summary>
    Negate = 0,

    /// <summary>Prefix <c>+</c>: identity (level 4).</summary>
    Plus,

    /// <summary>Prefix <c>@</c>: implicit intersection (level 4), stored as <c>_xlfn.SINGLE</c>.</summary>
    ImplicitIntersection,

    /// <summary>Postfix <c>%</c>: division by 100 (level 5).</summary>
    Percent,

    /// <summary>Postfix <c>#</c>: the spill range of a reference (part of the range rule), stored as <c>_xlfn.ANCHORARRAY</c>.</summary>
    Spill,
}

/// <summary>The binary operators of spec 16 section 6.11.2, every one of them left-associative.</summary>
internal enum FormulaBinaryOperator : byte
{
    /// <summary><c>:</c>: the smallest range that holds both operands (level 1).</summary>
    Range = 0,

    /// <summary>A space between two operands: the intersection (level 2).</summary>
    Intersection,

    /// <summary><c>,</c> where the comma rule makes it the union (level 3).</summary>
    Union,

    /// <summary><c>^</c> (level 6).</summary>
    Power,

    /// <summary><c>*</c> (level 7).</summary>
    Multiply,

    /// <summary><c>/</c> (level 7).</summary>
    Divide,

    /// <summary><c>+</c> (level 8).</summary>
    Add,

    /// <summary><c>-</c> (level 8).</summary>
    Subtract,

    /// <summary><c>&amp;</c> (level 9).</summary>
    Concatenate,

    /// <summary><c>=</c> (level 10).</summary>
    Equal,

    /// <summary><c>&lt;&gt;</c> (level 10).</summary>
    NotEqual,

    /// <summary><c>&lt;</c> (level 10).</summary>
    Less,

    /// <summary><c>&lt;=</c> (level 10).</summary>
    LessOrEqual,

    /// <summary><c>&gt;</c> (level 10).</summary>
    Greater,

    /// <summary><c>&gt;=</c> (level 10).</summary>
    GreaterOrEqual,
}

/// <summary>One end of a cell reference as written: a zero-based row and column inside the grid and their <c>$</c> markers.</summary>
/// <param name="Row">The zero-based row.</param>
/// <param name="Column">The zero-based column.</param>
/// <param name="RowAbsolute">Whether the row has a <c>$</c>.</param>
/// <param name="ColumnAbsolute">Whether the column has a <c>$</c>.</param>
internal readonly record struct FormulaCellAddress(int Row, int Column, bool RowAbsolute, bool ColumnAbsolute);

/// <summary>
/// A node of the immutable syntax tree of a formula (spec 16 sections 3.16 and 6.11.2, FR-CHM-300): what <see cref="FormulaParser"/> builds and the
/// evaluation and the reference rewriting read. Every node knows the part of the text it was read from, so the text itself is never rebuilt:
/// a formula that is not changed is written back exactly as it was read.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="Start"/> and <see cref="Length"/> cover the node with its operators, parentheses and worksheet prefix, as zero-based UTF-16
/// offsets in the parsed text; a missing argument covers no character and sits where its argument would start.
/// </para>
/// <para>
/// Nesting is bounded by the parser (parentheses, calls and prefix operators, <see cref="ChartWorkbookOptions.MaxEvaluationDepth"/>), but a chain of
/// left-associative binary operators such as <c>A1+A2+…+A300</c> builds a left spine as long as the chain, which only the formula length bounds;
/// code that walks a tree follows such spines with a loop or an explicit stack, as <see cref="ToString"/> does.
/// </para>
/// </remarks>
internal abstract class FormulaExpression
{
    private protected FormulaExpression(int start, int length)
    {
        Start = start;
        Length = length;
    }

    /// <summary>Gets the kind of the node.</summary>
    internal abstract FormulaExpressionKind Kind { get; }

    /// <summary>Gets the zero-based offset of the first character of the node.</summary>
    internal int Start { get; }

    /// <summary>Gets the number of characters of the node.</summary>
    internal int Length { get; }

    /// <summary>Gets the offset after the last character of the node.</summary>
    internal int End => Start + Length;

    /// <summary>Gets the operands of the node in the order they are written; empty for a constant or a reference.</summary>
    internal virtual IReadOnlyList<FormulaExpression> Children => [];

    /// <summary>Gets the text of the node as written.</summary>
    /// <param name="formula">The text that was parsed.</param>
    /// <returns>The characters of the node.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The node does not lie inside the text.</exception>
    internal ReadOnlySpan<char> Slice(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return formula.AsSpan(Start, Length);
    }

    /// <summary>
    /// Describes the tree as an invariant S-expression for tests, the fuzz harness and debugging, for example <c>(+ 1 (* 2 A1))</c>; operators are
    /// <c>(neg x)</c>, <c>(plus x)</c>, <c>(@ x)</c>, <c>(% x)</c>, <c>(# x)</c>, <c>(: a b)</c>, <c>(isect a b)</c>, <c>(union a b)</c> and the
    /// operator symbols, parentheses are <c>(group x)</c>, calls are <c>(call NAME args…)</c> and a missing argument is <c>missing</c>.
    /// The walk uses an explicit stack, so a tree of any depth is described.
    /// </summary>
    /// <returns>The description.</returns>
    public override string ToString()
    {
        var builder = new StringBuilder();
        var pending = new Stack<object>();
        pending.Push(this);
        while (pending.Count > 0)
        {
            object item = pending.Pop();
            if (item is string literal)
            {
                builder.Append(literal);
                continue;
            }

            var node = (FormulaExpression)item;
            string? head = node.DescribeHead(builder);
            if (head is null)
            {
                continue;
            }

            // A node with operands: "(head child child…)", children pushed in reverse order.
            builder.Append('(').Append(head);
            pending.Push(")");
            IReadOnlyList<FormulaExpression> children = node.Children;
            for (int i = children.Count - 1; i >= 0; i--)
            {
                pending.Push(children[i]);
                pending.Push(" ");
            }
        }

        return builder.ToString();
    }

    /// <summary>Writes a leaf, or returns the head of a node with operands.</summary>
    /// <param name="builder">The description being written.</param>
    /// <returns>The head of an operator, a group or a call; <see langword="null"/> when the node was written as a leaf.</returns>
    private protected abstract string? DescribeHead(StringBuilder builder);

    /// <summary>Writes a worksheet prefix for <see cref="ToString"/>: <c>[n]First:Last!</c>, without quotes.</summary>
    private protected static void DescribePrefix(StringBuilder builder, FormulaSheetPrefix? prefix)
    {
        if (prefix is null)
        {
            return;
        }

        if (prefix.WorkbookIndex is { } index)
        {
            builder.Append('[').Append(index.ToString(CultureInfo.InvariantCulture)).Append(']');
        }

        builder.Append(prefix.FirstSheet);
        if (prefix.LastSheet is not null)
        {
            builder.Append(':').Append(prefix.LastSheet);
        }

        builder.Append('!');
    }

    /// <summary>Writes a cell as A1 text with its <c>$</c> markers.</summary>
    private protected static void DescribeCell(StringBuilder builder, FormulaCellAddress cell)
    {
        if (cell.ColumnAbsolute)
        {
            builder.Append('$');
        }

        DescribeColumn(builder, cell.Column);
        if (cell.RowAbsolute)
        {
            builder.Append('$');
        }

        builder.Append((cell.Row + 1).ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>Writes the letters of a zero-based column.</summary>
    private protected static void DescribeColumn(StringBuilder builder, int column)
    {
        Span<char> letters = stackalloc char[3];
        int count = 0;
        int value = column + 1;
        while (value > 0)
        {
            int digit = (value - 1) % 26;
            letters[count++] = (char)('A' + digit);
            value = (value - 1) / 26;
        }

        for (int i = count - 1; i >= 0; i--)
        {
            builder.Append(letters[i]);
        }
    }

    /// <summary>Writes a constant value of an array constant or of a leaf.</summary>
    private protected static void DescribeValue(StringBuilder builder, CellValue value)
    {
        switch (value.Kind)
        {
            case CellValueKind.Number:
                builder.Append(value.Number.ToString("R", CultureInfo.InvariantCulture));
                break;
            case CellValueKind.Text:
                builder.Append('"').Append(value.Text!.Replace("\"", "\"\"", StringComparison.Ordinal)).Append('"');
                break;
            case CellValueKind.Boolean:
                builder.Append(value.Boolean ? "TRUE" : "FALSE");
                break;
            case CellValueKind.Error:
                builder.Append(ErrorText(value.Error));
                break;
            default:
                builder.Append("empty");
                break;
        }
    }

    /// <summary>Gets the literal of an error constant.</summary>
    private protected static string ErrorText(CellError error)
    {
        return error switch
        {
            CellError.Null => "#NULL!",
            CellError.Div0 => "#DIV/0!",
            CellError.Value => "#VALUE!",
            CellError.Ref => "#REF!",
            CellError.Name => "#NAME?",
            CellError.Num => "#NUM!",
            CellError.NA => "#N/A",
            CellError.GettingData => "#GETTING_DATA",
            CellError.Spill => "#SPILL!",
            _ => "#CALC!",
        };
    }

    /// <summary>Gets the text of a future-function prefix.</summary>
    private protected static string PrefixText(FormulaPrefix prefix)
    {
        return prefix switch
        {
            FormulaPrefix.Future => "_xlfn.",
            FormulaPrefix.FutureWorksheet => "_xlfn._xlws.",
            FormulaPrefix.Parameter => "_xlpm.",
            _ => string.Empty,
        };
    }
}

/// <summary>A number constant. A sign before it is a separate <see cref="FormulaUnaryExpression"/>.</summary>
internal sealed class FormulaNumberExpression : FormulaExpression
{
    internal FormulaNumberExpression(int start, int length, double value)
        : base(start, length)
    {
        Value = value;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Number;

    /// <summary>Gets the value, finite and not negative.</summary>
    internal double Value { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribeValue(builder, CellValue.FromNumber(Value));
        return null;
    }
}

/// <summary>A string constant with <c>""</c> undone.</summary>
internal sealed class FormulaTextExpression : FormulaExpression
{
    internal FormulaTextExpression(int start, int length, string value)
        : base(start, length)
    {
        Value = value;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Text;

    /// <summary>Gets the string, at most 255 characters.</summary>
    internal string Value { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribeValue(builder, CellValue.FromText(Value));
        return null;
    }
}

/// <summary><c>TRUE</c> or <c>FALSE</c>.</summary>
internal sealed class FormulaBooleanExpression : FormulaExpression
{
    internal FormulaBooleanExpression(int start, int length, bool value)
        : base(start, length)
    {
        Value = value;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Boolean;

    /// <summary>Gets the value.</summary>
    internal bool Value { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        builder.Append(Value ? "TRUE" : "FALSE");
        return null;
    }
}

/// <summary>An error constant; <c>#REF!</c> may carry the worksheet prefix of the reference it replaced, as in <c>Sheet1!#REF!</c>.</summary>
internal sealed class FormulaErrorExpression : FormulaExpression
{
    internal FormulaErrorExpression(int start, int length, CellError error, FormulaSheetPrefix? sheet)
        : base(start, length)
    {
        Error = error;
        Sheet = sheet;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Error;

    /// <summary>Gets the error.</summary>
    internal CellError Error { get; }

    /// <summary>Gets the worksheet prefix of a <c>#REF!</c>, or <see langword="null"/>.</summary>
    internal FormulaSheetPrefix? Sheet { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribePrefix(builder, Sheet);
        builder.Append(ErrorText(Error));
        return null;
    }
}

/// <summary>An array constant such as <c>{1,2;3,4}</c>.</summary>
internal sealed class FormulaArrayExpression : FormulaExpression
{
    internal FormulaArrayExpression(int start, int length, FormulaArrayConstant value)
        : base(start, length)
    {
        Value = value;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Array;

    /// <summary>Gets the rows, the columns and the values.</summary>
    internal FormulaArrayConstant Value { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        builder.Append('{');
        for (int row = 0; row < Value.Rows; row++)
        {
            if (row > 0)
            {
                builder.Append(';');
            }

            for (int column = 0; column < Value.Columns; column++)
            {
                if (column > 0)
                {
                    builder.Append(',');
                }

                DescribeValue(builder, Value.Get(row, column));
            }
        }

        builder.Append('}');
        return null;
    }
}

/// <summary>An empty argument of a function call, as in <c>IF(A1,,2)</c>; it covers no character.</summary>
internal sealed class FormulaMissingArgumentExpression : FormulaExpression
{
    internal FormulaMissingArgumentExpression(int position)
        : base(position, 0)
    {
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.MissingArgument;

    private protected override string? DescribeHead(StringBuilder builder)
    {
        builder.Append("missing");
        return null;
    }
}

/// <summary>A cell reference with its worksheet prefix, such as <c>B2</c>, <c>$B$2</c> or <c>'My sheet'!B2</c>.</summary>
internal sealed class FormulaCellExpression : FormulaExpression
{
    internal FormulaCellExpression(int start, int length, FormulaSheetPrefix? sheet, FormulaCellAddress cell)
        : base(start, length)
    {
        Sheet = sheet;
        Cell = cell;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Cell;

    /// <summary>Gets the worksheet prefix, or <see langword="null"/> for the worksheet of the formula.</summary>
    internal FormulaSheetPrefix? Sheet { get; }

    /// <summary>Gets the cell.</summary>
    internal FormulaCellAddress Cell { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribePrefix(builder, Sheet);
        DescribeCell(builder, Cell);
        return null;
    }
}

/// <summary>
/// A rectangle written as a cell, <c>:</c> and a cell with nothing between them and no worksheet prefix on the second cell, such as
/// <c>Sheet1!$A$1:$B$5</c>. The corners are kept in the order written; any other use of <c>:</c> is a <see cref="FormulaBinaryOperator.Range"/>.
/// </summary>
internal sealed class FormulaAreaExpression : FormulaExpression
{
    internal FormulaAreaExpression(int start, int length, FormulaSheetPrefix? sheet, FormulaCellAddress first, FormulaCellAddress last)
        : base(start, length)
    {
        Sheet = sheet;
        First = first;
        Last = last;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Area;

    /// <summary>Gets the worksheet prefix, or <see langword="null"/> for the worksheet of the formula.</summary>
    internal FormulaSheetPrefix? Sheet { get; }

    /// <summary>Gets the cell written first.</summary>
    internal FormulaCellAddress First { get; }

    /// <summary>Gets the cell written last.</summary>
    internal FormulaCellAddress Last { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribePrefix(builder, Sheet);
        DescribeCell(builder, First);
        builder.Append(':');
        DescribeCell(builder, Last);
        return null;
    }
}

/// <summary>Whole columns such as <c>A:C</c> or whole rows such as <c>$1:$3</c>, with the ends in the order written.</summary>
internal sealed class FormulaLineRangeExpression : FormulaExpression
{
    internal FormulaLineRangeExpression(int start, int length, FormulaSheetPrefix? sheet, bool isColumns, int first, int last, bool firstAbsolute, bool lastAbsolute)
        : base(start, length)
    {
        Sheet = sheet;
        IsColumns = isColumns;
        First = first;
        Last = last;
        FirstAbsolute = firstAbsolute;
        LastAbsolute = lastAbsolute;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.LineRange;

    /// <summary>Gets the worksheet prefix, or <see langword="null"/> for the worksheet of the formula.</summary>
    internal FormulaSheetPrefix? Sheet { get; }

    /// <summary>Gets a value that tells whether the range is of columns (<see langword="true"/>) or of rows.</summary>
    internal bool IsColumns { get; }

    /// <summary>Gets the zero-based column or row written first.</summary>
    internal int First { get; }

    /// <summary>Gets the zero-based column or row written last.</summary>
    internal int Last { get; }

    /// <summary>Gets whether the first end has a <c>$</c>.</summary>
    internal bool FirstAbsolute { get; }

    /// <summary>Gets whether the last end has a <c>$</c>.</summary>
    internal bool LastAbsolute { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribePrefix(builder, Sheet);
        DescribeLine(builder, First, FirstAbsolute);
        builder.Append(':');
        DescribeLine(builder, Last, LastAbsolute);
        return null;
    }

    private void DescribeLine(StringBuilder builder, int index, bool absolute)
    {
        if (absolute)
        {
            builder.Append('$');
        }

        if (IsColumns)
        {
            DescribeColumn(builder, index);
        }
        else
        {
            builder.Append((index + 1).ToString(CultureInfo.InvariantCulture));
        }
    }
}

/// <summary>A defined name, a name of another workbook (<c>[1]!Name</c>) or a <c>LET</c> parameter (<c>_xlpm.x</c>).</summary>
internal sealed class FormulaNameExpression : FormulaExpression
{
    internal FormulaNameExpression(int start, int length, FormulaSheetPrefix? sheet, FormulaPrefix prefix, string name)
        : base(start, length)
    {
        Sheet = sheet;
        Prefix = prefix;
        Name = name;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Name;

    /// <summary>Gets the worksheet or workbook prefix, or <see langword="null"/>.</summary>
    internal FormulaSheetPrefix? Sheet { get; }

    /// <summary>Gets the future-function prefix that was written, such as <see cref="FormulaPrefix.Parameter"/>.</summary>
    internal FormulaPrefix Prefix { get; }

    /// <summary>Gets the name as written, without its prefix.</summary>
    internal string Name { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        DescribePrefix(builder, Sheet);
        builder.Append(PrefixText(Prefix)).Append(Name);
        return null;
    }
}

/// <summary>A structured reference such as <c>Table1[Column]</c> or <c>[@Column]</c>, kept as written (P2).</summary>
internal sealed class FormulaStructuredReferenceExpression : FormulaExpression
{
    internal FormulaStructuredReferenceExpression(int start, int length, FormulaStructuredReference reference)
        : base(start, length)
    {
        Reference = reference;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.StructuredReference;

    /// <summary>Gets the table name and the specifier.</summary>
    internal FormulaStructuredReference Reference { get; }

    private protected override string? DescribeHead(StringBuilder builder)
    {
        builder.Append(Reference.TableName).Append(Reference.Specifier);
        return null;
    }
}

/// <summary>A prefix operator (<c>-</c>, <c>+</c>, <c>@</c>) or a postfix operator (<c>%</c>, the spill <c>#</c>) and its operand.</summary>
internal sealed class FormulaUnaryExpression : FormulaExpression
{
    private readonly FormulaExpression[] _children;

    internal FormulaUnaryExpression(int start, int length, FormulaUnaryOperator op, FormulaExpression operand, int operatorPosition)
        : base(start, length)
    {
        Operator = op;
        Operand = operand;
        OperatorPosition = operatorPosition;
        _children = [operand];
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Unary;

    /// <summary>Gets the operator.</summary>
    internal FormulaUnaryOperator Operator { get; }

    /// <summary>Gets the operand.</summary>
    internal FormulaExpression Operand { get; }

    /// <summary>Gets the offset of the operator character.</summary>
    internal int OperatorPosition { get; }

    /// <summary>Gets a value that tells whether the operator is written after its operand.</summary>
    internal bool IsPostfix => Operator is FormulaUnaryOperator.Percent or FormulaUnaryOperator.Spill;

    /// <inheritdoc/>
    internal override IReadOnlyList<FormulaExpression> Children => _children;

    private protected override string? DescribeHead(StringBuilder builder)
    {
        return Operator switch
        {
            FormulaUnaryOperator.Negate => "neg",
            FormulaUnaryOperator.Plus => "plus",
            FormulaUnaryOperator.ImplicitIntersection => "@",
            FormulaUnaryOperator.Percent => "%",
            _ => "#",
        };
    }
}

/// <summary>A binary operator and its operands.</summary>
internal sealed class FormulaBinaryExpression : FormulaExpression
{
    private readonly FormulaExpression[] _children;

    internal FormulaBinaryExpression(FormulaBinaryOperator op, FormulaExpression left, FormulaExpression right, int operatorPosition)
        : base(left.Start, right.End - left.Start)
    {
        Operator = op;
        Left = left;
        Right = right;
        OperatorPosition = operatorPosition;
        _children = [left, right];
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Binary;

    /// <summary>Gets the operator.</summary>
    internal FormulaBinaryOperator Operator { get; }

    /// <summary>Gets the left operand.</summary>
    internal FormulaExpression Left { get; }

    /// <summary>Gets the right operand.</summary>
    internal FormulaExpression Right { get; }

    /// <summary>Gets the offset of the operator; for an intersection, the offset of the white space between the operands.</summary>
    internal int OperatorPosition { get; }

    /// <inheritdoc/>
    internal override IReadOnlyList<FormulaExpression> Children => _children;

    private protected override string? DescribeHead(StringBuilder builder)
    {
        return Operator switch
        {
            FormulaBinaryOperator.Range => ":",
            FormulaBinaryOperator.Intersection => "isect",
            FormulaBinaryOperator.Union => "union",
            FormulaBinaryOperator.Power => "^",
            FormulaBinaryOperator.Multiply => "*",
            FormulaBinaryOperator.Divide => "/",
            FormulaBinaryOperator.Add => "+",
            FormulaBinaryOperator.Subtract => "-",
            FormulaBinaryOperator.Concatenate => "&",
            FormulaBinaryOperator.Equal => "=",
            FormulaBinaryOperator.NotEqual => "<>",
            FormulaBinaryOperator.Less => "<",
            FormulaBinaryOperator.LessOrEqual => "<=",
            FormulaBinaryOperator.Greater => ">",
            _ => ">=",
        };
    }
}

/// <summary>An expression between parentheses. Inside them a comma is the union operator, as in <c>SUM((A1,C1))</c>.</summary>
internal sealed class FormulaParenthesesExpression : FormulaExpression
{
    private readonly FormulaExpression[] _children;

    internal FormulaParenthesesExpression(int start, int length, FormulaExpression inner)
        : base(start, length)
    {
        Inner = inner;
        _children = [inner];
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.Parentheses;

    /// <summary>Gets the expression inside.</summary>
    internal FormulaExpression Inner { get; }

    /// <inheritdoc/>
    internal override IReadOnlyList<FormulaExpression> Children => _children;

    private protected override string? DescribeHead(StringBuilder builder)
    {
        return "group";
    }
}

/// <summary>A function call with its future-function prefix and at most 255 arguments, empty ones included.</summary>
internal sealed class FormulaFunctionCallExpression : FormulaExpression
{
    private readonly FormulaExpression[] _arguments;

    internal FormulaFunctionCallExpression(int start, int length, FormulaSheetPrefix? workbook, FormulaPrefix prefix, string name, FormulaExpression[] arguments)
        : base(start, length)
    {
        Workbook = workbook;
        Prefix = prefix;
        Name = name;
        _arguments = arguments;
    }

    /// <inheritdoc/>
    internal override FormulaExpressionKind Kind => FormulaExpressionKind.FunctionCall;

    /// <summary>Gets the <c>[n]!</c> prefix of a function of another workbook, or <see langword="null"/>.</summary>
    internal FormulaSheetPrefix? Workbook { get; }

    /// <summary>Gets the future-function prefix that was written.</summary>
    internal FormulaPrefix Prefix { get; }

    /// <summary>Gets the function name as written, without its prefix.</summary>
    internal string Name { get; }

    /// <summary>Gets the arguments in order; an empty argument is a <see cref="FormulaMissingArgumentExpression"/>, and <c>F()</c> has none.</summary>
    internal IReadOnlyList<FormulaExpression> Arguments => _arguments;

    /// <inheritdoc/>
    internal override IReadOnlyList<FormulaExpression> Children => _arguments;

    private protected override string? DescribeHead(StringBuilder builder)
    {
        var head = new StringBuilder("call ");
        DescribePrefix(head, Workbook);
        return head.Append(PrefixText(Prefix)).Append(Name).ToString();
    }
}
