// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Xml;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>
/// Writes the text body of a table cell as <c>a:txBody</c>: what chapter 11 registers with <see cref="TableWriter.TextBodies"/>, the counterpart of <see cref="CellTextBodyReader"/>. The
/// members follow those of <see cref="TextBodyWriter"/>.
/// </summary>
internal interface ICellTextBodyWriter
{
    /// <summary>Tells whether the model holds the text body of a cell.</summary>
    /// <param name="cell">The cell.</param>
    /// <returns><see langword="true"/> when <see cref="Write"/> writes it; <see langword="false"/> to have the preserved or a minimal body written.</returns>
    bool HasTextBody(TableCell cell);

    /// <summary>Plans the preserved content of the text body of a cell; called only when <see cref="HasTextBody"/> is <see langword="true"/>.</summary>
    /// <param name="emitter">The emitter of the part, whose root is not written yet.</param>
    /// <param name="cell">The cell.</param>
    void Plan(PreservedXmlEmitter emitter, TableCell cell);

    /// <summary>Registers the namespaces that the text body of a cell uses on the root of the part; called only when <see cref="HasTextBody"/> is <see langword="true"/>.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="cell">The cell.</param>
    void RegisterNamespaces(NamespaceOrder namespaces, TableCell cell);

    /// <summary>Writes the <c>a:txBody</c> element with at least one paragraph; called only when <see cref="HasTextBody"/> is <see langword="true"/>.</summary>
    /// <param name="services">The services of the shape-tree write.</param>
    /// <param name="cell">The cell.</param>
    void Write(ShapeWriteServices services, TableCell cell);
}

/// <summary>
/// Writes a <see cref="Table"/> as the <c>a:graphicData</c> and the <c>p:xfrm</c> of its <c>p:graphicFrame</c> (spec 13 section 5.1, SR-TBL-001 to SR-TBL-010, SR-TBL-040, T13.01.06), the
/// counterpart of <see cref="TableReader"/>: the writer of <see cref="ShapeTreeWriteSeams.GraphicData"/> for tables.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> <c>a:tbl</c> has <c>a:tblPr</c>, <c>a:tblGrid</c> and the rows; <c>a:tblPr</c> has the fill, the effects, the table style and the extension list; every <c>a:tr</c> has one
/// <c>a:tc</c> for each grid column; every <c>a:tc</c> has its <c>a:txBody</c>, its <c>a:tcPr</c> (<see cref="CellPropertiesMapping"/>) and its extension list (SR-TBL-002, SR-TBL-009).
/// <c>a:tblPr</c> is left out only for a table whose file had none and which still has nothing to say there.
/// </para>
/// <para>
/// <b>Merges.</b> The spans and flags are written as the cells hold them, without those at their default unless the file had them. An area that the model made has its spans on the origin and
/// the flags on the other cells (SR-TBL-009). PowerPoint also writes <c>rowSpan</c> on the cells right of an origin and <c>gridSpan</c> on those below it; a file that has them keeps them.
/// </para>
/// <para>
/// <b>Text bodies.</b> A body that the model holds is written by <see cref="TextBodies"/>; otherwise the <see cref="TableCell.PreservedTextBody"/> goes back verbatim, and a cell with neither
/// gets a body with one empty paragraph.
/// </para>
/// <para>
/// <b>Frame width (SR-TBL-010).</b> The width of the frame is the sum of the column widths. A table that was read with another width keeps it while neither its transform nor the total of
/// its columns changed, so that an unedited table is written as it was read. The height is the declared one, as there is no layout service here (FR-TBL-133); a frame that declares no
/// extent gets the sum of the row heights.
/// </para>
/// <para>
/// <b>Preserved content.</b> What the reader kept on the columns, rows and cells and on the nodes of <see cref="TablePreservation"/> goes back to its place, extra cells of a row behind the
/// cells of the grid. A second fill or effect choice is dropped when the value that was read in its place changed. An <c>mc:AlternateContent</c> block whose selected branch was read is not
/// written beside the content that came from it; PS2112 is reported for the branches that are lost.
/// </para>
/// <para>
/// <b>Use.</b> The write of a part calls <see cref="Register"/>, then, before the root is written, <see cref="Plan"/> and <see cref="RegisterNamespaces"/> with the tree of the page, besides
/// those of the shape-tree writer. One writer serves the part that its blip host belongs to, on one thread.
/// </para>
/// </remarks>
internal sealed class TableWriter
{
    private const string A = PptxNames.DrawingMl;
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    private const string Prefix = "a";
    private const string TableStyleName = "tableStyle";
    private const string TableStyleIdName = "tableStyleId";

