// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO;
using System.Runtime.CompilerServices;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Pptx.DrawingML;
using PowerSharp.Formats.Pptx.Preservation;
using PowerSharp.Formats.Pptx.Shapes;
using PowerSharp.Formats.Pptx.Text;
using PowerSharp.Formatting;
using PowerSharp.Packaging.Namespaces;
using PowerSharp.Packaging.Opc;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Values;
using PowerSharp.Shapes;
using PowerSharp.Tables;

namespace PowerSharp.Formats.Pptx.Tables;

/// <summary>Reads the <c>a:txBody</c> of a table cell into the text body of the cell: the reader that chapter 11 registers with <see cref="TableReader.TextBodyReader"/>.</summary>
/// <param name="services">The services of the shape-tree read.</param>
/// <param name="reader">The reader of the part, on the start tag of <c>a:txBody</c>.</param>
/// <param name="cell">The cell; the current frame of the recorder targets it.</param>
/// <returns><see langword="true"/> when the body was read; <see langword="false"/>, before anything was read, to have it kept as the preserved payload of the cell.</returns>
internal delegate bool CellTextBodyReader(ShapeReadServices services, PptxPartReader reader, TableCell cell);

/// <summary>The boolean attributes of <c>a:tblPr</c> whose presence <see cref="TablePreservation.DeclaredOptions"/> records.</summary>
[Flags]
internal enum TableOptionAttributes
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>rtl</c>.</summary>
    RightToLeft = 1,

    /// <summary><c>firstRow</c>.</summary>
    FirstRow = 2,

    /// <summary><c>firstCol</c>.</summary>
    FirstColumn = 4,

    /// <summary><c>lastRow</c>.</summary>
    LastRow = 8,

    /// <summary><c>lastCol</c>.</summary>
    LastColumn = 16,

    /// <summary><c>bandRow</c>.</summary>
    BandedRows = 32,

    /// <summary><c>bandCol</c>.</summary>
    BandedColumns = 64,
}

/// <summary>The merge attributes of <c>a:tc</c> that the file had at their default (<see cref="TablePreservation.GetExplicitMergeDefaults"/>).</summary>
[Flags]
internal enum CellMergeAttributes
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><c>rowSpan</c>.</summary>
    RowSpan = 1,

    /// <summary><c>gridSpan</c>.</summary>
    ColumnSpan = 2,

    /// <summary><c>hMerge</c>.</summary>
    HorizontalContinuation = 4,

    /// <summary><c>vMerge</c>.</summary>
    VerticalContinuation = 8,
}

/// <summary>
/// Holds the preserved content of an element of a table that has no model node of its own: <see cref="ModelNode.Preserved"/> of the <see cref="Table"/> belongs to its
/// <c>p:graphicFrame</c>. The node hangs under its table and the API does not show it.
/// </summary>
internal sealed class TableElementNode : ModelNode
{
    private readonly string _elementName;

    /// <summary>Initializes the node of one element.</summary>
    /// <param name="elementName">The local name of the element.</param>
    internal TableElementNode(string elementName)
    {
        _elementName = elementName;
    }

    /// <inheritdoc/>
    internal override string DiagnosticName => "a:" + _elementName;
}

/// <summary>
/// What <see cref="TableReader"/> kept of a table besides the values that the model holds (spec 13 section 5.1, SR-TBL-003, SR-TBL-004, FR-TBL-010).
/// <see cref="TableWriter"/> puts each part back into its element. It lives as long as its table. What a row, a column or a cell keeps is on the node itself, and the rest of an <c>a:tcPr</c> is
/// with <see cref="CellPropertiesMapping"/>.
/// </summary>
internal sealed class TablePreservation
{
    private static readonly ConditionalWeakTable<Table, TablePreservation> s_tables = [];

    private readonly Dictionary<ModelNode, ExtensionListLayout> _extensionLists = new(ReferenceEqualityComparer.Instance);
    private Dictionary<TableCell, CellMergeAttributes>? _mergeDefaults;

    private TablePreservation(Table table)
    {
        GraphicData = Create(table, "graphicData");
        TableElement = Create(table, TableReader.TableName);
        Properties = Create(table, TableReader.PropertiesName);
        Grid = Create(table, TableReader.GridName);
    }

    /// <summary>Gets the node with the unknown attributes and children of <c>a:graphicData</c>; the anchors count <c>a:tbl</c>.</summary>
    public TableElementNode GraphicData { get; }

    /// <summary>Gets the node with the unknown attributes and children of <c>a:tbl</c>; the anchors count the <c>a:tblPr</c>, the <c>a:tblGrid</c> and the rows that were read.</summary>
    public TableElementNode TableElement { get; }

    /// <summary>
    /// Gets the node with what <c>a:tblPr</c> keeps: its unknown attributes, children and extensions, and its <c>a:tableStyle</c> or <c>a:tableStyleId</c>.
    /// The anchors count the fill and the effects that were read.
    /// </summary>
    public TableElementNode Properties { get; }

    /// <summary>Gets the node with the unknown attributes and children of <c>a:tblGrid</c>; the anchors count the columns.</summary>
    public TableElementNode Grid { get; }

    /// <summary>Gets the four nodes, for the emitter to plan (<see cref="PreservedXmlEmitter.Plan(ModelNode)"/>).</summary>
    public ImmutableArray<TableElementNode> Nodes => [GraphicData, TableElement, Properties, Grid];

