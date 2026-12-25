// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Text;

namespace PowerSharp.Spreadsheet.Formulas;

/// <summary>The special items of a structured reference (spec 16 section 6.11.1): <c>#All</c>, <c>#Data</c>, <c>#Headers</c>, <c>#Totals</c> and <c>#This Row</c>.</summary>
[Flags]
internal enum StructuredItems : byte
{
    /// <summary>No item was written; the reference covers the data rows.</summary>
    None = 0,

    /// <summary><c>#All</c>: the header, data and totals rows.</summary>
    All = 1,

    /// <summary><c>#Data</c>: the data rows.</summary>
    Data = 2,

    /// <summary><c>#Headers</c>: the header row.</summary>
    Headers = 4,

    /// <summary><c>#Totals</c>: the totals row.</summary>
    Totals = 8,

    /// <summary><c>#This Row</c> or <c>@</c>: the data row of the formula cell.</summary>
    ThisRow = 16,
}

/// <summary>What the specifier of a structured reference selects: its items and its column or range of columns.</summary>
/// <param name="Items">The special items; <see cref="StructuredItems.None"/> when none was written.</param>
/// <param name="FirstColumn">The column, or the first column of a range, with escapes undone; <see langword="null"/> for every column.</param>
/// <param name="LastColumn">The last column of a range such as <c>[[Col1]:[Col3]]</c>; <see langword="null"/> for one column or every column.</param>
internal readonly record struct StructuredSpecifier(StructuredItems Items, string? FirstColumn, string? LastColumn);

/// <summary>
/// Resolves structured references (spec 16 sections 6.11.1 and 6.12.2, FR-CHM-312) to the ranges of their table: <c>Table1[Column]</c> and
/// <c>Table1[[Col1]:[Col3]]</c> select the data rows of columns, <c>[#All]</c>, <c>[#Data]</c>, <c>[#Headers]</c> and <c>[#Totals]</c> select rows of
/// the table, <c>[#This Row]</c> and <c>[@Column]</c> the data row of the formula cell, and the items combine with columns, as in
/// <c>Table1[[#Headers],[#Data],[Sales]]</c>.
/// </summary>
/// <remarks>
/// <para>
/// A table name is matched without regard to case against the display name of every table of the workbook (<c>x:table@displayName</c>, which formulas
/// use) and then against its name. A reference without a table name (<c>[@Sales]</c>, written inside a table) uses the table of the formula's worksheet
/// that holds the formula cell. Column names are matched without regard to case; in them <c>'</c> makes the next character literal.
/// </para>
/// <para>
/// Decisions where the spec is silent. An unknown table is <c>#NAME?</c>, as an undefined name is; an unknown column, a specifier that cannot be read,
/// <c>#Headers</c> or <c>#Totals</c> alone on a table without that row, a table without data rows, and items that do not combine (<c>#This Row</c> with any
/// other item, <c>#Headers</c> with <c>#Totals</c> without <c>#Data</c>) are <c>#REF!</c>; <c>#All</c> covers every row whatever else is written. A reference
/// without a table name outside every table, and <c>#This Row</c> from a cell that has no row among the data rows (or no cell, as a chart reference), are
/// <c>#VALUE!</c>. A worksheet prefix before a structured reference is ignored, since table names are unique in the workbook.
/// </para>
/// </remarks>
internal static class StructuredReferences
{
    private const string AllItem = "#All";
    private const string DataItem = "#Data";
    private const string HeadersItem = "#Headers";
    private const string TotalsItem = "#Totals";
    private const string ThisRowItem = "#This Row";

