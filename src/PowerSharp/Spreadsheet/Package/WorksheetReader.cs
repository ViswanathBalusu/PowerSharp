// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Spreadsheet.Calculation;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Reads one worksheet part (<c>x:worksheet</c>, ECMA-376-1:2016 section 18.3) into the cells of a <see cref="Worksheet"/> with a forward-only
/// reader (spec 16 FR-CHM-272, FR-CHM-273, sections 5.13.3 to 5.13.5). The worksheet calls it when its cells are first accessed; nothing of the
/// part is read before that (FR-CHM-270).
/// </summary>
/// <remarks>
/// <para>
/// <b>What is read.</b> <c>x:cols</c> (hidden columns and column styles) and <c>x:sheetData</c> (rows, with <c>hidden</c> and the row style, and
/// cells). A workbook that keeps its <see cref="SheetLayout"/> also gets sizes, outlines and the relationship of the drawing. Everything else in the part is skipped; the writer preserves it from the original part. Rows and cells without <c>r</c> take the
/// position after the previous one. A cell takes room only when it has a value, a formula, a style or a formula detail, and each cell that takes room
/// is charged to <see cref="WorkbookPackageSource.CellBudget"/> before it is stored, so a worksheet that holds more cells than
/// <see cref="ChartWorkbookOptions.MaxCells"/> fails with <see cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException"/> without
/// allocating for the excess (FR-CHM-901).
/// </para>
/// <para>
/// <b>Values</b> follow the value table of spec 16 section 5.13.4. A value that contradicts its <c>t</c> loads as an empty cell, keeps the formula
/// of the cell, and is reported once per worksheet with PS1607. A position or attribute that cannot be read is reported with PS1602 and the cell, row
/// or column is left out. A part that is not well-formed ends the read where the damage is: what was read stays, and PS1607 is reported once.
/// </para>
/// <para>
/// <b>Formulas.</b> The text is kept as written and is not parsed (FR-CHM-273): the evaluation parses it when it needs to. The members of a shared
/// group carry no text and are expanded later (T16.20.07); data-table formulas keep no text and so read as the constants they are.
/// </para>
/// </remarks>
internal static class WorksheetReader
{
    private const string RootPath = "/x:worksheet";
    private const string ColPath = "/x:worksheet/x:cols/x:col";
    private const string RowPath = "/x:worksheet/x:sheetData/x:row";
    private const string SheetFormatPath = "/x:worksheet/x:sheetFormatPr";
    private const string CellPath = "/x:worksheet/x:sheetData/x:row/x:c";
    private const string FormulaPath = "/x:worksheet/x:sheetData/x:row/x:c/x:f";
    private const string ValuePath = "/x:worksheet/x:sheetData/x:row/x:c/x:v";
    private const string TablePartPath = "/x:worksheet/x:tableParts/x:tablePart";
    private const string TableType = OoxmlNamespaces.TransitionalRelationshipTypePrefix + "table";

    // The largest width in characters that a column can have, and a bound for the sizes of a damaged part.
    private const int MaxColumnWidth = 255;
    private const double MaxSize = 1_000_000;

    private static readonly string[] s_otherFormulaAttributes = ["aca", "dt2D", "dtr", "del1", "del2", "r1", "r2", "bx"];

    private static readonly string[] s_dateTimeFormats =
    [
        "yyyy-MM-dd'T'HH:mm",
        "yyyy-MM-dd'T'HH:mm:ss",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFF",
    ];

    private static readonly string[] s_timeFormats = ["HH:mm", "HH:mm:ss", "HH:mm:ss.FFFFFFF"];