    /// <summary>Gets a value indicating whether the frame had an <c>a:tbl</c>; without one the table has no columns and rows.</summary>
    public bool HasTableElement { get; internal set; }

    /// <summary>Gets a value indicating whether the file had <c>a:tblPr</c>, which is optional.</summary>
    public bool HasProperties { get; internal set; }

    /// <summary>Gets a value indicating whether the file had <c>a:tblGrid</c> in front of the rows, where the schema requires it.</summary>
    public bool HasGrid { get; internal set; }

    /// <summary>Gets the attributes of <c>a:tblPr</c> that the file had, whatever their value, so that an explicit default is written back.</summary>
    public TableOptionAttributes DeclaredOptions { get; internal set; }

    /// <summary>Gets <see cref="Table.Background"/> as it was read, or <see langword="null"/> when the file had no fill that the model holds.</summary>
    public Fill? ReadBackground { get; internal set; }

    /// <summary>Gets <see cref="Table.Effects"/> as it was read, or <see langword="null"/> when the file had none.</summary>
    public EffectProperties? ReadEffects { get; internal set; }

    /// <summary>Gets the sum of the column widths as it was read, or <see langword="null"/> when the table had no columns; the writer compares it to see whether the grid was resized.</summary>
    public Length? ReadGridWidth { get; internal set; }

    /// <summary>Gets what the fill mapper kept beside <see cref="Table.Background"/>, or <see langword="null"/> when the file had no fill.</summary>
    public FillReadDetails? BackgroundDetails { get; internal set; }

    /// <summary>Gets what the effect mapper kept beside an <see cref="EffectList"/> in <see cref="Table.Effects"/>, or <see langword="null"/> when the file had none.</summary>
    public EffectListReadDetails? EffectDetails { get; internal set; }

    /// <summary>Gets the order of the extension lists of <see cref="Properties"/> and of the columns, rows and cells that had one.</summary>
    public IReadOnlyDictionary<ModelNode, ExtensionListLayout> ExtensionLists => _extensionLists;

    /// <summary>Gets what the read of a table kept.</summary>
    /// <param name="table">The table.</param>
    /// <param name="preservation">The parts, or <see langword="null"/> when the table was not read from a file.</param>
    /// <returns><see langword="true"/> when the table was read.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="table"/> is <see langword="null"/>.</exception>
    public static bool TryGet(Table table, [NotNullWhen(true)] out TablePreservation? preservation)
    {
        ArgumentNullException.ThrowIfNull(table);
        return s_tables.TryGetValue(table, out preservation);
    }

    /// <summary>Gets the merge attributes that the <c>a:tc</c> of a cell had although they held their default (<c>gridSpan="1"</c>, <c>hMerge="0"</c>), so that they are written back.</summary>
    /// <param name="cell">A cell of the table.</param>
    /// <returns>The attributes; none for a cell that was not read.</returns>
    public CellMergeAttributes GetExplicitMergeDefaults(TableCell cell)
    {
        ArgumentNullException.ThrowIfNull(cell);
        return _mergeDefaults is not null && _mergeDefaults.TryGetValue(cell, out CellMergeAttributes attributes) ? attributes : CellMergeAttributes.None;
    }

    internal void SetExplicitMergeDefaults(TableCell cell, CellMergeAttributes attributes)
    {
        if (attributes != CellMergeAttributes.None)
        {
            (_mergeDefaults ??= new Dictionary<TableCell, CellMergeAttributes>(ReferenceEqualityComparer.Instance))[cell] = attributes;
        }
    }

    internal static TablePreservation CreateFor(Table table)
    {
        var preservation = new TablePreservation(table);
        s_tables.Add(table, preservation);
        return preservation;
    }

    internal void SetExtensionList(ModelNode node, ExtensionListLayout layout)
    {
        _extensionLists[node] = layout;
    }

    private static TableElementNode Create(Table table, string elementName)
    {
        var node = new TableElementNode(elementName);
        node.AttachTo(table);
        return node;
    }
}

