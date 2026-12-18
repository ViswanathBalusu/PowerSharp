// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>The kind of one token of formula text (spec 16 section 6.11.1).</summary>
internal enum FormulaTokenKind : byte
{
    /// <summary>The end of the text: the last token of every token list, with <see cref="FormulaToken.Length"/> 0 at the length of the text.</summary>
    End = 0,

    /// <summary>A run of spaces, CR and LF. A space between two references is the intersection operator, which the parser decides.</summary>
    Whitespace,

    /// <summary>A number such as <c>12</c>, <c>1.5</c>, <c>.5</c> or <c>2E-3</c>; the value is <see cref="FormulaToken.Number"/>. A sign is a separate operator token.</summary>
    Number,

    /// <summary>A string between <c>"</c> characters with <c>""</c> read as one quote; the value is <see cref="FormulaToken.Text"/>.</summary>
    String,

    /// <summary><c>TRUE</c> or <c>FALSE</c> in any case, not followed by <c>(</c>; the value is <see cref="FormulaToken.Boolean"/>.</summary>
    Boolean,

    /// <summary>One of the ten error constants; the value is <see cref="FormulaToken.Error"/>.</summary>
    Error,

    /// <summary>An array constant such as <c>{1,2;3,4}</c>, as one token; the value is <see cref="FormulaToken.Array"/>.</summary>
    ArrayConstant,

    /// <summary>An A1 cell inside the grid, such as <c>B2</c> or <c>$B$2</c>.</summary>
    Cell,

    /// <summary>Whole columns, such as <c>A:C</c> or <c>$A:$C</c>, in the order written.</summary>
    ColumnRange,

    /// <summary>Whole rows, such as <c>1:3</c> or <c>$1:$3</c>, in the order written.</summary>
    RowRange,

    /// <summary>A worksheet prefix with its <c>!</c>, such as <c>Sheet1!</c>, <c>'My sheet'!</c>, <c>Sheet1:Sheet3!</c> or <c>[1]Sheet1!</c>; the value is <see cref="FormulaToken.SheetPrefix"/>.</summary>
    SheetPrefix,

    /// <summary>A name that is not followed by <c>(</c>, with its future-function prefix (<see cref="FormulaToken.Prefix"/>) taken off in <see cref="FormulaToken.Text"/>.</summary>
    Name,

    /// <summary>A name that is followed by <c>(</c>, which is the next token; the prefix and the name are as for <see cref="Name"/>.</summary>
    Function,

    /// <summary>A structured reference such as <c>Table1[Column]</c> or <c>[@Column]</c>; the value is <see cref="FormulaToken.StructuredReference"/>.</summary>
    StructuredReference,

    /// <summary><c>+</c>.</summary>
    Plus,

    /// <summary><c>-</c>.</summary>
    Minus,

    /// <summary><c>*</c>.</summary>
    Multiply,

    /// <summary><c>/</c>.</summary>
    Divide,

    /// <summary><c>^</c>.</summary>
    Power,

    /// <summary><c>&amp;</c>.</summary>
    Concatenate,

    /// <summary><c>%</c>.</summary>
    Percent,

    /// <summary><c>=</c>.</summary>
    Equal,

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

    /// <summary><c>:</c>.</summary>
    Colon,

    /// <summary><c>,</c>, which is an argument separator or the union operator by the comma rule of spec 16 section 6.11.2.</summary>
    Comma,

    /// <summary><c>(</c>.</summary>
    LeftParenthesis,

    /// <summary><c>)</c>.</summary>
    RightParenthesis,

    /// <summary>The spill operator <c>#</c> after a cell, a name, a structured reference or <c>)</c>.</summary>
    Spill,

    /// <summary>The implicit-intersection operator <c>@</c>.</summary>
    At,
}

/// <summary>The future-function prefix that a name or a function carries (spec 16 section 6.11.1), read in any case.</summary>
internal enum FormulaPrefix : byte
{
    /// <summary>No prefix.</summary>
    None = 0,