    /// <summary>Reads the part of a worksheet into the worksheet.</summary>
    /// <param name="worksheet">The worksheet; its cells must be empty.</param>
    /// <param name="source">The package of the workbook.</param>
    /// <param name="entry">The sheet entry of the worksheet, which names its part.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.ResourceLimitExceededException">The part is longer than the XML limit, or the cells pass <see cref="ChartWorkbookOptions.MaxCells"/> (PS0511).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static void Load(Worksheet worksheet, WorkbookPackageSource source, WorkbookSheetEntry entry)
    {
        ArgumentNullException.ThrowIfNull(worksheet);
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(entry);
        OperationScope scope = source.Scope;
        scope.Cancellation.ThrowIfCancellationRequested();
        OpcPart? part = entry.Part is { } name ? source.Package?.GetPart(name) : null;
        if (part is null)
        {
            SpreadsheetXml.Corrupt(scope.Diagnostics, entry.Part?.Value ?? "/xl/worksheets", null, RootPath, "part-" + worksheet.Index.ToString(CultureInfo.InvariantCulture));
            return;
        }

        string partName = part.Name.Value;
        try
        {
            using Stream stream = part.OpenRead();
            using XmlReader reader = new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, partName));
            if (reader.MoveToContent() != XmlNodeType.Element || reader.LocalName != "worksheet" || reader.NamespaceURI != SpreadsheetXml.Main)
            {
                SpreadsheetXml.Corrupt(scope.Diagnostics, partName, null, RootPath, "root");
                return;
            }

