# 13. Tables

Status: Draft 0.1 · Area code: TBL · Epic: [E13](../backlog/E13-tables.md) · Depends on: [01](01-architecture.md), [03](03-display-list.md), [07](07-document-model.md), [08](08-themes-styles.md), [09](09-shapes-geometry.md), [10](10-fill-line-effects-3d.md), [11](11-text-model.md), [12](12-fonts-text-layout.md), [21](21-pptx-io.md), [24](24-scene-construction.md), [38](38-ai-agent-interface.md)

## 1. Scope

In scope:

- Tables as graphic frames (`p:graphicFrame` with `a:tbl`): table properties (`a:tblPr` flags `firstRow`, `firstCol`, `lastRow`, `lastCol`, `bandRow`, `bandCol`, `rtl`; table-level fill and effects; style reference `a:tableStyleId` or inline `a:tableStyle`), grid columns, rows, cells, horizontal and vertical merges (`gridSpan`, `rowSpan`, `hMerge`, `vMerge`), and Office row and column identifiers.
- Cell properties (`a:tcPr`): margins, anchor, anchor centring, vertical text, horizontal overflow, the six borders including both diagonals, cell 3D, and fills. Cell text bodies are owned by [11](11-text-model.md).
- The table styles part (`tableStyles.xml`) with its default style, custom styles, and the 74 built-in table styles of PowerPoint (definitions authored by the PowerSharp team from PowerPoint-created reference files), plus the `None` and custom cases of the inventoried preset vocabulary (76 values).
- Style-region classification, region precedence, banding, effective cell formatting (fill, borders, margins and the table-style text contribution), and border conflict rules between neighbouring cells and merged areas.
- Editing: create tables, set cell content, insert and delete rows and columns, merge and split cells, distribute rows and columns, bulk text formatting, with formatting propagation rules.
- Layout: column widths, row-height growth with content, frame size, right-to-left tables, and (Enhancement) auto-layout that fits columns to text and shrinks text to bounds.
- Rendering rules for table backgrounds, cell fills, borders, diagonals, cell text placement, clipping, table effects and cell 3D.
- The table AI surface: operations, `DeckView` fields and lint rules.

Out of scope:

- Text bodies, paragraphs and runs inside cells, and the text inheritance chain: [11](11-text-model.md); text layout: [12](12-fonts-text-layout.md).
- Fill, line, effect and 3D records: [10](10-fill-line-effects-3d.md); theme style matrix lookups for table-style references: [08](08-themes-styles.md).
- Graphic-frame shell (identity, transform, locks): [09](09-shapes-geometry.md).
- Chart data tables: [16](16-charts-model-data.md); Excel range import: [31](31-import.md).
- PPT and ODP table mappings: [22](22-ppt-binary-io.md), [23](23-odp-io.md).
- Automatic header repair and RTL mirroring of whole slides: chapter 40.

## 2. Normative references

Per [ADR-0008](adr/0008-latest-standards-policy.md) the newest edition or revision is normative; `docs/standards/README.md` records the revision used.

| Reference | Used for |
|---|---|
| ECMA-376-1:2016, DrawingML tables | `a:tbl`, `a:tblPr`, `a:tblGrid`, `a:gridCol`, `a:tr`, `a:tc`, `a:tcPr`, `a:lnL`, `a:lnR`, `a:lnT`, `a:lnB`, `a:lnTlToBr`, `a:lnBlToTr`, `a:cell3D`, `a:tableStyleId`, `a:tableStyle`; simple types `ST_TextAnchoringType`, `ST_TextVerticalType`, `ST_TextHorzOverflowType`, `ST_Guid` |
| ECMA-376-1:2016, DrawingML table styles | `a:tblStyleLst`, `a:tblStyle`, `a:tblBg`, `a:wholeTbl`, `a:band1H`, `a:band2H`, `a:band1V`, `a:band2V`, `a:firstRow`, `a:lastRow`, `a:firstCol`, `a:lastCol`, `a:nwCell`, `a:neCell`, `a:swCell`, `a:seCell`, `a:tcTxStyle`, `a:tcStyle`, `a:tcBdr` (`a:left`, `a:right`, `a:top`, `a:bottom`, `a:insideH`, `a:insideV`, `a:tl2br`, `a:tr2bl`), `a:fillRef`, `a:lnRef`, `a:effectRef`, `a:fontRef`; `ST_OnOffStyleType` |
| ECMA-376-1:2016, PresentationML | Table styles part (content type `application/vnd.openxmlformats-officedocument.presentationml.tableStyles+xml`, relationship type `http://schemas.openxmlformats.org/officeDocument/2006/relationships/tableStyles`), `p:graphicFrame` |
| [MS-OI29500], latest revision | PowerPoint behaviour for tables (row growth, style application, required table styles part) |
| [MS-OE376], latest revision, Part 4 section 5.1.6.10 | GUIDs of the 74 built-in table styles |
| [MS-ODRAWXML], latest revision | `a16:colId` and `a16:rowId` extensions on grid columns and rows |
| WCAG 2.2 §1.3.1 | Table structure and header rows |

## 3. Concepts and model

### 3.1 Terms

| Term | Meaning |
|---|---|
| Grid | The table's columns (`a:gridCol`) and rows (`a:tr`); every row holds one `a:tc` per grid column. |
| Merge area | A rectangle of grid cells shown as one cell: its origin (top-left) carries `gridSpan` and `rowSpan`; the other cells are continuations (`hMerge`, `vMerge`). |
| Region | A style part's area: whole table, odd and even row bands, odd and even column bands, first and last row, first and last column, and the four corner cells. |
| Effective row height | The declared minimum row height grown to fit the row's content. |
| Table frame | The graphic frame that holds the table; its extent follows the grid and effective heights. |

### 3.2 Units and invariants

- Widths, heights and margins are `Length` (EMU). Column widths and row heights are non-negative.
- Every row has exactly as many cells as the grid has columns (repaired on read, section 6.1).
- Merge areas are rectangles that do not overlap; inside an area the origin is the top-left cell, cells in the origin's row are horizontal continuations, cells in the origin's column are vertical continuations, and the remaining cells are both.
- Row and column indexes are zero-based in the logical (left-to-right) order; right-to-left tables reverse only the visual order.

### 3.3 Model (C# sketch)

