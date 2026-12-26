# Drawn charts for agents

This page tells how an agent sees a chart as it is drawn: where its parts are, which labels were left out, how well it can be read, and what to do about it. How a chart is made and changed is in [Charts for agents](charts.md).

Everything here comes from the engine that also draws the chart, so the numbers are those of the picture. Reading never changes the deck.

## Fields of `chart.layout`

`describe` with the detail level Layout or above adds `chart.layout` when it has a layout engine (`DescribeOptions.Layout`, a `RenderingLayoutProvider`; the MCP server has one). Without it `chart.layoutAvailable` is false and there is no `layout`. This does not mean that the chart is empty.

A box has `x`, `y`, `w` and `h` in EMU on the slide (12,700 EMU are one point) and `xPct`, `yPct`, `wPct` and `hPct` in percent of the chart.

| Level | Field | Content |
|---|---|---|
| Layout | `converged` | false when the plot area was still changing after the last pass; the chart is drawn all the same |
| Layout | `plotArea` | the boxes `inner` (the data) and `outer` (with the axis labels) |
| Layout | `title` | `box` and the number of `lines` |
| Layout | `legend` | `box`, `flow`, and the numbers of `entries` drawn, `truncated` for want of room and `deleted` in the file |
| Layout | `axes` | for each axis `ref`, `role`, `min`, `max`, `majorUnit`, `minorUnit`, `logBase` on a logarithmic axis, `reversed`, `crossesAt`, `displayUnit`, `auto` (which of `min`, `max`, `majorUnit` and `minorUnit` were chosen automatically), `labelRotation` in degrees, `labelSkip` (1 shows every label), `labelLines`, `hiddenLabels` |
| Layout | `dataLabels` | how many are `drawn`, `hidden` and `overlapping` |
| Layout | `series` | for each series `ref`, how many points are `plotted` and `notPlotted`, and `trendlines` with `ref`, `drawn`, `equation`, `rSquared` and the `text` of the label |
| Layout | `notes` | what the engine changed or left out: `kind`, `count` and the diagnostic `code`, such as `PS1702` |
| Layout | `readability` | `score` and `factors`; see below |
| Style | `colors` | `series` and `points` with `ref` and the drawn `fill` and `line`, each as `slot` (the theme color, null for another color) and `hex`; at most 50 points of a series |
| Full | `statistics` | the numbers behind statistical charts: `boxes` (`series`, `category`, `count`, `lowerWhisker`, `lowerQuartile`, `median`, `upperQuartile`, `upperWhisker`, `mean` and the number of `outliers`), `histogram` (`binWidth` and `bins` with `start`, `end`, `count` and, for the first or last open one, `kind`), `waterfall` (for each `point` the running total at its `start` and `end`); `truncated` is true after 1,000 entries |
| Full | `trace` | the decisions of the layout; see below |

Quote `equation`, `rSquared` and `statistics` in the text of a slide instead of computing them again: they are what the reader sees.

```json
{ "layoutAvailable": true, "layout": { "converged": true, "axes": [ { "ref": "slide:256/shape:4/chart/axis:value", "role": "value", "min": 0, "max": 25, "majorUnit": 5, "auto": { "min": true, "max": true, "majorUnit": true, "minorUnit": true } } ], "dataLabels": { "drawn": 10, "hidden": 2, "overlapping": 0 }, "readability": { "score": 95, "factors": [ { "name": "labelRotation", "measured": -45, "penalty": 5 } ] } } }
```

## Pictures with marks and crops

`RenderForVision` with `MarkScope.ChartElements` numbers the parts of each chart: plot area, title, legend and its entries, axes with their titles, series, then points. `MaxPointMarks` limits the points of one chart (default 24, 0 for none). The mark map gives the ref of each number. The first mark of a chart also has a summary of its data, so that the picture can be compared with the numbers. A part that is not drawn has no mark.

`Crop` takes the ref of a part and gives a picture of it with some room around it:

- `slide:256/shape:4/chart/legend` for the legend, `.../chart/axis:value` for an axis, `.../chart/series:1/point:4` for a point;
- floor, walls, and up and down bars have no box of their own, so their crop shows the plot area;
- `workbook`, `sheet:N` and `cell:rRcC` are data and are not drawn.

| Code | Meaning | What to do |
|---|---|---|
| `PSA1701` | The part exists but is not drawn; `found` says why, for example a deleted axis or a legend entry without room. | Show it first, for example with `setLegend` and `visible`, or ask for another part. |
| `PSA1702` | The chart cannot have this part, for example `axis:value` of a pie. | Take one of the steps in `expected`. |

## Lint rules of drawn charts

`lint` with a layout engine checks each chart. A finding names the chart, the part, the measured values and, where a change helps, `suggestedOps` that can be applied as they are. A threshold is set in `LintOptions` with the name given here.