    private static readonly PptxAttributeOrder s_graphicDataOrder = new("uri");
    private static readonly PptxAttributeOrder s_propertiesOrder = new("rtl", "firstRow", "firstCol", "lastRow", "lastCol", "bandRow", "bandCol");
    private static readonly PptxAttributeOrder s_columnOrder = new("w");
    private static readonly PptxAttributeOrder s_rowOrder = new("h");
    private static readonly PptxAttributeOrder s_cellOrder = new("rowSpan", "gridSpan", "hMerge", "vMerge", "id");
    private static readonly string[] s_emptyBodyChildren = ["bodyPr", "lstStyle", "p"];

    private readonly IBlipWriteHost _blipHost;

    /// <summary>Initializes the writer of the tables of one part.</summary>
    /// <param name="blipHost">The relationships of the part that is written, which the picture fills of the tables and their cells need.</param>
    /// <exception cref="ArgumentNullException"><paramref name="blipHost"/> is <see langword="null"/>.</exception>
    public TableWriter(IBlipWriteHost blipHost)
    {
        ArgumentNullException.ThrowIfNull(blipHost);
        _blipHost = blipHost;
    }

    /// <summary>Gets or sets the writer of the text bodies of the cells, which chapter 11 owns, or <see langword="null"/> when no cell has one in the model.</summary>
    public ICellTextBodyWriter? TextBodies { get; set; }

    /// <summary>
    /// Registers this writer for the graphic data and the transform of tables. A writer of graphic data that is registered already is asked first; the transforms of other frames are left to
    /// the shape-tree writer.
    /// </summary>
    /// <param name="seams">The seams of the shape-tree write.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A writer of the <c>p:xfrm</c> of graphic frames is registered already.</exception>
    public void Register(ShapeTreeWriteSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        _ = seams.RegisterChild(ShapeElementKind.GraphicFrame, "xfrm", WriteTransform);
        ShapeChildWriter? previous = seams.GraphicData;
        seams.GraphicData = previous is null ? WriteGraphicData : (services, shape) => previous(services, shape) || WriteGraphicData(services, shape);
    }