    /// <summary>Resolves a structured reference to the rectangle of its table that it selects.</summary>
    /// <param name="references">The resolver of the formula, which knows the workbook and the formula's worksheet.</param>
    /// <param name="reference">The structured reference as written.</param>
    /// <param name="formulaCell">The zero-based row and column of the formula cell, or <see langword="null"/> for a formula outside a cell.</param>
    /// <returns>A reference to one rectangle, or the error that the reference gives.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="references"/> or <paramref name="reference"/> is <see langword="null"/>.</exception>
    internal static ReferenceValue Resolve(ReferenceResolver references, FormulaStructuredReference reference, (int Row, int Column)? formulaCell)
    {
        ArgumentNullException.ThrowIfNull(references);
        ArgumentNullException.ThrowIfNull(reference);
        Worksheet? sheet;
        SpreadsheetTable? table;
        if (reference.TableName is null)
        {
            sheet = references.CurrentSheet;
            table = sheet is null || formulaCell is null ? null : TableAt(sheet, formulaCell.Value.Row, formulaCell.Value.Column);
            if (table is null)
            {
                return ReferenceValue.ForError(CellError.Value);
            }
        }
        else if (!TryFindTable(references.Workbook, reference.TableName, out sheet, out table))
        {
            return ReferenceValue.ForError(CellError.Name);
        }

        if (!TryParse(reference.Specifier, out StructuredSpecifier specifier))
        {
            return ReferenceValue.ForError(CellError.Ref);
        }

        return Select(sheet!, table!, specifier, formulaCell);
    }

    /// <summary>Gets the cells of a table that a specifier selects, for a reference that is not in a cell.</summary>
    /// <param name="sheet">The worksheet of the table.</param>
    /// <param name="table">The table.</param>
    /// <param name="text">The specifier with its outer brackets.</param>
    /// <param name="range">The cells.</param>
    /// <returns><see langword="false"/> when the text is not a specifier, or the table does not have what it asks for.</returns>
    internal static bool TrySelect(Worksheet sheet, SpreadsheetTable table, string text, out GridRange range)
    {
        range = default;
        if (!TryParse(text, out StructuredSpecifier specifier) || Select(sheet, table, specifier, null) is not { Kind: ReferenceValueKind.Blocks, Blocks: [ReferenceBlock block, ..] })
        {
            return false;
        }

        range = new GridRange(block.FirstRow, block.FirstColumn, block.LastRow, block.LastColumn);
        return true;
    }

