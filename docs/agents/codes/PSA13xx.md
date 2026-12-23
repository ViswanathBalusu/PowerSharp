# Table operation error codes PSA1301 to PSA1312

The error catalog of the table operations (spec 13 section 12.4, FR-TBL-402). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json` and listed in [the code reference](../../reference/codes.md)), with the remediation text below; the operation sets `hint` from the facts of the request. PSA1312 is a warning on the result of an operation that succeeded.

This page is written by hand next to `src/PowerSharp/Agent/Operations/Tables/TableOperationErrors.cs`; the test `TableErrorCatalogTests` checks it.

## PSA1301

- Name: `CellAddressOutOfRange`
- Meaning: Cell address out of range.
- Severity: error
- Raised by: every table operation that names rows, columns or cells

Remediation: A row, column or range lies outside the table. Use zero-based indexes below the row and column counts that the error gives.

## PSA1302

- Name: `RangePartiallyOverlapsExistingMergedArea`
- Meaning: Range partially overlaps an existing merged area.
- Severity: error
- Raised by: `mergeCells`

Remediation: The range overlaps a merged area without containing it. Extend the range to contain the whole area that the error names, or set allowSplitting to true to unmerge it first.

## PSA1303

- Name: `DataBlockExceedsTable`
- Meaning: Data block exceeds the table.
- Severity: error
- Raised by: `setCells`

Remediation: The values do not fit into the table from the start cell. Set extend to true to add the missing rows and columns, or give fewer values.

## PSA1304

- Name: `CannotDeleteEveryRowOrColumn`
- Meaning: Cannot delete every row or column.
- Severity: error
- Raised by: `deleteRows`, `deleteColumns`

Remediation: The delete would remove every row or column, and a table has at least one of each. Delete the table shape with deleteElement instead.

## PSA1305

- Name: `UnknownTableStyle`
- Meaning: Unknown table style.
- Severity: error
- Raised by: `addTable`, `setTableStyle`

Remediation: No table style has this name or ID. Use one of the names that the error lists, the style ID in braces, or none.

## PSA1306

- Name: `InvalidSplitCounts`
- Meaning: Invalid split counts.
- Severity: error
- Raised by: `splitCell`

Remediation: The split counts are not valid for this cell. Give columns and rows from 1 to 100 that leave each new cell wider than 4 EMU.

## PSA1307

- Name: `TargetIsNotTableOrTable`
- Meaning: Target is not a table or table cell.
- Severity: error
- Raised by: every table operation

Remediation: The target is not a table or a table cell, as the operation needs; the error names what it is. Use a ref from the DeckView.

## PSA1308

- Name: `MergeRangeMustBeRectangular`
- Meaning: Merge range must be rectangular and contain at least two cells.
- Severity: error
- Raised by: `mergeCells`

Remediation: A merge needs a rectangle of at least two cells. Give range with rowSpan and columnSpan, or two corner cells as from and to.

## PSA1309

- Name: `TableSizeLimitExceeded`
- Meaning: Table size limit exceeded.
- Severity: error
- Raised by: `addTable`, `setCells`, `insertRows`, `insertColumns`, `splitCell`

Remediation: The table would exceed a limit on rows, columns or cells, which the error gives. Add fewer, or split the data over several tables.

## PSA1310

- Name: `WidthOrHeightOutOfRange`
- Meaning: Width or height out of range.
- Severity: error
- Raised by: `addTable`, `insertColumns`, `setColumnWidth`, `setRowHeight`, `autoFitTable`

Remediation: A width or height is out of range. Give a positive size that leaves room for the other columns when keepTableWidth is true, and exactly one of the size and equal.

## PSA1311

- Name: `AutoFitNeedsRenderingLayoutServices`
- Meaning: Auto-fit needs the rendering layout services.
- Severity: error
- Raised by: `addTable`, `autoFitTable`

Remediation: Auto-fit measures text, which needs the layout services of the package PowerSharp.Rendering. Reference it and set ApplyOptions.Layout to RenderingLayoutServices.Create().

## PSA1312

- Name: `CellsStillOverflowAfterAutoFit`
- Meaning: Cells still overflow after auto-fit.
- Severity: warning
- Raised by: `autoFitTable`

Remediation: A word is wider than its cell, or the table is still higher than the target, after autoFitTable; the operation succeeded. Give more room, use the mode both, lower minFontSize or shorten the text.
