// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml;
using System.Xml.Linq;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;
using PowerSharp.Primitives.Values;
using PowerSharp.Spreadsheet.Formulas;

namespace PowerSharp.Spreadsheet.Package;

/// <summary>
/// Writes worksheet parts (<c>x:worksheet</c>, spec 16 SR-CHM-123, SR-CHM-124, section 5.13.3 to 5.13.5): the parts of new worksheets from the
/// model, and the rewrite of an edited worksheet that merges the model's changed cells into the part as it was read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Cells from the model.</b> A cell is written with <c>r</c>, <c>s</c> when it is not 0, <c>t</c> by the value table of section 5.13.4, then
/// <c>x:f</c> and <c>x:v</c>. Text constants are shared strings; a formula has its text as the model holds it, <c>ca</c> as read, and a legacy array
/// or dynamic-array anchor keeps <c>t="array"</c> and <c>ref</c>; a dynamic-array anchor gets the <c>cm</c> of the dynamic-array cell metadata
/// (SR-CHM-128). <c>t="inlineStr"</c> and <c>t="d"</c> are never written.
/// </para>
/// <para>
/// <b>Edited worksheets.</b> The part is copied node by node with its unknown elements, attributes and extensions where they were (SR-CHM-129),
/// except: <c>x:dimension@ref</c> is recomputed from the used range; in <c>x:sheetData</c> each <c>x:row</c> is written with <c>r</c> first and
/// without <c>spans</c>, keeping its other attributes; a cell that was not edited is copied as it was, an edited cell is written from the model, and
/// a removed cell is dropped; rows and cells that only the model has are inserted in order. A copied cell with an inline string becomes a shared
/// string and a copied <c>t="d"</c> cell a number. A shared-formula group with any edited cell is written as normal formulas, one per cell, each
/// with the anchor's text moved to the cell (<see cref="FormulaReferenceShifter"/>); a group whose cells are all unchanged stays as read
/// (SR-CHM-124). Tables that a data edit added get their <c>x:tablePart</c>.
/// </para>
/// <para>
/// <b>Restructured worksheets.</b> When rows or columns of the worksheet were inserted or deleted (FR-CHM-278), every cell is written from the
/// model; each <c>x:row</c> of the part keeps its attributes and moves to the row that the edits give it, or goes with a deleted row, and the
/// <c>x:col</c> spans, merged ranges, conditional-formatting and data-validation ranges and formulas, hyperlink ranges and the auto filter move
/// through the edits too (<see cref="WorksheetStructureEdit"/>).
/// </para>
/// </remarks>
internal static class WorksheetWriter
{
    private static readonly XName s_formula = XName.Get("f", SpreadsheetXml.Main);
    private static readonly XName s_value = XName.Get("v", SpreadsheetXml.Main);
    private static readonly XName s_inline = XName.Get("is", SpreadsheetXml.Main);

    /// <summary>Writes a cell address without <c>$</c> markers, for example <c>B3</c>.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The address.</returns>
    internal static string Address(int row, int column)
    {
        return CellReferenceFormatter.ColumnName(column) + Text(row + 1);
    }

    /// <summary>Writes the used range of the stored cells: <c>A1</c> when there are none, one address for one cell, else <c>first:last</c> (SR-CHM-123).</summary>
    /// <param name="cells">The cells in row-major order.</param>
    /// <returns>The reference of <c>x:dimension</c>.</returns>
    internal static string Dimension(StoredCell[] cells)
    {
        if (cells.Length == 0)
        {
            return "A1";
        }

        int firstRow = cells[0].Row;
        int lastRow = cells[^1].Row;
        int firstColumn = int.MaxValue;
        int lastColumn = -1;
        foreach (StoredCell cell in cells)
        {
            firstColumn = Math.Min(firstColumn, cell.Column);
            lastColumn = Math.Max(lastColumn, cell.Column);
        }

        string first = Address(firstRow, firstColumn);
        return firstRow == lastRow && firstColumn == lastColumn ? first : first + ":" + Address(lastRow, lastColumn);
    }