    /// <summary><c>_xlfn.</c>.</summary>
    Future,

    /// <summary><c>_xlfn._xlws.</c>.</summary>
    FutureWorksheet,

    /// <summary><c>_xlpm.</c>, the prefix of a parameter of <c>LET</c>.</summary>
    Parameter,
}

/// <summary>A worksheet prefix: the worksheet or the first and last worksheet of a three-dimensional reference, in an external workbook or not.</summary>
/// <param name="WorkbookIndex">The one-based position in <c>x:externalReferences</c> for <c>[n]</c>, 0 for <c>[0]</c> (the workbook itself), or <see langword="null"/> when the prefix has no <c>[n]</c>.</param>
/// <param name="FirstSheet">The worksheet name with the quotes taken off and <c>''</c> undone, or <see langword="null"/> for <c>[n]!</c>.</param>
/// <param name="LastSheet">The last worksheet of <c>Sheet1:Sheet3!</c>, or <see langword="null"/> when the prefix names one worksheet.</param>
internal sealed record FormulaSheetPrefix(int? WorkbookIndex, string? FirstSheet, string? LastSheet);

/// <summary>A structured reference, kept as written: the table name and the text between its outer brackets (spec 16 section 6.11.1, P2).</summary>
/// <param name="TableName">The table name, or <see langword="null"/> for a reference inside the table, such as <c>[@Column]</c>.</param>
/// <param name="Specifier">The text from the first <c>[</c> to its closing <c>]</c> with the brackets, apostrophe escapes not undone.</param>
internal sealed record FormulaStructuredReference(string? TableName, string Specifier);

/// <summary>The value of an array constant: its rows and columns and its values in row-major order.</summary>
internal sealed class FormulaArrayConstant
{
    private readonly CellValue[] _values;

    internal FormulaArrayConstant(int rows, int columns, CellValue[] values)
    {
        Rows = rows;
        Columns = columns;
        _values = values;
    }

    /// <summary>Gets the number of rows, at least 1.</summary>
    internal int Rows { get; }

    /// <summary>Gets the number of columns, at least 1; every row has this many.</summary>
    internal int Columns { get; }

    /// <summary>Gets the values in row-major order: a number, a string, a Boolean or an error each.</summary>
    internal IReadOnlyList<CellValue> Values => _values;

    /// <summary>Gets one value.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The row or the column is outside the array.</exception>
    internal CellValue Get(int row, int column)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)row, (uint)Rows);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)column, (uint)Columns);
        return _values[(row * Columns) + column];
    }
}

