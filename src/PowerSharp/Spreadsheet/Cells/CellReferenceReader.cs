// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Spreadsheet;

/// <summary>The shape of one area of a reference.</summary>
internal enum ReferenceAreaKind
{
    /// <summary>One cell, as in <c>$B$2</c>.</summary>
    Cell,

    /// <summary>A rectangle of cells, as in <c>A1:B2</c>.</summary>
    Range,

    /// <summary>Whole columns, as in <c>A:C</c>; the range runs from the first to the last row of the grid.</summary>
    Columns,

    /// <summary>Whole rows, as in <c>1:3</c>; the range runs from the first to the last column of the grid.</summary>
    Rows,
}

/// <summary>One area of a reference: a cell, a range, whole columns or whole rows.</summary>
/// <param name="Kind">The shape that the text had.</param>
/// <param name="Range">
/// The cells of the area. The start is the top left cell and the end the bottom right one, whatever order the text had; both carry the worksheet of
/// the text, or <see langword="null"/>. A cell has the same start and end. Whole columns run from row 0 to row 1,048,575 and whole rows from
/// column 0 to column 16,383, with no <c>$</c> marker on the side that the text did not write.
/// </param>
internal readonly record struct ReferenceArea(ReferenceAreaKind Kind, CellRange Range);

/// <summary>What a piece of reference text is.</summary>
internal enum ReferenceKind
{
    /// <summary>One area: a cell, a range, whole columns or whole rows.</summary>
    Area,

    /// <summary>A parenthesized union of areas on one worksheet.</summary>
    Union,

    /// <summary>A defined name, which the workbook resolves.</summary>
    Name,

    /// <summary>The <c>#REF!</c> reference error of a reference whose cells were deleted.</summary>
    Deleted,
}

/// <summary>
/// The result of reading reference text (spec 16 FR-CHM-275, FR-CHM-301, section 6.11.10): an area, a union of areas, a defined name or the
/// <c>#REF!</c> reference error, each with the worksheet that qualifies it.
/// </summary>
internal sealed class ParsedReference
{
    private static readonly ReferenceArea[] s_noAreas = [];

    private ParsedReference(ReferenceKind kind, string? sheet, string? name, bool workbookQualified, IReadOnlyList<ReferenceArea> areas)
    {
        Kind = kind;
        Sheet = sheet;
        Name = name;
        WorkbookQualified = workbookQualified;
        Areas = areas;
    }

    /// <summary>Gets what the text is.</summary>
    internal ReferenceKind Kind { get; }

    /// <summary>
    /// Gets the worksheet that qualifies the text, with <c>''</c> undone and without quotes, or <see langword="null"/> when the text has no
    /// worksheet prefix. A union has one worksheet for all its areas.
    /// </summary>
    internal string? Sheet { get; }

    /// <summary>Gets the defined name of a <see cref="ReferenceKind.Name"/>, or <see langword="null"/> for the other kinds.</summary>
    internal string? Name { get; }

    /// <summary>Gets a value that tells whether a defined name was qualified with <c>[0]!</c>, the workbook scope (spec 16 section 6.11.10, form 3).</summary>
    internal bool WorkbookQualified { get; }

    /// <summary>Gets the areas: one for <see cref="ReferenceKind.Area"/>, one or more for <see cref="ReferenceKind.Union"/> in the order of the text, and none for the other kinds.</summary>
    internal IReadOnlyList<ReferenceArea> Areas { get; }

    /// <summary>Gets a value that tells whether the text is exactly one cell, as the argument of <c>GetCell</c> needs.</summary>
    internal bool IsSingleCell => Kind == ReferenceKind.Area && Areas[0].Kind == ReferenceAreaKind.Cell;

    /// <summary>Gets the cell of a text that is exactly one cell.</summary>
    /// <param name="cell">The cell, or <c>default</c> when the text is not exactly one cell.</param>
    /// <returns><see langword="true"/> when <see cref="IsSingleCell"/> is true.</returns>
    internal bool TryGetSingleCell(out CellReference cell)
    {
        if (IsSingleCell)
        {
            cell = Areas[0].Range.Start;
            return true;
        }

        cell = default;
        return false;
    }