    /// <summary>
    /// Writes the part of a worksheet from the model, in schema order: <c>dimension</c>, <c>sheetViews</c>, <c>sheetFormatPr</c>,
    /// <c>cols</c> when columns are hidden, <c>sheetData</c> and <c>tableParts</c> (section 5.13.3).
    /// </summary>
    /// <param name="writer">The writer, at the start of the document.</param>
    /// <param name="sheet">The worksheet.</param>
    /// <param name="tableCount">The number of its tables, related as <c>rId1</c> and up.</param>
    /// <param name="cells">How to write the cells.</param>
    /// <param name="scope">The operation, for cancellation.</param>
    internal static void WriteNew(XmlWriter writer, Worksheet sheet, int tableCount, CellWriter cells, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(sheet);
        ArgumentNullException.ThrowIfNull(cells);
        StoredCell[] stored = sheet.Store.GetOrdered();
        WorkbookPackageWriter.StartRoot(writer, "worksheet", withRelationships: tableCount > 0);

        writer.WriteStartElement("dimension", SpreadsheetXml.Main);
        writer.WriteAttributeString("ref", Dimension(stored));
        writer.WriteEndElement();

        writer.WriteStartElement("sheetViews", SpreadsheetXml.Main);
        writer.WriteStartElement("sheetView", SpreadsheetXml.Main);
        writer.WriteAttributeString("workbookViewId", "0");
        writer.WriteEndElement();
        writer.WriteEndElement();

        writer.WriteStartElement("sheetFormatPr", SpreadsheetXml.Main);
        writer.WriteAttributeString("defaultRowHeight", "15");
        writer.WriteEndElement();

        WriteHiddenColumns(writer, sheet);
        writer.WriteStartElement("sheetData", SpreadsheetXml.Main);
        int currentRow = -1;
        for (int i = 0; i < stored.Length; i++)
        {
            ref readonly StoredCell cell = ref stored[i];
            if (cell.Row != currentRow)
            {
                if (currentRow >= 0)
                {
                    writer.WriteEndElement();
                }

                scope.Cancellation.ThrowIfCancellationRequested();
                currentRow = cell.Row;
                writer.WriteStartElement("row", SpreadsheetXml.Main);
                writer.WriteAttributeString("r", Text(currentRow + 1));
                if (sheet.IsRowHidden(currentRow))
                {
                    writer.WriteAttributeString("hidden", "1");
                }
            }

            CellRecord record = cell.Record;
            cells.Write(writer, cell.Row, cell.Column, in record, cells.StyleOf(in record, 0), formula: null, kept: null);
        }

        if (currentRow >= 0)
        {
            writer.WriteEndElement();
        }

        writer.WriteEndElement();

        if (tableCount > 0)
        {
            WriteTableParts(writer, null, Enumerable.Range(1, tableCount).Select(RelationshipId));
        }

        writer.WriteEndElement();
    }

    // Hidden columns that are next to each other share an element. The width is the one of a new worksheet, which x:col needs.
    private static void WriteHiddenColumns(XmlWriter writer, Worksheet sheet)
    {
        int[] hidden = [.. sheet.HiddenColumns.Order()];
        for (int i = 0; i < hidden.Length; i++)
        {
            int first = i;
            while (i + 1 < hidden.Length && hidden[i + 1] == hidden[i] + 1)
            {
                i++;
            }

            if (first == 0)
            {
                writer.WriteStartElement("cols", SpreadsheetXml.Main);
            }

            writer.WriteStartElement("col", SpreadsheetXml.Main);
            writer.WriteAttributeString("min", Text(hidden[first] + 1));
            writer.WriteAttributeString("max", Text(hidden[i] + 1));
            writer.WriteAttributeString("width", "9.140625");
            writer.WriteAttributeString("hidden", "1");
            writer.WriteEndElement();
        }

        if (hidden.Length > 0)
        {
            writer.WriteEndElement();
        }
    }

    /// <summary>Rewrites the part of an edited worksheet (SR-CHM-123, SR-CHM-124, SR-CHM-129).</summary>
    /// <param name="original">The bytes of the part as it was read.</param>
    /// <param name="writer">The writer of the new part, at the start of the document.</param>
    /// <param name="edit">What to merge.</param>
    /// <exception cref="XmlException">The part is not well-formed.</exception>
    internal static void Rewrite(Func<Stream> original, XmlWriter writer, SheetEdit edit)
    {
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(writer);
        ArgumentNullException.ThrowIfNull(edit);
        if (edit.Changes.AreCellsChanged(edit.Sheet))
        {
            using Stream scan = original();
            using XmlReader scanReader = edit.OpenReader(scan);
            ScanSharedGroups(scanReader, edit);
        }

        using Stream stream = original();
        using XmlReader reader = edit.OpenReader(stream);
        _ = reader.MoveToContent();
        new Merge(reader, writer, edit).Run();
    }