/// <summary>
/// Reads the table of a graphic frame, <c>a:graphicData/a:tbl</c>, into a <see cref="Table"/> (spec 13 section 5.1, SR-TBL-001 to SR-TBL-004, SR-TBL-006 to SR-TBL-008, FR-TBL-005,
/// FR-TBL-006, FR-TBL-007, FR-TBL-010, T13.01.04): the handler of the table URI in the <see cref="ShapeTreeSeams.GraphicData"/> of the shape-tree read.
/// </summary>
/// <remarks>
/// <para>
/// <b>Mapping.</b> <c>a:tblPr</c> gives <see cref="Table.Options"/>, <see cref="Table.Background"/> and <see cref="Table.Effects"/>; its table style gives <see cref="Table.Style"/>. <c>a:gridCol</c> gives a column with <c>w</c> and <c>a16:colId</c>, <c>a:tr</c> a row with <c>h</c> and <c>a16:rowId</c>, and <c>a:tc</c> a cell
/// with <c>id</c>, the spans and continuation flags, the text body and, through <see cref="CellPropertiesMapping"/>, the format. The text body goes to <see cref="TextBodyReader"/>;
/// without one, or when it declines, the element is <see cref="TableCell.PreservedTextBody"/>. A cell without <c>a:txBody</c> gets an empty body with one paragraph, and PS1307 is
/// reported once for the table; the body is a <see cref="TableCell.TextBody"/> when a <see cref="TextBodyReader"/> is registered (<see cref="CellTextBodyMapping"/>), else the preserved payload.
/// </para>
/// <para>
/// <b>Damaged tables.</b> Every row gets one cell for each column, as the model needs (section 6.1 step 1): a shorter row gets empty cells appended, and the <c>a:tc</c> elements beyond
/// the grid are kept verbatim on the row; PS1301 is reported once for the table. Once the rows are read, <see cref="TableGridRepair"/> repairs the spans and the continuation flags
/// (section 6.1 steps 2 and 3, PS1301 and PS1302). A span below 1 is clamped to 1 (PS0411). A width or height outside the range of the model is
/// clamped into it (PS0411), and one that is missing or not a coordinate is 0 (PS0410). A table whose <c>a:tblGrid</c> is missing or stands behind a row has no columns, so every cell
/// is an extra cell of its row and nothing is lost. A frame without <c>a:tbl</c> is a table without columns and rows, with PS0410.
/// </para>
/// <para>
/// <b>Preserved content.</b> Columns, rows and cells keep their unknown attributes, children and extensions themselves. Those of <c>a:graphicData</c>, <c>a:tbl</c>, <c>a:tblPr</c> and
/// <c>a:tblGrid</c> are on the nodes of <see cref="TablePreservation"/>, because the preserved content of the table belongs to the graphic frame. A second <c>a:tbl</c>,
/// <c>a:tblPr</c>, <c>a:tblGrid</c>, fill or effect choice, text body or cell format is kept verbatim in the same places.
/// </para>
/// <para>
/// <b>Limits.</b> <c>MaxTableRows</c>, <c>MaxTableColumns</c> and <c>MaxTableCells</c> of <see cref="ResourceLimits"/> bound the grid and are checked before each column and each row is made; a table without columns
/// or rows counts as if it had one, so the limit bounds the rows and the columns alone too. The load fails with the limit failure of chapter 05 (PS0511). The elements kept verbatim
/// count against the limit of preserved content.
/// </para>
/// <para>
/// <b>The frame.</b> The table takes over what the shape-tree reader read into the staging frame in front of <c>a:graphic</c>. What follows <c>a:graphic</c> in the
/// <c>p:graphicFrame</c>, its extension list above all, is still recorded on the staging frame after the handler returned: <see cref="CompleteFrames"/> moves it to the table and is
/// called once the tree was read. A reader serves one part, on one thread, with the blip host of that part.
/// </para>
/// </remarks>
internal sealed class TableReader
{
    /// <summary>The local name of the table element.</summary>
    internal const string TableName = "tbl";

    /// <summary>The local name of the table properties.</summary>
    internal const string PropertiesName = "tblPr";

    /// <summary>The local name of the table grid.</summary>
    internal const string GridName = "tblGrid";

    /// <summary>The URI of the <c>a:gridCol</c> extension of <c>a16:colId</c> ([MS-ODRAWXML] 2.10).</summary>
    internal const string ColumnIdUri = "{9D8B030D-6E8A-4147-A177-3AD203B41FA5}";

    /// <summary>The URI of the <c>a:tr</c> extension of <c>a16:rowId</c> ([MS-ODRAWXML] 2.10).</summary>
    internal const string RowIdUri = "{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}";

    /// <summary>The local name of an inline table style.</summary>
    internal const string StyleName = "tableStyle";

    /// <summary>The local name of the reference to a table style.</summary>
    internal const string StyleIdName = "tableStyleId";

    private const string A = PptxNames.DrawingMl;
    private const string A16 = "http://schemas.microsoft.com/office/drawing/2014/main";
    /// <summary>The local name of the element that holds the table in its graphic frame.</summary>
    internal const string GraphicDataName = "graphicData";

    /// <summary>The local name of a column of the grid.</summary>
    internal const string ColumnName = "gridCol";

    /// <summary>The local name of a row.</summary>
    internal const string RowName = "tr";

    /// <summary>The local name of a cell.</summary>
    internal const string CellName = "tc";

    /// <summary>The local name of the text body of a cell.</summary>
    internal const string TextBodyName = "txBody";

    private static readonly Func<string, string, bool> s_isKnownGraphicDataAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is "uri";
    private static readonly Func<string, string, bool> s_isKnownColumnAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is "w";
    private static readonly Func<string, string, bool> s_isKnownRowAttribute = static (namespaceUri, name) => namespaceUri.Length == 0 && name is "h";
    private static readonly Func<string, string, bool> s_noKnownAttributes = static (_, _) => false;

    private static readonly Func<string, string, bool> s_isKnownPropertiesAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "rtl" or "firstRow" or "firstCol" or "lastRow" or "lastCol" or "bandRow" or "bandCol";

    private static readonly Func<string, string, bool> s_isKnownCellAttribute =
        static (namespaceUri, name) => namespaceUri.Length == 0 && name is "rowSpan" or "gridSpan" or "hMerge" or "vMerge" or "id";

    // PS0410 is owned by chapter 04 and is not among the generated descriptors of this assembly; the value reader declares it the same way.
    private static readonly DiagnosticDescriptor s_missingValue = new(
        DiagnosticCode.Parse("PS0410", CultureInfo.InvariantCulture),
        "InvalidValue",
        DiagnosticSeverity.Warning,
        DiagnosticCategory.SourceCorruption,
        CompositeFormatTemplate.Parse("A value could not be parsed for its type, or a required value is missing; the default is used."),
        "ps0410");