    internal static ParsedReference ForArea(ReferenceArea area)
    {
        return new ParsedReference(ReferenceKind.Area, area.Range.Start.Sheet, null, false, [area]);
    }

    internal static ParsedReference ForUnion(string? sheet, IReadOnlyList<ReferenceArea> areas)
    {
        return new ParsedReference(ReferenceKind.Union, sheet, null, false, areas);
    }

    internal static ParsedReference ForName(string? sheet, string name, bool workbookQualified)
    {
        return new ParsedReference(ReferenceKind.Name, sheet, name, workbookQualified, s_noAreas);
    }

    internal static ParsedReference ForDeleted(string? sheet)
    {
        return new ParsedReference(ReferenceKind.Deleted, sheet, null, false, s_noAreas);
    }
}

/// <summary>
/// Reads the reference text of <c>GetCell</c>, <c>GetCells</c> and the chart references <c>c:f</c> and <c>cx:f</c> (spec 16 FR-CHM-275,
/// FR-CHM-301, section 6.11.10): A1 cells with <c>$</c> markers, ranges, whole columns and rows, worksheet prefixes (unquoted, or quoted with
/// doubled apostrophes), parenthesized unions and defined names.
/// </summary>
/// <remarks>
/// <para>
/// The grid is A1:XFD1048576. A letters-then-digits token outside it is a name when it stands alone (<c>XFE1</c>) and an error inside a range or
/// with a <c>$</c> marker, so the workbook finds no such name and rejects the text with <c>InvalidCellReferenceException</c>. The reader is
/// one pass over the text with no recursion: the text is capped at 8,192 characters (the formula limit of Excel) before anything is allocated,
/// and a union holds at most one area per two characters.
/// </para>
/// <para>
/// Not read, each with its own message: three-dimensional references (<c>Sheet1:Sheet3!A1</c>), references to another workbook
/// (<c>[1]Sheet1!A1</c>), the intersection operator (a space between references), spill references (<c>A1#</c>, P2) and references inside
/// function calls. Chart references of those shapes are kept verbatim by the caller (spec 16 section 6.11.10). A union must hold areas of one
/// worksheet, all qualified with it or none of them; an area of a union is never a name.
/// </para>
/// <para>
/// The type is named <c>Reader</c> and not <c>Parser</c> because the architecture rule of NFR-NFR-170 asks every <c>*Parser</c> type for a fuzz
/// target; the reader never throws on any text through <see cref="TryParse(string, out ParsedReference?, out string?)"/>.
/// </para>
/// </remarks>
internal static class CellReferenceReader
{
    /// <summary>The longest reference text that is read; a longer text is invalid.</summary>
    internal const int MaxTextLength = 8_192;

    /// <summary>The longest defined name, as in Excel.</summary>
    internal const int MaxNameLength = 255;

    private const string OutsideGrid = "the address is outside the grid A1:XFD1048576";

    /// <summary>Reads reference text.</summary>
    /// <param name="text">The text, for example <c>Sheet1!$B$2:$B$5</c>.</param>
    /// <param name="reporter">The reporter that receives the diagnostic before the exception is thrown, or <see langword="null"/> for none.</param>
    /// <returns>What the text is.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidCellReferenceException">The text is empty, is malformed, is outside the grid, or has a form that the reader does not read.</exception>
    internal static ParsedReference Parse(string text, DiagnosticsReporter? reporter = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (!TryParse(text, out ParsedReference? result, out string? reason))
        {
            ThrowInvalid(text, reason, reporter);
        }

        return result;
    }

    /// <summary>Reads reference text without throwing for any text.</summary>
    /// <param name="text">The text.</param>
    /// <param name="result">What the text is, when it was read.</param>
    /// <param name="reason">Why the text was not read, on one line and free of document text, when it was not.</param>
    /// <returns><see langword="true"/> when the text is a reference.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string text, [NotNullWhen(true)] out ParsedReference? result, [NotNullWhen(false)] out string? reason)
    {
        ArgumentNullException.ThrowIfNull(text);
        var scanner = new Scanner(text);
        result = scanner.ReadAll();
        reason = result is null ? scanner.Error ?? "the text is not a reference" : null;
        return result is not null;
    }