    /// <summary>Counts the cells of a worksheet part that name a shared string (<c>t="s"</c>), for the <c>count</c> of the shared strings.</summary>
    /// <param name="reader">The reader of the part.</param>
    /// <returns>The number of cells.</returns>
    internal static int CountSharedStringCells(XmlReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);
        int count = 0;
        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.LocalName == "c" && reader.NamespaceURI == SpreadsheetXml.Main
                && reader.GetAttribute("t") == "s")
            {
                count++;
            }
        }

        return count;
    }

    private static string RelationshipId(int number)
    {
        return "rId" + Text(number);
    }

    private static string Text(int value)
    {
        return value.ToString(CultureInfo.InvariantCulture);
    }

    private static void WriteTableParts(XmlWriter writer, XElement? existing, IEnumerable<string> relationshipIds)
    {
        List<XElement> parts = existing is null ? [] : [.. existing.Elements(XName.Get("tablePart", SpreadsheetXml.Main))];
        writer.WriteStartElement("tableParts", SpreadsheetXml.Main);
        int count = parts.Count;
        List<string> added = [.. relationshipIds];
        writer.WriteAttributeString("count", Text(count + added.Count));
        if (existing is not null)
        {
            foreach (XAttribute attribute in existing.Attributes())
            {
                if (attribute.Name != "count")
                {
                    writer.WriteAttributeString(attribute.Name.LocalName, attribute.Name.NamespaceName, attribute.Value);
                }
            }

            foreach (XNode node in existing.Nodes())
            {
                node.WriteTo(writer);
            }
        }

        foreach (string id in added)
        {
            writer.WriteStartElement("tablePart", SpreadsheetXml.Main);
            writer.WriteAttributeString("r", "id", NewWorkbookTemplate.RelationshipsNamespace, id);
            writer.WriteEndElement();
        }

        writer.WriteEndElement();
    }

    // The anchors of the shared groups and the groups that have an edited cell (SR-CHM-124).
    private static void ScanSharedGroups(XmlReader reader, SheetEdit edit)
    {
        var position = new CellPosition();
        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != SpreadsheetXml.Main)
            {
                continue;
            }

            switch (reader.LocalName)
            {
                case "row":
                    position.StartRow(reader.GetAttribute("r"));
                    break;
                case "c":
                    position.StartCell(reader.GetAttribute("r"));
                    break;
                case "f" when reader.GetAttribute("t") == "shared" && position.IsValid
                    && int.TryParse(reader.GetAttribute("si"), NumberStyles.None, CultureInfo.InvariantCulture, out int group):
                    if (edit.Changes.IsCellChanged(edit.Sheet, position.Row, position.Column))
                    {
                        _ = edit.ChangedGroups.Add(group);
                    }

                    if (reader.GetAttribute("ref") is not null)
                    {
                        int row = position.Row;
                        int column = position.Column;
                        string text = reader.ReadElementContentAsString();
                        if (text.Length > 0)
                        {
                            edit.Anchors[group] = (row, column, text);
                        }
                    }

                    break;
            }
        }
    }

    /// <summary>The position of the row and the cell that a reader is on, with the implied <c>r</c> of rows and cells that have none.</summary>
    private sealed class CellPosition
    {
        private int _nextRow;
        private int _nextColumn;

        internal int Row { get; private set; } = -1;

        internal int Column { get; private set; } = -1;

        internal bool IsValid => Row >= 0 && Column >= 0;

        internal int CurrentRow { get; private set; } = -1;

        internal bool StartRow(string? r)
        {
            _nextColumn = 0;
            if (r is null)
            {
                CurrentRow = _nextRow < SpreadsheetGrid.MaxRows ? _nextRow : -1;
            }
            else
            {
                CurrentRow = int.TryParse(r, NumberStyles.None, CultureInfo.InvariantCulture, out int value) && value >= 1 && value <= SpreadsheetGrid.MaxRows ? value - 1 : -1;
            }

            if (CurrentRow >= 0)
            {
                _nextRow = CurrentRow + 1;
            }

            return CurrentRow >= 0;
        }

        internal bool StartCell(string? r)
        {
            if (r is null)
            {
                Row = CurrentRow;
                Column = CurrentRow >= 0 && _nextColumn < SpreadsheetGrid.MaxColumns ? _nextColumn : -1;
            }
            else if (WorksheetReader.TryParseCell(r, out int row, out int column))
            {
                Row = row;
                Column = column;
            }
            else
            {
                Row = -1;
                Column = -1;
            }

            if (Column >= 0)
            {
                _nextColumn = Column + 1;
            }

            return IsValid;
        }
    }

    /// <summary>
    /// Moves what a worksheet part says about rows, columns and ranges through the structural edits of the worksheet, oldest first (FR-CHM-278):
    /// row numbers, <c>x:col</c> spans, merged ranges, conditional-formatting and data-validation ranges with their formulas, hyperlink ranges and
    /// the worksheet's auto filter. A range that loses all its cells goes, and so does a merged range that keeps one cell.
    /// </summary>
    private sealed class StructureReplay
    {
        private static readonly XName s_col = XName.Get("col", SpreadsheetXml.Main);
        private static readonly XName s_mergeCell = XName.Get("mergeCell", SpreadsheetXml.Main);
        private static readonly XName s_cfRule = XName.Get("cfRule", SpreadsheetXml.Main);
        private static readonly XName s_cfFormula = XName.Get("formula", SpreadsheetXml.Main);
        private static readonly XName s_dataValidation = XName.Get("dataValidation", SpreadsheetXml.Main);
        private static readonly XName s_formula1 = XName.Get("formula1", SpreadsheetXml.Main);
        private static readonly XName s_formula2 = XName.Get("formula2", SpreadsheetXml.Main);
        private static readonly XName s_hyperlink = XName.Get("hyperlink", SpreadsheetXml.Main);

        private readonly Worksheet _sheet;
        private readonly IReadOnlyList<WorksheetStructureEdit> _edits;
        private readonly ReferenceRewriter[] _rewriters;

        internal StructureReplay(Worksheet sheet, IReadOnlyList<WorksheetStructureEdit> edits)
        {
            _sheet = sheet;
            _edits = edits;
            _rewriters = new ReferenceRewriter[edits.Count];
            for (int i = 0; i < edits.Count; i++)
            {
                _rewriters[i] = ReferenceRewriter.ForStructure(sheet, edits[i]);
            }
        }

        /// <summary>Gets where a row of the part is now, or -1 when it was deleted.</summary>
        /// <param name="row">The zero-based row as the part has it.</param>
        /// <returns>The zero-based row of the model.</returns>
        internal int MapRow(int row)
        {
            foreach (WorksheetStructureEdit edit in _edits)
            {
                if (!edit.IsColumns)
                {
                    row = edit.Map(row);
                    if (row < 0)
                    {
                        return -1;
                    }
                }
            }

            return row;
        }

        /// <summary>Moves one child of <c>x:worksheet</c> in place.</summary>
        /// <param name="element">The element.</param>
        /// <returns><see langword="false"/> when the element goes.</returns>
        internal bool Move(XElement element)
        {
            switch (element.Name.LocalName)
            {
                case "cols":
                    foreach (XElement col in element.Elements(s_col).ToList())
                    {
                        if (!MoveColumns(col))
                        {
                            col.Remove();
                        }
                    }

                    return element.Elements(s_col).Any();
                case "mergeCells":
                    foreach (XElement merge in element.Elements(s_mergeCell).ToList())
                    {
                        string? moved = MoveList((string?)merge.Attribute("ref"));
                        if (moved is null || !moved.Contains(':', StringComparison.Ordinal))
                        {
                            merge.Remove();
                        }
                        else
                        {
                            merge.SetAttributeValue("ref", moved);
                        }
                    }

                    return Count(element, s_mergeCell);
                case "conditionalFormatting":
                    if (!MoveAttribute(element, "sqref"))
                    {
                        return false;
                    }

                    foreach (XElement formula in element.Elements(s_cfRule).Elements(s_cfFormula))
                    {
                        formula.Value = MoveFormula(formula.Value);
                    }

                    return true;
                case "dataValidations":
                    foreach (XElement validation in element.Elements(s_dataValidation).ToList())
                    {
                        if (!MoveAttribute(validation, "sqref"))
                        {
                            validation.Remove();
                            continue;
                        }

                        foreach (XElement formula in validation.Elements(s_formula1).Concat(validation.Elements(s_formula2)))
                        {
                            formula.Value = MoveFormula(formula.Value);
                        }
                    }

                    return Count(element, s_dataValidation);
                case "hyperlinks":
                    foreach (XElement link in element.Elements(s_hyperlink).ToList())
                    {
                        if (!MoveAttribute(link, "ref"))
                        {
                            link.Remove();
                        }
                    }

                    return element.Elements(s_hyperlink).Any();
                default:
                    return MoveAttribute(element, "ref");
            }
        }

        // Sets the count of a list to the number of its items; false when none is left.
        private static bool Count(XElement element, XName item)
        {
            int count = element.Elements(item).Count();
            if (element.Attribute("count") is not null)
            {
                element.SetAttributeValue("count", Text(count));
            }

            return count > 0;
        }

        // An attribute that holds cells and ranges; false when the attribute names cells and all of them are gone.
        private bool MoveAttribute(XElement element, string name)
        {
            if ((string?)element.Attribute(name) is not { } text)
            {
                return true;
            }

            string? moved = MoveList(text);
            if (moved is null)
            {
                return false;
            }

            if (!ReferenceEquals(moved, text))
            {
                element.SetAttributeValue(name, moved);
            }

            return true;
        }

        private string? MoveList(string? text)
        {
            return text is null ? null : ReferenceRewriter.MapRangeList(text, _edits);
        }

        private string MoveFormula(string formula)
        {
            foreach (ReferenceRewriter rewriter in _rewriters)
            {
                formula = rewriter.RewriteFormula(formula, _sheet);
            }

            return formula;
        }

        // x:col@min and @max are one-based columns.
        private bool MoveColumns(XElement col)
        {
            if (!int.TryParse((string?)col.Attribute("min"), NumberStyles.None, CultureInfo.InvariantCulture, out int min)
                || !int.TryParse((string?)col.Attribute("max"), NumberStyles.None, CultureInfo.InvariantCulture, out int max)
                || min < 1 || max < min || max > SpreadsheetGrid.MaxColumns)
            {
                return true;
            }

            int first = min - 1;
            int last = max - 1;
            foreach (WorksheetStructureEdit edit in _edits)
            {
                if (edit.IsColumns && !edit.TryMapSpan(ref first, ref last))
                {
                    return false;
                }
            }

            if (first != min - 1 || last != max - 1)
            {
                col.SetAttributeValue("min", Text(first + 1));
                col.SetAttributeValue("max", Text(last + 1));
            }

            return true;
        }
    }

    /// <summary>The streaming merge of one edited worksheet part.</summary>
    private sealed class Merge
    {
        private readonly XmlReader _reader;
        private readonly XmlWriter _writer;
        private readonly SheetEdit _edit;
        private readonly StoredCell[] _cells;
        private readonly CellPosition _position = new();
        private readonly StructureReplay? _structure;
        private int _next;
        private bool _tablePartsWritten;

        internal Merge(XmlReader reader, XmlWriter writer, SheetEdit edit)
        {
            _reader = reader;
            _writer = writer;
            _edit = edit;
            _cells = edit.Sheet.Store.GetOrdered();
            _tablePartsWritten = edit.NewTableRelationshipIds.Count == 0;
            IReadOnlyList<WorksheetStructureEdit> edits = edit.Changes.GetStructureEdits(edit.Sheet);
            _structure = edits.Count > 0 ? new StructureReplay(edit.Sheet, edits) : null;
        }

        internal void Run()
        {
            XmlCopy.WriteStartElement(_writer, _reader);
            XmlCopy.CopyChildren(_reader, _writer, OnChild);
            if (!_tablePartsWritten)
            {
                WriteTableParts(_writer, null, _edit.NewTableRelationshipIds);
            }

            _writer.WriteEndElement();
        }

        private bool OnChild()
        {
            if (_reader.NamespaceURI != SpreadsheetXml.Main)
            {
                return false;
            }

            switch (_reader.LocalName)
            {
                case "dimension":
                    XmlCopy.WriteStartElement(_writer, _reader, static name => name == "ref");
                    _writer.WriteAttributeString("ref", Dimension(_cells));
                    _writer.WriteEndElement();
                    _reader.Skip();
                    return true;
                case "sheetData":
                    MergeSheetData();
                    return true;
                case "tableParts" when !_tablePartsWritten:
                    XElement existing = XmlCopy.ReadElement(_reader);
                    WriteTableParts(_writer, existing, _edit.NewTableRelationshipIds);
                    _tablePartsWritten = true;
                    return true;
                case "extLst" when !_tablePartsWritten:
                    WriteTableParts(_writer, null, _edit.NewTableRelationshipIds);
                    _tablePartsWritten = true;
                    return false;
                case "cols" or "mergeCells" or "conditionalFormatting" or "dataValidations" or "hyperlinks" or "autoFilter" when _structure is not null:
                    // The ranges of a restructured worksheet move with its cells (FR-CHM-278); what loses all its cells goes.
                    XElement element = XmlCopy.ReadElement(_reader);
                    if (_structure.Move(element))
                    {
                        element.WriteTo(_writer);
                    }

                    return true;
                default:
                    return false;
            }
        }

        private void MergeSheetData()
        {
            XmlCopy.WriteStartElement(_writer, _reader);
            XmlCopy.CopyChildren(_reader, _writer, () =>
            {
                if (!XmlCopy.IsMain(_reader, "row") || !_position.StartRow(_reader.GetAttribute("r")))
                {
                    return false;
                }

                int row = _position.CurrentRow;
                if (_structure is not null)
                {
                    // A row of a restructured worksheet takes its new place with its attributes, or goes when it was deleted.
                    row = _structure.MapRow(row);
                    if (row < 0)
                    {
                        _reader.Skip();
                        return true;
                    }
                }

                WriteModelRowsBefore(row);
                MergeRow(row);
                return true;
            });

            WriteModelRowsBefore(SpreadsheetGrid.MaxRows);
            _writer.WriteEndElement();
        }

        // Rows that only the model has, before the given row.
        private void WriteModelRowsBefore(int row)
        {
            while (_next < _cells.Length && _cells[_next].Row < row)
            {
                int current = _cells[_next].Row;
                _edit.Scope.Cancellation.ThrowIfCancellationRequested();
                _writer.WriteStartElement("row", SpreadsheetXml.Main);
                _writer.WriteAttributeString("r", Text(current + 1));
                WriteModelCellsBefore(current, SpreadsheetGrid.MaxColumns);
                _writer.WriteEndElement();
            }
        }

        // Cells of the row that only the model has, before the given column.
        private void WriteModelCellsBefore(int row, int column)
        {
            while (_next < _cells.Length && _cells[_next].Row == row && _cells[_next].Column < column)
            {
                StoredCell cell = _cells[_next++];
                WriteFromModel(cell, original: null);
            }
        }

        private void MergeRow(int row)
        {
            List<XmlAttributeCopy> attributes = XmlCopy.ReadAttributes(_reader);
            _writer.WriteStartElement(_reader.Prefix, "row", SpreadsheetXml.Main);
            _writer.WriteAttributeString("r", Text(row + 1));
            foreach (XmlAttributeCopy attribute in attributes)
            {
                if (attribute.Namespace.Length == 0 && attribute.LocalName is "r" or "spans")
                {
                    continue;
                }

                attribute.WriteTo(_writer);
            }

            XmlCopy.CopyChildren(_reader, _writer, () =>
            {
                if (!XmlCopy.IsMain(_reader, "c"))
                {
                    return false;
                }

                if (_structure is not null)
                {
                    // Every cell of a restructured worksheet is written from the model, at its new place.
                    _reader.Skip();
                    return true;
                }

                XElement cell = XmlCopy.ReadElement(_reader);
                if (!_position.StartCell((string?)cell.Attribute("r")) || _position.Row != row)
                {
                    // A cell whose reference cannot be read, or that names another row, is kept as it was.
                    cell.WriteTo(_writer);
                    return true;
                }

                int column = _position.Column;
                WriteModelCellsBefore(row, column);
                bool inModel = _next < _cells.Length && _cells[_next].Row == row && _cells[_next].Column == column;
                if (_edit.Changes.IsCellChanged(_edit.Sheet, row, column))
                {
                    if (inModel)
                    {
                        WriteFromModel(_cells[_next++], cell);
                    }

                    return true;
                }

                CellRecord record = inModel ? _cells[_next++].Record : default;
                WriteUnchanged(cell, row, column, in record, inModel);
                return true;
            });

            WriteModelCellsBefore(row, SpreadsheetGrid.MaxColumns);
            _writer.WriteEndElement();
        }

        private void WriteFromModel(StoredCell cell, XElement? original)
        {
            CellRecord record = cell.Record;
            int baseStyle = record.StyleIndex != 0 ? record.StyleIndex : _edit.BaseStyle(cell.Row, cell.Column);
            string? formula = record.Formula;
            XElement? keptFormula = null;
            if (record.FormulaDetails is { Kind: CellFormulaKind.Shared, SharedIndex: { } group } && formula is null
                && _edit.Anchors.TryGetValue(group, out (int Row, int Column, string Text) anchor))
            {
                formula = FormulaReferenceShifter.Shift(anchor.Text, cell.Row - anchor.Row, cell.Column - anchor.Column);
            }
            else if (record.FormulaDetails is { Kind: CellFormulaKind.DataTable } && original?.Element(s_formula) is { } dataTable)
            {
                keptFormula = dataTable;
            }

            var kept = original?.Attributes()
                .Where(attribute => attribute.IsNamespaceDeclaration || attribute.Name.NamespaceName.Length > 0 || attribute.Name.LocalName is not ("r" or "s" or "t" or "cm" or "vm"))
                .ToList();
            CellWriter cells = _edit.Cells;
            cells.Write(_writer, cell.Row, cell.Column, in record, cells.StyleOf(in record, baseStyle), formula, kept, keptFormula);
        }

        private void WriteUnchanged(XElement cell, int row, int column, in CellRecord record, bool inModel)
        {
            if (cell.Attribute("r") is null)
            {
                List<XAttribute> attributes = [new XAttribute("r", Address(row, column)), .. cell.Attributes()];
                cell.ReplaceAttributes(attributes);
            }

            string? type = (string?)cell.Attribute("t");
            switch (type)
            {
                case "s":
                    _edit.Cells.Strings.CountReference();
                    break;
                case "inlineStr" when inModel && record.Value.Kind == CellValueKind.Text && cell.Element(s_inline) is { } inline:
                    int index = _edit.Cells.Strings.AddInline(inline, record.Value.Text!);
                    inline.Remove();
                    cell.SetAttributeValue("t", "s");
                    cell.SetElementValue(s_value, Text(index));
                    break;
                case "d" when inModel && record.Value.Kind == CellValueKind.Number:
                    cell.SetAttributeValue("t", null);
                    cell.SetElementValue(s_value, CellWriter.NumberText(record.Value.Number));
                    break;
            }

            if (cell.Element(s_formula) is { } formula && (string?)formula.Attribute("t") == "shared"
                && int.TryParse((string?)formula.Attribute("si"), NumberStyles.None, CultureInfo.InvariantCulture, out int group)
                && _edit.ChangedGroups.Contains(group) && _edit.Anchors.TryGetValue(group, out (int Row, int Column, string Text) anchor))
            {
                // A member of a group with an edited cell becomes a normal formula with the anchor's text moved to it (SR-CHM-124).
                formula.SetAttributeValue("t", null);
                formula.SetAttributeValue("ref", null);
                formula.SetAttributeValue("si", null);
                formula.Value = FormulaReferenceShifter.Shift(anchor.Text, row - anchor.Row, column - anchor.Column);
            }

            cell.WriteTo(_writer);
        }
    }
}