            new Session(worksheet, source, part).ReadWorksheet(reader);
        }
        catch (Exception exception) when (exception is XmlException || WorkbookPackageReader.IsDamage(exception))
        {
            SpreadsheetXml.Corrupt(scope.Diagnostics, partName, null, RootPath, "damaged");
        }
    }

    // A1 notation of one cell without $ markers: letters then digits, inside the grid.
    internal static bool TryParseCell(ReadOnlySpan<char> text, out int row, out int column)
    {
        row = 0;
        column = 0;
        int i = 0;
        long letters = 0;
        while (i < text.Length && char.IsAsciiLetter(text[i]))
        {
            letters = (letters * 26) + (char.ToUpperInvariant(text[i]) - 'A' + 1);
            if (letters > SpreadsheetGrid.MaxColumns)
            {
                return false;
            }

            i++;
        }

        if (i == 0 || i == text.Length)
        {
            return false;
        }

        long digits = 0;
        int start = i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
        {
            digits = (digits * 10) + (text[i] - '0');
            if (digits > SpreadsheetGrid.MaxRows)
            {
                return false;
            }

            i++;
        }

        if (i != text.Length || i == start || digits == 0)
        {
            return false;
        }

        row = (int)digits - 1;
        column = (int)letters - 1;
        return true;
    }

    // One cell or two cells joined by a colon; the corners are put in order.
    internal static bool TryParseRange(string text, out GridRange range)
    {
        range = default;
        ReadOnlySpan<char> span = text.AsSpan();
        int colon = span.IndexOf(':');
        if (colon < 0)
        {
            if (!TryParseCell(span, out int row, out int column))
            {
                return false;
            }

            range = new GridRange(row, column, row, column);
            return true;
        }

        if (!TryParseCell(span[..colon], out int row1, out int column1) || !TryParseCell(span[(colon + 1)..], out int row2, out int column2))
        {
            return false;
        }

        range = new GridRange(Math.Min(row1, row2), Math.Min(column1, column2), Math.Max(row1, row2), Math.Max(column1, column2));
        return true;
    }

    internal static CellValue ErrorValue(string literal)
    {
        // An error that the model does not know loads as #VALUE! and keeps its literal, which is written back as it was (FR-CHM-272).
        return ErrorPolicy.TryParse(literal, StringComparison.Ordinal, out CellError error)
            ? CellValue.FromError(error)
            : new CellValue(CellValueKind.Error, 0d, literal, false, CellError.Value);
    }

    // xsd:double in invariant form, plus INF, -INF and NaN, which are #NUM! (spec 16 section 5.13.4).
    internal static bool TryParseNumber(string text, out CellValue value)
    {
        value = default;
        if (text is "INF" or "-INF" or "NaN")
        {
            value = CellValue.FromError(CellError.Num);
            return true;
        }

        foreach (char c in text)
        {
            if (!(char.IsAsciiDigit(c) || c is '+' or '-' or '.' or 'e' or 'E'))
            {
                return false;
            }
        }

        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double number))
        {
            return false;
        }

        // A literal beyond the range of binary64 is not a number of the grid either.
        value = double.IsFinite(number) ? CellValue.FromNumber(number) : CellValue.FromError(CellError.Num);
        return true;
    }

    // ISO 8601 date, date and time, or time of day; a time-zone designator is ignored and the clock time is used.
    internal static bool TryParseDate(string text, DateSystem system, out double serial)
    {
        serial = 0;
        string s = StripZone(text.Trim());
        try
        {
            if (DateOnly.TryParseExact(s, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            {
                serial = DateSerial.FromDateOnly(date, system);
                return true;
            }

            if (DateTime.TryParseExact(s, s_dateTimeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime dateTime))
            {
                serial = DateSerial.FromDateTime(dateTime, system);
                return true;
            }

            if (TimeOnly.TryParseExact(s, s_timeFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out TimeOnly time))
            {
                serial = DateSerial.FromTimeOnly(time);
                return true;
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            // A date before the first day of the date system has no serial.
        }

        return false;
    }

    private static string StripZone(string text)
    {
        if (text.EndsWith('Z'))
        {
            return text[..^1];
        }

        if (text.Length >= 6
            && text[^6] is '+' or '-'
            && text[^3] == ':'
            && char.IsAsciiDigit(text[^5])
            && char.IsAsciiDigit(text[^4])
            && char.IsAsciiDigit(text[^2])
            && char.IsAsciiDigit(text[^1]))
        {
            return text[..^6];
        }

        return text;
    }

    private sealed class Session
    {
        private readonly Worksheet _worksheet;
        private readonly CellStore _store;
        private readonly WorkbookPackageSource _source;
        private readonly OperationScope _scope;
        private readonly OpcPart _part;
        private readonly string _partName;
        private readonly DateSystem _dateSystem;
        private int _nextRow;
        private int _nextColumn;
        private int _rowsRead;

        // The sizes and outlines, for a workbook that keeps them.
        private readonly SheetLayout? _layout;

        // The style of the row that is being read when it has customFormat="1", else null (FR-CHM-274).
        private int? _rowStyle;

        // The style of each column that has one, or null when no column has (FR-CHM-274); -1 marks a column without.
        private int[]? _columnStyles;

        internal Session(Worksheet worksheet, WorkbookPackageSource source, OpcPart part)
        {
            _worksheet = worksheet;
            _store = worksheet.Store;
            _source = source;
            _scope = source.Scope;
            _part = part;
            _partName = part.Name.Value;
            _dateSystem = worksheet.Workbook.DateSystem;
            if (source.KeepLayout)
            {
                worksheet.Layout = _layout = new SheetLayout();
            }
        }

        internal void ReadWorksheet(XmlReader reader)
        {
            if (reader.IsEmptyElement)
            {
                return;
            }

            int depth = reader.Depth;
            reader.Read();
            while (!SpreadsheetXml.AtEnd(reader, depth))
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (reader.NamespaceURI != SpreadsheetXml.Main)
                {
                    reader.Skip();
                    continue;
                }

                switch (reader.LocalName)
                {
                    case "cols":
                        ReadColumns(reader);
                        break;
                    case "sheetData":
                        ReadSheetData(reader);
                        break;
                    case "tableParts":
                        ReadTableParts(reader);
                        break;
                    case "mergeCells":
                        ReadMergedCells(reader);
                        break;
                    default:
                        ReadLayoutElement(reader);
                        reader.Skip();
                        break;
                }
            }
        }

        // The elements that say how the grid looks; the caller skips the element.
        private void ReadLayoutElement(XmlReader reader)
        {
            if (_layout is not { } layout)
            {
                return;
            }

            switch (reader.LocalName)
            {
                case "sheetFormatPr":
                    layout.DefaultColumnWidth = ReadSize(reader, "defaultColWidth", SheetFormatPath);
                    layout.DefaultRowHeight = ReadSize(reader, "defaultRowHeight", SheetFormatPath);
                    layout.BaseColumnWidth = Math.Min(ReadIndex(reader, "baseColWidth", SheetFormatPath) ?? layout.BaseColumnWidth, MaxColumnWidth);
                    layout.HidesUnlistedRows = SpreadsheetXml.ReadBoolean(reader, "zeroHeight", false, _scope.Diagnostics, _partName, SheetFormatPath);
                    break;
                case "autoFilter":
                    layout.FilterRange = reader.GetAttribute("ref") is { } text && TryParseRange(text, out GridRange range) ? range : null;
                    break;
                case "conditionalFormatting":
                    layout.HasConditionalFormatting = true;
                    break;
                case "drawing":
                    layout.DrawingRelationshipId = reader.GetAttribute("id", WorkbookPartReader.RelationshipsNamespace);
                    break;
                default:
                    break;
            }
        }

        // A width in characters or a height in points: not negative and finite. Anything else is reported and reads as absent.
        private double? ReadSize(XmlReader reader, string attribute, string path)
        {
            string? text = reader.GetAttribute(attribute);
            if (text is null)
            {
                return null;
            }

            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double size) && size >= 0 && size <= MaxSize)
            {
                return size;
            }

            SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, path, attribute);
            return null;
        }

        private void ReadColumns(XmlReader reader)
        {
            ForEachElement(reader, "col", () =>
            {
                bool minOk = TryReadPosition(reader, "min", SpreadsheetGrid.MaxColumns, out int min);
                bool maxOk = TryReadPosition(reader, "max", SpreadsheetGrid.MaxColumns, out int max);
                if (!minOk || !maxOk || max < min)
                {
                    if (minOk && maxOk)
                    {
                        SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, ColPath, "max");
                    }

                    return;
                }

                if (SpreadsheetXml.ReadBoolean(reader, "hidden", false, _scope.Diagnostics, _partName, ColPath))
                {
                    for (int column = min - 1; column < max; column++)
                    {
                        _worksheet.SetColumnHidden(column, true);
                    }
                }

                if (_layout is { } layout)
                {
                    layout.Columns.Add(new ColumnLayout(
                        min - 1,
                        max - 1,
                        ReadSize(reader, "width", ColPath),
                        ReadIndex(reader, "outlineLevel", ColPath) ?? 0,
                        SpreadsheetXml.ReadBoolean(reader, "collapsed", false, _scope.Diagnostics, _partName, ColPath)));
                }

                if (ReadIndex(reader, "style", ColPath) is { } style and not 0)
                {
                    _worksheet.AddColumnStyle(new ColumnStyleSpan(min - 1, max - 1, style));
                    if (_columnStyles is null)
                    {
                        _columnStyles = new int[SpreadsheetGrid.MaxColumns];
                        Array.Fill(_columnStyles, -1);
                    }

                    for (int column = min - 1; column < max; column++)
                    {
                        // Where spans overlap, which a worksheet should not, the first one counts.
                        if (_columnStyles[column] < 0)
                        {
                            _columnStyles[column] = style;
                        }
                    }
                }
            });
        }

        // x:mergeCells: the ranges a dynamic array does not spill into (spec 16 section 6.12.8). A reference that is not a range of the grid is
        // skipped; the writer keeps the element as it was.
        private void ReadMergedCells(XmlReader reader)
        {
            ForEachElement(reader, "mergeCell", () =>
            {
                if (reader.GetAttribute("ref") is { } text && TryParseRange(text, out GridRange range))
                {
                    _worksheet.AddMergedRange(range);
                }
            });
        }

        private void ReadSheetData(XmlReader reader)
        {
            ForEachElement(reader, "row", () => ReadRow(reader), skipAfter: false);
        }

        private void ReadRow(XmlReader reader)
        {
            if ((++_rowsRead & 0xFF) == 0)
            {
                _scope.Cancellation.ThrowIfCancellationRequested();
            }

            int rowIndex;
            string? rText = reader.GetAttribute("r");
            if (rText is null)
            {
                rowIndex = _nextRow;
                if (rowIndex >= SpreadsheetGrid.MaxRows)
                {
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, RowPath, "r");
                    reader.Skip();
                    return;
                }
            }
            else if (int.TryParse(rText, NumberStyles.None, CultureInfo.InvariantCulture, out int r) && r >= 1 && r <= SpreadsheetGrid.MaxRows)
            {
                rowIndex = r - 1;
            }
            else
            {
                SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, RowPath, "r");
                reader.Skip();
                return;
            }

            _nextRow = rowIndex + 1;
            _nextColumn = 0;
            if (SpreadsheetXml.ReadBoolean(reader, "hidden", false, _scope.Diagnostics, _partName, RowPath))
            {
                _worksheet.SetRowHidden(rowIndex, true);
            }

            if (_layout is { } layout)
            {
                ReadRowLayout(reader, layout, rowIndex);
            }

            int style = ReadIndex(reader, "s", RowPath) ?? 0;
            _rowStyle = null;
            if (SpreadsheetXml.ReadBoolean(reader, "customFormat", false, _scope.Diagnostics, _partName, RowPath))
            {
                _worksheet.AddRowStyle(rowIndex, style);
                _rowStyle = style;
            }

            ForEachElement(reader, "c", () => ReadCell(reader, rowIndex), skipAfter: false);
        }

        private void ReadRowLayout(XmlReader reader, SheetLayout layout, int rowIndex)
        {
            if (layout.HidesUnlistedRows)
            {
                _ = layout.ListedRows.Add(rowIndex);
            }

            double? height = ReadSize(reader, "ht", RowPath);
            int level = ReadIndex(reader, "outlineLevel", RowPath) ?? 0;
            bool collapsed = SpreadsheetXml.ReadBoolean(reader, "collapsed", false, _scope.Diagnostics, _partName, RowPath);
            if (height is not null || level > 0 || collapsed)
            {
                layout.Rows[rowIndex] = new RowLayout(height, level, collapsed);
            }
        }

        private void ReadCell(XmlReader reader, int rowIndex)
        {
            int row = rowIndex;
            int column;
            string? rText = reader.GetAttribute("r");
            if (rText is null)
            {
                column = _nextColumn;
                if (column >= SpreadsheetGrid.MaxColumns)
                {
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, CellPath, "r");
                    reader.Skip();
                    return;
                }
            }
            else if (!TryParseCell(rText, out row, out column))
            {
                SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, CellPath, "r");
                reader.Skip();
                return;
            }

            _nextColumn = column + 1;
            string? type = reader.GetAttribute("t");
            int? explicitStyle = ReadIndex(reader, "s", CellPath);
            int style = explicitStyle ?? 0;
            int? metadata = ReadIndex(reader, "cm", CellPath);

            bool hasValue = false;
            string? valueText = null;
            SharedStringEntry? inline = null;
            string? formulaText = null;
            CellFormulaDetails? details = null;
            if (reader.IsEmptyElement)
            {
                reader.Read();
            }
            else
            {
                int depth = reader.Depth;
                reader.Read();
                while (!SpreadsheetXml.AtEnd(reader, depth))
                {
                    if (reader.NodeType != XmlNodeType.Element)
                    {
                        reader.Read();
                        continue;
                    }

                    if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "v")
                    {
                        hasValue = true;
                        valueText = SpreadsheetXml.ReadText(reader);
                    }
                    else if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "f")
                    {
                        ReadFormula(reader, metadata, out formulaText, out details);
                    }
                    else if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == "is")
                    {
                        inline = SharedStringsReader.ReadItem(reader);
                    }
                    else
                    {
                        reader.Skip();
                    }
                }

                reader.Read();
            }

            var record = new CellRecord
            {
                Formula = formulaText,
                StyleIndex = style,
                FormulaDetails = details,
            };
            if (!TryConvertValue(type, hasValue, valueText, inline, out CellValue value, out int sharedIndex))
            {
                SpreadsheetXml.Corrupt(_scope.Diagnostics, _partName, reader, ValuePath, "value");
                value = default;
                sharedIndex = -1;
            }

            record.Value = value;
            record.SharedStringIndexPlusOne = sharedIndex + 1;
            if (record.IsEmpty)
            {
                return;
            }

            // The cell is charged before it is stored: the first cell past the limit fails and nothing is allocated for it (FR-CHM-901).
            _source.CellBudget?.Charge(1, _partName);

            // The number format comes from the style the cell has: its own, else its row's when the row has customFormat, else its column's, else
            // xf 0 (FR-CHM-274). StyleIndex stays what the file wrote, so that the writer writes the same s back.
            int effectiveStyle = explicitStyle ?? _rowStyle ?? ColumnStyle(column);
            ResolvedNumberFormat format = _source.Styles.Resolve(effectiveStyle);
            record.NumberFormat = format.Code;
            record.BuiltInNumberFormatId = format.BuiltInId;
            if (_layout is not null)
            {
                // A workbook that is only read and never written shows the style that the cell has.
                record.StyleIndex = effectiveStyle;
                if (inline is { IsRich: true })
                {
                    _layout.AddInlineString(row, column, inline);
                }
            }

            _store.Put(row, column, record);
        }

        // The style of a column; 0 when it has none.
        private int ColumnStyle(int column)
        {
            return _columnStyles is { } styles && styles[column] >= 0 ? styles[column] : 0;
        }

        // x:tableParts: each x:tablePart names a table part by the relationship of the worksheet part, in document order.
        private void ReadTableParts(XmlReader reader)
        {
            HashSet<string>? seen = null;
            ForEachElement(reader, "tablePart", () =>
            {
                string? id = reader.GetAttribute("id", WorkbookPartReader.RelationshipsNamespace);
                Relationship? relationship = id is null ? null : _part.Relationships.GetById(id);
                if (relationship is not { TargetMode: TargetMode.Internal, ResolvedTarget: { } target } || relationship.Type != TableType)
                {
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, TablePartPath, "id");
                    return;
                }

                // A table part that two entries name is one table.
                seen ??= new HashSet<string>(StringComparer.Ordinal);
                if (!seen.Add(target.Value))
                {
                    return;
                }

                _scope.Cancellation.ThrowIfCancellationRequested();
                if (_source.Package?.GetPart(target) is not { } tablePart)
                {
                    SpreadsheetXml.Corrupt(_scope.Diagnostics, target.Value, null, "/x:table", "part");
                    return;
                }

                if (TableReader.Load(_source, tablePart, _worksheet.Name) is { } table)
                {
                    _worksheet.AddTable(table);
                }
            });
        }

        private void ReadFormula(XmlReader reader, int? metadata, out string? text, out CellFormulaDetails? details)
        {
            string? kindText = reader.GetAttribute("t");
            CellFormulaKind kind = CellFormulaKind.Normal;
            switch (kindText)
            {
                case null:
                case "normal":
                    break;
                case "shared":
                    kind = CellFormulaKind.Shared;
                    break;
                case "array":
                    kind = CellFormulaKind.Array;
                    break;
                case "dataTable":
                    kind = CellFormulaKind.DataTable;
                    break;
                default:
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, FormulaPath, "t");
                    break;
            }

            GridRange? range = null;
            if (reader.GetAttribute("ref") is { } refText)
            {
                if (TryParseRange(refText, out GridRange parsed))
                {
                    range = parsed;
                }
                else
                {
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, FormulaPath, "ref");
                }
            }

            int? sharedIndex = null;
            if (kind == CellFormulaKind.Shared)
            {
                sharedIndex = ReadIndex(reader, "si", FormulaPath);
                if (sharedIndex is null)
                {
                    // A shared formula without a group is a formula that stands for itself.
                    SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, FormulaPath, "si");
                    kind = CellFormulaKind.Normal;
                    range = null;
                }
            }

            if (kind == CellFormulaKind.Array && range is null)
            {
                SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, FormulaPath, "ref");
                kind = CellFormulaKind.Normal;
            }

            bool calculateAlways = SpreadsheetXml.ReadBoolean(reader, "ca", false, _scope.Diagnostics, _partName, FormulaPath);
            List<KeyValuePair<string, string>>? others = null;
            foreach (string name in s_otherFormulaAttributes)
            {
                if (reader.GetAttribute(name) is { } attribute)
                {
                    others ??= [];
                    others.Add(new KeyValuePair<string, string>(name, attribute));
                }
            }

            string content = SpreadsheetXml.ReadText(reader);
            text = content.Length == 0 || kind == CellFormulaKind.DataTable ? null : content;
            bool dynamic = kind == CellFormulaKind.Array && metadata is { } cm && _source.DynamicArrays.IsDynamicArray(cm);
            if (kind == CellFormulaKind.Normal && !calculateAlways && others is null)
            {
                details = null;
                return;
            }

            details = new CellFormulaDetails
            {
                Kind = kind,
                CalculateAlways = calculateAlways,
                SharedIndex = sharedIndex,
                Range = kind is CellFormulaKind.Shared or CellFormulaKind.Array or CellFormulaKind.DataTable ? range : null,
                MetadataIndex = kind == CellFormulaKind.Array ? metadata : null,
                IsDynamicArray = dynamic,
                OtherAttributes = (IReadOnlyList<KeyValuePair<string, string>>?)others ?? [],
            };
        }

        // The value table of spec 16 section 5.13.4. False when the value contradicts its type.
        private bool TryConvertValue(string? type, bool hasValue, string? valueText, SharedStringEntry? inline, out CellValue value, out int sharedIndex)
        {
            value = default;
            sharedIndex = -1;
            switch (type)
            {
                case null:
                case "n":
                    {
                        string text = valueText?.Trim() ?? string.Empty;
                        return !hasValue || text.Length == 0 || TryParseNumber(text, out value);
                    }

                case "s":
                    {
                        if (!hasValue)
                        {
                            return true;
                        }

                        if (!int.TryParse(valueText!.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int index))
                        {
                            return false;
                        }

                        SharedStringTable table = _source.SharedStrings;
                        if (index >= table.Count)
                        {
                            return false;
                        }

                        value = CellValue.FromText(table.Entries[index].Text);
                        sharedIndex = index;
                        return true;
                    }

                case "str":
                    if (hasValue)
                    {
                        value = CellValue.FromText(SpreadsheetXml.DecodeEscapes(valueText!));
                    }

                    return true;
                case "inlineStr":
                    if (inline is not null)
                    {
                        value = CellValue.FromText(inline.Text);
                        return true;
                    }

                    return !hasValue || string.IsNullOrWhiteSpace(valueText);
                case "b":
                    if (!hasValue)
                    {
                        return true;
                    }

                    switch (valueText!.Trim())
                    {
                        case "0":
                            value = CellValue.FromBoolean(false);
                            return true;
                        case "1":
                            value = CellValue.FromBoolean(true);
                            return true;
                        default:
                            return false;
                    }

                case "e":
                    {
                        if (!hasValue)
                        {
                            return true;
                        }

                        string literal = valueText!.Trim();
                        if (literal.Length == 0)
                        {
                            return false;
                        }

                        value = ErrorValue(literal);
                        return true;
                    }

                case "d":
                    if (!hasValue)
                    {
                        return true;
                    }

                    if (!TryParseDate(valueText!, _dateSystem, out double serial))
                    {
                        return false;
                    }

                    value = CellValue.FromNumber(serial);
                    return true;
                default:
                    return !hasValue;
            }
        }

        private int? ReadIndex(XmlReader reader, string attribute, string path)
        {
            string? text = reader.GetAttribute(attribute);
            if (text is null)
            {
                return null;
            }

            if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out int value))
            {
                return value;
            }

            SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, path, attribute);
            return null;
        }

        private bool TryReadPosition(XmlReader reader, string attribute, int limit, out int value)
        {
            value = 0;
            string? text = reader.GetAttribute(attribute);
            if (text is not null && int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value >= 1 && value <= limit)
            {
                return true;
            }

            SpreadsheetXml.Invalid(_scope.Diagnostics, _partName, reader, ColPath, attribute);
            return false;
        }

        // Calls the action on every child with the given name in the main namespace and skips the other children. The action may consume
        // the element itself (skipAfter false); otherwise the element is skipped after the action. The end tag of the parent is consumed.
        private static void ForEachElement(XmlReader reader, string localName, Action action, bool skipAfter = true)
        {
            if (reader.IsEmptyElement)
            {
                reader.Read();
                return;
            }

            int depth = reader.Depth;
            reader.Read();
            while (!SpreadsheetXml.AtEnd(reader, depth))
            {
                if (reader.NodeType != XmlNodeType.Element)
                {
                    reader.Read();
                    continue;
                }

                if (reader.NamespaceURI == SpreadsheetXml.Main && reader.LocalName == localName)
                {
                    action();
                    if (skipAfter)
                    {
                        reader.Skip();
                    }
                }
                else
                {
                    reader.Skip();
                }
            }

            reader.Read();
        }
    }
}