    /// <summary>Tells whether a token is an A1 cell inside the grid, without <c>$</c> markers: one to three column letters and a row from 1 to 1,048,576.</summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> for <c>A1</c>, <c>xfd1048576</c> and <c>Q1</c>; <see langword="false"/> for <c>XFE1</c>, <c>A0</c> and <c>ABCD1</c>.</returns>
    internal static bool IsA1Cell(ReadOnlySpan<char> token)
    {
        return TryReadCell(token, 0, out CellToken cell) && cell.End == token.Length && cell.InGrid && !cell.HasDollar;
    }

    /// <summary>Tells whether a token reads as an R1C1 reference, which is not a name (spec 16 section 6.11.1): <c>R</c>, <c>C</c>, <c>RC</c>, <c>R1</c>, <c>C5</c>, <c>R1C1</c>, <c>RC2</c> or <c>R3C</c> in any case.</summary>
    /// <param name="token">The token.</param>
    /// <returns><see langword="true"/> when it does.</returns>
    internal static bool IsR1C1Reference(ReadOnlySpan<char> token)
    {
        if (token.Length == 0)
        {
            return false;
        }

        int i = 1;
        char first = (char)(token[0] | 0x20);
        if (first == 'c')
        {
            while (i < token.Length && char.IsAsciiDigit(token[i]))
            {
                i++;
            }

            return i == token.Length;
        }

        if (first != 'r')
        {
            return false;
        }

        while (i < token.Length && char.IsAsciiDigit(token[i]))
        {
            i++;
        }

        if (i == token.Length)
        {
            return true;
        }

        if ((token[i] | 0x20) != 'c')
        {
            return false;
        }

        i++;
        while (i < token.Length && char.IsAsciiDigit(token[i]))
        {
            i++;
        }

        return i == token.Length;
    }

    /// <summary>Tells whether a character may start a defined name: a letter, <c>_</c> or <c>\</c> (spec 16 section 6.11.1).</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    internal static bool IsNameStart(char c)
    {
        return char.IsLetter(c) || c == '_' || c == '\\';
    }

    /// <summary>Tells whether a character may continue a defined name: a name start, a digit or <c>.</c>.</summary>
    /// <param name="c">The character.</param>
    /// <returns><see langword="true"/> when it may.</returns>
    internal static bool IsNamePart(char c)
    {
        return char.IsLetter(c) || char.IsAsciiDigit(c) || c == '_' || c == '\\' || c == '.';
    }

    [DoesNotReturn]
    private static void ThrowInvalid(string text, string reason, DiagnosticsReporter? reporter)
    {
        var exception = new InvalidCellReferenceException(text, reason);
        var diagnostic = new Diagnostic
        {
            Code = exception.Code,
            Severity = DiagnosticSeverity.Error,
            Category = DiagnosticCategory.UnexpectedContent,
            Message = exception.Message,
        };
        (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(diagnostic, exception);
    }

    /// <summary>Reads an A1 cell token at a position: <c>$</c>, one to three letters, <c>$</c>, digits, and no character of a name after it.</summary>
    private static bool TryReadCell(ReadOnlySpan<char> text, int start, out CellToken token)
    {
        token = default;
        int i = start;
        bool columnAbsolute = false;
        bool rowAbsolute = false;
        if (i < text.Length && text[i] == '$')
        {
            columnAbsolute = true;
            i++;
        }

        int lettersStart = i;
        while (i < text.Length && char.IsAsciiLetter(text[i]))
        {
            i++;
        }

        int letters = i - lettersStart;
        if (letters < 1 || letters > 3)
        {
            return false;
        }

        if (i < text.Length && text[i] == '$')
        {
            rowAbsolute = true;
            i++;
        }

        int digitsStart = i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
        }

        if (i == digitsStart || (i < text.Length && IsNamePart(text[i])))
        {
            return false;
        }

        int column = ColumnNumber(text.Slice(lettersStart, letters));
        long row = RowNumber(text.Slice(digitsStart, i - digitsStart));
        bool inGrid = column <= SpreadsheetGrid.MaxColumns && row >= 1 && row <= SpreadsheetGrid.MaxRows;
        token = new CellToken(
            inGrid ? (int)(row - 1) : 0,
            inGrid ? column - 1 : 0,
            rowAbsolute,
            columnAbsolute,
            inGrid,
            columnAbsolute || rowAbsolute,
            i);
        return true;
    }