```csharp
namespace PowerSharp.Tables;

public sealed class Table : GraphicFrame                          // graphicData uri …/drawingml/2006/table
{
    public TableColumnCollection Columns { get; }
    public TableRowCollection Rows { get; }
    public TableCell this[int row, int column] { get; }           // grid cell, possibly a continuation
    public TableOptions Options { get; set; }                     // tblPr flags
    public TableStyleReference Style { get; set; }                // tableStyleId, inline tableStyle or none
    public Fill? Background { get; set; }                         // tblPr fill
    public EffectProperties? Effects { get; set; }                // tblPr effects
    public TableRange? GetMergeArea(int row, int column);
    public TableCell MergeCells(TableRange range, MergeOptions? options = null);
    public IReadOnlyList<TableCell> SplitCell(int row, int column, int columns, int rows);
    public IReadOnlyList<TableCell> SplitCellAt(int row, int column, Length? offsetX, Length? offsetY);
    public IReadOnlyList<TableCell> UnmergeCells(int row, int column);
    public IReadOnlyList<TableRow> InsertRows(int index, int count, FormatSource source = FormatSource.Before);
    public IReadOnlyList<TableColumn> InsertColumns(int index, int count, FormatSource source = FormatSource.Before, bool keepTableWidth = true);
    public void DeleteRows(int index, int count, DeleteOptions? options = null);
    public void DeleteColumns(int index, int count, DeleteOptions? options = null);
    public void DistributeColumns(int first, int count);
    public void DistributeRows(int first, int count);
    public void ApplyTextFormat(TableRange range, RunProperties? run = null, ParagraphProperties? paragraph = null,
        TextBodyProperties? body = null);                         // types from chapter 11
    public EffectiveCellFormat GetEffectiveCellFormat(int row, int column);
    public EffectiveRegionFormat GetEffectiveRegionFormat(TableRegion region, int index = 0);
    public EffectiveTableFormat GetEffectiveTableFormat();
}

public readonly record struct TableOptions(bool FirstRow, bool FirstColumn, bool LastRow, bool LastColumn,
    bool BandedRows, bool BandedColumns, bool RightToLeft);
public readonly record struct TableRange(int Row, int Column, int RowSpan, int ColumnSpan);
public enum FormatSource { Before, After, None }

public sealed class TableColumn : ModelNode
{
    public int Index { get; }
    public Length Width { get; set; }
    public uint? ColumnId { get; }                                // a16:colId
    public IReadOnlyList<TableCell> Cells { get; }
}
public sealed class TableRow : ModelNode
{
    public int Index { get; }
    public Length Height { get; set; }                            // declared minimum height
    public uint? RowId { get; }                                   // a16:rowId
    public IReadOnlyList<TableCell> Cells { get; }
}
public sealed class TableCell : ModelNode
{
    public int RowIndex { get; }
    public int ColumnIndex { get; }
    public int RowSpan { get; }                                   // origins only, else 1
    public int ColumnSpan { get; }
    public bool IsHorizontalContinuation { get; }                 // hMerge
    public bool IsVerticalContinuation { get; }                   // vMerge
    public bool IsMergeOrigin { get; }
    public TableCell MergeOrigin { get; }
    public string? CellId { get; }                                // tc@id
    public TextBody TextBody { get; }                             // chapter 11
    public CellFormat Format { get; }
}
public sealed class CellFormat : ModelNode                        // a:tcPr (declared)
{
    public Length? MarginLeft { get; set; }
    public Length? MarginRight { get; set; }
    public Length? MarginTop { get; set; }
    public Length? MarginBottom { get; set; }
    public TextAnchor? Anchor { get; set; }                       // chapter 11 enumeration
    public bool? AnchorCenter { get; set; }
    public TextVerticalType? Vertical { get; set; }               // chapter 11 enumeration
    public HorizontalOverflow? HorizontalOverflow { get; set; }   // Clip, Overflow
    public LineProperties? BorderLeft { get; set; }
    public LineProperties? BorderRight { get; set; }
    public LineProperties? BorderTop { get; set; }
    public LineProperties? BorderBottom { get; set; }
    public LineProperties? BorderDiagonalDown { get; set; }       // lnTlToBr
    public LineProperties? BorderDiagonalUp { get; set; }         // lnBlToTr
    public Fill? Fill { get; set; }
    public Cell3D? Cell3D { get; set; }
}
public sealed record Cell3D(Bevel3D? Bevel, LightRig3D? LightRig, PresetMaterial? Material);

public abstract record TableStyleReference;
public sealed record NoTableStyle : TableStyleReference;
public sealed record BuiltInTableStyleReference(BuiltInTableStyle Style) : TableStyleReference;
public sealed record TableStyleIdReference(Guid StyleId) : TableStyleReference;      // style in the table styles part
public sealed record InlineTableStyleReference(TableStyle Style) : TableStyleReference;

public enum BuiltInTableStyle                                     // 74 PowerPoint built-in styles
{
    NoStyleNoGrid, NoStyleTableGrid,
    ThemedStyle1Accent1, ThemedStyle1Accent2, ThemedStyle1Accent3, ThemedStyle1Accent4, ThemedStyle1Accent5, ThemedStyle1Accent6,
    ThemedStyle2Accent1, ThemedStyle2Accent2, ThemedStyle2Accent3, ThemedStyle2Accent4, ThemedStyle2Accent5, ThemedStyle2Accent6,
    LightStyle1, LightStyle1Accent1, /* … Accent6 */ LightStyle2, /* … */ LightStyle3, /* … */
    MediumStyle1, /* … */ MediumStyle2, /* … */ MediumStyle3, /* … */ MediumStyle4, /* … */
    DarkStyle1, /* … Accent6 */ DarkStyle2, DarkStyle2Accent1Accent2, DarkStyle2Accent3Accent4, DarkStyle2Accent5Accent6,
}

public sealed class TableStyleCollection : IReadOnlyList<TableStyle>   // Presentation.TableStyles (tableStyles.xml)
{
    public Guid DefaultStyleId { get; set; }                      // tblStyleLst@def
    public TableStyle? Find(Guid styleId);
    public TableStyle AddCustom(string name, TableStyle? basedOn = null);
    public TableStyle EnsureBuiltIn(BuiltInTableStyle style);     // copies the catalog definition into the part
    public void Remove(TableStyle style);
}
public sealed class TableStyle : ModelNode
{
    public Guid StyleId { get; }
    public string Name { get; set; }
    public TableBackgroundStyle? Background { get; set; }         // tblBg
    public TableStylePart? this[TableRegion region] { get; set; }
    public BuiltInTableStyle? BuiltIn { get; }                    // when the ID is a built-in GUID
}
public enum TableRegion { WholeTable, Band1Horizontal, Band2Horizontal, Band1Vertical, Band2Vertical, FirstRow, LastRow,
    FirstColumn, LastColumn, NorthWestCell, NorthEastCell, SouthWestCell, SouthEastCell }
public sealed record TableStylePart(TableCellTextStyle? Text, TableCellStyle? Cell);
public sealed record TableCellTextStyle(OnOffStyle? Bold, OnOffStyle? Italic, TableFontStyle? Font, ColorSpec? Color);
public sealed record TableCellStyle(TableBorderStyle? Borders, StyledFill? Fill, Cell3D? Cell3D);
public sealed record TableBorderStyle(StyledLine? Left, StyledLine? Right, StyledLine? Top, StyledLine? Bottom,
    StyledLine? InsideHorizontal, StyledLine? InsideVertical, StyledLine? DiagonalDown, StyledLine? DiagonalUp);
public sealed record TableBackgroundStyle(StyledFill? Fill, StyledEffect? Effect);
// StyledFill / StyledLine / StyledEffect: either a direct record from chapter 10 or a style-matrix reference (chapter 08).

public sealed record EffectiveCellFormat(EffectiveValue<Fill> Fill,
    EffectiveValue<LineProperties?> BorderLeft, EffectiveValue<LineProperties?> BorderRight,
    EffectiveValue<LineProperties?> BorderTop, EffectiveValue<LineProperties?> BorderBottom,
    EffectiveValue<LineProperties?> BorderDiagonalDown, EffectiveValue<LineProperties?> BorderDiagonalUp,
    EffectiveValue<Length> MarginLeft, EffectiveValue<Length> MarginRight, EffectiveValue<Length> MarginTop, EffectiveValue<Length> MarginBottom,
    EffectiveValue<TextAnchor> Anchor, EffectiveValue<bool> AnchorCenter, EffectiveValue<TextVerticalType> Vertical,
    EffectiveValue<HorizontalOverflow> HorizontalOverflow, EffectiveTableTextStyle Text, IReadOnlyList<TableRegion> Regions);
public sealed record EffectiveRegionFormat(TableRegion Region, EffectiveValue<Fill> Fill, TableBorderStyle Borders, EffectiveTableTextStyle Text);
public sealed record EffectiveTableFormat(EffectiveValue<Fill> Background, EffectiveValue<EffectProperties> Effects);
```

Layout results (rendering package):

```csharp
public sealed record TableLayoutOptions { public IFontProvider? Fonts { get; init; } public DiagnosticsOptions Diagnostics { get; init; } }
public sealed record TableLayout(IReadOnlyList<Length> ColumnOffsets, IReadOnlyList<Length> RowOffsets, IReadOnlyList<Length> ColumnWidths,
    IReadOnlyList<Length> EffectiveRowHeights, Size2D Size, IReadOnlyList<CellLayout> Cells) { public CellLayout GetCell(int row, int column); }
public sealed record CellLayout(int Row, int Column, int RowSpan, int ColumnSpan, Rect2D Bounds, Rect2D TextBounds, Length MinimalHeight, bool Overflows);
public static class TableLayoutEngine { public static TableLayout Layout(Table table, TableLayoutOptions? options = null, CancellationToken cancellationToken = default); }
public static class TableAutoFit
{
    public static ColumnFitResult AutoFitColumns(Table table, ColumnFitOptions? options = null, CancellationToken cancellationToken = default);
    public static TextShrinkResult ShrinkTextToFit(Table table, Length targetHeight, TextShrinkOptions? options = null, CancellationToken cancellationToken = default);
}
```

## 4. Functional requirements

### 4.1 Public API shape

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| IR-TBL-001 | `Table` MUST be a sealed `GraphicFrame` subclass ([09](09-shapes-geometry.md)) created through `ShapeCollection.AddTable` and `InsertTable`. | P0 | M1 | A |
| IR-TBL-002 | Rows, columns and cells MUST be exposed as `IReadOnlyList<T>` with explicit mutation methods on `Table` (insert, delete, merge, split, distribute); no settable collections. | P0 | M1 | A |
| IR-TBL-003 | `TableOptions`, `TableRange` and `TableStyleReference` MUST be immutable values; `CellFormat` and `TableStyle` MUST be model nodes with nullable declared members. | P0 | M1 | A |
| IR-TBL-004 | Cell formatting MUST reuse the fill, line and 3D records of [10](10-fill-line-effects-3d.md) and the text types of [11](11-text-model.md). | P0 | M1 | A |
| IR-TBL-005 | `BuiltInTableStyle` MUST have exactly the 74 PowerPoint built-in styles, each mapped to its style GUID and display name. | P0 | M1 | U |
| IR-TBL-006 | Effective formatting MUST be returned as immutable `EffectiveValue<T>` snapshots with source levels (`Declared`, `TableStyle` with region, `BuiltInDefault`). | P0 | M1 | U |
| IR-TBL-007 | Indexes outside the grid MUST throw `ArgumentOutOfRangeException` naming the parameter. | P0 | M1 | U |
| IR-TBL-008 | Every public table type and member MUST carry XML documentation citing its ECMA-376 element. | P1 | M1 | A |

### 4.2 Table structure

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-001 | The model MUST represent the grid columns with widths, the rows with declared minimum heights, and one cell per grid position. | P0 | M1 | R |
| FR-TBL-002 | `TableOptions` MUST carry the seven `a:tblPr` flags. | P0 | M1 | R |
| FR-TBL-003 | `Table.Background` and `Table.Effects` MUST hold the table-level fill and effects of `a:tblPr`. | P0 | M1 | R |
| FR-TBL-004 | `Table.Style` MUST distinguish no style, a built-in style, a style in the table styles part and an inline style. | P0 | M1 | R |
| FR-TBL-005 | Office column and row identifiers (`a16:colId`, `a16:rowId`) MUST be preserved, and new columns and rows MUST receive identifiers derived deterministically from the presentation ID seed and the table's maximum identifier. | P1 | M1 | R |
| FR-TBL-006 | Cell identifiers (`a:tc@id`) MUST be preserved. | P2 | M1 | R |
| FR-TBL-007 | Every cell MUST own a text body; a cell read without `a:txBody` MUST get an empty body (one empty paragraph) and report `PS1307`. | P0 | M1 | U |
| FR-TBL-008 | `TableCell` MUST expose computed bounds within the table (`GetBounds`) from the table layout, covering the inventoried offset, width, height and minimal-height members. | P1 | M2 | U |
| FR-TBL-009 | The table styles part MUST be modeled as `Presentation.TableStyles` with its default style ID and every style it contains. | P0 | M1 | R |
| FR-TBL-010 | Unknown `a:tblPr`, `a:tc`, `a:tcPr`, `a:tr`, `a:gridCol` and table-style extensions MUST be preserved in order. | P0 | M1 | R |