| Rule | It reports | Thresholds | Fix |
|---|---|---|---|
| `PSL1701` | Data labels that cover each other, or a title, tick label or legend. | `maxOverlap` 0.15 | `setDataLabels` with fewer parts or another position (`bestFit` for a pie); `setChartText` with a smaller size |
| `PSL1702` | Category labels left out because they do not fit. | `minSkip` 2 | `setChartType` to bars; `setChartText` with a smaller size |
| `PSL1703` | Category labels turned upright or broken into many lines. | `maxLines` 3 | `setChartType` to bars; `setAxis` with `labelRotation` -45 |
| `PSL1704` | Legend entries cut for want of room. | | `setLegend` with another `position`; `setChartText` with a smaller size |
| `PSL1705` | Two series that can hardly be told apart, also for color-blind readers. | `minDifference` 10, `minSimulatedDifference` 6 | `setSeriesFormat` with another theme color; `setChartStyle` |
| `PSL1706` | Text that is too small on the slide. | `minChartTextSize` 9 | `setChartText` with a larger size |
| `PSL1707` | Text with too little contrast. | `minRatio` 4.5, `minLargeRatio` 3 | `setChartText` with the dark or the light text color of the theme |
| `PSL1708` | Bars, areas or slices that hardly differ from the background and have no outline. | `minRatio` 3 | `setSeriesFormat` with an outline |
| `PSL1709` | A plot area that is too small. | `minShare` 0.3, `minSide` 72 | `setChartLayout` back to automatic; `setLegend` at the bottom; `setAxis` without a title |
| `PSL1710` | Values outside of fixed axis bounds. | | `setAxis` with automatic bounds |
| `PSL1711` | Values that a logarithmic axis cannot show. | | `setAxis` with a linear scale |
| `PSL1712` | A part that was not drawn, with the reason. | | `setTrendline` with `linear`, or `removeTrendline`; nothing for other parts |
| `PSL1713` | A readability score that is too low. | `minReadabilityScore` 60 | the fix of the factor that costs most; `setChartType` when another type reads much better |

Apply one fix, then `describe` or `lint` again: a smaller legend can also make room for labels.

## Readability score

`chart.layout.readability` has a `score` from 0 to 100 and the `factors` that cost something, each with `name`, `measured` and `penalty`. A chart without factors has 100.

| Factor | Measured | Most it costs | Rule |
|---|---|---|---|
| `labelOverlap` | share of the drawn data labels that overlap | 25 | `PSL1701` |
| `hiddenCategoryLabels` | share of the category labels that are left out | 20 | `PSL1702` |
| `labelRotation` | degrees by which labels were turned | 10 | `PSL1703` |
| `legendTruncation` | share of the legend entries that are cut | 15 | `PSL1704` |
| `colorDistinctness` | 1 when two colors are too much alike | 15 | `PSL1705` |
| `smallText` | 1 when a text is too small | 10 | `PSL1706` |
| `textContrast` | 1 when a text has too little contrast | 10 | `PSL1707` |
| `plotAreaFraction` | share of the chart that the plot area has | 10 | `PSL1709` |

## Layout trace

At the detail level Full, `chart.layout.trace` lists what the engine decided, in order, each with `kind`, `ref`, a `reason` in English and `measured` numbers. It answers questions such as why a label is missing.

| Kind | Recorded when |
|---|---|
| `scaleRule` | an automatic bound of an axis was chosen |
| `intervalBudget` | the unit of an axis was chosen |
| `labelStrategy` | category labels were wrapped, turned or left out to fit |
| `labelHidden` | a data label was not drawn |
| `legendTruncated` | entries of the legend were cut |
| `labelMoved` | a data label was moved |
| `layoutFallback` | a value of the file could not be used and was replaced |
| `iterationSummary` | the passes of the layout ended |
| `limitApplied` | a limit cut the chart |
| `trendlineSkipped` | a trendline could not be computed |

## Options of a render

`RenderOptions.Charts`, also as `VisionRenderOptions.Render.Charts`, changes how charts are drawn, not the deck. All are off or automatic unless set, because PowerPoint does not draw charts so.

| Option | Effect |
|---|---|
| `ColorVisionSafe` | Patterns, dashes and markers tell the series apart besides their colors. |
| `ResolveLabelCollisions` | Overlapping data labels move to a free place, with a line to their point. |
| `Accessibility.DataTable` | `Auto` adds the data as a table for screen readers to tagged output such as PDF, `Always` to every output that can have it, `Off` to none. |
| `Accessibility.MaxDataTableCells` | The most cells of this table (2,000). |
| `Accessibility.UseSummaryAltText` | A chart without alternative text gets a summary of its data as one (default true). |

In JSON the first three are the optional object `charts`, whose members keep their defaults when they are left out and which refuses other members:

```json
{ "charts": { "colorVisionSafe": true, "resolveLabelCollisions": true, "dataTable": "always" } }
```

| Where | How |
|---|---|
| Tool `render_slide` | the argument `charts` |
| Tool `export_presentation` and `ExportOperations` | the member `charts` of the request, for every format that draws charts; the schema is `export-request` |
| `VisionRenderOptions.FromJson` | the member `charts`, which becomes `Render.Charts` |

`dataTable` is `off`, `auto` or `always`, and matters only to a tagged file: an image has no table for screen readers. In code `VisionChartOptions` is the same object.

To keep such a change in the deck, use `setSeriesFormat` or `setDataLabels`.
