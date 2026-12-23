# Chart cache observations

`manifest.json` records, for each fixture, the cells of a small workbook (with hidden rows and columns, `plotVisOnly`, `dispBlanksAs` and `dispNaAsBlank`) and the caches that the chart engine of Office wrote for it. The files themselves are not kept: Office writes user metadata into them, and they cannot be rebuilt without Office. `tests/PowerSharp.Conformance/Charts/Data/RefreshObservationTests.cs` builds a workbook and a chart from each record and compares the refreshed caches.

Measured with Excel 16.0 build 20625 (32-bit, Office Home & Business 2019). PowerPoint uses the same chart engine, but it was not the program measured.

| Case | Cache |
|---|---|
| Hidden row or column, `plotVisOnly` true | Hidden positions are left out of categories and values; the later points move up and `ptCount` counts the shown ones. A series in a hidden column keeps its name; its values have no number cache. |
| Hidden cells, `plotVisOnly` false | All cells are points. |
| Multi-level categories with a hidden row | The group label of the hidden row is lost. |
| Blank in values | No `pt`. |
| Text in values, including `"12"` and `=""` | `0`. |
| `#N/A` in values | `#N/A`. |
| Other errors in values | `0`. |
| `TRUE` / `FALSE` in values | `1` / `0`. |
| Categories that are not all numbers | A string cache with the displayed texts. |

Differences from Office, by choice: the series `formatCode` is the format of the first shown cell (Office's choice was not consistent; the effective format of each point is the same), numbers are written in the shortest form that reads back, and the name of a series that comes from an empty cell has no cached point (Office writes `ptCount` 1 without a point).

Extended (cx) charts: the workbooks that Excel saved for waterfall and treemap charts hold no caches, so nothing could be observed; they follow the rules above.
