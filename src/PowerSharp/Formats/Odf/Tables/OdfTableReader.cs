// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Shapes;
using PowerSharp.Formats.Odf.Styles;
using PowerSharp.Formats.Odf.Text;
using PowerSharp.Formats.Odf.Values;
using PowerSharp.Formats.Odf.Xml;
using PowerSharp.Formatting;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.RichText;
using PowerSharp.Shapes;
using PowerSharp.Tables;
using PowerSharp.Tables.Effective;

namespace PowerSharp.Formats.Odf.Tables;

/// <summary>
/// Reads <c>table:table</c> in a frame as a table (T23.09.01, FR-ODP-230 to FR-ODP-233): the columns and rows with their repeats and sizes, and the cells with
/// their spans, styles and text.
/// </summary>
/// <remarks>
/// <b>Sizes.</b> A column or row that has no size, or the size zero of an optimal one, gets a share of what the others leave of the frame; relative
/// column widths are the weights. <b>Repairs.</b> Rows that are shorter than the grid are filled with empty cells, and a span that leaves the grid or runs
/// into another one is cut; both are reported as <c>PS2327</c>. <b>Limits.</b> The repeats are checked against the limits of tables before anything is made
/// for them. <b>Borders.</b> An edge between two cells gets the wider of their borders, and both cells declare it.
/// </remarks>
internal sealed class OdfTableReader
{
    // The least share of a column or row without a size when the others fill the frame: 5 mm.
    private static readonly Length s_leastShare = new(180_000);
    private static readonly CellEdge[] s_edges = [CellEdge.Left, CellEdge.Top, CellEdge.Right, CellEdge.Bottom];

    private readonly OdfPageContext _page;
    private readonly OdfPartContext _part;
    private readonly OdfReadContext _document;
    private readonly AutoShape _loose = new();
    private readonly List<ColumnSpec> _columns = [];
    private readonly List<RowSpec> _rows = [];
    private int _widest;
    private long _copiedText;
    private bool _hasHeaderRow;

    private OdfTableReader(OdfPageContext page)
    {
        _page = page;
        _part = page.Part;
        _document = page.Part.Document;
    }

    /// <summary>Reads the table the reader is on; the reader ends on the node after it.</summary>
    /// <param name="reader">The reader, on the start tag of <c>table:table</c>.</param>
    /// <param name="page">The page.</param>
    /// <param name="attributes">The attributes of the frame.</param>
    /// <returns>The table, or <see langword="null"/> when the element has no cell; the reader has not moved then.</returns>
    /// <exception cref="ResourceLimitExceededException">The table has more rows, columns or cells than the limits allow (PS0511).</exception>
    public static Table? Read(XmlReader reader, OdfPageContext page, OdfShapeAttributes attributes)
    {
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(page);
        ArgumentNullException.ThrowIfNull(attributes);
        return reader.IsEmptyElement ? null : new OdfTableReader(page).ReadTable(reader, attributes);
    }

