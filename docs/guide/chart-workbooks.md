# Chart workbooks

A chart keeps its data in an embedded workbook (or links to an external one). The program continues from [charts.md](charts.md).

## Cells, formulas, recalculation and refresh

`Recalculate` evaluates formulas; `Refresh` writes the caches of the chart from the cells. Both take a cancellation token. A function that would reach outside the workbook (`WEBSERVICE`, `CALL`) gives `#NAME?`; nothing is executed.

```csharp
ChartWorkbook workbook = chart.Data.GetWorkbook();
Worksheet sheet = workbook.Worksheets[0];
sheet[1, 1].SetFormula("10+2");
_ = workbook.Recalculate();
_ = chart.Data.Refresh();
```

## Data from text

`Bind` takes CSV, JSON, rows or a `DataTable`.

```csharp
ChartBindingResult bound = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9"));
```

## External links and recovery

A linked workbook is opened only through `IResourceResolver`; without one PS1609 is reported and the caches stay. A missing or damaged embedded workbook is rebuilt from the caches when an edit needs it, and `CreateWorkbookFromCaches` does it on request. Macro projects of Xlsm workbooks are kept and never run.

```csharp
using var copy = new MemoryStream();
chart.Data.CopyWorkbookTo(copy);
chart.Data.LinkExternalWorkbook(new Uri("sales.xlsx", UriKind.Relative), new ExternalWorkbookLinkOptions { UpdateChartData = false });
chart.Data.EmbedWorkbook();
```