### 4.3 Merged cells

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-020 | Merge areas MUST be modeled from `gridSpan`, `rowSpan`, `hMerge` and `vMerge` with the invariants of section 3.2. | P0 | M1 | R |
| FR-TBL-021 | `GetMergeArea` MUST return the area containing any grid position, or `null` for unmerged cells. | P0 | M1 | U |
| FR-TBL-022 | Inconsistent merge markup (continuations without an origin, spans beyond the grid, overlapping areas) MUST be repaired on read by section 6.1 and reported `PS1302`. | P0 | M1 | U |
| FR-TBL-023 | `MergeCells` MUST merge a rectangular range of at least two cells into its top-left origin, setting spans and continuation flags. | P0 | M1 | U |
| FR-TBL-024 | `MergeCells` MUST concatenate the non-empty text bodies of the merged cells into the origin in row-major order (PowerPoint behaviour) unless `MergeOptions.Text = KeepOrigin`. | P0 | M1 | U |
| FR-TBL-025 | A merge range that partially overlaps an existing area MUST fail, unless `MergeOptions.AllowSplitting` is set, in which case the overlapping areas are split first. | P0 | M1 | U |
| FR-TBL-026 | `SplitCell(row, column, columns, rows)` MUST split a cell or merge area into sub-cells of equal size, using the grid lines at their boundaries and inserting grid columns or rows where one is missing, as in section 6.7. | P0 | M1 | U |
| FR-TBL-027 | `SplitCellAt` MUST split a cell at a horizontal or vertical offset by inserting one grid column or row, covering the inventoried split-by-width and split-by-height behaviour. | P1 | M1 | U |
| FR-TBL-028 | Unmerging an area (`UnmergeCells`) MUST keep the text in the origin and give continuation cells empty text bodies with the origin's paragraph and run defaults and the origin's cell formatting by section 6.7, as PowerPoint does. | P0 | M1 | U |
| FR-TBL-029 | Cells of a merge area MUST keep their own `a:tcPr`; only the origin's fill, text and text style are used for rendering the area (section 6.4). | P0 | M1 | R |

### 4.4 Cell properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-040 | `CellFormat` MUST hold the four margins with effective defaults 91,440 EMU (left, right) and 45,720 EMU (top, bottom). | P0 | M1 | R |
| FR-TBL-041 | `CellFormat.Anchor` MUST support `t`, `ctr`, `b`, `just` and `dist` with effective default `t`, and `AnchorCenter` default false. | P0 | M1 | R |
| FR-TBL-042 | `CellFormat.Vertical` MUST support every `ST_TextVerticalType` value with effective default `horz`. | P0 | M1 | R |
| FR-TBL-043 | `CellFormat.HorizontalOverflow` MUST support `clip` and `overflow` with effective default `clip`. | P0 | M1 | R |
| FR-TBL-044 | The six borders MUST be `LineProperties` values (or `null` to inherit from the table style); a border with no fill MUST mean "explicitly no border". | P0 | M1 | R |
| FR-TBL-045 | `CellFormat.Fill` MUST accept every fill kind except group fill. | P0 | M1 | U |
| FR-TBL-046 | `Cell3D` MUST hold bevel, light rig and material. | P1 | M1 | R |
| FR-TBL-047 | Helpers MUST set cell fill transparency as an alpha transform on the fill color, covering the inventoried cell and table transparency members. | P1 | M1 | U |
| FR-TBL-048 | Setting formatting on a merge area through the API MUST apply it to the origin and keep continuation cells consistent for borders on the area's edges (section 6.4). | P1 | M1 | U |

### 4.5 Table styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-060 | The built-in catalog MUST contain team-authored definitions of all 74 PowerPoint built-in styles (background, all 13 region parts, text styles, borders, fills, cell 3D) with their GUIDs and names, recorded from PowerPoint-created reference files. | P0 | M2 | V |
| FR-TBL-061 | The catalog definitions MUST express colors as theme references (`accent1`–`accent6`, `dk1`, `lt1`, …) and style-matrix references so they follow the deck's theme. | P0 | M2 | U |
| FR-TBL-062 | A table referencing a built-in GUID that is absent from the table styles part MUST render with the catalog definition and report `PS1305` at info level. | P0 | M2 | U |
| FR-TBL-063 | A table referencing an unknown, non-built-in GUID MUST render with no style and report `PS1303`. | P0 | M1 | U |
| FR-TBL-064 | Saving MUST ensure that the built-in style of every table that was created, copied or restyled is present in the table styles part with its catalog definition, and that the part exists with a default style ID. A loaded table whose style the file does not define MUST NOT add a definition; its effective format uses the catalog. | P0 | M1 | R |
| FR-TBL-065 | Custom styles MUST be creatable from scratch or by copying a built-in definition, edited part by part, and removed when unreferenced. | P1 | M1 | U |
| FR-TBL-066 | Inline styles (`a:tableStyle` inside `a:tblPr`) MUST be modeled and round-trip. | P1 | M1 | R |
| FR-TBL-067 | `TableStyleCollection.DefaultStyleId` MUST be used for new tables when no style is requested; a part without `def` MUST default to Medium Style 2 – Accent 1 (`{5C22544A-7EE6-4342-B048-85BDC9FD1C3A}`). | P0 | M1 | U |
| FR-TBL-068 | Style-matrix references inside table styles (`a:fillRef`, `a:lnRef`, `a:effectRef`, `a:fontRef`) MUST resolve through [08](08-themes-styles.md) with their override colors. | P0 | M1 | U |

### 4.6 Effective formatting

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-080 | Every cell MUST be classified into its style regions by section 6.2 (flags, banding with the header and first-column offsets, corner cells). | P0 | M1 | U |
| FR-TBL-081 | Region parts MUST apply in the precedence order of section 6.3, each later part overriding only the properties it defines, and direct cell formatting MUST override every part. | P0 | M1 | U |
| FR-TBL-082 | Effective fills MUST resolve from the cell's `a:tcPr`, then the regions by precedence, then no fill; the table background (style `tblBg` and `a:tblPr` fill) MUST paint beneath all cells. | P0 | M1 | U |
| FR-TBL-083 | Effective borders MUST resolve by section 6.4 for outer edges, inside edges, diagonals and shared edges between neighbours. | P0 | M1 | U |
| FR-TBL-084 | Effective margins, anchor, anchor centring, vertical text and overflow MUST resolve from the cell, then built-in defaults (table styles do not define them). | P0 | M1 | U |
| FR-TBL-085 | The table-style text contribution (bold, italic, font, color from `a:tcTxStyle`) MUST be provided to the text chain of [11](11-text-model.md) as one level, positioned by section 6.5. | P0 | M1 | U |
| FR-TBL-086 | Merge areas MUST resolve style fill, borders and text from one set of regions: the bands of the origin, and every first or last row, column and corner that the area reaches. Direct fill and box properties come from the origin. | P0 | M1 | U |
| FR-TBL-087 | `GetEffectiveRegionFormat` MUST return the resolved format of a region (for example the first row or the second column band), covering the inventoried row, column and table format effective data. | P1 | M1 | U |
| FR-TBL-088 | Effective table formatting MUST be cached with the presentation version and invalidated by any change to the table, its style or the theme. | P0 | M1 | U |
| FR-TBL-089 | Right-to-left tables MUST classify first and last columns by logical index (column 0 is the first column and is drawn on the right). | P1 | M2 | U |

### 4.7 Editing

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-100 | `AddTable(rows, columns, bounds)` MUST create a table by section 6.11 with the presentation's default style, header-row and banded-row flags on, equal column widths and default row heights. | P0 | M1 | U |
| FR-TBL-101 | Cell text MUST be settable through the chapter 11 text model on `TableCell.TextBody`, and a convenience `SetText(row, column, string)` MUST replace a cell's text keeping its first run's formatting. | P0 | M1 | U |
| FR-TBL-102 | `InsertRows` MUST insert rows whose height, cell formatting and empty-text defaults copy the adjacent row named by `FormatSource`, and extend vertical merges that span the insertion point. | P0 | M1 | U |
| FR-TBL-103 | `InsertColumns` MUST insert columns whose width, cell formatting and text defaults copy the adjacent column, extend horizontal merges that span the insertion point, and keep the width of the table as PowerPoint 16.0 does: all columns, the new ones included, shrink in proportion, with the grid lines rounded to whole EMU. | P0 | M1 | U |
| FR-TBL-104 | Enhancement: `InsertColumns` MUST support widening the table by the inserted widths instead (`keepTableWidth: false`). | P1 | M1 | U |
| FR-TBL-105 | `DeleteRows` and `DeleteColumns` MUST shrink merge areas they cross, move the origin's text to the new origin when the origin row or column is deleted, and with `DeleteOptions.WholeMergeAreas` delete every row or column of areas they touch. | P0 | M1 | U |
| FR-TBL-106 | Deleting all rows or all columns MUST fail; removing the table is a shape deletion. | P0 | M1 | U |
| FR-TBL-107 | `DistributeColumns` and `DistributeRows` MUST make the selected widths or minimum heights equal while keeping their sum. | P1 | M1 | U |
| FR-TBL-108 | `ApplyTextFormat` MUST apply run, paragraph and body properties to every cell in a range, covering the inventoried bulk text formatting of tables, rows and columns. | P1 | M1 | U |
| FR-TBL-109 | Column and row cloning (inserting copies of an existing column or row with content) MUST be supported, covering the inventoried clone methods. | P1 | M1 | U |
| FR-TBL-110 | Every table mutation MUST increment the presentation version once and keep the grid and merge invariants. | P0 | M1 | U |
| FR-TBL-111 | Changing `Table.Style` MUST keep direct cell formatting; `ClearDirectFormatting(range)` MUST remove it. | P1 | M1 | U |
| FR-TBL-112 | Setting a column width or row height MUST NOT move the table frame's offset; the frame extent follows on save (section 6.9). | P0 | M1 | U |