    /// <summary>Reads a column token: <c>$</c>, one to three letters, and no character of a name after it.</summary>
    private static bool TryReadColumn(ReadOnlySpan<char> text, int start, out EdgeToken token)
    {
        token = default;
        int i = start;
        bool absolute = false;
        if (i < text.Length && text[i] == '$')
        {
            absolute = true;
            i++;
        }

        int lettersStart = i;
        while (i < text.Length && char.IsAsciiLetter(text[i]))
        {
            i++;
        }

        int letters = i - lettersStart;
        if (letters < 1 || letters > 3 || (i < text.Length && IsNamePart(text[i])))
        {
            return false;
        }

        int column = ColumnNumber(text.Slice(lettersStart, letters));
        bool inGrid = column <= SpreadsheetGrid.MaxColumns;
        token = new EdgeToken(inGrid ? column - 1 : 0, absolute, inGrid, i);
        return true;
    }

    /// <summary>Reads a row token: <c>$</c>, digits, and no character of a name after it.</summary>
    private static bool TryReadRow(ReadOnlySpan<char> text, int start, out EdgeToken token)
    {
        token = default;
        int i = start;
        bool absolute = false;
        if (i < text.Length && text[i] == '$')
        {
            absolute = true;
            i++;
        }

        int digitsStart = i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            i++;
        }

        if (i == digitsStart || (i < text.Length && IsNamePart(text[i])))
        {
            return false;
        }