    // The body of a cell that has none (FR-TBL-007): one empty paragraph. A payload is immutable, so the cells share it.
    private static readonly PreservedPayload s_emptyTextBody = CreateEmptyTextBody(A);
    private static readonly PreservedPayload s_emptyStrictTextBody = CreateEmptyTextBody(OoxmlNamespaces.DrawingMlStrict);

    private static readonly XmlReaderSettings s_payloadSettings = new() { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };

    private readonly NonVisualPropertiesReader? _nonVisual;
    private readonly ShapeTransformTable? _transforms;
    private readonly IBlipReadHost _blipHost;
    private readonly List<(UnknownGraphicFrame Staging, Table Table)> _frames = [];

    /// <summary>Initializes the reader of the tables of one part.</summary>
    /// <param name="blipHost">The relationships of the part and the image handles they lead to, which the picture fills of the table and its cells need.</param>
    /// <param name="nonVisual">
    /// The reader of the non-visual properties that is registered with the same seams, whose record of a frame moves to its table, or <see langword="null"/> when there is none.
    /// </param>
    /// <param name="transforms">
    /// The table of the transforms that the reader of <c>p:xfrm</c> fills, whose entry of a frame moves to its table, or <see langword="null"/> when there is none.
    /// </param>
    /// <exception cref="ArgumentNullException"><paramref name="blipHost"/> is <see langword="null"/>.</exception>
    public TableReader(IBlipReadHost blipHost, NonVisualPropertiesReader? nonVisual = null, ShapeTransformTable? transforms = null)
    {
        ArgumentNullException.ThrowIfNull(blipHost);
        _blipHost = blipHost;
        _nonVisual = nonVisual;
        _transforms = transforms;
    }

    // What became of a child element.
    private enum Outcome
    {
        // Nothing read it: it is kept verbatim.
        Unread,

        // It was read, but the anchors do not count it (an extension list).
        Read,

        // It was read into the model, so the anchors count it.
        Mapped,
    }

    /// <summary>Gets the handler over the extension table of <c>a:gridCol</c>, whose row reads and writes <see cref="TableColumn.ColumnId"/> (SR-TBL-006).</summary>
    internal static ExtensionListHandler ColumnExtensionHandler { get; } = new(new PptxExtensionTable(
        [
            CreateIdRow(
                ColumnName,
                ColumnIdUri,
                "a16:colId",
                static (context, reader, owner) => ((TableColumn)owner).ColumnId = ReadId(context, reader, "colId"),
                static (writer, owner) => TableWriter.WriteId(writer, "colId", ((TableColumn)owner).ColumnId),
                static owner => ((TableColumn)owner).ColumnId is not null),
        ]));

    /// <summary>Gets the handler over the extension table of <c>a:tr</c>, whose row reads and writes <see cref="TableRow.RowId"/> (SR-TBL-007).</summary>
    internal static ExtensionListHandler RowExtensionHandler { get; } = new(new PptxExtensionTable(
        [
            CreateIdRow(
                RowName,
                RowIdUri,
                "a16:rowId",
                static (context, reader, owner) => ((TableRow)owner).RowId = ReadId(context, reader, "rowId"),
                static (writer, owner) => TableWriter.WriteId(writer, "rowId", ((TableRow)owner).RowId),
                static owner => ((TableRow)owner).RowId is not null),
        ]));

    /// <summary>Gets or sets the reader of the text body of a cell, which chapter 11 owns, or <see langword="null"/> to keep every text body as a preserved payload.</summary>
    public CellTextBodyReader? TextBodyReader { get; set; }

    /// <summary>Registers this reader as the handler of the table URI.</summary>
    /// <param name="seams">The seams of the shape-tree read.</param>
    /// <exception cref="ArgumentNullException"><paramref name="seams"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">A handler is registered for the table URI already.</exception>
    public void Register(ShapeTreeSeams seams)
    {
        ArgumentNullException.ThrowIfNull(seams);
        _ = seams.GraphicData.Register(GraphicDataKind.Table, Read);
    }

    /// <summary>Reads the <c>a:graphicData</c> of a table frame: the handler that <see cref="Register"/> registers.</summary>
    /// <param name="services">The services of the shape-tree read.</param>
    /// <param name="reader">The reader, on the start tag of <c>a:graphicData</c>. On return it is on the end tag of the element.</param>
    /// <param name="staging">The frame with what was read in front of the graphic, which the table takes over.</param>
    /// <param name="uri">The URI of the graphic data.</param>
    /// <returns>The table, or <see langword="null"/>, before anything was read, for an empty <c>a:graphicData</c>, which stays an <see cref="UnknownGraphicFrame"/>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="ResourceLimitExceededException">The table has more cells than <c>MaxTableCells</c>.</exception>
    public GraphicFrame? Read(ShapeReadServices services, PptxPartReader reader, UnknownGraphicFrame staging, string uri)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(reader);
        ArgumentNullException.ThrowIfNull(staging);
        ArgumentNullException.ThrowIfNull(uri);
        _ = reader.MoveToElement();
        if (reader.IsEmptyElement)
        {
            return null;
        }