### 4.8 Layout

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-130 | The table layout MUST use grid column widths for horizontal geometry; a frame width that differs from their sum MUST report `PS1304`. | P0 | M2 | U |
| FR-TBL-131 | Effective row heights MUST grow to fit cell content by section 6.9, including spanning cells, margins, vertical text and the minimum one-line height of empty cells. | P0 | M2 | V |
| FR-TBL-132 | Cell text MUST be laid out by [12](12-fonts-text-layout.md) in the cell's text rectangle (spanned width minus margins), anchored vertically per the effective anchor. | P0 | M2 | V |
| FR-TBL-133 | With a save-time layout service ([01](01-architecture.md) §3.2) the writer MUST update row `h` values that grew and the frame extent to the table size; without one it MUST keep declared values and report `PS1306` once per save. | P0 | M2 | R |
| FR-TBL-134 | Right-to-left tables MUST lay out column 0 at the right edge and mirror cell positions, with text direction from the text model. | P1 | M2 | V |
| FR-TBL-135 | The layout MUST expose per-cell bounds, text bounds and overflow flags for lint and agents. | P1 | M2 | U |

### 4.9 Auto-layout (Enhancement)

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-150 | Enhancement: `AutoFitColumns` MUST compute column widths from the cells' minimum and maximum content widths by section 6.10 for a target table width. | P1 | M2 | V |
| FR-TBL-151 | Enhancement: `ShrinkTextToFit` MUST scale run font sizes of a table uniformly in steps of 5% down to a minimum (default 10 pt) until the table fits a target height, reporting the final scale. | P1 | M2 | V |
| FR-TBL-152 | Enhancement: auto-layout MUST be deterministic and MUST report cells that still overflow. | P1 | M2 | U |
| FR-TBL-153 | Enhancement: `AddTable` and `addTable` MUST accept a fit mode that applies auto-layout after filling data. | P1 | M2 | U |

## 5. Serialization mapping

PPTX mapping only; PPT and ODP tables are mapped in [22](22-ppt-binary-io.md) and [23](23-odp-io.md). Writers emit children in schema order, omit attributes at schema defaults unless present on read, and preserve unknown extensions at their anchors.

### 5.1 Table element

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TBL-001 | A `p:graphicFrame` whose `a:graphicData@uri` is `http://schemas.openxmlformats.org/drawingml/2006/table` and which contains `a:tbl` MUST map to `Table`. | P0 | M1 | R |
| SR-TBL-002 | `a:tbl` MUST map children `a:tblPr` (optional), `a:tblGrid` (required) and `a:tr` (any number) in that order. | P0 | M1 | R |
| SR-TBL-003 | `a:tblPr` attributes `rtl`, `firstRow`, `firstCol`, `lastRow`, `lastCol`, `bandRow` and `bandCol` (boolean, default false) MUST map to `TableOptions`. | P0 | M1 | R |
| SR-TBL-004 | `a:tblPr` children MUST map the fill choice to `Background`, the effect choice to `Effects`, then either `a:tableStyle` (inline style) or `a:tableStyleId` (GUID text), and preserve `a:extLst`. | P0 | M1 | R |
| SR-TBL-005 | A `a:tableStyleId` equal to a catalog GUID MUST map to `BuiltInTableStyleReference`; any other GUID to `TableStyleIdReference`; GUID text MUST be compared case-insensitively and written as PowerPoint writes it (braced, upper case). | P0 | M1 | R |
| SR-TBL-006 | `a:gridCol@w` MUST map to `TableColumn.Width`, and `a16:colId@val` in its extension list (URI `{9D8B030D-6E8A-4147-A177-3AD203B41FA5}`) to `ColumnId`. | P0 | M1 | R |
| SR-TBL-007 | `a:tr@h` MUST map to `TableRow.Height`, and `a16:rowId@val` in its extension list (URI `{0D108BD9-81ED-4DB2-BD59-A6C34878D82A}`) to `RowId`. | P0 | M1 | R |
| SR-TBL-008 | `a:tc` MUST map `rowSpan` and `gridSpan` (default 1), `hMerge` and `vMerge` (default false), `id`, and children `a:txBody` ([11](11-text-model.md)), `a:tcPr` and `a:extLst`. | P0 | M1 | R |
| SR-TBL-009 | The writer MUST emit one `a:tc` per grid column in every row, spans on origins only, continuation flags on continuations, and a text body in every cell with at least one paragraph, as PowerPoint requires. | P0 | M1 | C |
| SR-TBL-010 | The writer MUST set the frame extent width to the sum of column widths. | P0 | M1 | R |

### 5.2 Cell properties

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TBL-020 | `a:tcPr` MUST map `marL`, `marR` (default 91,440), `marT`, `marB` (default 45,720), `vert` (default `horz`), `anchor` (`t`, `ctr`, `b`, `just`, `dist`; default `t`), `anchorCtr` (default false) and `horzOverflow` (`clip`, `overflow`; default `clip`). | P0 | M1 | R |
| SR-TBL-021 | `a:tcPr` children MUST map `a:lnL`, `a:lnR`, `a:lnT`, `a:lnB`, `a:lnTlToBr`, `a:lnBlToTr` (line properties of [10](10-fill-line-effects-3d.md)), `a:cell3D` and the fill choice in schema order; other children MUST be preserved. | P0 | M1 | R |
| SR-TBL-022 | `a:cell3D` MUST map `prstMaterial` and children `a:bevel`, `a:lightRig` and `a:extLst`. | P1 | M1 | R |
| SR-TBL-023 | The writer MUST omit `a:tcPr` attributes at their defaults unless read, and re-emit an empty `a:tcPr` that was present on read. | P1 | M1 | R |

### 5.3 Table styles

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| SR-TBL-030 | The table styles part (`/ppt/tableStyles.xml`, related from the presentation part) MUST map its root `a:tblStyleLst@def` to `DefaultStyleId` and each `a:tblStyle` to a `TableStyle`. | P0 | M1 | R |
| SR-TBL-031 | `a:tblStyle` MUST map `styleId` and `styleName` and children `a:tblBg`, `a:wholeTbl`, `a:band1H`, `a:band2H`, `a:band1V`, `a:band2V`, `a:lastCol`, `a:firstCol`, `a:lastRow`, `a:seCell`, `a:swCell`, `a:firstRow`, `a:neCell`, `a:nwCell` and `a:extLst`, written in that schema order. | P0 | M1 | R |
| SR-TBL-032 | `a:tblBg` MUST map a fill choice or `a:fillRef`, and an effect choice or `a:effectRef`. | P0 | M1 | R |
| SR-TBL-033 | Region parts MUST map optional `a:tcTxStyle` and `a:tcStyle`. | P0 | M1 | R |
| SR-TBL-034 | `a:tcTxStyle` MUST map `b` and `i` (`on`, `off`, `def`; default `def`), the font choice (`a:font` typefaces or `a:fontRef@idx` `major`, `minor`, `none` with color) and the color choice. | P0 | M1 | R |
| SR-TBL-035 | `a:tcStyle` MUST map `a:tcBdr`, the fill (`a:fill` holding a fill choice, or `a:fillRef`) and `a:cell3D`. | P0 | M1 | R |
| SR-TBL-036 | `a:tcBdr` MUST map `a:left`, `a:right`, `a:top`, `a:bottom`, `a:insideH`, `a:insideV`, `a:tl2br` and `a:tr2bl`, each holding `a:ln` or `a:lnRef`. | P0 | M1 | R |
| SR-TBL-037 | Inline `a:tableStyle` MUST use the same mapping as `a:tblStyle`. | P1 | M1 | R |
| SR-TBL-038 | New custom styles MUST get GUIDs derived deterministically from the presentation ID seed and the style name (constraint C8). | P1 | M1 | U |
| SR-TBL-039 | The writer MUST create the table styles part with a `def` attribute when absent, because PowerPoint expects it ([MS-OI29500] notes on the table styles part). | P0 | M1 | R |
| SR-TBL-040 | New tables MUST be written with `a:graphicFrameLocks noGrp="1"` in `p:cNvGraphicFramePr`, as PowerPoint does. | P1 | M1 | R |

## 6. Behaviour and algorithms

### 6.1 Grid repair on read

1. Let C be the number of `a:gridCol` elements. A row with more than C cells keeps the extra cells as preserved content outside the model; a row with fewer gets empty cells appended. Both report `PS1301`.
2. Spans are clamped so that column + `gridSpan` ≤ C and row + `rowSpan` ≤ the row count (`PS1301`).
3. Each origin marks the cells its spans cover. Covered cells without the matching continuation flags get them; continuation cells covered by no origin become ordinary cells; when two areas overlap, the later origin in row-major order is reduced to a single cell. Each change reports `PS1302`.

### 6.2 Region classification

For cell (r, c) of an R × C table with options O (a merge area is classified as one box: bands by its origin; `FirstRow`, `LastRow`, `FirstColumn`, `LastColumn` and the corner cells apply when the area reaches that side or corner):