/// <summary>Writes the cells of the model: the style index, the shared strings and the dynamic-array metadata that they use (SR-CHM-123, SR-CHM-124).</summary>
internal sealed class CellWriter
{
    private readonly StyleResolver _styles;
    private readonly Func<int>? _dynamicArrayBlock;

    /// <summary>Initializes a writer of cells.</summary>
    /// <param name="strings">The shared strings.</param>
    /// <param name="styles">Gives the <c>x:cellXfs</c> index of a cell from its record and the index of its previous entry.</param>
    /// <param name="dynamicArrayBlock">Gives the <c>cm</c> of a dynamic-array anchor, or <see langword="null"/> when anchors are written without one.</param>
    internal CellWriter(SharedStringsWriter strings, StyleResolver styles, Func<int>? dynamicArrayBlock)
    {
        ArgumentNullException.ThrowIfNull(strings);
        ArgumentNullException.ThrowIfNull(styles);
        Strings = strings;
        _styles = styles;
        _dynamicArrayBlock = dynamicArrayBlock;
    }

    /// <summary>Gives the <c>x:cellXfs</c> index of a cell.</summary>
    /// <param name="record">The record of the cell.</param>
    /// <param name="baseStyle">The index of the cell's previous entry: its <c>s</c>, or the style of its row or column, or 0.</param>
    /// <returns>The index.</returns>
    internal delegate int StyleResolver(in CellRecord record, int baseStyle);