    /// <summary>Finds a table of the workbook by its display name, or else by its name, without regard to case.</summary>
    /// <param name="workbook">The workbook.</param>
    /// <param name="name">The table name as a formula writes it.</param>
    /// <param name="sheet">The worksheet of the table.</param>
    /// <param name="table">The table.</param>
    /// <returns><see langword="true"/> when the workbook has the table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="workbook"/> or <paramref name="name"/> is <see langword="null"/>.</exception>
    internal static bool TryFindTable(ChartWorkbook workbook, string name, out Worksheet? sheet, out SpreadsheetTable? table)
    {
        ArgumentNullException.ThrowIfNull(workbook);
        ArgumentNullException.ThrowIfNull(name);
        for (int pass = 0; pass < 2; pass++)
        {
            foreach (Worksheet candidate in workbook.Worksheets)
            {
                foreach (SpreadsheetTable found in candidate.Tables)
                {
                    if (string.Equals(pass == 0 ? found.DisplayName : found.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        sheet = candidate;
                        table = found;
                        return true;
                    }
                }
            }
        }

        sheet = null;
        table = null;
        return false;
    }

    /// <summary>
    /// Reads the specifier of a structured reference: <c>[Column]</c>, <c>[#Item]</c>, <c>[]</c>, <c>[@Column]</c>, <c>[@[Column]]</c>, <c>[@]</c>, and
    /// the lists <c>[[#Item],…,[Column]]</c> and <c>[[Col1]:[Col3]]</c>, with spaces allowed around the parts of a list.
    /// </summary>
    /// <param name="text">The specifier with its outer brackets, as the tokenizer keeps it.</param>
    /// <param name="specifier">What it selects.</param>
    /// <returns><see langword="true"/> when the text is a specifier.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is <see langword="null"/>.</exception>
    internal static bool TryParse(string text, out StructuredSpecifier specifier)
    {
        ArgumentNullException.ThrowIfNull(text);
        specifier = default;
        if (text.Length < 2 || text[0] != '[' || text[^1] != ']')
        {
            return false;
        }

        string inner = text[1..^1];
        StructuredItems items = StructuredItems.None;
        if (inner.StartsWith('@'))
        {
            items = StructuredItems.ThisRow;
            inner = inner[1..];
            if (inner.Length == 0)
            {
                specifier = new StructuredSpecifier(items, null, null);
                return true;
            }

            if (inner[0] != '[')
            {
                specifier = new StructuredSpecifier(items, Unescape(inner), null);
                return true;
            }

            return TryParseList(inner, items, out specifier);
        }

        if (FirstUnescaped(inner, '[') >= 0)
        {
            return TryParseList(inner, items, out specifier);
        }

        if (inner.Length == 0)
        {
            specifier = new StructuredSpecifier(StructuredItems.Data, null, null);
            return true;
        }

        if (inner[0] == '#')
        {
            if (!TryReadItem(inner, out StructuredItems item))
            {
                return false;
            }

            specifier = new StructuredSpecifier(item, null, null);
            return true;
        }

        specifier = new StructuredSpecifier(StructuredItems.None, Unescape(inner), null);
        return true;
    }

    // The table of a worksheet that holds a cell, or null.
    private static SpreadsheetTable? TableAt(Worksheet sheet, int row, int column)
    {
        foreach (SpreadsheetTable table in sheet.Tables)
        {
            GetBounds(table, out int top, out int left, out int bottom, out int right);
            if (row >= top && row <= bottom && column >= left && column <= right)
            {
                return table;
            }
        }

        return null;
    }

    private static void GetBounds(SpreadsheetTable table, out int top, out int left, out int bottom, out int right)
    {
        CellRange range = table.Range;
        top = Math.Min(range.Start.Row, range.End.Row);
        bottom = Math.Max(range.Start.Row, range.End.Row);
        left = Math.Min(range.Start.Column, range.End.Column);
        right = Math.Max(range.Start.Column, range.End.Column);
    }

    private static ReferenceValue Select(Worksheet sheet, SpreadsheetTable table, StructuredSpecifier specifier, (int Row, int Column)? formulaCell)
    {
        GetBounds(table, out int top, out int left, out int bottom, out int right);
        int dataFirst = top + table.HeaderRowCount;
        int dataLast = bottom - table.TotalsRowCount;
        StructuredItems items = specifier.Items == StructuredItems.None ? StructuredItems.Data : specifier.Items;

        int firstRow;
        int lastRow;
        if ((items & StructuredItems.All) != 0)
        {
            firstRow = top;
            lastRow = bottom;
        }
        else if ((items & StructuredItems.ThisRow) != 0)
        {
            if (items != StructuredItems.ThisRow)
            {
                return ReferenceValue.ForError(CellError.Ref);
            }

            if (formulaCell is null || formulaCell.Value.Row < dataFirst || formulaCell.Value.Row > dataLast)
            {
                return ReferenceValue.ForError(CellError.Value);
            }

            firstRow = formulaCell.Value.Row;
            lastRow = firstRow;
        }
        else if (!TrySelectRows(items, table, top, bottom, dataFirst, dataLast, out firstRow, out lastRow))
        {
            return ReferenceValue.ForError(CellError.Ref);
        }

        int firstColumn = left;
        int lastColumn = right;
        if (specifier.FirstColumn is not null)
        {
            int first = IndexOfColumn(table, specifier.FirstColumn);
            int last = specifier.LastColumn is null ? first : IndexOfColumn(table, specifier.LastColumn);
            if (first < 0 || last < 0 || left + Math.Max(first, last) > right)
            {
                return ReferenceValue.ForError(CellError.Ref);
            }

            firstColumn = left + Math.Min(first, last);
            lastColumn = left + Math.Max(first, last);
        }

        return ReferenceValue.ForBlocks([new ReferenceBlock(sheet, firstRow, firstColumn, lastRow, lastColumn)]);
    }

    // The rows of #Headers, #Data and #Totals and their combinations; a part that the table does not have is left out unless it is alone.
    private static bool TrySelectRows(StructuredItems items, SpreadsheetTable table, int top, int bottom, int dataFirst, int dataLast, out int firstRow, out int lastRow)
    {
        bool headers = (items & StructuredItems.Headers) != 0;
        bool data = (items & StructuredItems.Data) != 0;
        bool totals = (items & StructuredItems.Totals) != 0;
        firstRow = 0;
        lastRow = -1;
        if (headers && totals && !data)
        {
            return false;
        }

        if (headers && table.HeaderRowCount == 1)
        {
            firstRow = top;
            lastRow = top;
        }

        if (data && dataLast >= dataFirst)
        {
            if (lastRow < firstRow)
            {
                firstRow = dataFirst;
            }

            lastRow = dataLast;
        }

        if (totals && table.TotalsRowCount == 1)
        {
            if (lastRow < firstRow)
            {
                firstRow = bottom;
            }

            lastRow = bottom;
        }

        return lastRow >= firstRow;
    }

    private static int IndexOfColumn(SpreadsheetTable table, string name)
    {
        for (int i = 0; i < table.Columns.Count; i++)
        {
            if (string.Equals(table.Columns[i], name, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }

    // A list of bracketed parts separated by commas, with one column or one range of columns (two columns joined by ':').
    private static bool TryParseList(string text, StructuredItems items, out StructuredSpecifier specifier)
    {
        specifier = default;
        string? firstColumn = null;
        string? lastColumn = null;
        bool rangePending = false;
        int position = 0;
        while (true)
        {
            position = SkipSpaces(text, position);
            if (position >= text.Length || text[position] != '[')
            {
                return false;
            }

            int close = FirstUnescaped(text, ']', position + 1);
            if (close < 0)
            {
                return false;
            }

            string part = text.Substring(position + 1, close - position - 1);
            position = SkipSpaces(text, close + 1);
            if (part.StartsWith('#'))
            {
                if (rangePending || !TryReadItem(part, out StructuredItems item))
                {
                    return false;
                }

                items |= item;
            }
            else if (rangePending)
            {
                lastColumn = Unescape(part);
                rangePending = false;
            }
            else
            {
                if (firstColumn is not null)
                {
                    return false;
                }

                firstColumn = Unescape(part);
                if (position < text.Length && text[position] == ':')
                {
                    rangePending = true;
                    position++;
                    continue;
                }
            }

            if (position >= text.Length)
            {
                break;
            }

            if (text[position] != ',' || rangePending)
            {
                return false;
            }

            position++;
        }

        if (rangePending)
        {
            return false;
        }

        specifier = new StructuredSpecifier(items, firstColumn, lastColumn);
        return true;
    }

    private static bool TryReadItem(string text, out StructuredItems item)
    {
        item = StructuredItems.None;
        string trimmed = text.Trim(' ');
        if (string.Equals(trimmed, AllItem, StringComparison.OrdinalIgnoreCase))
        {
            item = StructuredItems.All;
        }
        else if (string.Equals(trimmed, DataItem, StringComparison.OrdinalIgnoreCase))
        {
            item = StructuredItems.Data;
        }
        else if (string.Equals(trimmed, HeadersItem, StringComparison.OrdinalIgnoreCase))
        {
            item = StructuredItems.Headers;
        }
        else if (string.Equals(trimmed, TotalsItem, StringComparison.OrdinalIgnoreCase))
        {
            item = StructuredItems.Totals;
        }
        else if (string.Equals(trimmed, ThisRowItem, StringComparison.OrdinalIgnoreCase))
        {
            item = StructuredItems.ThisRow;
        }

        return item != StructuredItems.None;
    }

    private static int SkipSpaces(string text, int position)
    {
        while (position < text.Length && text[position] == ' ')
        {
            position++;
        }

        return position;
    }

    // The position of the first character c at or after start that no ' escapes, or -1.
    private static int FirstUnescaped(string text, char c, int start = 0)
    {
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] == '\'')
            {
                i++;
                continue;
            }

            if (text[i] == c)
            {
                return i;
            }
        }

        return -1;
    }

    private static string Unescape(string text)
    {
        if (!text.Contains('\'', StringComparison.Ordinal))
        {
            return text;
        }

        var builder = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\'' && i + 1 < text.Length)
            {
                i++;
            }

            builder.Append(text[i]);
        }

        return builder.ToString();
    }
}