/// <summary>
/// One token of formula text (spec 16 section 6.11.1): its kind, where it lies in the text and the value that the kind carries. The tokens of a
/// text follow each other without a gap, so that the first starts at 0 and each starts where the one before it ended.
/// </summary>
/// <remarks>
/// The properties of a kind that a token does not have hold their defaults: <see cref="Number"/> is 0, <see cref="Text"/> is <see langword="null"/>
/// and so on. Offsets are zero-based UTF-16 positions in the text.
/// </remarks>
internal readonly struct FormulaToken
{
    private const byte FirstAbsoluteFlag = 1;
    private const byte SecondAbsoluteFlag = 2;

    private readonly double _number;
    private readonly int _first;
    private readonly int _second;
    private readonly byte _flags;
    private readonly object? _value;

    private FormulaToken(FormulaTokenKind kind, int start, int length, FormulaPrefix prefix, double number, int first, int second, byte flags, object? value)
    {
        Kind = kind;
        Start = start;
        Length = length;
        Prefix = prefix;
        _number = number;
        _first = first;
        _second = second;
        _flags = flags;
        _value = value;
    }

    /// <summary>Gets the kind.</summary>
    internal FormulaTokenKind Kind { get; }

    /// <summary>Gets the zero-based offset of the first character of the token.</summary>
    internal int Start { get; }

    /// <summary>Gets the number of characters of the token as written, including a prefix, quotes and a worksheet prefix's <c>!</c>.</summary>
    internal int Length { get; }

    /// <summary>Gets the offset after the last character of the token.</summary>
    internal int End => Start + Length;

    /// <summary>Gets the future-function prefix of a <see cref="FormulaTokenKind.Name"/> or <see cref="FormulaTokenKind.Function"/>.</summary>
    internal FormulaPrefix Prefix { get; }

    /// <summary>Gets the value of a <see cref="FormulaTokenKind.Number"/>.</summary>
    internal double Number => Kind == FormulaTokenKind.Number ? _number : 0d;

    /// <summary>Gets the value of a <see cref="FormulaTokenKind.Boolean"/>.</summary>
    internal bool Boolean => Kind == FormulaTokenKind.Boolean && _number != 0d;

    /// <summary>Gets the value of a <see cref="FormulaTokenKind.Error"/>.</summary>
    internal CellError Error => Kind == FormulaTokenKind.Error ? (CellError)_first : CellError.Null;

    /// <summary>
    /// Gets the string of a <see cref="FormulaTokenKind.String"/> with <c>""</c> undone, or the name of a <see cref="FormulaTokenKind.Name"/> or
    /// <see cref="FormulaTokenKind.Function"/> as written without its prefix; <see langword="null"/> for the other kinds.
    /// </summary>
    internal string? Text => Kind is FormulaTokenKind.String or FormulaTokenKind.Name or FormulaTokenKind.Function ? (string?)_value : null;

    /// <summary>Gets the zero-based row of a <see cref="FormulaTokenKind.Cell"/>.</summary>
    internal int Row => Kind == FormulaTokenKind.Cell ? _first : 0;

    /// <summary>Gets the zero-based column of a <see cref="FormulaTokenKind.Cell"/>.</summary>
    internal int Column => Kind == FormulaTokenKind.Cell ? _second : 0;

    /// <summary>Gets whether the row of a <see cref="FormulaTokenKind.Cell"/> has a <c>$</c>.</summary>
    internal bool RowAbsolute => Kind == FormulaTokenKind.Cell && (_flags & FirstAbsoluteFlag) != 0;

    /// <summary>Gets whether the column of a <see cref="FormulaTokenKind.Cell"/> has a <c>$</c>.</summary>
    internal bool ColumnAbsolute => Kind == FormulaTokenKind.Cell && (_flags & SecondAbsoluteFlag) != 0;

    /// <summary>Gets the zero-based column or row that a <see cref="FormulaTokenKind.ColumnRange"/> or <see cref="FormulaTokenKind.RowRange"/> names first, in the order written.</summary>
    internal int RangeStart => Kind is FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange ? _first : 0;

    /// <summary>Gets the zero-based column or row that a <see cref="FormulaTokenKind.ColumnRange"/> or <see cref="FormulaTokenKind.RowRange"/> names last.</summary>
    internal int RangeEnd => Kind is FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange ? _second : 0;

    /// <summary>Gets whether the first end of a column or row range has a <c>$</c>.</summary>
    internal bool RangeStartAbsolute => Kind is FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange && (_flags & FirstAbsoluteFlag) != 0;

    /// <summary>Gets whether the last end of a column or row range has a <c>$</c>.</summary>
    internal bool RangeEndAbsolute => Kind is FormulaTokenKind.ColumnRange or FormulaTokenKind.RowRange && (_flags & SecondAbsoluteFlag) != 0;

    /// <summary>Gets the value of a <see cref="FormulaTokenKind.SheetPrefix"/>.</summary>
    internal FormulaSheetPrefix? SheetPrefix => Kind == FormulaTokenKind.SheetPrefix ? (FormulaSheetPrefix?)_value : null;

    /// <summary>Gets the value of a <see cref="FormulaTokenKind.StructuredReference"/>.</summary>
    internal FormulaStructuredReference? StructuredReference => Kind == FormulaTokenKind.StructuredReference ? (FormulaStructuredReference?)_value : null;

    /// <summary>Gets the value of an <see cref="FormulaTokenKind.ArrayConstant"/>.</summary>
    internal FormulaArrayConstant? Array => Kind == FormulaTokenKind.ArrayConstant ? (FormulaArrayConstant?)_value : null;

    /// <summary>Gets the text of the token as written.</summary>
    /// <param name="formula">The text that was tokenized.</param>
    /// <returns>The characters of the token.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="formula"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The token does not lie inside the text.</exception>
    internal ReadOnlySpan<char> Slice(string formula)
    {
        ArgumentNullException.ThrowIfNull(formula);
        return formula.AsSpan(Start, Length);
    }

    internal static FormulaToken Simple(FormulaTokenKind kind, int start, int length)
    {
        return new FormulaToken(kind, start, length, FormulaPrefix.None, 0d, 0, 0, 0, null);
    }

    internal static FormulaToken ForNumber(int start, int length, double number)
    {
        return new FormulaToken(FormulaTokenKind.Number, start, length, FormulaPrefix.None, number, 0, 0, 0, null);
    }

    internal static FormulaToken ForString(int start, int length, string text)
    {
        return new FormulaToken(FormulaTokenKind.String, start, length, FormulaPrefix.None, 0d, 0, 0, 0, text);
    }

    internal static FormulaToken ForBoolean(int start, int length, bool value)
    {
        return new FormulaToken(FormulaTokenKind.Boolean, start, length, FormulaPrefix.None, value ? 1d : 0d, 0, 0, 0, null);
    }

    internal static FormulaToken ForError(int start, int length, CellError error)
    {
        return new FormulaToken(FormulaTokenKind.Error, start, length, FormulaPrefix.None, 0d, (int)error, 0, 0, null);
    }

    internal static FormulaToken ForArray(int start, int length, FormulaArrayConstant array)
    {
        return new FormulaToken(FormulaTokenKind.ArrayConstant, start, length, FormulaPrefix.None, 0d, 0, 0, 0, array);
    }

    internal static FormulaToken ForCell(int start, int length, int row, int column, bool rowAbsolute, bool columnAbsolute)
    {
        byte flags = (byte)((rowAbsolute ? FirstAbsoluteFlag : 0) | (columnAbsolute ? SecondAbsoluteFlag : 0));
        return new FormulaToken(FormulaTokenKind.Cell, start, length, FormulaPrefix.None, 0d, row, column, flags, null);
    }

    internal static FormulaToken ForRange(FormulaTokenKind kind, int start, int length, int first, int last, bool firstAbsolute, bool lastAbsolute)
    {
        byte flags = (byte)((firstAbsolute ? FirstAbsoluteFlag : 0) | (lastAbsolute ? SecondAbsoluteFlag : 0));
        return new FormulaToken(kind, start, length, FormulaPrefix.None, 0d, first, last, flags, null);
    }

    internal static FormulaToken ForSheetPrefix(int start, int length, FormulaSheetPrefix prefix)
    {
        return new FormulaToken(FormulaTokenKind.SheetPrefix, start, length, FormulaPrefix.None, 0d, 0, 0, 0, prefix);
    }

    internal static FormulaToken ForName(FormulaTokenKind kind, int start, int length, FormulaPrefix prefix, string name)
    {
        return new FormulaToken(kind, start, length, prefix, 0d, 0, 0, 0, name);
    }

    internal static FormulaToken ForStructuredReference(int start, int length, FormulaStructuredReference reference)
    {
        return new FormulaToken(FormulaTokenKind.StructuredReference, start, length, FormulaPrefix.None, 0d, 0, 0, 0, reference);
    }
}