    /// <summary>Gets the shared strings.</summary>
    internal SharedStringsWriter Strings { get; }

    /// <summary>Gives the <c>x:cellXfs</c> index of a cell.</summary>
    /// <param name="record">The record of the cell.</param>
    /// <param name="baseStyle">The index of the cell's previous entry.</param>
    /// <returns>The index.</returns>
    internal int StyleOf(in CellRecord record, int baseStyle)
    {
        return _styles(in record, baseStyle);
    }

    /// <summary>Writes the shortest text that round-trips, in the invariant form of xsd:double.</summary>
    /// <param name="number">The number.</param>
    /// <returns>The text; <c>0</c> for negative zero.</returns>
    internal static string NumberText(double number)
    {
        Span<char> buffer = stackalloc char[32];
        return InvariantFormat.TryFormat(number, DoubleField.XsdDouble, buffer, out int written) ? new string(buffer[..written]) : "0";
    }

    /// <summary>Writes one cell: <c>x:c</c> with <c>r</c>, <c>s</c>, <c>t</c> and <c>cm</c>, then <c>x:f</c> and <c>x:v</c> (section 5.13.4).</summary>
    /// <param name="writer">The writer.</param>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <param name="record">The record of the cell.</param>
    /// <param name="style">The <c>x:cellXfs</c> index.</param>
    /// <param name="formula">The formula text to write in place of the record's, or <see langword="null"/>.</param>
    /// <param name="kept">Other attributes of the cell as it was read, written after the ones above, or <see langword="null"/>.</param>
    /// <param name="keptFormula">An <c>x:f</c> element to write as it is in place of one from the record, or <see langword="null"/>.</param>
    internal void Write(XmlWriter writer, int row, int column, in CellRecord record, int style, string? formula, IReadOnlyList<XAttribute>? kept, XElement? keptFormula = null)
    {
        CellValue value = record.Value;
        if (value.Kind == CellValueKind.Number && !double.IsFinite(value.Number))
        {
            value = CellValue.FromError(CellError.Num);
        }

        formula ??= record.Formula;
        CellFormulaDetails? details = record.FormulaDetails;
        writer.WriteStartElement("c", SpreadsheetXml.Main);
        writer.WriteAttributeString("r", WorksheetWriter.Address(row, column));
        if (style != 0)
        {
            writer.WriteAttributeString("s", style.ToString(CultureInfo.InvariantCulture));
        }

        bool isFormula = formula is not null || keptFormula is not null;
        string? sharedIndex = null;
        switch (value.Kind)
        {
            case CellValueKind.Text when !isFormula:
                sharedIndex = Strings.Add(value.Text!, record.SharedStringIndexPlusOne).ToString(CultureInfo.InvariantCulture);
                writer.WriteAttributeString("t", "s");
                break;
            case CellValueKind.Text:
                writer.WriteAttributeString("t", "str");
                break;
            case CellValueKind.Boolean:
                writer.WriteAttributeString("t", "b");
                break;
            case CellValueKind.Error:
                writer.WriteAttributeString("t", "e");
                break;
        }

        bool isArray = formula is not null && details is { Kind: CellFormulaKind.Array, Range: not null };
        if (isArray && details!.IsDynamicArray && _dynamicArrayBlock is not null)
        {
            writer.WriteAttributeString("cm", _dynamicArrayBlock().ToString(CultureInfo.InvariantCulture));
        }

        if (kept is not null)
        {
            foreach (XAttribute attribute in kept)
            {
                writer.WriteAttributeString(attribute.Name.LocalName, attribute.Name.NamespaceName, attribute.Value);
            }
        }

        if (keptFormula is not null)
        {
            keptFormula.WriteTo(writer);
        }
        else if (formula is not null)
        {
            writer.WriteStartElement("f", SpreadsheetXml.Main);
            if (isArray)
            {
                GridRange range = details!.Range!.Value;
                writer.WriteAttributeString("t", "array");
                writer.WriteAttributeString(
                    "ref",
                    range.FirstRow == range.LastRow && range.FirstColumn == range.LastColumn
                        ? WorksheetWriter.Address(range.FirstRow, range.FirstColumn)
                        : WorksheetWriter.Address(range.FirstRow, range.FirstColumn) + ":" + WorksheetWriter.Address(range.LastRow, range.LastColumn));
            }

            if (details is { CalculateAlways: true })
            {
                writer.WriteAttributeString("ca", "1");
            }

            if (details is not null)
            {
                foreach (KeyValuePair<string, string> attribute in details.OtherAttributes)
                {
                    writer.WriteAttributeString(attribute.Key, attribute.Value);
                }
            }

            writer.WriteString(FutureFunctionPrefixes.ToStoredText(formula));
            writer.WriteEndElement();
        }

        if (value.Kind != CellValueKind.Empty)
        {
            writer.WriteStartElement("v", SpreadsheetXml.Main);
            switch (value.Kind)
            {
                case CellValueKind.Number:
                    writer.WriteString(NumberText(value.Number));
                    break;
                case CellValueKind.Text when isFormula:
                    writer.WriteString(OoxmlValues.EncodeXstring(value.Text));
                    break;
                case CellValueKind.Text:
                    writer.WriteString(sharedIndex);
                    break;
                case CellValueKind.Boolean:
                    writer.WriteString(value.Boolean ? "1" : "0");
                    break;
                default:
                    writer.WriteString(WorkbookPackageWriter.ErrorLiteral(value));
                    break;
            }

            // An empty text result is written as <v></v>, not as <v/>.
            writer.WriteFullEndElement();
        }

        writer.WriteEndElement();
    }
}