- `WholeTable` always.
- Row bands when `O.BandedRows`: k = r − (`O.FirstRow` ? 1 : 0); when k ≥ 0 and the row is not the last row under `O.LastRow`: `Band1Horizontal` for even k, `Band2Horizontal` for odd k.
- Column bands when `O.BandedColumns`: m = c − (`O.FirstColumn` ? 1 : 0), same rule with `O.LastColumn`: `Band1Vertical` or `Band2Vertical`.
- `FirstRow` when `O.FirstRow` and r = 0; `LastRow` when `O.LastRow` and r = R − 1.
- `FirstColumn` when `O.FirstColumn` and c = 0; `LastColumn` when `O.LastColumn` and c = C − 1.
- `NorthWestCell` at (0, 0) with `FirstRow` and `FirstColumn`; `NorthEastCell` at (0, C − 1) with `FirstRow` and `LastColumn`; `SouthWestCell` at (R − 1, 0) with `LastRow` and `FirstColumn`; `SouthEastCell` at (R − 1, C − 1) with `LastRow` and `LastColumn`.

### 6.3 Region precedence

From lowest to highest; each property (fill, each border edge, bold, italic, font, color, cell 3D) takes its value from the highest level that defines it:

1. `WholeTable`
2. `Band1Vertical`, `Band2Vertical`
3. `Band1Horizontal`, `Band2Horizontal`
4. `LastColumn`, then `FirstColumn`
5. `LastRow`, then `FirstRow`
6. `SouthEastCell`, then `SouthWestCell`, then `NorthEastCell`, then `NorthWestCell`
7. Direct cell formatting (`a:tcPr`)

This order was measured in PowerPoint 16.0; TR-TBL-002 checks it for all 74 built-in styles.

### 6.4 Borders

- A region part defines borders relative to the region rectangle (whole grid, one row or band row, one column or band column, one corner cell): a cell edge on the region's boundary takes the part's `left`, `right`, `top` or `bottom`; an interior edge takes `insideV` or `insideH`; diagonals take `tl2br` and `tr2bl`.
- Shared edge between cell A (above or left) and cell B (below or right):
  1. If A declares the edge directly (`a:lnB` or `a:lnR`), use it, also when it has no fill (measured in PowerPoint 16.0 build 20625). An edge that only B declares (`a:lnT` or `a:lnL`) is not drawn; rule 2 applies to it.
  2. Otherwise resolve A's style border for its bottom or right edge and B's for its top or left edge by section 6.3, and take the one from the higher-precedence level, or B's on a tie.
  3. A resolved line without fill means no border on that edge.