        var table = new Table(uri);
        TakeOver(staging, table, _nonVisual, _transforms);
        _frames.Add((staging, table));
        new Walk(this, services, reader, table).ReadGraphicData();
        return table;
    }

    /// <summary>
    /// Moves to each table what the shape-tree reader kept on its staging frame after the table was read: the extension list of <c>p:graphicFrame</c> and any other content behind
    /// <c>a:graphic</c>. Call it after <see cref="ShapeTreeReader.Read"/>; a second call does nothing.
    /// </summary>
    public void CompleteFrames()
    {
        foreach ((UnknownGraphicFrame staging, Table table) in _frames)
        {
            MovePreserved(staging, table);
        }

        _frames.Clear();
    }

    /// <summary>Reads the GUID of a preserved <c>a:tableStyleId</c> that holds nothing but a braced GUID.</summary>
    /// <param name="payload">The payload.</param>
    /// <param name="id">The GUID.</param>
    /// <returns><see langword="false"/> for any other payload and for an element with attributes or children.</returns>
    internal static bool TryParseStyleId(PreservedPayload payload, out Guid id)
    {
        id = default;
        if (payload is not { Kind: PreservedKind.Element, LocalName: StyleIdName, Text: { } xml })
        {
            return false;
        }

        try
        {
            using var text = new StringReader(xml);
            using var reader = XmlReader.Create(text, s_payloadSettings);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return false;
            }

            while (reader.MoveToNextAttribute())
            {
                if (reader.Prefix != "xmlns" && reader.Name != "xmlns")
                {
                    return false;
                }
            }

            _ = reader.MoveToElement();
            return !reader.IsEmptyElement && Guid.TryParseExact(reader.ReadElementContentAsString().Trim(), "B", out id);
        }
        catch (XmlException)
        {
            // Not readable on its own, or with a child element: it stays preserved.
            return false;
        }
    }

    // The state of the staging frame: the non-visual properties, the customer data, bwMode, the transform and the payloads, with what the readers of those keep beside the model.
    internal static void TakeOver(Shape staging, Shape table, NonVisualPropertiesReader? nonVisual, ShapeTransformTable? transforms)
    {
        if (staging.HasId)
        {
            table.SetIdFromFile(staging.Id);
        }

        table.Name = staging.Name;
        table.AltText = staging.AltText;
        table.AltTextTitle = staging.AltTextTitle;
        table.IsHidden = staging.IsHidden;
        table.IsPhoto = staging.IsPhoto;
        table.IsUserDrawn = staging.IsUserDrawn;
        table.DeclaredDecorative = staging.DeclaredDecorative;
        table.CreationId = staging.CreationId;
        table.Locks = staging.Locks;
        table.Placeholder = staging.Placeholder;
        table.CopyHyperlinksFrom(staging);
        table.TakeCustomDataFrom(staging);
        if (staging.BlackWhiteModeToken is { } token)
        {
            table.SetBlackWhiteModeFromToken(token);
        }

        nonVisual?.TransferPreservation(staging, table);
        transforms?.Transfer(staging, table);
        MovePreserved(staging, table);
    }

    internal static void MovePreserved(Shape staging, Shape table)
    {
        if (staging.PreservedOrNull is not { Count: > 0 } content)
        {
            return;
        }

        foreach (PreservedPayload payload in content.SnapshotPayloads())
        {
            table.Preserved.Add(payload);
        }

        content.Clear();
    }

    private static PreservedPayload CreateEmptyTextBody(string namespaceUri)
    {
        return PreservedPayload.CreateXml(
            PreservedFormat.Ooxml,
            PreservedKind.Element,
            PreservedAnchor.BeforeChild(0),
            namespaceUri,
            TextBodyName,
            "<a:txBody xmlns:a=\"" + namespaceUri + "\"><a:bodyPr/><a:lstStyle/><a:p/></a:txBody>",
            "a");
    }

    private static PptxExtensionRow CreateIdRow(
        string parent,
        string uri,
        string element,
        PptxExtensionReadHandler read,
        PptxExtensionWriteHandler write,
        PptxExtensionPresence isPresent)
    {
        return new PptxExtensionRow([new PptxExtensionParent(A, parent)], uri, element, A16, PptxExtensionStatus.Confirmed, "[MS-ODRAWXML] 2.10", [13], read, write, isPresent);
    }

    // a16:colId@val or a16:rowId@val (xsd:unsignedInt) of the extension that the reader is on; null with PS0410 when it has none.
    private static uint? ReadId(PptxReadContext context, PptxPartReader reader, string element)
    {
        uint? id = null;
        if (!reader.IsEmptyElement)
        {
            int depth = reader.Depth;
            while (FillReader.NextChild(reader, depth))
            {
                int childDepth = reader.Depth;
                if (id is null
                    && string.Equals(reader.NamespaceURI, A16, StringComparison.Ordinal)
                    && string.Equals(reader.LocalName, element, StringComparison.Ordinal)
                    && new PptxValueReader(context, reader).TryReadInteger("val", 0, uint.MaxValue, out long value, required: true))
                {
                    id = (uint)value;
                }

                TextReadSupport.FinishChild(reader, childDepth);
            }
        }

        return id;
    }

    // The read of one table.
    private sealed class Walk
    {
        private readonly TableReader _owner;
        private readonly ShapeReadServices _services;
        private readonly PptxReadContext _context;
        private readonly PreservedXmlRecorder _recorder;
        private readonly PptxPartReader _reader;
        private readonly PptxValueReader _values;
        private readonly Table _table;
        private readonly TablePreservation _kept;
        private readonly string _key;

        public Walk(TableReader owner, ShapeReadServices services, PptxPartReader reader, Table table)
        {
            _owner = owner;
            _services = services;
            _context = services.Context;
            _recorder = services.Recorder;
            _reader = reader;
            _values = new PptxValueReader(_context, reader);
            _table = table;
            _kept = TablePreservation.CreateFor(table);

            // The codes of this chapter are reported once for a table.
            _key = string.Create(CultureInfo.InvariantCulture, $"tbl:{reader.PartName}:{reader.LineNumber}:{reader.LinePosition}");
        }

        private PreservedPayload EmptyTextBody => _context.Conformance == ConformanceClass.Strict ? s_emptyStrictTextBody : s_emptyTextBody;

        public void ReadGraphicData()
        {
            DiagnosticLocation location = _reader.CurrentLocation();
            int depth = _reader.Depth;
            var parent = new TextReadSupport.ParentElement(A, GraphicDataName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(_kept.GraphicData, tracker.Map);
            _ = _recorder.RecordUnknownAttributes(s_isKnownGraphicDataAttribute);
            for (int index = 0; FillReader.NextChild(_reader, depth); index++)
            {
                int childDepth = _reader.Depth;
                Outcome outcome = Outcome.Unread;
                if (!_kept.HasTableElement && TextReadSupport.IsDrawingMl(_reader, TableName))
                {
                    _kept.HasTableElement = true;
                    ReadTable();
                    outcome = Outcome.Mapped;
                }

                EndChild(parent, tracker, index, childDepth, outcome);
            }

            if (!_kept.HasTableElement)
            {
                _context.Scope.Diagnostics.Report(s_missingValue, location, default, "graphicData:tbl");
            }
        }

        // a:tbl: a:tblPr, a:tblGrid, a:tr (SR-TBL-002).
        private void ReadTable()
        {
            DiagnosticLocation location = _reader.CurrentLocation();
            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            var parent = new TextReadSupport.ParentElement(A, TableName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(_kept.TableElement, tracker.Map);
            _ = _recorder.RecordUnknownAttributes(s_noKnownAttributes);
            for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
            {
                int childDepth = _reader.Depth;
                Outcome outcome = Outcome.Unread;
                if (TextReadSupport.IsDrawingMl(_reader, RowName))
                {
                    ReadRow();
                    outcome = Outcome.Mapped;
                }
                else if (!_kept.HasProperties && TextReadSupport.IsDrawingMl(_reader, PropertiesName))
                {
                    _kept.HasProperties = true;
                    ReadProperties();
                    outcome = Outcome.Mapped;
                }
                else if (!_kept.HasGrid && _table.Rows.Count == 0 && TextReadSupport.IsDrawingMl(_reader, GridName))
                {
                    _kept.HasGrid = true;
                    ReadGrid();
                    outcome = Outcome.Mapped;
                }

                EndChild(parent, tracker, index, childDepth, outcome);
            }

            _kept.ReadGridWidth = TableWriter.GetGridWidth(_table);
            _ = TableGridRepair.RepairMerges(_table, _context.Scope.Diagnostics, location, _key);
            _table.MarkLayoutClean();
        }

        // a:tblPr (SR-TBL-003, SR-TBL-004).
        private void ReadProperties()
        {
            _table.Options = new TableOptions(
                FirstRow: ReadOption("firstRow", TableOptionAttributes.FirstRow),
                FirstColumn: ReadOption("firstCol", TableOptionAttributes.FirstColumn),
                LastRow: ReadOption("lastRow", TableOptionAttributes.LastRow),
                LastColumn: ReadOption("lastCol", TableOptionAttributes.LastColumn),
                BandedRows: ReadOption("bandRow", TableOptionAttributes.BandedRows),
                BandedColumns: ReadOption("bandCol", TableOptionAttributes.BandedColumns),
                RightToLeft: ReadOption("rtl", TableOptionAttributes.RightToLeft));

            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            TableElementNode node = _kept.Properties;
            var parent = new TextReadSupport.ParentElement(A, PropertiesName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(node, tracker.Map);
            _ = _recorder.RecordUnknownAttributes(s_isKnownPropertiesAttribute);
            for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
            {
                int childDepth = _reader.Depth;
                Outcome outcome = Outcome.Unread;
                if (TextReadSupport.IsDrawingMl(_reader, "solidFill") && _reader.IsEmptyElement)
                {
                    // Not a SolidFill, which needs a color: the element is kept, as in a:tcPr.
                    _context.Scope.Diagnostics.Report(s_missingValue, _reader.CurrentLocation(), default, "tblPr:fill");
                }
                else if (_kept.BackgroundDetails is null && FillReader.IsFillChoice(_reader))
                {
                    FillReadResult fill = FillReader.Read(_context, _reader, _owner._blipHost);
                    _kept.BackgroundDetails = fill.Details;
                    _kept.ReadBackground = _table.Background = fill.Fill;
                    outcome = fill.Fill is null ? Outcome.Read : Outcome.Mapped;
                }
                else if (_table.Effects is null && EffectListReader.IsEffectList(_reader))
                {
                    EffectListReadResult effects = EffectListReader.Read(_context, _reader, _owner._blipHost);
                    _kept.EffectDetails = effects.Details;
                    _kept.ReadEffects = _table.Effects = effects.List;
                    outcome = Outcome.Mapped;
                }
                else if (_table.Effects is null && EffectDagMapping.IsEffectDag(_reader))
                {
                    _kept.ReadEffects = _table.Effects = EffectDagMapping.Read(_context, _reader, _owner._blipHost);
                    outcome = Outcome.Mapped;
                }
                else if (TryReadExtensions(node, PropertiesName, ExtensionListHandler.Default))
                {
                    outcome = Outcome.Read;
                }

                EndChild(parent, tracker, index, childDepth, outcome);
            }

            ReadStyle(node);
        }

        // a:tableStyleId or a:tableStyle (SR-TBL-004, SR-TBL-005, SR-TBL-037). Both stay preserved: the writer drops the payload that the model no longer matches.
        private void ReadStyle(TableElementNode node)
        {
            if (node.PreservedOrNull is not { } content)
            {
                return;
            }

            foreach (PreservedPayload payload in content)
            {
                if (TryParseStyleId(payload, out Guid id))
                {
                    _table.ReadStyle(BuiltInTableStyleIds.TryFind(id, out BuiltInTableStyle style) ? new BuiltInTableStyleReference(style) : new TableStyleIdReference(id));
                    return;
                }

                if (payload.LocalName == StyleName && payload.Kind == PreservedKind.Element)
                {
                    _table.ReadStyle(new InlineTableStyleReference(TableStylesPartReader.ReadStyle(_context, payload.Text!, _owner._blipHost)));
                    return;
                }
            }
        }

        private bool ReadOption(string attribute, TableOptionAttributes flag)
        {
            if (!_values.TryReadBoolean(attribute, out bool value))
            {
                return false;
            }

            _kept.DeclaredOptions |= flag;
            return value;
        }

        // a:tblGrid: a:gridCol (SR-TBL-006).
        private void ReadGrid()
        {
            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            var parent = new TextReadSupport.ParentElement(A, GridName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(_kept.Grid, tracker.Map);
            _ = _recorder.RecordUnknownAttributes(s_noKnownAttributes);
            for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
            {
                int childDepth = _reader.Depth;
                Outcome outcome = Outcome.Unread;
                if (TextReadSupport.IsDrawingMl(_reader, ColumnName))
                {
                    CheckCells(_table.Columns.Count + 1L, 1);
                    var column = new TableColumn(ReadSize("w"));
                    ReadColumnContent(column);
                    _table.Columns.AttachLastForRead(column);
                    outcome = Outcome.Mapped;
                }

                EndChild(parent, tracker, index, childDepth, outcome);
            }
        }

        // The attributes besides w and the extension list of a:gridCol.
        private void ReadColumnContent(TableColumn column)
        {
            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            var parent = new TextReadSupport.ParentElement(A, ColumnName);
            var tracker = new TextReadSupport.ChildTracker();
            using PreservedXmlRecorder.FrameScope frame = _recorder.Enter(column, tracker.Map);
            _ = _recorder.RecordUnknownAttributes(s_isKnownColumnAttribute);
            for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
            {
                int childDepth = _reader.Depth;
                Outcome outcome = TryReadExtensions(column, ColumnName, ColumnExtensionHandler) ? Outcome.Read : Outcome.Unread;
                EndChild(parent, tracker, index, childDepth, outcome);
            }
        }

        // a:tr: h; a:tc, a:extLst (SR-TBL-007), with one cell for each column (section 6.1 step 1).
        private void ReadRow()
        {
            int columns = _table.Columns.Count;
            CheckCells(columns, _table.Rows.Count + 1L);
            DiagnosticLocation location = _reader.CurrentLocation();
            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            var row = new TableRow(ReadSize("h"));
            var parent = new TextReadSupport.ParentElement(A, RowName);
            var tracker = new TextReadSupport.ChildTracker();
            bool hasExtraCells = false;
            using (_recorder.Enter(row, tracker.Map))
            {
                _ = _recorder.RecordUnknownAttributes(s_isKnownRowAttribute);
                for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
                {
                    int childDepth = _reader.Depth;
                    Outcome outcome = Outcome.Unread;
                    if (TextReadSupport.IsDrawingMl(_reader, CellName))
                    {
                        if (row.CellList.Count < columns)
                        {
                            row.CellList.AttachLastForRead(ReadCell());
                            outcome = Outcome.Mapped;
                        }
                        else
                        {
                            hasExtraCells = true;
                        }
                    }
                    else if (TryReadExtensions(row, RowName, RowExtensionHandler))
                    {
                        outcome = Outcome.Read;
                    }

                    EndChild(parent, tracker, index, childDepth, outcome);
                }
            }

            if (hasExtraCells || row.CellList.Count < columns)
            {
                _context.Scope.Diagnostics.Report(DiagnosticDescriptors.GridInconsistencyRepaired, location, default, "PS1301:" + _key);
            }

            while (row.CellList.Count < columns)
            {
                row.CellList.AttachLastForRead(NewEmptyCell());
            }

            _table.Rows.AttachLastForRead(row);
        }

        // a:tc: rowSpan, gridSpan, hMerge, vMerge, id; a:txBody, a:tcPr, a:extLst (SR-TBL-008).
        private TableCell ReadCell()
        {
            DiagnosticLocation location = _reader.CurrentLocation();
            int depth = _reader.Depth;
            bool isEmpty = _reader.IsEmptyElement;
            var cell = new TableCell { CellId = _reader.GetAttribute("id") };
            CellMergeAttributes defaults = CellMergeAttributes.None;
            _ = cell.SetMergeState(new CellMergeState(
                ReadSpan("rowSpan", CellMergeAttributes.RowSpan, ref defaults),
                ReadSpan("gridSpan", CellMergeAttributes.ColumnSpan, ref defaults),
                ReadFlag("hMerge", CellMergeAttributes.HorizontalContinuation, ref defaults),
                ReadFlag("vMerge", CellMergeAttributes.VerticalContinuation, ref defaults)));
            _kept.SetExplicitMergeDefaults(cell, defaults);

            var parent = new TextReadSupport.ParentElement(A, CellName);
            var tracker = new TextReadSupport.ChildTracker();
            bool hasTextBody = false;
            bool hasFormat = false;
            using (_recorder.Enter(cell, tracker.Map))
            {
                _ = _recorder.RecordUnknownAttributes(s_isKnownCellAttribute);
                for (int index = 0; !isEmpty && FillReader.NextChild(_reader, depth); index++)
                {
                    int childDepth = _reader.Depth;
                    Outcome outcome = Outcome.Unread;
                    if (!hasTextBody && TextReadSupport.IsDrawingMl(_reader, TextBodyName))
                    {
                        // A body that nobody reads is kept verbatim and is then the PreservedTextBody of the cell.
                        hasTextBody = true;
                        outcome = _owner.TextBodyReader is { } readTextBody && readTextBody(_services, _reader, cell) ? Outcome.Mapped : Outcome.Unread;
                    }
                    else if (!hasFormat && TextReadSupport.IsDrawingMl(_reader, CellPropertiesMapping.ElementName))
                    {
                        hasFormat = true;
                        CellPropertiesMapping.Read(_context, _reader, cell.Format, _owner._blipHost, _recorder);
                        outcome = Outcome.Mapped;
                    }
                    else if (TryReadExtensions(cell, CellName, ExtensionListHandler.Default))
                    {
                        outcome = Outcome.Read;
                    }

                    EndChild(parent, tracker, index, childDepth, outcome);
                }
            }

            if (!hasTextBody)
            {
                GiveEmptyTextBody(cell);
                _context.Scope.Diagnostics.Report(DiagnosticDescriptors.CellWithoutTextBody, location, default, "PS1307:" + _key);
            }

            return cell;
        }

        // FR-TBL-007: the body of a cell that has none is one empty paragraph, in the model when a text-body reader is registered, else as the preserved payload.
        private void GiveEmptyTextBody(TableCell cell)
        {
            if (_owner.TextBodyReader is null)
            {
                cell.PreservedTextBody = EmptyTextBody;
            }
            else
            {
                CellTextBodyMapping.CreateEmpty(cell);
            }
        }

        private TableCell NewEmptyCell()
        {
            var cell = new TableCell();
            GiveEmptyTextBody(cell);
            return cell;
        }

        // Reads the child that the reader is on when it is the first a:extLst of the node.
        private bool TryReadExtensions(ModelNode node, string parentName, ExtensionListHandler handler)
        {
            if (!TextReadSupport.IsDrawingMl(_reader, PptxNames.ExtLst) || _kept.ExtensionLists.ContainsKey(node))
            {
                return false;
            }

            _kept.SetExtensionList(node, handler.Read(_context, _reader, _recorder, A, parentName, node));
            return true;
        }

        private void EndChild(TextReadSupport.ParentElement parent, TextReadSupport.ChildTracker tracker, int index, int childDepth, Outcome outcome)
        {
            if (outcome == Outcome.Unread)
            {
                TextReadSupport.Preserve(_recorder, _reader, parent, index);
            }
            else if (outcome == Outcome.Mapped)
            {
                tracker.Add(index);
            }

            TextReadSupport.FinishChild(_reader, childDepth);
        }

        // The width of a column or the height of a row: what the model refuses is clamped into its range, and a missing value is 0.
        private Length ReadSize(string attribute)
        {
            return _values.TryReadCoordinate(attribute, CoordinateType.PositiveCoordinate, out Length value, required: true) ? value : Length.Zero;
        }

        // A span of the cell, 1 when it has none; an attribute that says 1 is noted in the defaults, to be written back.
        private int ReadSpan(string attribute, CellMergeAttributes flag, ref CellMergeAttributes defaults)
        {
            if (!_values.TryReadInteger(attribute, 1, int.MaxValue, out long value))
            {
                return 1;
            }

            defaults |= value == 1 ? flag : CellMergeAttributes.None;
            return (int)value;
        }

        // A continuation flag of the cell, false when it has none; an attribute that says false is noted in the defaults, to be written back.
        private bool ReadFlag(string attribute, CellMergeAttributes flag, ref CellMergeAttributes defaults)
        {
            if (!_values.TryReadBoolean(attribute, out bool value))
            {
                return false;
            }

            defaults |= value ? CellMergeAttributes.None : flag;
            return value;
        }

        // Called before a column or row is made: the cells of the table with it, where no columns or no rows count as one.
        private void CheckCells(long columns, long rows)
        {
            _ = _context.Scope.Budget.Check(LimitIds.MaxTableRows, rows, _reader.CurrentLocation());
            _ = _context.Scope.Budget.Check(LimitIds.MaxTableColumns, columns, _reader.CurrentLocation());
            _ = _context.Scope.Budget.Check(LimitIds.MaxTableCells, Math.Max(columns, 1) * Math.Max(rows, 1), _reader.CurrentLocation());
        }
    }
}