/// <summary>What the rewrite of one edited worksheet needs: the worksheet, its edits, the writers of cells and what the scan of its part found.</summary>
internal sealed class SheetEdit
{
    /// <summary>Initializes the edit of a worksheet.</summary>
    /// <param name="sheet">The worksheet, loaded.</param>
    /// <param name="changes">The edits of the workbook.</param>
    /// <param name="cells">The writer of cells.</param>
    /// <param name="strict">Whether the workbook is Strict.</param>
    /// <param name="partName">The worksheet part.</param>
    /// <param name="newTableRelationshipIds">The relationship IDs of tables that a data edit added, in order.</param>
    /// <param name="scope">The operation of the save.</param>
    internal SheetEdit(Worksheet sheet, WorkbookChangeTracker changes, CellWriter cells, bool strict, string partName, IReadOnlyList<string> newTableRelationshipIds, OperationScope scope)
    {
        Sheet = sheet;
        Changes = changes;
        Cells = cells;
        IsStrict = strict;
        PartName = partName;
        NewTableRelationshipIds = newTableRelationshipIds;
        Scope = scope;
    }

    /// <summary>Gets the worksheet.</summary>
    internal Worksheet Sheet { get; }

    /// <summary>Gets the edits of the workbook.</summary>
    internal WorkbookChangeTracker Changes { get; }