        long row = RowNumber(text.Slice(digitsStart, i - digitsStart));
        bool inGrid = row >= 1 && row <= SpreadsheetGrid.MaxRows;
        token = new EdgeToken(inGrid ? (int)(row - 1) : 0, absolute, inGrid, i);
        return true;
    }

    /// <summary>Converts one to three ASCII letters to the one-based column number: A is 1, Z is 26, AA is 27.</summary>
    private static int ColumnNumber(ReadOnlySpan<char> letters)
    {
        int number = 0;
        foreach (char c in letters)
        {
            number = (number * 26) + ((c | 0x20) - 'a' + 1);
        }

        return number;
    }

    /// <summary>Converts ASCII digits to a number, saturating far above the last row so that a long run of digits cannot overflow.</summary>
    private static long RowNumber(ReadOnlySpan<char> digits)
    {
        long number = 0;
        foreach (char c in digits)
        {
            number = Math.Min((number * 10) + (c - '0'), 100_000_000);
        }

        return number;
    }

    private readonly record struct CellToken(int Row, int Column, bool RowAbsolute, bool ColumnAbsolute, bool InGrid, bool HasDollar, int End);

    private readonly record struct EdgeToken(int Index, bool Absolute, bool InGrid, int End);

    private enum ItemKind
    {
        Area,
        Name,
        Deleted,
    }

    private readonly record struct Item(ItemKind Kind, string? Sheet, ReferenceArea Area, string? Name, bool WorkbookQualified);

    /// <summary>One pass over the text. It records the first problem as the reason and never throws.</summary>
    private sealed class Scanner
    {
        private readonly string _text;
        private int _pos;

        internal Scanner(string text)
        {
            _text = text;
        }

        internal string? Error { get; private set; }

        private bool AtEnd => _pos >= _text.Length;

        internal ParsedReference? ReadAll()
        {
            if (_text.Length > MaxTextLength)
            {
                Fail("the text is longer than 8,192 characters");
                return null;
            }

            SkipSpaces();
            if (AtEnd)
            {
                Fail("the text is empty");
                return null;
            }

            ParsedReference? result;
            if (_text[_pos] == '(')
            {
                result = ReadUnion();
            }
            else
            {
                result = ReadItem(out Item item) ? ToParsed(item) : null;
            }

            if (result is null)
            {
                return null;
            }

            int before = _pos;
            SkipSpaces();
            if (!AtEnd)
            {
                Fail(_pos > before
                    ? "the intersection of references is not supported"
                    : string.Create(CultureInfo.InvariantCulture, $"unexpected text at position {_pos}"));
                return null;
            }

            return result;
        }

        private static ParsedReference ToParsed(Item item)
        {
            return item.Kind switch
            {
                ItemKind.Area => ParsedReference.ForArea(item.Area),
                ItemKind.Name => ParsedReference.ForName(item.Sheet, item.Name!, item.WorkbookQualified),
                _ => ParsedReference.ForDeleted(item.Sheet),
            };
        }

        private ParsedReference? ReadUnion()
        {
            _pos++;
            var areas = new List<ReferenceArea>();
            while (true)
            {
                SkipSpaces();
                if (!ReadItem(out Item item))
                {
                    return null;
                }

                if (item.Kind != ItemKind.Area)
                {
                    Fail("a union holds cells and ranges only");
                    return null;
                }

                areas.Add(item.Area);
                SkipSpaces();
                if (AtEnd)
                {
                    Fail("a union is not closed with ')'");
                    return null;
                }

                char c = _text[_pos];
                _pos++;
                if (c == ')')
                {
                    break;
                }

                if (c != ',')
                {
                    _pos--;
                    Fail(string.Create(CultureInfo.InvariantCulture, $"unexpected text at position {_pos}"));
                    return null;
                }
            }

            string? sheet = areas[0].Range.Start.Sheet;
            for (int i = 1; i < areas.Count; i++)
            {
                string? other = areas[i].Range.Start.Sheet;
                if (!string.Equals(sheet, other, StringComparison.OrdinalIgnoreCase))
                {
                    Fail("the areas of a union must be on one worksheet and all qualified with it or none");
                    return null;
                }
            }

            return ParsedReference.ForUnion(sheet, areas);
        }

        private bool ReadItem(out Item item)
        {
            item = default;
            if (!ReadSheetPrefix(out string? sheet, out bool workbook))
            {
                return false;
            }

            if (sheet is not null && AtEnd)
            {
                return Fail("a reference must follow the worksheet name");
            }

            if (AtEnd)
            {
                return Fail("a reference is missing");
            }

            if (!workbook && string.Compare(_text, _pos, "#REF!", 0, 5, StringComparison.OrdinalIgnoreCase) == 0)
            {
                _pos += 5;
                item = new Item(ItemKind.Deleted, sheet, default, null, false);
                return true;
            }

            ReadOnlySpan<char> span = _text;
            if (!workbook)
            {
                if (TryReadCell(span, _pos, out CellToken first))
                {
                    bool colon = first.End < _text.Length && _text[first.End] == ':';
                    if (first.InGrid)
                    {
                        _pos = first.End;
                        if (!colon)
                        {
                            item = new Item(ItemKind.Area, sheet, CellArea(first, sheet), null, false);
                            return true;
                        }

                        _pos++;
                        if (!ReadRangeEnd(sheet, out CellToken second))
                        {
                            return false;
                        }

                        item = new Item(ItemKind.Area, sheet, RangeArea(first, second, sheet), null, false);
                        return true;
                    }

                    if (first.HasDollar || colon)
                    {
                        return Fail(OutsideGrid);
                    }

                    // A letters-then-digits token outside the grid that stands alone is a name (FR-CHM-301).
                }
                else if (TryReadColumn(span, _pos, out EdgeToken firstColumn) && firstColumn.End < _text.Length && _text[firstColumn.End] == ':')
                {
                    if (!firstColumn.InGrid)
                    {
                        return Fail(OutsideGrid);
                    }

                    _pos = firstColumn.End + 1;
                    if (!ReadSamePrefix(sheet))
                    {
                        return false;
                    }

                    if (!TryReadColumn(span, _pos, out EdgeToken lastColumn))
                    {
                        return Fail("a column must follow ':'");
                    }

                    if (!lastColumn.InGrid)
                    {
                        return Fail(OutsideGrid);
                    }

                    _pos = lastColumn.End;
                    item = new Item(ItemKind.Area, sheet, ColumnsArea(firstColumn, lastColumn, sheet), null, false);
                    return true;
                }
                else if (TryReadRow(span, _pos, out EdgeToken firstRow) && firstRow.End < _text.Length && _text[firstRow.End] == ':')
                {
                    if (!firstRow.InGrid)
                    {
                        return Fail(OutsideGrid);
                    }

                    _pos = firstRow.End + 1;
                    if (!ReadSamePrefix(sheet))
                    {
                        return false;
                    }

                    if (!TryReadRow(span, _pos, out EdgeToken lastRow))
                    {
                        return Fail("a row must follow ':'");
                    }

                    if (!lastRow.InGrid)
                    {
                        return Fail(OutsideGrid);
                    }

                    _pos = lastRow.End;
                    item = new Item(ItemKind.Area, sheet, RowsArea(firstRow, lastRow, sheet), null, false);
                    return true;
                }
            }

            return ReadName(sheet, workbook, out item);
        }

        private bool ReadName(string? sheet, bool workbook, out Item item)
        {
            item = default;
            if (!IsNameStart(_text[_pos]))
            {
                return Fail(string.Create(CultureInfo.InvariantCulture, $"unexpected character at position {_pos}"));
            }

            int end = _pos + 1;
            while (end < _text.Length && IsNamePart(_text[end]))
            {
                end++;
            }

            if (end - _pos > MaxNameLength)
            {
                return Fail("a name is longer than 255 characters");
            }

            ReadOnlySpan<char> token = _text.AsSpan(_pos, end - _pos);
            if (IsA1Cell(token) || IsR1C1Reference(token))
            {
                return Fail("the name reads as a cell reference and is not a name");
            }

            string name = _text.Substring(_pos, end - _pos);
            _pos = end;
            item = new Item(ItemKind.Name, sheet, default, name, workbook);
            return true;
        }

        /// <summary>Reads the cell after the <c>:</c> of a range, with an optional repeat of the worksheet prefix.</summary>
        private bool ReadRangeEnd(string? sheet, out CellToken second)
        {
            second = default;
            if (!ReadSamePrefix(sheet))
            {
                return false;
            }

            if (!TryReadCell(_text, _pos, out second))
            {
                return Fail("a cell must follow ':'");
            }

            if (!second.InGrid)
            {
                return Fail(OutsideGrid);
            }

            _pos = second.End;
            return true;
        }

        /// <summary>Reads a worksheet prefix at the position, which is allowed only when it names the worksheet that qualifies the first half of a range.</summary>
        private bool ReadSamePrefix(string? sheet)
        {
            if (!ReadSheetPrefix(out string? again, out bool workbook))
            {
                return false;
            }

            if (workbook)
            {
                return Fail("a range cannot be qualified with the workbook");
            }

            if (again is not null && !string.Equals(sheet, again, StringComparison.OrdinalIgnoreCase))
            {
                return Fail("a range must lie on one worksheet");
            }

            return true;
        }

        /// <summary>
        /// Reads <c>Name!</c>, <c>'Quoted name'!</c> or <c>[0]!</c> when one starts at the position. It returns <see langword="false"/> only for
        /// text that is wrong, and leaves the position where it was when there is no prefix.
        /// </summary>
        private bool ReadSheetPrefix(out string? sheet, out bool workbook)
        {
            sheet = null;
            workbook = false;
            if (AtEnd)
            {
                return true;
            }

            char c = _text[_pos];
            if (c == '\'')
            {
                if (!ReadQuoted(out sheet))
                {
                    return false;
                }

                if (AtEnd || _text[_pos] != '!')
                {
                    return Fail("a quoted worksheet name must be followed by '!'");
                }

                _pos++;
                return true;
            }

            if (c == '[')
            {
                if (string.CompareOrdinal(_text, _pos, "[0]!", 0, 4) == 0)
                {
                    workbook = true;
                    _pos += 4;
                    return true;
                }

                return Fail("references to other workbooks are not supported");
            }

            int end = _pos;
            while (end < _text.Length && IsNamePart(_text[end]))
            {
                end++;
            }

            if (end == _pos || end >= _text.Length)
            {
                return true;
            }

            if (_text[end] == '!')
            {
                sheet = _text.Substring(_pos, end - _pos);
                _pos = end + 1;
                return true;
            }

            if (_text[end] == ':')
            {
                int second = end + 1;
                while (second < _text.Length && IsNamePart(_text[second]))
                {
                    second++;
                }

                if (second > end + 1 && second < _text.Length && _text[second] == '!')
                {
                    return Fail("three-dimensional references are not supported");
                }
            }

            return true;
        }

        private bool ReadQuoted(out string? name)
        {
            name = null;
            StringBuilder? builder = null;
            int i = _pos + 1;
            int segment = i;
            while (true)
            {
                if (i >= _text.Length)
                {
                    return Fail("a quoted worksheet name is not closed");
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

            name = builder is null
                ? _text.Substring(segment, i - segment)
                : builder.Append(_text, segment, i - segment).ToString();
            if (name.Length == 0)
            {
                name = null;
                return Fail("the worksheet name is empty");
            }

            _pos = i + 1;
            return true;
        }

        private void SkipSpaces()
        {
            while (_pos < _text.Length && _text[_pos] == ' ')
            {
                _pos++;
            }
        }

        private bool Fail(string reason)
        {
            Error ??= reason;
            return false;
        }

        private static ReferenceArea CellArea(CellToken cell, string? sheet)
        {
            var reference = new CellReference(cell.Row, cell.Column, cell.RowAbsolute, cell.ColumnAbsolute, sheet);
            return new ReferenceArea(ReferenceAreaKind.Cell, new CellRange(reference, reference));
        }

        private static ReferenceArea RangeArea(CellToken a, CellToken b, string? sheet)
        {
            // Each coordinate keeps the $ marker that was written with it, whichever corner the text named first.
            CellToken top = b.Row < a.Row ? b : a;
            CellToken bottom = b.Row < a.Row ? a : b;
            CellToken left = b.Column < a.Column ? b : a;
            CellToken right = b.Column < a.Column ? a : b;
            var start = new CellReference(top.Row, left.Column, top.RowAbsolute, left.ColumnAbsolute, sheet);
            var end = new CellReference(bottom.Row, right.Column, bottom.RowAbsolute, right.ColumnAbsolute, sheet);
            return new ReferenceArea(ReferenceAreaKind.Range, new CellRange(start, end));
        }

        private static ReferenceArea ColumnsArea(EdgeToken a, EdgeToken b, string? sheet)
        {
            EdgeToken left = b.Index < a.Index ? b : a;
            EdgeToken right = b.Index < a.Index ? a : b;
            var start = new CellReference(0, left.Index, RowAbsolute: false, left.Absolute, sheet);
            var end = new CellReference(SpreadsheetGrid.MaxRows - 1, right.Index, RowAbsolute: false, right.Absolute, sheet);
            return new ReferenceArea(ReferenceAreaKind.Columns, new CellRange(start, end));
        }

        private static ReferenceArea RowsArea(EdgeToken a, EdgeToken b, string? sheet)
        {
            EdgeToken top = b.Index < a.Index ? b : a;
            EdgeToken bottom = b.Index < a.Index ? a : b;
            var start = new CellReference(top.Index, 0, top.Absolute, ColumnAbsolute: false, sheet);
            var end = new CellReference(bottom.Index, SpreadsheetGrid.MaxColumns - 1, bottom.Absolute, ColumnAbsolute: false, sheet);
            return new ReferenceArea(ReferenceAreaKind.Rows, new CellRange(start, end));
        }
    }
}
