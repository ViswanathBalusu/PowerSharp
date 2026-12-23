# Chart operation error codes PSA1601 to PSA1621

The error catalog of the chart operations (spec 16 section 12.4, FR-CHM-431). Every code is in the embedded catalog (`codes.json`, generated from `eng/diagnostics/registry.json`); the operation sets `hint` from the facts of the request. PSA1605, PSA1612, PSA1618 and PSA1620 belong to operations that are not there yet.

The codes are written next to `src/PowerSharp/Agent/Operations/Charts/ChartErrorCodes.cs`; the test `ChartErrorCatalogTests` checks them.

## PSA1601

- Name: `UnknownChartType`
- Meaning: The type name is not a ChartType value; found lists close names.
- Severity: error
- Raised by: the chart operations

Remediation: Use a ChartType name such as clusteredColumn; found lists close names.

## PSA1602

- Name: `DataShapeInvalid`
- Meaning: The data does not fit the type (for example stock without three or four series, bubble without sizes, references not rectangular); the hint names the expected shape.
- Severity: error
- Raised by: the chart operations

Remediation: Give data of the shape that the type needs: values per series, xValues for scatter and bubble, three or four series for stock.

## PSA1603

- Name: `CombinationNotAllowed`
- Meaning: A combination rule was violated; found names the rule and the conflicting group.
- Severity: error
- Raised by: the chart operations

Remediation: Change the type of the whole chart with setChartType, or use a type that combines with the other series.

## PSA1604

- Name: `IndexOutOfRange`
- Meaning: Series, point, group, trendline or legend-entry index out of range; expected gives the valid range.
- Severity: error
- Raised by: the chart operations

Remediation: Use an index or a name from the DeckView; expected gives the range.

## PSA1605

- Name: `DataParseError`
- Meaning: CSV or JSON input could not be read; row, column and reason are given.
- Severity: error
- Raised by: csv and json data (not there yet)

Remediation: Send data that parses: check the delimiter, the quotes and the JSON pointer.

## PSA1606

- Name: `PropertyNotSupportedByKind`
- Meaning: The property does not apply to this chart or series kind; the hint lists kinds that support it.
- Severity: error
- Raised by: the chart operations

Remediation: The chart or series kind has no such property; change the type first or leave the property out.

## PSA1607

- Name: `AxisNotFound`
- Meaning: No axis with that role exists; the hint suggests setSeriesType with a secondary axis group.
- Severity: error
- Raised by: the chart operations

Remediation: Use the ref of an axis, such as .../chart/axis:value; setSeriesType with axisGroup secondary makes a secondary axis.

## PSA1608

- Name: `InvalidNumberFormat`
- Meaning: The number format code is invalid; the parser error is given.
- Severity: error
- Raised by: the chart operations

Remediation: Use a number format code such as #,##0 or 0.0%.

## PSA1609

- Name: `FormulaSyntaxError`
- Meaning: The formula or reference text is invalid; the position is given.
- Severity: error
- Raised by: the chart operations

Remediation: Correct the formula; write it as in a spreadsheet, with or without the leading =.

## PSA1610

- Name: `CircularReference`
- Meaning: The edit creates a circular reference; the cycle is given.
- Severity: error
- Raised by: the chart operations

Remediation: Change a formula so that no cell depends on itself.

## PSA1611

- Name: `InvalidCellReference`
- Meaning: Unknown sheet or out-of-range cell.
- Severity: error
- Raised by: the chart operations

Remediation: Use a reference such as Sheet1!B2 that names a sheet of the workbook.

## PSA1612

- Name: `ResolverRequired`
- Meaning: Linked data needs an IResourceResolver that is not configured.
- Severity: error
- Raised by: external workbook links (not there yet)

Remediation: Give a resolver for external workbooks, or embed the workbook.

## PSA1613

- Name: `LabelPositionNotAllowed`
- Meaning: The data-label position is not allowed for the kind; allowed positions are listed.
- Severity: error
- Raised by: the chart operations

Remediation: Use one of the label positions that expected lists.

## PSA1614

- Name: `InvalidManualLayout`
- Meaning: Non-finite values, or inner on an element other than the plot area.
- Severity: error
- Raised by: the chart operations

Remediation: Give auto, or finite fractions of the chart for x, y, width and height.

## PSA1615

- Name: `PivotChartNotEditable`
- Meaning: The chart is bound to a pivot table.
- Severity: error
- Raised by: the chart operations

Remediation: Change the data in the pivot table; the chart follows it.

## PSA1616

- Name: `WorkbookNotEditable`
- Meaning: The workbook is not editable and recovery from caches is disabled.
- Severity: error
- Raised by: the chart operations

Remediation: The workbook cannot be edited; set the data with setChartData after replacing the workbook.

## PSA1617

- Name: `ExtendedFeatureNotSupported`
- Meaning: The feature does not apply to extended charts (for example trendlines on treemaps).
- Severity: error
- Raised by: the chart operations

Remediation: Extended chart types are not supported by this operation; use a classic chart type.

## PSA1618

- Name: `TableNotUsableAsData`
- Meaning: The table shape is empty or has merged cells in the data area.
- Severity: error
- Raised by: `addChart` with `tableRef` (not there yet)

Remediation: Point at a table with a header row and at least one column of numbers.

## PSA1619

- Name: `LimitExceeded`
- Meaning: A limit of section 8.3 would be exceeded.
- Severity: error
- Raised by: the chart operations

Remediation: Stay within the limit that the message names.

## PSA1620

- Name: `UnknownStyleOrPalette`
- Meaning: The style number or palette name is unknown.
- Severity: error
- Raised by: `setChartStyle` (not there yet)

Remediation: Use a style from 1 to 48 and a palette name of the catalog.

## PSA1621

- Name: `NoWorkbook`
- Meaning: The chart has only literals; pass createWorkbook: true.
- Severity: error
- Raised by: the chart operations

Remediation: Set createWorkbook to true, or set the data with setChartData.