    /// <summary>Gets the writer of cells.</summary>
    internal CellWriter Cells { get; }

    /// <summary>Gets a value indicating whether the workbook is Strict.</summary>
    internal bool IsStrict { get; }

    /// <summary>Gets the worksheet part name.</summary>
    internal string PartName { get; }

    /// <summary>Gets the relationship IDs of the tables that a data edit added.</summary>
    internal IReadOnlyList<string> NewTableRelationshipIds { get; }

    /// <summary>Gets the operation of the save.</summary>
    internal OperationScope Scope { get; }

    /// <summary>Gets the shared groups with an edited cell (<c>x:f@si</c>).</summary>
    internal HashSet<int> ChangedGroups { get; } = [];

    /// <summary>Gets the anchors of the shared groups: position and formula text, by <c>x:f@si</c>.</summary>
    internal Dictionary<int, (int Row, int Column, string Text)> Anchors { get; } = [];

    /// <summary>Opens a reader of the part in Transitional namespaces.</summary>
    /// <param name="stream">The bytes of the part.</param>
    /// <returns>The reader.</returns>
    internal XmlReader OpenReader(Stream stream)
    {
        return new NamespaceNormalizingReader(SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, Scope, PartName));
    }

    /// <summary>Gets the style that a cell without <c>s</c> shows: the style of its row when the row has <c>customFormat</c>, else of its column, else 0.</summary>
    /// <param name="row">The zero-based row.</param>
    /// <param name="column">The zero-based column.</param>
    /// <returns>The <c>x:cellXfs</c> index.</returns>
    internal int BaseStyle(int row, int column)
    {
        if (Sheet.RowStyles.TryGetValue(row, out int rowStyle))
        {
            return rowStyle;
        }

        foreach (ColumnStyleSpan span in Sheet.ColumnStyles)
        {
            if (column >= span.FirstColumn && column <= span.LastColumn)
            {
                return span.Style;
            }
        }

        return 0;
    }
}
