# Table operations

The operations of spec 13 section 12.3. Refs come from the `DeckView`: `@slide` stands for the ref of a slide, `@table` for the ref of a table and `@cell` for the ref of one of its cells. Rows and columns are counted from 0, also in a right-to-left table. Every operation is atomic: when it reports an error, nothing changes. The schema of each operation is `schemas/agent/operations/<name>.schema.json`.

Value types:

- **Cell value**: a string, a number, a Boolean, `null` (leave the cell as it is) or an object with text and formatting.
- **Cell range**: `{ "row": 0, "column": 0, "rowSpan": 2, "columnSpan": 2 }`.
- **Selection of rows or columns**: an index, `{ "from": 1, "to": 3 }` with both ends included, or `"all"`.
- **Table options**: `firstRow`, `firstColumn`, `lastRow`, `lastColumn`, `bandedRows`, `bandedColumns`, `rightToLeft`; what is left out stays.

## addTable

Creates a table from `rows` and `columns`, or from `headers` and `data`. `style` is a name, a style ID or `none`; `fit` fits columns, text or both to the content.

```json
{ "op": "addTable", "parent": "@slide", "headers": ["Region", "Revenue"], "data": [["North", "12"], ["South", "9"]], "style": "Medium Style 2 - Accent 1" }
```

## setCells

Writes a block of values from `start`, row by row. `extend` adds rows and columns when the block needs them; `expectText` rejects the operation when the start cell holds other text.

```json
{ "op": "setCells", "target": "@table", "start": { "row": 1, "column": 0 }, "values": [["North", "12"], ["South", "9"]] }
```

## setTableStyle

Sets the style, the parts of it that show, or both. Formats of single cells stay.

```json
{ "op": "setTableStyle", "target": "@table", "style": "Light Style 1 - Accent 2", "options": { "firstRow": true, "bandedRows": true } }
```

## setTableBackground

Sets the fill behind all cells and the effects of the table as a whole. `"none"` declares no fill, `"inherit"` gives the table the background of its style again.

```json
{ "op": "setTableBackground", "target": "@table", "fill": "accent1", "effects": { "outerShadow": { "blur": "4pt", "distance": "3pt" } } }
```

## setCellFormat

Sets fill, borders, margins and text placement of the cells in `targets`, or of `range` in the table `target`.

```json
{ "op": "setCellFormat", "target": "@table", "range": { "row": 0, "column": 0, "rowSpan": 1, "columnSpan": 3 }, "format": { "fill": "accent2", "anchor": "middle" } }
```

## insertRows

Inserts `count` rows before `index`. `formatFrom` says which neighbour they copy; `values` gives their text.

```json
{ "op": "insertRows", "target": "@table", "index": 1, "count": 2, "formatFrom": "below" }
```

## insertColumns

Inserts columns before `index`. The table keeps its width, as in PowerPoint; `keepTableWidth: false` widens it.

```json
{ "op": "insertColumns", "target": "@table", "index": 1, "keepTableWidth": false }
```

## deleteRows

Deletes `count` rows from `index`. A merged area that reaches out of the run is an error unless `wholeMergeAreas` is true. Destructive.

```json
{ "op": "deleteRows", "target": "@table", "index": 2, "count": 1 }
```

## deleteColumns

Deletes columns, with the same rule for merged areas as `deleteRows`. Destructive.

```json
{ "op": "deleteColumns", "target": "@table", "index": 2 }
```

## mergeCells

Merges `range`, or the rectangle between the cell refs `from` and `to`. `text` says whether the texts of the covered cells are joined or dropped.

```json
{ "op": "mergeCells", "target": "@table", "range": { "row": 0, "column": 0, "rowSpan": 1, "columnSpan": 2 }, "text": "concatenate" }
```

## splitCell

Splits a cell into `columns` and `rows`.

```json
{ "op": "splitCell", "target": "@cell", "columns": 2, "rows": 1 }
```

## setColumnWidth

Gives columns a `width`, or shares their widths with `equal`.

```json
{ "op": "setColumnWidth", "target": "@table", "columns": { "from": 0, "to": 1 }, "equal": true }
```

## setRowHeight

Gives rows a minimal `height`, or shares their heights with `equal`. A row is never drawn lower than its text.

```json
{ "op": "setRowHeight", "target": "@table", "rows": "all", "height": "36pt" }
```

## autoFitTable

Fits columns, text or both to the content and reports what still overflows. It needs the layout services of `PowerSharp.Rendering`; without them it is an error (`PSA1311`), so the example is not part of a plain document.

```json rendering
{ "op": "autoFitTable", "target": "@table", "mode": "columns" }
```

## importWorkbookTable

Adds a table with the texts and the look of a range of an Excel workbook or a CSV file. `source` has one of `blob`, `dataUri` and `path`. `range` is an A1 reference with the name of its sheet, a defined name or a table of the workbook. Hidden rows and columns are left out. `applyCellStyles` set to `false` gives the table style of the deck instead of the formats of the cells. The result has the import report. With `recordProvenance`, which is on, `refreshImported` can read the range again.

```json
{ "op": "importWorkbookTable", "source": { "dataUri": "data:text/csv;base64,UmVnaW9uLFJldmVudWUKTm9ydGgsMTIKU291dGgsOQo=" }, "range": "A1:B3", "slide": "@slide" }
```

## Errors

| Code | Meaning |
|---|---|
| `PSA1301` | A cell, row or column is not in the table. |
| `PSA1302` | A range takes only part of a merged area. |
| `PSA1303` | A block of values is larger than the table and `extend` is not set. |
| `PSA1304` | The operation would delete every row or column. |
| `PSA1305` | There is no table style of that name or ID. |
| `PSA1306` | The split counts are not possible for the cell. |
| `PSA1307` | The target is not a table or a table cell. |
| `PSA1308` | A merge range is not a rectangle of at least two cells. |
| `PSA1309` | The table would pass a size limit. |
| `PSA1310` | A width or height is out of range. |
| `PSA1311` | Auto-fit needs the layout services of the rendering package. |
| `PSA1312` | Warning: cells still overflow after auto-fit. |

## Lint rules

| Rule | Finds |
|---|---|
| `PSL1301` | A table whose cells are all empty. |
| `PSL1302` | Merged cells in the header row, or merges across header and body rows. |
| `PSL1303` | A table that reaches below the slide after its rows grew. |
| `PSL1304` | Text that is clipped in a cell. |
| `PSL1305` | A style that is neither built in nor part of the presentation. |
| `PSL1306` | The header-row option on an empty first row. |
| `PSL1307` | A column narrower than 0.3 inch that holds text. |
| `PSL1308` | More than 100 cells with text in one table on a slide. |