    private Table ReadTable(XmlReader reader, OdfShapeAttributes attributes)
    {
        DiagnosticLocation? location = _part.Locate(reader);
        string? name = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "name");
        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "style-name");
        OdfTableTemplate? template = _document.TableTemplates.Map(OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "template-name"), _part.Source, location);
        TableOptions options = TableTemplateMapper.ReadOptions(reader, _document, location);
        _ = _part.Capture.CaptureAttributes(reader, _loose, static r => IsMapped(r));
        OdfXmlWalk.ReadChildren(reader, ReadChild);
        if (_rows.Count == 0)
        {
            // The model has no table without a row.
            Repair(location);
            AddRow(new RowSpec(null, []), 1, location);
        }

        int count = Math.Max(_widest, Math.Max(_columns.Count, 1));
        CheckSize(_rows.Count, count, location);
        if (_columns.Count > 0 && _columns.Count < count)
        {
            Repair(location);
        }

        while (_columns.Count < count)
        {
            _columns.Add(new ColumnSpec(null, 1, null));
        }

        var widths = new Length?[count];
        double[] weights = new double[count];
        for (int i = 0; i < count; i++)
        {
            widths[i] = _columns[i].Width;
            weights[i] = _columns[i].Weight;
        }

        var heights = new Length?[_rows.Count];
        for (int i = 0; i < heights.Length; i++)
        {
            heights[i] = _rows[i].Height;
        }

        var table = new Table(
            Share(widths, weights, attributes.Box?.Width, s_leastShare),
            ShareRows(heights, attributes.Box?.Height));
        if (name is { Length: > 0 })
        {
            table.Name = name;
        }

        foreach (PreservedPayload payload in _loose.Preserved)
        {
            table.Preserved.Add(payload);
        }

        ApplyTableStyle(table, styleName, options, location);
        if (template is not null)
        {
            table.LoadStyle(new TableStyleIdReference(template.Style.StyleId));
        }

        var styles = new OdfCellStyle?[_rows.Count, count];
        bool[,] isStyled = new bool[_rows.Count, count];
        FillCells(table, location);
        for (int r = 0; r < _rows.Count; r++)
        {
            for (int c = 0; c < count; c++)
            {
                TableRange area = table.GetMergeArea(r, c) ?? new TableRange(r, c, 1, 1);
                string? cellStyle = StyleNameOf(area.Row, area.Column);
                styles[r, c] = _document.CellStyles.Map(cellStyle, _part.Source, location);
                isStyled[r, c] = template is not null && cellStyle == template.StyleOf(table, area.Row, area.Column);
                if (styles[r, c] is not { } style)
                {
                    continue;
                }

                CellFormat format = table[r, c].Format;
                if (table[r, c].TextBody is { } text && r == area.Row && c == area.Column)
                {
                    WindowFontColor.Apply(text, style.Fill);
                }

                style.ApplyTo(format);
                if (!isStyled[r, c])
                {
                    format.Fill = style.Fill ?? (template is null ? null : Fill.None);
                }
            }
        }

        SetBorders(table, styles, isStyled, template is not null);
        return table;
    }

    private static bool IsMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Table
            && (reader.LocalName is "name" or "style-name" or "template-name" || (reader.LocalName.StartsWith("use-", StringComparison.Ordinal) && reader.LocalName.EndsWith("-styles", StringComparison.Ordinal)));
    }

    private void ApplyTableStyle(Table table, string? styleName, TableOptions options, DiagnosticLocation? location)
    {
        bool rightToLeft = false;
        if (_document.Resolver.TryFindReferenced(OdfStyleFamily.Table, styleName, _part.Source, location, out OdfStyle style))
        {
            rightToLeft = _document.Resolver.TryResolve(style, OdfPropertyGroup.Table, OdfNamespace.Style, "writing-mode", out OdfResolvedValue mode) && mode.Value.Trim() is "rl-tb" or "rl";
            if (_document.Resolver.TryResolve(style, OdfPropertyGroup.Table, OdfNamespace.Fo, "background-color", out OdfResolvedValue background)
                && background.Value.Trim() != "transparent"
                && OdfColor.TryRead(background.Value, _document.Scope, "fo:background-color", location, out Rgb24 color))
            {
                table.Background = new SolidFill(ColorSpec.FromSrgb(color));
            }
        }

        table.Options = options with { RightToLeft = rightToLeft, FirstRow = options.FirstRow || _hasHeaderRow };
    }

    // The children of the table and of the groups of columns and rows in it.
    private void ReadChild(XmlReader reader)
    {
        if (OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Table)
        {
            switch (reader.LocalName)
            {
                case "table-column":
                    ReadColumn(reader);
                    return;
                case "table-row":
                    ReadRow(reader);
                    return;
                case "table-header-rows":
                    _hasHeaderRow |= _rows.Count == 0;
                    OdfXmlWalk.ReadChildren(reader, ReadChild);
                    return;
                case "table-columns" or "table-header-columns" or "table-column-group" or "table-rows" or "table-row-group":
                    OdfXmlWalk.ReadChildren(reader, ReadChild);
                    return;
                default:
                    break;
            }
        }
        else if (OdfNamespaces.IsElement(reader, OdfNamespace.Text, "soft-page-break"))
        {
            reader.Skip();
            return;
        }

        _part.Capture.CaptureElement(reader, _loose, PreservedAnchor.PartLevel);
    }

    private void ReadColumn(XmlReader reader)
    {
        DiagnosticLocation? location = _part.Locate(reader);
        int count = ReadCount(reader, "number-columns-repeated", location);
        CheckSize(_rows.Count, (long)_columns.Count + count, location);
        Length? width = null;
        double weight = 1;
        if (_document.Resolver.TryFindReferenced(OdfStyleFamily.TableColumn, OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "style-name"), _part.Source, location, out OdfStyle style))
        {
            width = ReadSize(style, OdfPropertyGroup.TableColumn, "column-width", location);
            if (width is null && _document.Resolver.TryResolve(style, OdfPropertyGroup.TableColumn, OdfNamespace.Style, "rel-column-width", out OdfResolvedValue relative)
                && relative.Value.Trim() is { Length: > 1 } text && text[^1] == '*' && OdfNumber.TryParseDouble(text.AsSpan(0, text.Length - 1), out double value) && value > 0 && double.IsFinite(value))
            {
                weight = value;
            }
        }

        var column = new ColumnSpec(width, weight, OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "default-cell-style-name"));
        for (int i = 0; i < count; i++)
        {
            _columns.Add(column);
        }

        reader.Skip();
    }

    private void ReadRow(XmlReader reader)
    {
        DiagnosticLocation? location = _part.Locate(reader);
        int count = ReadCount(reader, "number-rows-repeated", location);
        CheckSize((long)_rows.Count + count, Math.Max(_widest, _columns.Count), location);
        Length? height = null;
        if (_document.Resolver.TryFindReferenced(OdfStyleFamily.TableRow, OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "style-name"), _part.Source, location, out OdfStyle style))
        {
            height = ReadSize(style, OdfPropertyGroup.TableRow, "row-height", location) ?? ReadSize(style, OdfPropertyGroup.TableRow, "min-row-height", location);
        }

        string? defaultStyle = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "default-cell-style-name");
        var cells = new List<CellSpec>();
        var row = new RowSpec(height, cells);
        OdfXmlWalk.ReadChildren(reader, child =>
        {
            bool covered = OdfNamespaces.IsElement(child, OdfNamespace.Table, "covered-table-cell");
            if (covered || OdfNamespaces.IsElement(child, OdfNamespace.Table, "table-cell"))
            {
                ReadCell(child, cells, defaultStyle, covered);
            }
            else
            {
                _part.Capture.CaptureElement(child, _loose, PreservedAnchor.PartLevel);
            }
        });
        AddRow(row, count, location);
    }

    private void AddRow(RowSpec row, int count, DiagnosticLocation? location)
    {
        _widest = Math.Max(_widest, row.Cells.Count);
        CheckSize((long)_rows.Count + count, Math.Max(_widest, _columns.Count), location);
        for (int i = 0; i < count; i++)
        {
            _rows.Add(row);
        }
    }

    private void ReadCell(XmlReader reader, List<CellSpec> cells, string? defaultStyle, bool covered)
    {
        DiagnosticLocation? location = _part.Locate(reader);
        int count = ReadCount(reader, "number-columns-repeated", location);
        CheckSize(_rows.Count + 1L, (long)cells.Count + count, location);
        string? styleName = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, "style-name");
        if (string.IsNullOrEmpty(styleName))
        {
            styleName = !string.IsNullOrEmpty(defaultStyle) ? defaultStyle : cells.Count < _columns.Count ? _columns[cells.Count].DefaultCellStyle : null;
        }

        var spec = new CellSpec(
            styleName,
            covered ? 1 : ReadCount(reader, "number-rows-spanned", location),
            covered ? 1 : ReadCount(reader, "number-columns-spanned", location),
            location);
        _ = _part.Capture.CaptureAttributes(reader, spec.Holder, static r => IsCellAttributeMapped(r));
        if (!reader.IsEmptyElement)
        {
            OdfCellStyle? style = _document.CellStyles.Map(styleName, _part.Source, location);
            OdfTextBodyBuilder body = _part.BeginCellText(style?.Text);
            OdfPartContext.ReadTextChildren(reader, body);
            spec.Body = body.Complete();
        }
        else
        {
            reader.Skip();
        }

        for (int i = 0; i < count; i++)
        {
            cells.Add(spec);
        }
    }

    private static bool IsCellAttributeMapped(XmlReader reader)
    {
        return OdfNamespaces.Identify(reader.NamespaceURI) == OdfNamespace.Table
            && reader.LocalName is "style-name" or "number-columns-repeated" or "number-rows-spanned" or "number-columns-spanned";
    }

    private void FillCells(Table table, DiagnosticLocation? location)
    {
        bool ragged = false;
        bool[,] taken = new bool[table.Rows.Count, table.Columns.Count];
        for (int r = 0; r < _rows.Count; r++)
        {
            List<CellSpec> cells = _rows[r].Cells;
            ragged |= cells.Count < table.Columns.Count;
            for (int c = 0; c < cells.Count; c++)
            {
                CellSpec spec = cells[c];
                TableCell cell = table[r, c];
                if (spec.Body is { } body)
                {
                    ((ITextBodyOwner)cell).SetTextBody(spec.IsUsed ? Copy(body, spec.Location) : body);
                }

                foreach (PreservedPayload payload in spec.Holder.Preserved)
                {
                    cell.Preserved.Add(payload);
                }

                spec.IsUsed = true;
                if ((spec.RowSpan > 1 || spec.ColumnSpan > 1) && !Merge(table, taken, r, c, spec))
                {
                    Repair(spec.Location);
                }
            }
        }

        if (ragged)
        {
            Repair(location);
        }
    }

    // Merges the area of a cell, cut where the grid or another area ends it; the result says whether nothing was cut.
    private static bool Merge(Table table, bool[,] taken, int row, int column, CellSpec spec)
    {
        if (taken[row, column])
        {
            return false;
        }

        int columns = 1;
        while (columns < spec.ColumnSpan && column + columns < table.Columns.Count && !taken[row, column + columns])
        {
            columns++;
        }

        int rows = 1;
        while (rows < spec.RowSpan && row + rows < table.Rows.Count && IsFree(row + rows))
        {
            rows++;
        }

        for (int r = row; r < row + rows; r++)
        {
            for (int c = column; c < column + columns; c++)
            {
                taken[r, c] = true;
            }
        }

        if (rows > 1 || columns > 1)
        {
            MergeMap.SetArea(table, new TableRange(row, column, rows, columns));
        }

        return rows == spec.RowSpan && columns == spec.ColumnSpan;

        bool IsFree(int r)
        {
            for (int c = column; c < column + columns; c++)
            {
                if (taken[r, c])
                {
                    return false;
                }
            }

            return true;
        }
    }

    // Every copy counts against the limit on the text of the document, so that a repeated cell cannot grow without bound.
    private TextBody Copy(TextBody body, DiagnosticLocation? location)
    {
        foreach (Paragraph paragraph in body.Paragraphs)
        {
            foreach (Run run in paragraph.Runs)
            {
                _copiedText += run.Text.Length;
            }
        }

        long most = _document.Scope.Limits.MaxTextLength;
        if (_copiedText > most)
        {
            _document.Scope.Diagnostics.ThrowLimitExceeded(LimitIds.MaxTextLength, most, _copiedText, location);
        }

        return body.Clone();
    }

    private string? StyleNameOf(int row, int column)
    {
        List<CellSpec> cells = _rows[row].Cells;
        return column < cells.Count ? cells[column].StyleName : _columns[column].DefaultCellStyle;
    }

    private static void SetBorders(Table table, OdfCellStyle?[,] styles, bool[,] isStyled, bool hasTemplate)
    {
        int rows = table.Rows.Count;
        int columns = table.Columns.Count;
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                TableRange area = table.GetMergeArea(r, c) ?? new TableRange(r, c, 1, 1);
                foreach (CellEdge edge in s_edges)
                {
                    int otherRow = r + (edge == CellEdge.Top ? -1 : edge == CellEdge.Bottom ? 1 : 0);
                    int otherColumn = c + (edge == CellEdge.Left ? -1 : edge == CellEdge.Right ? 1 : 0);
                    if (otherRow >= area.Row && otherRow <= area.LastRow && otherColumn >= area.Column && otherColumn <= area.LastColumn)
                    {
                        // Inside of a merged area.
                        continue;
                    }

                    bool isOutside = (uint)otherRow >= (uint)rows || (uint)otherColumn >= (uint)columns;
                    if (isStyled[r, c] && (isOutside || isStyled[otherRow, otherColumn]))
                    {
                        // The table style draws the edge.
                        continue;
                    }

                    LineProperties? own = styles[r, c]?.BorderOf(edge);
                    LineProperties? other = isOutside ? null : styles[otherRow, otherColumn]?.BorderOf(Opposite(edge));
                    LineProperties? line = edge is CellEdge.Right or CellEdge.Bottom ? TableTemplateMapper.Wider(own, other) : TableTemplateMapper.Wider(other, own);
                    line ??= hasTemplate ? new LineProperties(fill: Fill.None) : null;
                    if (line is not null)
                    {
                        table[r, c].Format.SetDeclaredBorder(edge, line);
                        bool isFirst = edge is CellEdge.Left or CellEdge.Right ? r == area.Row : c == area.Column;
                        if (isFirst && (r != area.Row || c != area.Column))
                        {
                            // The first cell of a merged area declares the far sides of the area (spec 13 section 6.4).
                            table[area.Row, area.Column].Format.SetDeclaredBorder(edge, line);
                        }
                    }
                }
            }
        }
    }

    private static CellEdge Opposite(CellEdge edge)
    {
        return edge switch
        {
            CellEdge.Left => CellEdge.Right,
            CellEdge.Right => CellEdge.Left,
            CellEdge.Top => CellEdge.Bottom,
            _ => CellEdge.Top,
        };
    }

    /// <summary>Gives the sizes that are missing a share of what the others leave.</summary>
    /// <param name="sizes">The sizes; <see langword="null"/> for a missing one.</param>
    /// <param name="weights">The weights of the shares, or <see langword="null"/> for equal ones.</param>
    /// <param name="total">The size of the frame, or <see langword="null"/>.</param>
    /// <param name="least">The least share.</param>
    /// <returns>The sizes.</returns>
    internal static Length[] Share(Length?[] sizes, double[]? weights, Length? total, Length least)
    {
        var result = new Length[sizes.Length];
        Int128 known = 0;
        double weight = 0;
        double smallest = double.MaxValue;
        for (int i = 0; i < sizes.Length; i++)
        {
            if (sizes[i] is { } size)
            {
                known += size.Emu;
            }
            else
            {
                weight += weights?[i] ?? 1;
                smallest = Math.Min(smallest, weights?[i] ?? 1);
            }
        }

        double left = Math.Max((double)((total?.Emu ?? 0) - known), least.Emu * weight / smallest);
        double before = 0;
        long start = 0;
        for (int i = 0; i < sizes.Length; i++)
        {
            if (sizes[i] is { } size)
            {
                result[i] = size;
                continue;
            }

            // The ends are rounded, not the shares, so that they add up to the whole.
            before += weights?[i] ?? 1;
            long end = (long)Math.Clamp(Math.Round(left * (before / weight), MidpointRounding.AwayFromZero), 0, Length.MaxCoordinate.Emu);
            result[i] = new Length(end - start);
            start = end;
        }

        return result;
    }

    // A row without a height is as high as its text. When the others fill the frame already, it has no height of its own.
    private static Length[] ShareRows(Length?[] heights, Length? total)
    {
        double known = heights.Sum(static height => (double)(height?.Emu ?? 0));
        Length least = total is not { } frame ? new Length(TableFactory.DefaultRowHeightEmu) : known > 0 && known >= frame.Emu - Length.EmuPerPoint ? Length.Zero : s_leastShare;
        return Fit(Share(heights, null, total, least), total);
    }

    /// <summary>Fits the heights of the rows to the height of the frame. A producer that lets its rows grow need not update what it writes for them, and LibreOffice draws the frame.</summary>
    /// <param name="sizes">The heights.</param>
    /// <param name="total">The height of the frame, or <see langword="null"/>.</param>
    /// <returns>The heights in the same proportions; the given ones when they fill the frame already.</returns>
    internal static Length[] Fit(Length[] sizes, Length? total)
    {
        double sum = 0;
        foreach (Length size in sizes)
        {
            sum += size.Emu;
        }

        if (total is not { Emu: > 0 } frame || sum <= 0 || Math.Abs(sum - frame.Emu) <= Length.EmuPerPoint * (double)sizes.Length)
        {
            return sizes;
        }

        var result = new Length[sizes.Length];
        double before = 0;
        long start = 0;
        for (int i = 0; i < sizes.Length; i++)
        {
            before += sizes[i].Emu;
            long end = (long)Math.Clamp(Math.Round(frame.Emu * (before / sum), MidpointRounding.AwayFromZero), start, Length.MaxCoordinate.Emu);
            result[i] = new Length(end - start);
            start = end;
        }

        return result;
    }

    // Zero is the size of an optimal column or row that was never laid out.
    private Length? ReadSize(OdfStyle style, OdfPropertyGroup group, string localName, DiagnosticLocation? location)
    {
        if (!_document.Resolver.TryResolve(style, group, OdfNamespace.Style, localName, out OdfResolvedValue value)
            || !OdfLength.TryRead(value.Value, _document.Scope, "style:" + localName, location, out Length size))
        {
            return null;
        }

        if (size < Length.Zero || !size.IsCoordinate)
        {
            OdfValueSupport.ReportInvalid(_document.Scope, "style:" + localName, location);
            return null;
        }

        return size == Length.Zero ? null : size;
    }

    private int ReadCount(XmlReader reader, string localName, DiagnosticLocation? location)
    {
        string? text = OdfNamespaces.GetAttribute(reader, OdfNamespace.Table, localName);
        if (text is null)
        {
            return 1;
        }

        if (OdfNumber.TryReadInt32(text, _document.Scope, "table:" + localName, location, out int count) && count > 0)
        {
            return count;
        }

        Repair(location);
        return 1;
    }

    private void CheckSize(long rows, long columns, DiagnosticLocation? location)
    {
        ResourceBudget budget = _document.Scope.Budget;
        _ = budget.Check(LimitIds.MaxTableRows, rows, location);
        _ = budget.Check(LimitIds.MaxTableColumns, columns, location);
        _ = budget.Check(LimitIds.MaxTableCells, Math.Max(rows, 1) * Math.Max(columns, 1), location);
    }

    private void Repair(DiagnosticLocation? location)
    {
        _document.Losses.Report(DiagnosticDescriptors.TableStructureRepaired, location, deduplicationKey: "odf.table");
    }

    private sealed record ColumnSpec(Length? Width, double Weight, string? DefaultCellStyle);

    private sealed record RowSpec(Length? Height, List<CellSpec> Cells);

    private sealed class CellSpec(string? styleName, int rowSpan, int columnSpan, DiagnosticLocation? location)
    {
        public string? StyleName { get; } = styleName;

        public int RowSpan { get; } = rowSpan;

        public int ColumnSpan { get; } = columnSpan;

        public DiagnosticLocation? Location { get; } = location;

        public TextBody? Body { get; set; }

        // Holds the attributes of the cell that the model does not have.
        public Paragraph Holder { get; } = new();

        public bool IsUsed { get; set; }
    }
}