- Outer table edges take the cell's own direct value, else its style value; a merge area's origin gives the whole side.
- Merge areas are one box with one set of regions (6.2). A side of the area takes a part's outer line when that side lies on the region's boundary (the table's side for `WholeTable`; top and bottom, or the table's side, for row regions; left and right, or the table's side, for column regions; always for corners), else its inside line. The origin's direct right and bottom borders count only for the first row or column of an inner side; along the others the direct `a:lnL` or `a:lnT` of the neighbour, or of the neighbour area's origin, counts (measured in PowerPoint 16.0 build 20625). Covered cells give no borders. Interior edges are not drawn; diagonals come from the origin and span the area.

Writing borders (FR-TBL-048). PowerPoint draws only the upper or left cell's declaration of a shared edge, so the typed API and the operations write both sides: setting `lnL`, `lnR`, `lnT` or `lnB` of a cell also sets the facing border of the neighbour across that edge and, where the neighbour belongs to a merged area and the edge lies in the area's first row (vertical edges) or column (horizontal edges), of that area's origin. Setting a side of a merged area's origin sets the whole side: the origin, the grid cells along it, and their neighbours. `ClearDirectFormatting` removes both sides of the borders it removes. Reading a file never changes its borders (measured in PowerPoint 16.0 build 20625).

### 6.5 Table-style text contribution

The level built from `a:tcTxStyle` sits between the cell text body's own list style and the presentation-level defaults that apply to table text; [11](11-text-model.md) places it in the run chain. `b` and `i` contribute true for `on`, false for `off` and nothing for `def`; `a:fontRef` contributes the theme major or minor font with its color; `a:font` contributes explicit typefaces; the color applies to runs without a declared text fill.

### 6.6 Merge

1. Validate the range: rectangular, at least two cells, inside the grid.
2. Existing areas that intersect the range without being contained in it fail the merge (`PSA1302`) unless `AllowSplitting`, which unmerges them first; contained areas are absorbed.
3. Unless `KeepOrigin`, append all paragraphs of every cell that has text (row-major, origin excluded; a space counts as text) to the origin's text body, replacing the paragraphs of an origin without text.
4. Set the origin's spans, mark the other cells as continuations, and reset their text bodies to one empty paragraph without paragraph properties, keeping the end-of-paragraph run properties of their first paragraph. PowerPoint also removes the grid lines that no cell uses any more; PowerSharp keeps the grid, so that cell addresses stay.

### 6.7 Split

For `SplitCell(r, c, n, m)` on the area A containing (r, c) with w grid columns and h grid rows:

- Columns: the sub-cells have equal widths. The boundaries are at round(i · W / n) of A's total width W; a grid line within 2 EMU of a boundary is used, and otherwise one is inserted. Inserting a grid line inside column j splits that column for the whole table, and every other cell covering column j grows its column span by one. PowerPoint 16.0 build 20625 does this also when A has at least n columns of unequal widths.
- Rows: the same with heights and row spans.
- The first sub-cell keeps the text; the other cells of the area get empty text bodies with the paragraph and end-of-paragraph properties of the origin's last paragraph and a copy of the origin's `a:tcPr`, in which an edge inside the area takes the origin's right or bottom border on both sides.
- `SplitCellAt` inserts one grid line at the given offset inside the cell by the same rule.

### 6.8 Inserting and deleting rows and columns

- `InsertRows(index, count, source)`: the source row is `index − 1` (`Before`), `index` (`After`) or none (default height 370,840 EMU and empty formatting). New rows copy its declared height; each new cell copies the `a:tcPr` of the source cell in its column (of the origin when that cell is a continuation) and gets an empty text body with that cell's first-paragraph and end-of-paragraph defaults. Vertical areas spanning the insertion point (starting above it and ending at or below it) grow by `count`, and the new cells become continuations.
- `InsertColumns` mirrors this for widths and horizontal areas; then every width is scaled so that the table keeps its width (measured: 1270000, 1524000, 1270000 with a column inserted in front of the third give 967619, 1161143, 967619, 967619), unless widening is requested.
- `DeleteRows(index, count)`: areas entirely inside the range disappear; areas crossing it lose the deleted rows; when the origin row is deleted, the first remaining row of the area becomes the origin and receives the origin's text, `a:tcPr` and spans. `DeleteOptions.WholeMergeAreas` first widens the range to whole areas. `DeleteColumns` mirrors this; the table narrows by the deleted widths.

### 6.9 Row heights and the frame

1. For each cell that is not a continuation, H = text height from [12](12-fonts-text-layout.md) (an empty cell counts one line of its end-of-paragraph run properties) + effective top and bottom margins. The text rectangle width is the spanned column width minus the left and right margins; vertical text wraps to the effective row height minus margins, whatever makes the row that high, and needs only 2 pt: it never grows a row (measured in PowerPoint 16.0 build 20625). The body properties of a cell (insets, wrapping, columns, rotation, autofit) do not count. A column is at least its left and right margins plus 2 pt wide; a spanning cell needs its margins plus 2 pt per column, and its columns share the deficit equally.
2. For single-row cells, the effective height of row r is max(declared height, H).
3. Cells spanning k > 1 rows are processed in row-major order of their last row: the deficit H − (sum of the spanned rows' effective heights) is added to the last spanned row when positive.
4. The table size is (sum of widths, sum of effective heights); the writer updates grown `h` values and the frame extent when a layout service is present (FR-TBL-133).

### 6.10 Auto-fit columns (Enhancement)

1. For each non-continuation cell compute the minimum content width (widest unbreakable segment) and maximum content width (widest paragraph without wrapping), both plus left and right margins, at current font sizes.
2. Per column j: m_j and M_j are the maxima over single-column cells; spanning cells distribute any excess over the spanned columns in proportion to their M_j.
3. For a target width W (default the current table width): if ΣM ≤ W, w_j = M_j + (W − ΣM)·M_j/ΣM (or w_j = M_j when shrinking is allowed); else if Σm ≤ W, w_j = m_j + (W − Σm)·(M_j − m_j)/Σ(M − m); else w_j = m_j·W/Σm and overflowing cells are reported.
4. Widths round to EMU with the remainder added to the last column.

`ShrinkTextToFit` lowers a uniform scale s from 1 in steps of 0.05 to the minimum, setting every run size to its effective size × s (rounded to 1/100 pt, written as declared sizes), until the laid-out height fits the target.

### 6.11 New tables

- Column widths: bounds width ÷ columns, remainder to the last column; without a width, two thirds of the slide width, as PowerPoint 16.0 (build 20625) gives on slides of 960 × 540, 720 × 540, 500 × 700 and 1000 × 400 points. Without bounds the table is centered on the slide.
- Row heights: bounds height ÷ rows when given, else 370,840 EMU (PowerPoint's default for 18 pt text).
- Options: header row and banded rows on, others off. Style: the presentation's default style (FR-TBL-067).
- Every cell: a text body with empty body properties and list style and one paragraph whose end-of-paragraph run carries the presentation's default language.
- Frame: default name `"Table <n>"` ([09](09-shapes-geometry.md) §6.16), `noGrp` lock, transform from the bounds; new column and row identifiers.

## 7. Rendering rules

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| RR-TBL-001 | Tables MUST render inside their frame translated to the frame offset, ignoring rotation and flips ([09](09-shapes-geometry.md) §6.17). | P0 | M2 | V |
| RR-TBL-002 | Drawing order MUST be: table background (style `tblBg`, then `a:tblPr` fill), cell fills in row-major order (each merge area once), cell 3D shading, borders (inner vertical, inner horizontal, left and right, top and bottom), diagonals (down, then up), then cell text. | P0 | M2 | V |
| RR-TBL-003 | Cell fills MUST cover each cell or area rectangle exactly, without gaps between neighbours: cells of one solid color are one path, and an opaque color reaches up to 1 pt under an opaque color painted after it, so that anti-aliasing lets no ground show as a line. | P0 | M2 | V |
| RR-TBL-004 | Table effects (`a:tblPr` effects and `tblBg` effect) MUST apply to the cell fills and borders as one layer; the text of the cells is drawn above it without the effects, as in PowerPoint. | P1 | M2 | V |
| RR-TBL-005 | Borders MUST be stroked centred on grid lines with the resolved line properties of section 6.4, each edge drawn once; equal borders in a row are one line whose dashes go on. With inset alignment a border lies to the right of its direction; borders run down or to the right, and both diagonals run down. | P0 | M2 | V |
| RR-TBL-006 | A border that ends at a grid point MUST extend by half of the width of the widest crossing border. Where a different border goes on behind the point, equal widths MUST meet at the point; otherwise the wider one extends by that half and the narrower one starts there. | P1 | M2 | V |
| RR-TBL-007 | Diagonal borders MUST run corner to corner across the cell or area rectangle. | P0 | M2 | V |
| RR-TBL-008 | Cell text MUST be laid out in the text rectangle and positioned by the effective anchor; `anchorCtr` MUST centre the text block across the other axis. | P0 | M2 | V |
| RR-TBL-009 | Cell text MUST NOT be clipped, whatever `horzOverflow` says, except stacked text (`wordArtVert`, `wordArtVertRtl`) without `horzOverflow="overflow"`: its lines that start beyond the text rectangle are left out, and the others are drawn whole. | P0 | M2 | V |
| RR-TBL-010 | Vertical text in cells MUST render with the rotation and stacking rules of [11](11-text-model.md) and [12](12-fonts-text-layout.md). | P1 | M2 | V |
| RR-TBL-011 | Geometry MUST use the effective row heights of section 6.9, so the rendered table can extend beyond the frame's declared extent. | P0 | M2 | V |
| RR-TBL-012 | Right-to-left tables MUST render with mirrored column positions, left and right borders and diagonals; margins and gradients are not mirrored. | P1 | M2 | V |
| RR-TBL-013 | Cell 3D MUST render with the level A bevel approximation of [10](10-fill-line-effects-3d.md) §6.15 on the cell rectangle. A cell without a light rig, without a fill or with `a:noFill` is flat, as a shape without a scene. The missing material is `plastic`. (Not measured in PowerPoint.) | P2 | M2 | V |
| RR-TBL-014 | Semi-transparent cell fills MUST composite over the table background. | P0 | M2 | V |
| RR-TBL-015 | Tables MUST emit `Table`, `TR`, `TH` and `TD` structure tags ([03](03-display-list.md) §4.8), with first-row cells as `TH` when the header-row flag is set. | P0 | M3 | C |
| RR-TBL-016 | All 74 built-in styles with default flags, with each single flag and with every flag on, MUST match PowerPoint references by the criterion below the TR-TBL table: fills and borders with SSIM ≥ 0.98 apart from the named exceptions, and text word by word. | P0 | M2 | V |

## 8. Errors, limits and security

| Limit | Default | On excess |
|---|---|---|
| `MaxTableRows` | 10,000 | `ResourceLimitExceededException` on read; `PSA1309` in operations |
| `MaxTableColumns` | 1,000 | As above |
| `MaxTableCells` | 100,000 | As above |

| Code | Severity | Meaning |
|---|---|---|
| PS1301 | Warning | Grid inconsistency repaired (cell count per row, spans beyond the grid) |
| PS1302 | Warning | Invalid merge markup repaired |
| PS1303 | Warning | Table style ID not found; no style applied |
| PS1304 | Warning | Frame width differs from the sum of column widths; grid used |
| PS1305 | Info | Built-in style definition supplied from the PowerSharp catalog |
| PS1306 | Info | Row heights and frame extent not recomputed at save (no layout service) |
| PS1307 | Warning | Cell without a text body; empty body created |

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-300 | Readers and operations MUST enforce the table limits above with the stated outcomes. | P0 | M1 | U |
| FR-TBL-301 | Every diagnostic code above MUST be registered (T05.01.01) with severity and remediation text. | P0 | M1 | C |
| FR-TBL-302 | Table layout and auto-fit MUST honour cancellation. | P1 | M2 | U |
| FR-TBL-303 | Cell text MUST be treated as untrusted document content in agent representations (FR-AIX-014). | P0 | M1 | U |

## 9. Non-functional requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| NFR-TBL-001 | Reading or writing a 100 × 20 table, excluding text bodies, MUST take ≤ 3 ms. | P1 | M1 | B |
| NFR-TBL-002 | Effective formatting of every cell of a 100 × 20 table MUST take ≤ 2 ms using per-table region caches. | P1 | M1 | B |
| NFR-TBL-003 | Layout of a 100 × 20 table with short texts MUST take ≤ 15 ms excluding font loading. | P1 | M2 | B |
| NFR-TBL-004 | Merge, split, insert and delete on a 100 × 20 table MUST each take ≤ 1 ms. | P2 | M1 | B |
| NFR-TBL-005 | Scene construction for a 20 × 10 table, excluding text shaping, MUST take ≤ 3 ms. | P2 | M2 | B |
| NFR-TBL-006 | Effective formatting and layout MUST be safe for concurrent readers of an unmodified presentation (FR-ARC-070). | P0 | M2 | U |

## 10. Test and acceptance

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| TR-TBL-001 | The round-trip corpus MUST cover merges of every shape, inline and custom styles, every `a:tcPr` attribute and child, identifiers and extensions, with no semantic XML diff (S36.03). | P0 | M1 | R |
| TR-TBL-002 | Each of the 74 built-in styles MUST be rendered with each single flag and with all flags against PowerPoint references by the criterion below the TR-TBL table, confirming region precedence and banding (section 6.3). | P0 | M2 | V |
| TR-TBL-003 | Effective-format tests MUST cover classification, precedence, every border case of section 6.4 and merge areas. | P0 | M1 | U |
| TR-TBL-004 | Editing tests MUST compare insert, delete, merge, split and distribute results with files produced by PowerPoint for the same commands. | P0 | M1 | U |
| TR-TBL-005 | Layout tests MUST match PowerPoint's grown row heights within 1 pt on a corpus of tables with long text, spans, vertical text and empty rows. | P0 | M2 | V |
| TR-TBL-006 | Grid-repair fixtures MUST cover every case of section 6.1. | P0 | M1 | U |
| TR-TBL-007 | Visual tests MUST cover borders (dashes, compound lines, conflicts, corners), diagonals, anchors, vertical text, clipping, transparency and right-to-left tables by the criterion below the TR-TBL table. | P0 | M2 | V |
| TR-TBL-008 | Every operation of section 12.3 MUST have tests for valid apply, each error code, dry run and rollback (TR-AIX-002). | P0 | M1 | U |
| TR-TBL-009 | `DeckView` snapshot tests MUST cover the table fields of every detail level (TR-AIX-001). | P0 | M1 | U |
| TR-TBL-010 | Every lint rule of section 12.5 MUST have positive and negative fixtures whose suggested operations clear the finding (TR-AIX-004). | P0 | M2 | U |
| TR-TBL-011 | Fuzz targets MUST cover the table and table-style readers (S36.06). | P0 | M2 | F |
| TR-TBL-012 | Written table XML and table styles parts MUST validate against the ECMA-376 and Office extension schemas (S36.05). | P0 | M1 | C |
| TR-TBL-013 | The performance suite MUST measure NFR-TBL-001..006. | P1 | M2 | B |
| TR-TBL-014 | Auto-layout tests MUST check determinism, width allocation for each case of section 6.10 and shrink-to-fit results. | P1 | M2 | U |

**Criterion of the visual tests.** One SSIM over a table with text measures mostly how the two rasterizers smooth glyph edges: correct output stays below 0.98, while text of a slightly wrong size changes the value little. The tests therefore compare two pictures of each slide, with and without text, at 1280 × 720 pixels:

1. *Fills and borders*, on the slide without text, per table: SSIM ≥ 0.98, with the exceptions below; a pixel in an area of one color differs by at most 2 of 255; a pixel at an edge has one beside it in the other picture that differs by at most 125 of 255.
2. *Text*, as the picture with text minus the one without, word by word: position within 1.25 pixels, spread of the ink within 13%, amount of ink within 25%, color direction within 0.05, correlation of the smoothed shapes ≥ 0.80. A missing or additional word fails.
3. *Text, median of all words of a table*, which a wrong font, size, weight, color or position moves in one direction, while the fitting of glyphs to pixels does not. At 9 points: position within 0.7 pixels, spread 6%, amount 12%, color 0.02, shape ≥ 0.925. At 14 points, which PowerPoint fits from 18.67 to 19 pixels: position within 0.35 pixels of (−0.65, 0.4), spread within 2.5% of 0.975 (7.5% on the slide with vertical text), amount 12%, color 0.02, shape ≥ 0.855.

The suites must also prove that they can fail: they spoil a deck by half a point of size, bold, another font (a similar and a different one), another color, one pixel of position, a missing word, another anchor or text direction, another fill, a border that is thicker or missing, and the wrong header or band flag, and each must be found. Known limit of the pictures: one border of a cell that is 1.25 points too thick is not found where line and fill differ by only 22 of 255 (white on the pale fills of *Medium Style 2*); with black lines it is. `BuiltInStyleBorderWidthTests` closes it without pixels: it compares the width of every border in the display list, for all 74 styles with no flag, the default flags, each single flag and all flags, with the definition of the style.

Exceptions to the SSIM of fills and borders. PowerPoint draws a line of 1 point, 1.33 pixels, as one whole pixel, while ours covers the second pixel in part; styles with dark lines around every cell on white or pale fills therefore stay just below 0.98. The measured value is the smallest of the eight variants, with PowerPoint 16.0 build 20625. A style or slide that is not in this table must reach 0.98.

| Style or slide | Measured | Floor | Reason |
|---|---|---|---|
| No Style, Table Grid | 0.9771 | 0.976 | 1-point black lines around every cell |
| Light Style 3 | 0.9774 | 0.976 | 1-point black lines around every cell |
| Medium Style 1 | 0.9790 | 0.978 | 1-point black lines between all rows and around the table |
| Medium Style 4 | 0.9778 | 0.976 | 1-point black lines around every cell |
| Slide with transparency (TR-TBL-007) | 0.944 | 0.94 | The edges of the shape and the cells lie between two pixels, and PowerPoint moves them to whole ones |

Exit criteria for E13:

1. All P0 requirements of sections 4, 5, 7, 8 and 12 implemented with tests passing on Tier 1 RIDs.
2. All 74 built-in styles pass TR-TBL-002, and row growth passes TR-TBL-005.
3. The table round-trip corpus has no semantic diffs; tables created by PowerSharp open in PowerPoint without repair.
4. Every table operation has a published schema and tests; every lint rule has fixtures.

## 11. Feature coverage matrix

| Aspose.Slides type | PowerSharp equivalent | Requirements | Pri | Notes |
|---|---|---|---|---|
| Table, ITable | `Table` (`Columns`, `Rows`, indexer, `Options`, `Style`, `MergeCells`, `ApplyTextFormat`) | FR-TBL-001..010, FR-TBL-023, FR-TBL-108, SR-TBL-001..010 | P0 | Flags live in `TableOptions` |
| TableFormat, ITableFormat, ITableFormatEffectiveData | `Table.Background`, `Table.Effects`, `GetEffectiveTableFormat` | FR-TBL-003, FR-TBL-047, FR-TBL-082 | P0 | Transparency is an alpha transform on the fill color |
| TableStylePreset | `BuiltInTableStyle` (74) with `NoTableStyle` and custom `TableStyleIdReference` | FR-TBL-060..068, IR-TBL-005 | P0 | Definitions authored by the team |
| Row, IRow | `TableRow` (`Height` as minimum height, `Cells`) | FR-TBL-001, FR-TBL-131 | P0 | |
| RowCollection, IRowCollection | `Table.Rows` with `InsertRows`, `DeleteRows`, row cloning | FR-TBL-102, FR-TBL-105, FR-TBL-109 | P0 | |
| RowFormat, IRowFormat, IRowFormatEffectiveData | `Table.GetEffectiveRegionFormat` for row regions | FR-TBL-087 | P1 | |
| Column, IColumn | `TableColumn` (`Width`, `Cells`) | FR-TBL-001 | P0 | |
| ColumnCollection, IColumnCollection | `Table.Columns` with `InsertColumns`, `DeleteColumns`, column cloning | FR-TBL-103..105, FR-TBL-109 | P0 | |
| ColumnFormat, IColumnFormat, IColumnFormatEffectiveData | `Table.GetEffectiveRegionFormat` for column regions | FR-TBL-087 | P1 | |
| Cell, ICell | `TableCell` (spans, continuation flags, `TextBody`, `Format`, bounds), `SplitCell`, `SplitCellAt` | FR-TBL-008, FR-TBL-020..029 | P0 | |
| CellCollection, ICellCollection | `TableRow.Cells`, `TableColumn.Cells` (`IReadOnlyList<TableCell>`) | IR-TBL-002 | P0 | |
| CellFormat, ICellFormat | `CellFormat` (margins, anchor, vertical text, overflow, six borders, fill, cell 3D) | FR-TBL-040..048, SR-TBL-020..023 | P0 | |
| ICellFormatEffectiveData, IBaseTableFormatEffectiveData | `EffectiveCellFormat` and `EffectiveRegionFormat` | FR-TBL-080..089 | P0 | |

## 12. AI surface

### 12.1 `DeckView` fields

| Detail level | Fields contributed by this chapter |
|---|---|
| `Outline` | None |
| `Content` | Per table: `table` {`rows`, `columns`, `header` (first-row flag), `cells`: row arrays of cell text with `null` for merge continuations, `merges`: [{row, column, rowSpan, columnSpan}]}; cells are addressable as `…/cell:r{i}c{j}` |
| `Layout` | Column widths, effective row heights (declared heights when no layout service is present), table size, and with a layout service per-cell overflow flags |
| `Style` | Style name and GUID, option flags, per-region fill summary, cells with direct fills or borders |
| `Full` | Inline or custom style definitions summary, column and row identifiers, cell 3D, preserved extension markers |

### 12.2 Element addressing

Cells use the `cell:r{row}c{column}` step of [38](38-ai-agent-interface.md) §4.1 (positional, guarded by `expectText`). A ref to a continuation cell resolves to its merge area's origin and reports the origin's position.

### 12.3 Operations

`CellValue` is a string (plain text), `null` (leave unchanged) or {`text` or `paragraphs` (as `setText` of [11](11-text-model.md)), `format`: `CellFormatSpec`}. `CellFormatSpec` is {`fill`: `FillSpec`, `borders` {`left`, `right`, `top`, `bottom`, `insideHorizontal`, `insideVertical`, `outer`, `all`, `diagonalDown`, `diagonalUp`: `LineSpec`}, `margins` {left, top, right, bottom}, `anchor`: `top` \| `middle` \| `bottom` \| `justified` \| `distributed`, `anchorCenter`, `vertical` (`ST_TextVerticalType` token), `horizontalOverflow`: `clip` \| `overflow`}. `FillSpec` and `LineSpec` are defined in [10](10-fill-line-effects-3d.md) §12.3.

| Operation | Parameters | Validation and errors |
|---|---|---|
| `addTable` | `parent` (slide or group ref); `bounds` (x, y, width; height optional); `rows` and `columns`, or `headers` plus `data` (array of rows of `CellValue`); `style` (built-in name, GUID or `"none"`); `options` {firstRow, firstColumn, lastRow, lastColumn, bandedRows, bandedColumns, rightToLeft}; `columnWidths`; `fit`: `none` \| `columns` \| `shrinkText` \| `both`; `name`; `altText` | `PSA1305`; `PSA1309`; `PSA1310`; `PSA1311` when `fit` needs layout services |
| `setCells` | `target` (table ref, or a cell ref as the start); `start` {row, column} (default r0c0); `values` (rectangular array of `CellValue`); `extend` (grow the table to fit) | `PSA1301`; `PSA1303` without `extend`; `PSA3802` on `expectText` mismatch |
| `insertRows` | `target`; `index`; `count` (1–1,000); `formatFrom`: `above` \| `below` \| `none`; `values` | `PSA1301`; `PSA1309` |
| `insertColumns` | `target`; `index`; `count`; `width`; `formatFrom`: `left` \| `right` \| `none`; `keepTableWidth`; `values` (one list per new column, from the top cell down) | `PSA1301`; `PSA1309`; `PSA1310` |
| `deleteRows` | `target`; `index`; `count`; `wholeMergeAreas` | `PSA1301`; `PSA1304` |
| `deleteColumns` | `target`; `index`; `count`; `wholeMergeAreas` | `PSA1301`; `PSA1304` |
| `mergeCells` | `target`; `range` {row, column, rowSpan, columnSpan} or `from` and `to` cell refs; `allowSplitting`; `text`: `concatenate` \| `keepOrigin` | `PSA1302`; `PSA1308`; `PSA1301` |
| `splitCell` | `target` (cell ref); `columns` 1–100; `rows` 1–100; one by one changes nothing | `PSA1306`; `PSA1307`; `PSA1309` |
| `setTableStyle` | `target`; `style` (built-in name, GUID or `"none"`); `options` (any subset of the seven flags) | `PSA1305`; `PSA1307` |
| `setCellFormat` | `targets` (cell refs) or `target` plus `range`; `format`: `CellFormatSpec` | Fill and line errors of [10](10-fill-line-effects-3d.md); `PSA1301` |
| `setColumnWidth` | `target`; `columns` (index, range or `"all"`); `width` or `equal: true`; `keepTableWidth` | `PSA1310`; `PSA1301` |
| `setRowHeight` | `target`; `rows` (index, range or `"all"`); `height` (minimum) or `equal: true` | `PSA1310`; `PSA1301` |
| `setTableBackground` | `target`; `fill`: `FillSpec`; `effects`: `EffectsSpec` | Errors of [10](10-fill-line-effects-3d.md) |
| `autoFitTable` (Enhancement) | `target`; `mode`: `columns` \| `shrinkText` \| `both`; `maxWidth`; `maxHeight` (default: to the slide bottom); `minFontSize` (default 10 pt) | `PSA1311` without layout services; result lists overflowing cells |

### 12.4 Operation error codes

| Code | Meaning | Hint pattern |
|---|---|---|
| PSA1301 | Cell address out of range | Gives the table's row and column counts |
| PSA1302 | Range partially overlaps an existing merged area | Names the area; suggests `allowSplitting: true` |
| PSA1303 | Data block exceeds the table | Gives the block and table sizes; suggests `extend: true` |
| PSA1304 | Cannot delete every row or column | Suggests `deleteElement` on the table |
| PSA1305 | Unknown table style | Lists the nearest built-in style names |
| PSA1306 | Invalid split counts | States the limits |
| PSA1307 | Target is not a table or table cell | Names the target kind |
| PSA1308 | Merge range must be rectangular and contain at least two cells | |
| PSA1309 | Table size limit exceeded | Gives the limit |
| PSA1310 | Width or height out of range | Gives the range |
| PSA1311 | Auto-fit needs the rendering layout services | Names the package to reference |
| PSA1312 | Cells still overflow after auto-fit (warning; the operation succeeds) | Targets the cell or table |

### 12.5 Lint rules

| Rule | Severity | Package | Checks | Suggested fix |
|---|---|---|---|---|
| PSL1301 | warning | core | Table whose cells are all empty | `deleteElement` |
| PSL1302 | info | core | Merged cells in the header row, or merges crossing header and body rows (WCAG 1.3.1) | `splitCell` |
| PSL1303 | warning | rendering | Table extends beyond the slide after row growth | `autoFitTable` with `shrinkText`; or `duplicateSlide` plus `deleteRows` |
| PSL1304 | warning | rendering | Text that does not fit into its cell (long words break, so a single character or vertical text) | `autoFitTable` with `columns`; none for vertical text, which wraps to the height |
| PSL1305 | warning | core | Style reference to an unknown, non-built-in style | `setTableStyle` |
| PSL1306 | warning | core | Header-row flag set but the first row is empty | `setCells`, or `setTableStyle` with `firstRow: false` |
| PSL1307 | info | rendering | Column narrower than 0.3 inch containing text | `autoFitTable` with `columns` |
| PSL1308 | info | core | More than 100 non-empty cells in one table on a slide | No mechanical fix (split the content) |

The generic rule PSL3812 (table without a header row, [38](38-ai-agent-interface.md) §7) also applies to tables.

### 12.6 Requirements

| ID | Requirement | Pri | MS | Verify |
|---|---|---|---|---|
| FR-TBL-400 | Every operation of section 12.3 MUST have a JSON schema, a validator and an applier in the shared engine (FR-AIX-030), and the typed table APIs MUST use the same appliers (FR-ARC-090). | P0 | M1 | U |
| FR-TBL-401 | `CellValue` and `CellFormatSpec` MUST accept every form of section 12.3. | P0 | M1 | U |
| FR-TBL-402 | Operation errors MUST use the codes of section 12.4 with expected, found and hint fields. | P0 | M1 | U |
| FR-TBL-410 | `addTable` MUST create tables from counts or data with style, options, widths and optional fit, returning the table ref. | P0 | M1 | U |
| FR-TBL-411 | `setCells` MUST write rectangular blocks of values with guards and optional growth. | P0 | M1 | U |
| FR-TBL-412 | `insertRows` and `insertColumns` MUST follow section 6.8 and accept initial values. | P0 | M1 | U |
| FR-TBL-413 | `deleteRows` and `deleteColumns` MUST follow section 6.8. | P0 | M1 | U |
| FR-TBL-414 | `mergeCells` MUST follow section 6.6 and return the origin cell ref. | P0 | M1 | U |
| FR-TBL-415 | `splitCell` MUST follow section 6.7 and return the new cell refs. | P0 | M1 | U |
| FR-TBL-416 | `setTableStyle` MUST set styles by built-in name or GUID and any subset of option flags. | P0 | M1 | U |
| FR-TBL-417 | `setCellFormat` MUST apply `CellFormatSpec` to cells and ranges, with `outer`, `all` and inside borders expanded per range. | P0 | M1 | U |
| FR-TBL-418 | `setColumnWidth` and `setRowHeight` MUST set or equalize sizes. | P0 | M1 | U |
| FR-TBL-419 | `setTableBackground` MUST set the table-level fill and effects. | P1 | M1 | U |
| FR-TBL-420 | Enhancement: `autoFitTable` MUST apply the auto-layout of section 6.10 and report remaining overflows. | P1 | M2 | U |
| FR-TBL-430 | `Describe` MUST add the `Content` table fields of section 12.1, with row arrays and merge lists. | P0 | M1 | U |
| FR-TBL-431 | `Describe` MUST add the `Layout`, `Style` and `Full` table fields. | P1 | M1 | U |
| FR-TBL-432 | Budgeted truncation MUST cut tables by whole rows and mark them truncated (FR-AIX-012). | P1 | M1 | U |
| FR-TBL-440 | The lint rules of section 12.5 MUST be implemented with configurable thresholds and the listed suggested operations. | P1 | M2 | U |

## 13. Open questions

1. Region precedence: answered by PowerPoint 16.0 (section 6.3): rows over columns over bands, row bands over column bands, first over last. Still open: with a style that has no `firstRow` or `lastRow` part, PowerPoint bands the header and total rows and does not offset the bands. Section 6.2 and the code follow the option flags alone. Decides: E13 with TR-TBL-002.
2. Whether the last row takes part in row banding under `lastRow` (section 6.2). Proposed: excluded. Decides: E13 by test.
3. Shared-edge conflicts and corners: answered by PowerPoint 16.0 (section 6.4, RR-TBL-005, RR-TBL-006). Still open: which style line wins on a shared edge was read through the object model only, because the picture export of PowerPoint draws custom table styles as a plain grid. Decides: E13 with a built-in style.
4. Drawing order of borders, diagonals and text: answered by PowerPoint 16.0 (RR-TBL-002).
5. Position of the table-style text level in the run chain (section 6.5). Proposed: between the cell's list style and the presentation defaults. Decides: E11 with E13.
6. Row growth for vertical text: answered by PowerPoint 16.0: none (section 6.9).
7. Default row height and default width of new tables (section 6.11). Answered by PowerPoint 16.0: 370,840 EMU and two thirds of the slide width.
8. Writing full built-in style definitions into the table styles part (FR-TBL-064). Answered: yes, for the built-in styles of tables that were created, copied or restyled and that the part does not define; the model does not change. A loaded table that still has the style of its file adds none, so that a save without edits changes nothing. A part that is otherwise preserved is rewritten for this without PS2112.
9. Paragraph separation when merging cells' text (FR-TBL-024): answered by PowerPoint 16.0: the paragraphs are appended as they are (section 6.6).
10. Table model, found by T13.01.01. The limits disagree: section 8 says 200,000 cells, 10,000 rows and 1,000 columns, chapter 05 and ResourceLimits.MaxTableCells say 100,000 cells and nothing else; the model enforces none, and the reader of T13.01.04 follows chapter 05 until this is settled. Unknown content of a:tbl and a:tblPr has no place in section 3.3, since Table.Preserved belongs to the graphic frame. Section 6.1 does not cover an invalid column width or row height, which the model refuses, so the reader must repair them first. A table without rows or columns may be read but not created.
11. Merges and cell format, found by T13.01.02 and T13.01.03. The chapter gives no range for cell margins (0 to 2,147,483,647 EMU is accepted from callers, any value from files) and no default for the material of a 3D cell (plastic, the default of CT_Cell3D). It does not say what the reader does with a group fill in a:tcPr; T13.01.05 decides, and must also keep a:cell3D/a:extLst and an empty a:tcPr. Broken merge areas read as unmerged until T13.01.07 repairs them. The overflow and text direction types of chapter 11 are used in place of new ones.
12. Table reading, found by T13.01.04 and T13.01.05. No PS13xx code fits a group fill in a cell, so PS0410 is reported and the element is kept until a fill is set. A missing a:tblGrid, or one after the rows, gives a table without columns whose cells are kept on their rows. A graphicData with other content but no a:tbl becomes an empty table that keeps it. Content after a:graphic is recorded on the staging frame, so TableReader.CompleteFrames must run after the shape tree is read until ShapeTreeReader moves it. The writer (T13.01.06) must call CellPropertiesMapping.RegisterNamespaces before the root, or picture fills in cells lose their relationship prefix.
13. Writing tables, found by T13.01.06 and T13.01.07. An unedited table keeps a frame width that differs from the sum of its columns; SR-TBL-010 applies once a width or the frame changes. PowerPoint writes spans on continuation cells too, so spans that were read stay there, although SR-TBL-009 puts them on origins only. Section 6.1 does not say what becomes of an origin inside an earlier merged area: it becomes a continuation, and a cell whose flags change loses its own spans. When alternate content inside a table was read, only the chosen branch is written, with PS2112.
14. Text of cells, found by T13.19.01. TextBody of a cell can be null, as for shapes, although FR-TBL-007 gives every cell a body: cells read from a file have one, and cells made in code get one from EnsureTextBody until the tasks that add tables and rows create them. The chapter does not say how the hidden text of a covered cell is addressed: it has no ref, and the ref of the origin stands for the area. Statistics, slide matching and XLIFF skip covered cells; hyperlinks include them. The PPT loss planner does not walk into tables yet (T22.22.05).
15. Table editing, found by T13.01.08, T13.04 and T13.05. The identifiers of all 74 built-in styles come from [MS-OE376]; PowerPoint 16.0 gave each one back with its name. A cell made by the Table constructor has no text body; AddTable creates it (FR-TBL-007). The limit of cells is the registered default of 100,000, while section 8 says 200,000, and MaxTableRows and MaxTableColumns are not registered (T13.14.01). FormatSource exists here and in chapter 11, so code that uses both namespaces needs an alias. A new column that copies no neighbor has the average width.
16. Table styles, found by T13.02.01 to T13.02.04. A picture fill cannot be assigned to a style yet, and a background effect can only be an effect list; an effect graph survives while the background is unedited. EnsureBuiltIn copies the definition of a built-in style, which AddCustom then takes as its base.
17. Table formatting, found by T13.04.02 to T13.05.06. Style values report ListStyle as their source level together with SourceRegion; there is no TableStyle level (IR-TBL-006). The background of a table is the fill of tblPr when it paints, else tblBg; StyleBackground gives the second layer. GetEffectiveRegionFormat looks at the style only and checks the range of its index. Built-in styles without a definition in the deck come from the catalog, with PS1305. All measurements were read through the object model of PowerPoint, not from pictures.