    /// <summary>Plans the preserved content of every table of a tree, before the root of the part is written.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="tree">The shape tree.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The root has been written.</exception>
    public void Plan(PreservedXmlEmitter emitter, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(emitter);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is Table table)
            {
                PlanTable(emitter, table);
            }
        }
    }

    /// <summary>Registers the namespaces that the tables of a tree use on the root of the part (FR-PPTX-061).</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="tree">The shape tree.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public void RegisterNamespaces(NamespaceOrder namespaces, ShapeTree tree)
    {
        ArgumentNullException.ThrowIfNull(namespaces);
        ArgumentNullException.ThrowIfNull(tree);
        foreach (Shape shape in tree.Descendants())
        {
            if (shape is Table table)
            {
                RegisterTableNamespaces(namespaces, table);
            }
        }
    }

    /// <summary>Registers the namespaces that one table uses.</summary>
    /// <param name="namespaces">The namespace set of the part.</param>
    /// <param name="table">The table.</param>
    public void RegisterTableNamespaces(NamespaceOrder namespaces, Table table)
    {
        _ = TablePreservation.TryGet(table, out TablePreservation? kept);
        _ = namespaces.UseKnown(Prefix);
        FillWriter.RegisterNamespaces(namespaces, table.Background, kept?.BackgroundDetails);
        EffectListWriter.RegisterNamespaces(namespaces, table.Effects as EffectList, kept?.EffectDetails);
        foreach (TableRow row in table.Rows)
        {
            foreach (TableCell cell in row.CellList)
            {
                CellPropertiesMapping.RegisterNamespaces(namespaces, cell.FormatOrNull);
                if (TextBodies is { } textBodies && textBodies.HasTextBody(cell))
                {
                    textBodies.RegisterNamespaces(namespaces, cell);
                }
            }
        }
    }

    /// <summary>Writes the <c>a:graphicData</c> of a table: the writer that <see cref="Register"/> registers.</summary>
    /// <param name="services">The services of the shape-tree write, inside <c>a:graphic</c>.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape is a table and was written; <see langword="false"/> otherwise, before anything was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The table holds preserved content that was not planned (<see cref="Plan"/>).</exception>
    public bool WriteGraphicData(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not Table table)
        {
            return false;
        }

        new Walk(this, services, table).WriteGraphicData();
        return true;
    }

    /// <summary>Writes the <c>p:xfrm</c> of a table with the width of its grid (SR-TBL-010): the writer that <see cref="Register"/> registers.</summary>
    /// <param name="services">The services of the shape-tree write, inside <c>p:graphicFrame</c>.</param>
    /// <param name="shape">The shape.</param>
    /// <returns><see langword="true"/> when the shape is a table with columns and was written; <see langword="false"/> otherwise, before anything was written.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public bool WriteTransform(ShapeWriteServices services, Shape shape)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(shape);
        if (shape is not Table table || GetGridWidth(table) is not { } width)
        {
            return false;
        }

        DeclaredTransform? declared = services.State.Transforms?.Get(table);
        ShapeTransformTable.Entry? entry = null;
        bool unedited = declared is not null
            && services.State.Transforms!.TryGetEntry(table, out entry)
            && entry.ReadTransform == declared
            && TablePreservation.TryGet(table, out TablePreservation? kept)
            && kept.ReadGridWidth == width;
        DeclaredTransform transform = declared ?? new DeclaredTransform(null, null, null, null, null);
        if (!unedited)
        {
            transform = transform with { Extent = new Size2D(width, transform.Extent?.Height ?? GetRowsHeight(table)) };
        }

        TransformWriter.Write(services, "p", "xfrm", table, transform);
        return true;
    }

    /// <summary>Gets the sum of the column widths of a table, at most the largest extent that a frame can have.</summary>
    /// <param name="table">The table.</param>
    /// <returns>The width, or <see langword="null"/> for a table without columns.</returns>
    internal static Length? GetGridWidth(Table table)
    {
        if (table.Columns.Count == 0)
        {
            return null;
        }

        Length width = Length.Zero;
        foreach (TableColumn column in table.Columns)
        {
            width = Length.Min(width + column.Width, Length.MaxCoordinate);
        }

        return width;
    }

    /// <summary>Writes the content of the identifier extension of a column or row, <c>a16:colId</c> or <c>a16:rowId</c> (SR-TBL-006, SR-TBL-007), with its namespace as Office declares it.</summary>
    /// <param name="writer">The writer, inside the <c>a:ext</c> element.</param>
    /// <param name="element">The local name of the element.</param>
    /// <param name="id">The identifier, or <see langword="null"/> to write nothing.</param>
    internal static void WriteId(PptxXmlWriter writer, string element, uint? id)
    {
        if (id is not { } value)
        {
            return;
        }

        XmlWriter xml = writer.Writer;
        xml.WriteStartElement("a16", element, A16);
        xml.WriteAttributeString("val", value.ToString(CultureInfo.InvariantCulture));
        xml.WriteEndElement();
    }

    private static Length GetRowsHeight(Table table)
    {
        Length height = Length.Zero;
        foreach (TableRow row in table.Rows)
        {
            height = Length.Min(height + row.Height, Length.MaxCoordinate);
        }

        return height;
    }

    /// <summary>Plans the preserved content of one table.</summary>
    /// <param name="emitter">The emitter of the part.</param>
    /// <param name="table">The table.</param>
    public void PlanTable(PreservedXmlEmitter emitter, Table table)
    {
        if (TablePreservation.TryGet(table, out TablePreservation? kept))
        {
            foreach (TableElementNode node in kept.Nodes)
            {
                PlanNode(emitter, node);
            }
        }

        foreach (TableColumn column in table.Columns)
        {
            PlanNode(emitter, column);
        }

        foreach (TableRow row in table.Rows)
        {
            PlanNode(emitter, row);
            foreach (TableCell cell in row.CellList)
            {
                PlanNode(emitter, cell);
                PlanNode(emitter, cell.FormatOrNull);
                if (TextBodies is { } textBodies && textBodies.HasTextBody(cell))
                {
                    textBodies.Plan(emitter, cell);
                }
            }
        }
    }

    private static void PlanNode(PreservedXmlEmitter emitter, ModelNode? node)
    {
        if (node?.PreservedOrNull is { Count: > 0 })
        {
            _ = emitter.Plan(node);
        }
    }

    // The write of one table.
    private sealed class Walk
    {
        private readonly TableWriter _owner;
        private readonly ShapeWriteServices _services;
        private readonly PptxXmlWriter _writer;
        private readonly PreservedXmlEmitter _emitter;
        private readonly Table _table;
        private readonly TablePreservation? _kept;

        public Walk(TableWriter owner, ShapeWriteServices services, Table table)
        {
            _owner = owner;
            _services = services;
            _writer = services.Writer;
            _emitter = services.Emitter;
            _table = table;
            _ = TablePreservation.TryGet(table, out _kept);
        }

        // a:tblPr is optional, but Office always writes it; only a file that had none gets its table back without.
        private bool NeedsProperties =>
            _kept is null || _table.Options != default || _table.Background is not null || _table.Effects is not null || _table.Style is not NoTableStyle;

        public void WriteGraphicData()
        {
            TableElementNode? node = _kept?.GraphicData;
            _writer.StartElement(Prefix, TableReader.GraphicDataName, s_graphicDataOrder);
            _writer.WriteAttribute("uri", GraphicDataUriTable.TableUri);
            WriteAttributes(node);
            TextWriteSupport.ChildGaps? gaps = CreateGaps(node, TableReader.GraphicDataName);

            // A frame that had no a:tbl gets one when there is something to write in it.
            if (_kept is null or { HasTableElement: true } || _table.Columns.Count > 0 || _table.Rows.Count > 0)
            {
                gaps?.BeforeChild();
                WriteTable();
                gaps?.ChildWritten();
            }

            gaps?.Finish();
            _writer.EndElement();
        }

        // a:tbl (SR-TBL-002). The anchors count the a:tblPr and the a:tblGrid that were read; one that the file did not have is written in front of everything.
        private void WriteTable()
        {
            TableElementNode? node = _kept?.TableElement;
            _writer.StartElement(Prefix, TableReader.TableName);
            WriteAttributes(node);

            // A grid that the reader kept because it stood behind a row goes back there as long as the model has no columns of its own.
            bool hadGrid = _kept is { HasGrid: true };
            bool keepsGrid = _table.Columns.Count == 0 && !hadGrid && Holds(node, TableReader.GridName);
            TextWriteSupport.ChildGaps? gaps = CreateGaps(node, TableReader.TableName, payload => !hadGrid && !keepsGrid && IsDrawingMl(payload, TableReader.GridName));
            if (_kept is { HasProperties: true })
            {
                gaps?.BeforeChild();
                WriteProperties();
                gaps?.ChildWritten();
            }
            else if (NeedsProperties)
            {
                WriteProperties();
            }

            if (hadGrid)
            {
                gaps?.BeforeChild();
                WriteGrid();
                gaps?.ChildWritten();
            }
            else if (!keepsGrid)
            {
                WriteGrid();
            }

            foreach (TableRow row in _table.Rows)
            {
                gaps?.BeforeChild();
                WriteRow(row);
                gaps?.ChildWritten();
            }

            gaps?.Finish();
            _writer.EndElement();
        }

        // ---- a:tblPr (SR-TBL-003, SR-TBL-004) ----

        private void WriteProperties()
        {
            TableElementNode? node = _kept?.Properties;
            _writer.StartElement(Prefix, TableReader.PropertiesName, s_propertiesOrder);
            TableOptions options = _table.Options;
            WriteOption("rtl", options.RightToLeft, TableOptionAttributes.RightToLeft);
            WriteOption("firstRow", options.FirstRow, TableOptionAttributes.FirstRow);
            WriteOption("firstCol", options.FirstColumn, TableOptionAttributes.FirstColumn);
            WriteOption("lastRow", options.LastRow, TableOptionAttributes.LastRow);
            WriteOption("lastCol", options.LastColumn, TableOptionAttributes.LastColumn);
            WriteOption("bandRow", options.BandedRows, TableOptionAttributes.BandedRows);
            WriteOption("bandCol", options.BandedColumns, TableOptionAttributes.BandedColumns);
            WriteAttributes(node);

            // The table style follows the fill and the effects in the schema, also when they are new and the anchor of the style does not count them.
            bool choicesWritten = false;
            var styles = new List<PreservedPayload>();
            Guid? styleId = _table.Style switch
            {
                BuiltInTableStyleReference builtIn => BuiltInTableStyleIds.IdOf(builtIn.Style),
                TableStyleIdReference other => other.StyleId,
                _ => null,
            };

            // A preserved element that says the same, as PowerPoint writes it, goes back where it stood; else the identifier is written anew.
            string? canonicalId = styleId?.ToString("B", CultureInfo.InvariantCulture).ToUpperInvariant();
            PreservedPayload? keptId = null;
            if (canonicalId is not null && node?.PreservedOrNull is { } content)
            {
                foreach (PreservedPayload payload in content)
                {
                    if (TableReader.TryParseStyleId(payload, out _) && payload.Text!.Contains(canonicalId, StringComparison.Ordinal))
                    {
                        keptId = payload;
                        break;
                    }
                }
            }

            // An inline style that was edited is written from the model in place of the element it was read from.
            TableStyle? inline = (_table.Style as InlineTableStyleReference)?.Style;
            bool writeInline = inline is { IsAsRead: false };
            TextWriteSupport.ChildGaps? gaps = CreateGaps(node, TableReader.PropertiesName, payload =>
            {
                if (writeInline && IsDrawingMl(payload, TableStyleName))
                {
                    return true;
                }

                if (!ReferenceEquals(payload, keptId) && IsReplacedStyle(payload, styleId))
                {
                    return true;
                }

                if (!choicesWritten && (IsDrawingMl(payload, TableStyleName) || IsDrawingMl(payload, TableStyleIdName)))
                {
                    styles.Add(payload);
                    return true;
                }

                return IsStaleChoice(payload);
            });
            if (_table.Background is { } background)
            {
                gaps?.BeforeChild();
                _ = FillWriter.Write(_writer, background, _owner._blipHost, _kept?.BackgroundDetails, Prefix);
                gaps?.ChildWritten();
            }

            if (_table.Effects is { } effects)
            {
                gaps?.BeforeChild();
                _ = effects is EffectDag dag
                    ? EffectDagMapping.Write(_writer, dag, _owner._blipHost)
                    : EffectListWriter.Write(_writer, effects as EffectList, _owner._blipHost, _kept?.EffectDetails, Prefix);
                gaps?.ChildWritten();
            }

            choicesWritten = true;
            foreach (PreservedPayload style in styles)
            {
                _ = _emitter.WritePayload(_writer.Writer, style);
            }

            if (canonicalId is not null && keptId is null)
            {
                _writer.StartElement(Prefix, TableStyleIdName);
                _writer.Writer.WriteString(canonicalId);
                _writer.EndElement();
            }

            if (writeInline)
            {
                TableStylesPartWriter.WriteStyle(_writer, TableStyleName, inline!, _owner._blipHost);
            }

            gaps?.Finish();
            WriteExtensions(node, TableReader.PropertiesName, ExtensionListHandler.Default);
            _writer.EndElement();
        }

        private void WriteOption(string attribute, bool value, TableOptionAttributes flag)
        {
            _writer.WriteBoolean(attribute, value, _kept is not null && (_kept.DeclaredOptions & flag) != 0 ? null : false);
        }

        // A preserved style element that the model has replaced: every one when the model writes an identifier; else an inline style that the table no longer
        // refers to, and an identifier that could be read and was taken away.
        private bool IsReplacedStyle(PreservedPayload payload, Guid? styleId)
        {
            bool inline = IsDrawingMl(payload, TableStyleName);
            if (!inline && !IsDrawingMl(payload, TableStyleIdName))
            {
                return false;
            }

            return styleId is not null
                || (_table.Style is NoTableStyle && (inline || TableReader.TryParseStyleId(payload, out _)));
        }

        // A fill or effect choice that stands beside the one that was read and whose value has changed since: the schema has room for one.
        private bool IsStaleChoice(PreservedPayload payload)
        {
            return IsDrawingMl(payload) && payload.LocalName switch
            {
                "noFill" or "solidFill" or "gradFill" or "blipFill" or "pattFill" or "grpFill" => !Equals(_table.Background, _kept?.ReadBackground),
                "effectLst" or EffectDagMapping.EffectDagName => !Equals(_table.Effects, _kept?.ReadEffects),
                _ => false,
            };
        }

        // ---- a:tblGrid (SR-TBL-006) ----

        private void WriteGrid()
        {
            TableElementNode? node = _kept?.Grid;
            _writer.StartElement(Prefix, TableReader.GridName);
            WriteAttributes(node);
            TextWriteSupport.ChildGaps? gaps = CreateGaps(node, TableReader.GridName);
            foreach (TableColumn column in _table.Columns)
            {
                gaps?.BeforeChild();
                _writer.StartElement(Prefix, TableReader.ColumnName, s_columnOrder);
                _writer.WriteCoordinate("w", column.Width, CoordinateType.PositiveCoordinate);
                WriteAttributes(column);
                CreateGaps(column, TableReader.ColumnName)?.Finish();
                WriteExtensions(column, TableReader.ColumnName, TableReader.ColumnExtensionHandler);
                _writer.EndElement();
                gaps?.ChildWritten();
            }

            gaps?.Finish();
            _writer.EndElement();
        }

        // ---- a:tr (SR-TBL-007) and a:tc (SR-TBL-008, SR-TBL-009) ----

        private void WriteRow(TableRow row)
        {
            _writer.StartElement(Prefix, TableReader.RowName, s_rowOrder);
            _writer.WriteCoordinate("h", row.Height, CoordinateType.PositiveCoordinate);
            WriteAttributes(row);
            TextWriteSupport.ChildGaps? gaps = CreateGaps(row, TableReader.RowName);
            foreach (TableCell cell in row.CellList)
            {
                gaps?.BeforeChild();
                WriteCell(cell);
                gaps?.ChildWritten();
            }

            gaps?.Finish();
            WriteExtensions(row, TableReader.RowName, TableReader.RowExtensionHandler);
            _writer.EndElement();
        }

        private void WriteCell(TableCell cell)
        {
            CellMergeState merge = cell.MergeState;
            CellMergeAttributes read = _kept?.GetExplicitMergeDefaults(cell) ?? CellMergeAttributes.None;
            _writer.StartElement(Prefix, TableReader.CellName, s_cellOrder);
            _writer.WriteInt32("rowSpan", merge.RowSpan, (read & CellMergeAttributes.RowSpan) != 0 ? null : 1);
            _writer.WriteInt32("gridSpan", merge.ColumnSpan, (read & CellMergeAttributes.ColumnSpan) != 0 ? null : 1);
            _writer.WriteBoolean("hMerge", merge.HorizontalContinuation, (read & CellMergeAttributes.HorizontalContinuation) != 0 ? null : false);
            _writer.WriteBoolean("vMerge", merge.VerticalContinuation, (read & CellMergeAttributes.VerticalContinuation) != 0 ? null : false);
            if (cell.CellId is { } id)
            {
                _writer.WriteAttribute("id", id);
            }

            WriteAttributes(cell);
            PreservedPayload? misplaced = null;
            TextWriteSupport.ChildGaps? gaps = CreateGaps(cell, TableReader.CellName, payload => misplaced is not null && payload.IsSameEntryAs(misplaced));
            if (_owner.TextBodies is { } textBodies && textBodies.HasTextBody(cell))
            {
                gaps?.BeforeChild();
                textBodies.Write(_services, cell);
                gaps?.ChildWritten();
            }
            else if (cell.PreservedTextBody is not { } body)
            {
                WriteEmptyTextBody();
            }
            else if (body.Anchor != PreservedAnchor.BeforeChild(0))
            {
                // The file had the a:tcPr in front of it; the schema has it behind.
                _ = _emitter.WritePayload(_writer.Writer, body);
                misplaced = body;
            }

            if (cell.FormatOrNull is { } format)
            {
                gaps?.BeforeChild();
                if (CellPropertiesMapping.Write(_writer, format, _owner._blipHost, _emitter))
                {
                    gaps?.ChildWritten();
                }
            }

            gaps?.Finish();
            WriteExtensions(cell, TableReader.CellName, ExtensionListHandler.Default);
            _writer.EndElement();
        }

        // FR-TBL-007: a body with one empty paragraph.
        private void WriteEmptyTextBody()
        {
            _writer.StartElement(Prefix, TableReader.TextBodyName);
            foreach (string child in s_emptyBodyChildren)
            {
                _writer.StartElement(Prefix, child);
                _writer.EndElement();
            }

            _writer.EndElement();
        }

        // ---- preserved content ----

        private void WriteAttributes(ModelNode? node)
        {
            if (node?.PreservedOrNull is { Count: > 0 })
            {
                _ = _emitter.WriteAttributes(_writer.Writer, node);
            }
        }

        // The walk over the gaps between the children of an element, or null when its node keeps nothing. A payload that isLeftOut selects is not written.
        private TextWriteSupport.ChildGaps? CreateGaps(ModelNode? node, string element, Func<PreservedPayload, bool>? isLeftOut = null)
        {
            return node?.PreservedOrNull is { Count: > 0 }
                ? new TextWriteSupport.ChildGaps(
                    _writer,
                    _emitter,
                    node,
                    payload => CellPropertiesMapping.IsReadAlternateContent(_writer, payload, element) || (isLeftOut is not null && isLeftOut(payload)))
                : null;
        }

        private void WriteExtensions(ModelNode? node, string parent, ExtensionListHandler handler)
        {
            if (node is null)
            {
                return;
            }

            ExtensionListLayout? layout = null;
            _ = _kept?.ExtensionLists.TryGetValue(node, out layout);
            IEnumerable<PreservedPayload> preserved = node.PreservedOrNull is { } content ? content : [];
            _ = handler.Write(_writer, Prefix, A, parent, node, preserved, layout, _emitter.WritePreserved);
        }

        private static bool Holds(ModelNode? node, string localName)
        {
            if (node?.PreservedOrNull is { } content)
            {
                foreach (PreservedPayload payload in content)
                {
                    if (IsDrawingMl(payload, localName))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        private static bool IsDrawingMl(PreservedPayload payload, string localName)
        {
            return IsDrawingMl(payload) && string.Equals(payload.LocalName, localName, StringComparison.Ordinal);
        }

        private static bool IsDrawingMl(PreservedPayload payload)
        {
            return payload is { Kind: PreservedKind.Element, NamespaceUri: { } namespaceUri }
                && string.Equals(OoxmlNamespaces.ToTransitional(namespaceUri), A, StringComparison.Ordinal);
        }
    }
}
