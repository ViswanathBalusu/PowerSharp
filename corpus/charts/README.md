# Visual corpus of charts

Five decks with one chart on each slide, and PowerPoint's picture of every slide. `tools/ChartCorpus/GenerateChartCorpus.cs` makes the decks, `tools/ChartCorpus/Export-ChartCorpus.ps1` saves them in PowerPoint, exports the pictures and reads the boxes of the object model. PowerPoint 16.0 build 20625, 32-bit, from an Office Home & Business 2019 retail installation. License MIT, author PowerSharp team, personal information removed.

| Deck, tag `feature:<deck>` | Slides | Content |
|---|---|---|
| `charts-default` | 82 | Every preset as a new chart |
| `charts-labels` | 82 | Every preset with other data, data labels and a legend |
| `charts-axes` | 82 | Every preset with titles, minor gridlines and other options of its axes |
| `charts-title-legend` | 23 | [Titles, legends and manual layouts](title-legend/README.md) |
| `charts-view3d` | 36 | [Twelve views of columns, surfaces and pies](view3d-grid/README.md) |

The decks and the pictures are not in git (docs/testing/corpus.md). The corpus store holds the decks as PowerPoint saved them, and the pictures as `slide<n>.png`, 1280 x 720, in an archive with the tag `feature:<deck>-reference`. In git are:

- `manifest.json`: deck, slide, type, kind and variant of every chart.
- `reference-boxes.json`: plot area, title, legend and scales of the value axes as PowerPoint reports them, in points. It counts from a point 4 points right of and below the corner of the frame.

Slide 81 of the first three decks is a region map. PowerPoint would ask a map service for it, so it has no picture and no boxes. The object model reports no boxes for the other extended types (slides 74 to 80).

The tests are in `tests/PowerSharp.Rendering.Tests/Charts/Visual`. Their `thresholds.json` names every kind that does not reach the median SSIM of 0.95 (TR-CHR-002), and every chart with a box outside the limits of TR-CHR-010, each with the reason. A test fails when an exception is no longer needed.

To make it again:

```powershell
dotnet run tools/ChartCorpus/GenerateChartCorpus.cs -- <folder> corpus/charts/manifest.json
tools/ChartCorpus/Export-ChartCorpus.ps1 -Application $app -Folder <folder> -Name charts-default -Skip 81
```
