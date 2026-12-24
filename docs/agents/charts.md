# Charts for agents

A chart operation works on the ref of a chart (`slide:256/shape:4/chart`) or of one of its parts. `addChart` makes a chart on a slide. The schema of every operation is in [the chart schema catalog](schemas/charts/README.md); the general rules of batches are those of the other operations.

## Chart ref steps

A ref starts at the slide and the frame of the chart, then names the parts.

| Ref | Part |
|---|---|
| `slide:256/shape:4/chart` | the chart |
| `slide:256/shape:4/chart/title` | its title |
| `slide:256/shape:4/chart/legend` and `.../legend/legendEntry:0` | the legend and an entry of it |
| `slide:256/shape:4/chart/series:1` | the second series |
| `slide:256/shape:4/chart/series:1/point:4` | its fifth point |
| `.../series:1/dataLabels`, `.../point:4/dataLabels` | data labels |
| `.../series:1/trendline:0`, `.../series:1/errorBars:y` | trendlines and error bars |
| `.../chart/axis:category`, `axis:value`, `axis:secondaryValue`, `axis:secondaryCategory`, `axis:series` | the axes; `.../axis:value/title` is the title of one |
| `.../chart/plotArea`, `dataTable`, `floor`, `backWall`, `sideWall`, `upBars`, `downBars` | other parts |
| `.../chart/shape:2` | a shape drawn on the chart; the operations for shapes and text work on it |
| `.../chart/workbook` and `.../workbook/sheet:0/cell:r0c2` | the embedded workbook and its cells |

## Chart fields of a DeckView

A chart frame has a `chart` object. What is in it depends on the detail level.

| Level | Fields |
|---|---|
| Outline | the frame only, with its `ref` |
| Content | `type`, `family`, `title`, `categories` or `categoryLevels` with their `counts`, `series` (each with `ref`, `name`, `values`, `xValues`, `sizes` or `bubbleSizes`, `points` and `truncated` when cut), `legend` (`visible`, `position`, `overlay`), `axes` (`ref`, `role`, `title`, `min`, `max`), `dataSource` (`workbook`, `externalLink`, `header`, `sheets`, `rows`, `formulaCount`, `unsupportedFunctions`, `staleCaches`, `recovered`, `protected`, `pivotChart`), `summary` (with `applyChartSummary` to write it), `shapes` (the shapes drawn on the chart, each with `ref`, `name`, `text` and its corners `from` and `to` as fractions of the chart; one of a fixed size has `width` and `height` in place of `to`), `extended` |
| Layout | what Content has, and `position`, `size`, `width`, `height`, `layout`, `titleLayout` |
| Full | what Layout has, and `style`, `color`, `fill`, `line`, `font`, `format`, `marker`, `dataLabels` (`show`, `position`, `numberFormat`, `separator`, `valueFromCells`), `trendlines` (`order`, `period`, `displayEquation`, `displayRSquared`), `errorBars`, `minorUnit`, `majorUnit`, `logBase`, `reversed`, `crosses`, `crossesAt`, `tickLabelRotation`, `tickLabelSkip`, `displayUnits`, `deleted`, `axisGroup`, `binning` (`binCount`, `binWidth`), `parentLabelLayout`, `quartileMethod`, `regionLabels`, `projection`, `subtotals`, `notes`, `preserved` |

At the detail level Layout, `layoutAvailable` tells whether a layout engine was given in `DescribeOptions.Layout`. If it is true, `layout` holds what the engine computed: where the parts of the chart are and which labels were left out. If it is false, nothing is known about the drawn chart, which does not mean that it is empty.

`DescribeOptions.ChartDataTables` adds the data of each chart as a table with `dataRange`. Long series are cut with `truncated`, keeping the figures `count`, `min`, `max`, `sum`, `trend` and `percentage`.

```json
{ "chart": { "type": "clusteredColumn", "title": "Sales", "categories": ["Q1", "Q2"], "series": [ { "ref": "slide:256/shape:4/chart/series:0", "name": "North", "values": [1, 2] } ] } }
```

All chart fields by name: `code`, `hex`, `sourceLinked`, `theme`, `area`, `axes`, `axisGroup`, `binCount`, `binning`, `binWidth`, `bubbleSizes`, `categories`, `categoryLevels`, `chart`, `color`, `count`, `counts`, `crosses`, `crossesAt`, `dataLabels`, `dataRange`, `dataSource`, `deleted`, `displayEquation`, `displayRSquared`, `displayUnits`, `errorBars`, `errors`, `extended`, `externalLink`, `family`, `fill`, `font`, `format`, `formulaCount`, `from`, `header`, `height`, `kind`, `layout`, `legend`, `line`, `logBase`, `majorUnit`, `marker`, `max`, `min`, `minorUnit`, `name`, `notes`, `numberFormat`, `order`, `overlay`, `parentLabelLayout`, `percentage`, `period`, `pivotChart`, `plotArea`, `point`, `points`, `position`, `preserved`, `projection`, `protected`, `quartileMethod`, `recovered`, `ref`, `regionLabels`, `reversed`, `role`, `rows`, `separator`, `series`, `shapes`, `sheets`, `show`, `size`, `sizes`, `staleCaches`, `style`, `subtotals`, `sum`, `summary`, `symbol`, `target`, `text`, `tickLabelRotation`, `tickLabelSkip`, `title`, `titleLayout`, `to`, `trend`, `trendlines`, `truncated`, `type`, `unsupportedFunctions`, `value`, `valueFromCells`, `values`, `visible`, `width`, `workbook`, `x`, `xValues`, `y`.

## Operations

### addChart

The Charts operation addChart: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `slide` | string | yes |  |
| `bounds` | boundsValue | yes |  |
| `type` | string | yes |  |
| `data` | object or null | no |  |
| `csv` | string or null | no |  |
| `json` | object or null | no |  |
| `tableRef` | string or null | no |  |
| `title` | any | no |  |
| `legend` | string or null | no |  |
| `style` | integer or null | no |  |
| `palette` | string or null | no |  |
| `dataLabels` | object or null | no |  |
| `numberFormat` | string or null | no |  |
| `altText` | string or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"addChart","slide":"slide:256","bounds":{"x":"1in","y":"1in","width":"6in","height":"4in"},"type":"clusteredColumn","data":{"categories":["Q1","Q2"],"series":[{"name":"North","values":[1,2]}]}} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"addChart","slide":"slide:999999","bounds":{"x":"1in","y":"1in","width":"6in","height":"4in"},"type":"clusteredColumn","data":{"categories":["Q1","Q2"],"series":[{"name":"North","values":[1,2]}]}} ] }
```

Result: `rejected` with `PSA3803`.

### applyChartSummary

The Charts operation applyChartSummary: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `overwrite` | boolean | no |  |
| `includeTitle` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"applyChartSummary","target":"slide:256/shape:4/chart","includeTitle":true} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"applyChartSummary","target":"slide:999999/shape:9999/chart","includeTitle":true} ] }
```

Result: `rejected` with `PSA3803`.

### setChartData

The Charts operation setChartData: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `categories` | any | no |  |
| `series` | array or null | no |  |
| `seriesUpdates` | array or null | no |  |
| `matchSeriesBy` | any | no | `position`, `name` |
| `csv` | string or null | no |  |
| `json` | object or null | no |  |
| `tableRef` | string or null | no |  |
| `removeExtraSeries` | boolean or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartData","target":"slide:256/shape:4/chart","categories":["Q1","Q2"],"series":[{"name":"Sales","values":[12,15]}]} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartData","target":"slide:999999/shape:9999/chart","categories":["Q1","Q2"],"series":[{"name":"Sales","values":[12,15]}]} ] }
```

Result: `rejected` with `PSA3803`.

### setPointValue

The Charts operation setPointValue: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `value` | number or null | yes |  |
| `xValue` | number or null | no |  |
| `bubbleSize` | number or null | no |  |
| `expectValue` | any | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setPointValue","target":"slide:256/shape:4/chart/series:0/point:1","value":18,"expectValue":15} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setPointValue","target":"slide:999999/shape:9999/chart","value":18,"expectValue":15} ] }
```

Result: `rejected` with `PSA3803`.

### addSeries

The Charts operation addSeries: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `name` | string | yes |  |
| `values` | array | yes |  |
| `xValues` | array or null | no |  |
| `bubbleSizes` | array or null | no |  |
| `type` | string or null | no |  |
| `axisGroup` | any | no | `primary`, `secondary`, `` |
| `position` | integer or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"addSeries","target":"slide:256/shape:4/chart","name":"Cost","values":[7,null]} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"addSeries","target":"slide:999999/shape:9999/chart","name":"Cost","values":[7,null]} ] }
```

Result: `rejected` with `PSA3803`.

### deleteSeries

The Charts operation deleteSeries: destructive.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `clearCells` | boolean | no |  |
| `expectText` | string or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"deleteSeries","target":"slide:256/shape:4/chart/series:1","expectText":"Cost"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"deleteSeries","target":"slide:999999/shape:9999/chart","expectText":"Cost"} ] }
```

Result: `rejected` with `PSA3803`.

### moveSeries

The Charts operation moveSeries: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `position` | integer | yes |  |
| `expectText` | string or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"moveSeries","target":"slide:256/shape:4/chart/series:1","position":0} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"moveSeries","target":"slide:999999/shape:9999/chart","position":0} ] }
```

Result: `rejected` with `PSA3803`.

### setChartType

The Charts operation setChartType: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `type` | string | yes |  |
| `keepFormatting` | boolean or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartType","target":"slide:256/shape:4/chart","type":"clusteredBar"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartType","target":"slide:999999/shape:9999/chart","type":"clusteredBar"} ] }
```

Result: `rejected` with `PSA3803`.

### setSeriesType

The Charts operation setSeriesType: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `type` | string | yes |  |
| `axisGroup` | any | no | `primary`, `secondary`, `` |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setSeriesType","target":"slide:256/shape:4/chart/series:1","type":"line","axisGroup":"secondary"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setSeriesType","target":"slide:999999/shape:9999/chart","type":"line","axisGroup":"secondary"} ] }
```

Result: `rejected` with `PSA3803`.

### setChartTitle

The Charts operation setChartTitle: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `text` | any | no |  |
| `overlay` | boolean or null | no |  |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `bold` | boolean or null | no |  |
| `color` | any | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartTitle","target":"slide:256/shape:4/chart","text":"Sales by quarter","bold":true} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartTitle","target":"slide:999999/shape:9999/chart","text":"Sales by quarter","bold":true} ] }
```

Result: `rejected` with `PSA3803`.

### setLegend

The Charts operation setLegend: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `visible` | boolean or null | no |  |
| `position` | any | no | `bottom`, `topRight`, `left`, `right`, `top`, `` |
| `overlay` | boolean or null | no |  |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `hiddenEntries` | array or null | no |  |
| `shownEntries` | array or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setLegend","target":"slide:256/shape:4/chart","visible":true,"position":"bottom"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setLegend","target":"slide:999999/shape:9999/chart","visible":true,"position":"bottom"} ] }
```

Result: `rejected` with `PSA3803`.

### setAxis

The Charts operation setAxis: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `visible` | boolean or null | no |  |
| `title` | any | no |  |
| `min` | any | no |  |
| `max` | any | no |  |
| `majorUnit` | any | no |  |
| `minorUnit` | any | no |  |
| `logBase` | any | no |  |
| `reversed` | boolean or null | no |  |
| `numberFormat` | object or null | no |  |
| `tickLabelPosition` | any | no | `high`, `low`, `nextTo`, `none`, `` |
| `majorTickMark` | any | no | `cross`, `inside`, `none`, `outside`, `` |
| `minorTickMark` | any | no | `cross`, `inside`, `none`, `outside`, `` |
| `majorGridlines` | boolean or null | no |  |
| `minorGridlines` | boolean or null | no |  |
| `crosses` | any | no |  |
| `displayUnits` | any | no |  |
| `labelRotation` | number or null | no | at least -90; at most 90 |
| `tickLabelSkip` | any | no |  |
| `tickMarkSkip` | any | no |  |
| `categoryType` | string or null | no |  |
| `baseTimeUnit` | any | no | `days`, `months`, `years`, `` |
| `position` | any | no | `bottom`, `left`, `right`, `top`, `` |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setAxis","target":"slide:256/shape:4/chart/axis:value","min":0,"max":"auto","majorGridlines":true,"numberFormat":{"code":"#,##0"}} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setAxis","target":"slide:999999/shape:9999/chart","min":0,"max":"auto","majorGridlines":true,"numberFormat":{"code":"#,##0"}} ] }
```

Result: `rejected` with `PSA3803`.

### setDataLabels

The Charts operation setDataLabels: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `show` | object or null | no |  |
| `position` | any | no | `bestFit`, `bottom`, `center`, `insideBase`, `insideEnd`, `left`, `outsideEnd`, `right`, `top`, `` |
| `numberFormat` | object or null | no |  |
| `separator` | string or null | no |  |
| `leaderLines` | boolean or null | no |  |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `color` | any | no |  |
| `text` | any | no |  |
| `valueFromCellsRange` | string or null | no |  |
| `delete` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setDataLabels","target":"slide:256/shape:4/chart/series:0","show":{"value":true},"position":"outsideEnd"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setDataLabels","target":"slide:999999/shape:9999/chart","show":{"value":true},"position":"outsideEnd"} ] }
```

Result: `rejected` with `PSA3803`.

### setWorkbookCells

The Charts operation setWorkbookCells: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `anchor` | string | yes |  |
| `values` | array | yes |  |
| `numberFormat` | string or null | no |  |
| `recalculate` | boolean or null | no |  |
| `createWorkbook` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setWorkbookCells","target":"slide:256/shape:4/chart","anchor":"Sheet1!B2","values":[[14,{"formula":"B2*2"}]]} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setWorkbookCells","target":"slide:999999/shape:9999/chart","anchor":"Sheet1!B2","values":[[14,{"formula":"B2*2"}]]} ] }
```

Result: `rejected` with `PSA3803`.

### switchRowColumn

The Charts operation switchRowColumn: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"switchRowColumn","target":"slide:256/shape:4/chart"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"switchRowColumn","target":"slide:999999/shape:9999/chart"} ] }
```

Result: `rejected` with `PSA3803`.

### linkExternalWorkbook

The Charts operation linkExternalWorkbook: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `uri` | string | yes |  |
| `autoUpdate` | boolean | no |  |
| `refresh` | boolean or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"linkExternalWorkbook","target":"slide:256/shape:4/chart","uri":"data/sales.xlsx"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"linkExternalWorkbook","target":"slide:999999/shape:9999/chart","uri":"data/sales.xlsx"} ] }
```

Result: `rejected` with `PSA3803`.

### embedWorkbook

The Charts operation embedWorkbook: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"embedWorkbook","target":"slide:256/shape:4/chart"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"embedWorkbook","target":"slide:999999/shape:9999/chart"} ] }
```

Result: `rejected` with `PSA3803`.

### refreshChartData

The Charts operation refreshChartData: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `mode` | any | no | `incremental`, `full`, `` |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"refreshChartData","target":"deck"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"refreshChartData","target":"slide:999999/shape:9999/chart"} ] }
```

Result: `rejected` with `PSA3803`.

### setChartStyle

The Charts operation setChartStyle: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `style` | integer or null | no |  |
| `palette` | string or null | no |  |
| `keepOverrides` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartStyle","target":"slide:256/shape:4/chart","palette":"Accessible1"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartStyle","target":"slide:999999/shape:9999/chart","palette":"Accessible1"} ] }
```

Result: `rejected` with `PSA3803`.

### setChartExOptions

The Charts operation setChartExOptions: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `binning` | object or null | no |  |
| `quartileMethod` | any | no | `exclusive`, `inclusive`, `` |
| `showMeanLine` | boolean or null | no |  |
| `showMeanMarkers` | boolean or null | no |  |
| `showInnerPoints` | boolean or null | no |  |
| `showOutliers` | boolean or null | no |  |
| `parentLabelLayout` | any | no | `none`, `banner`, `overlapping`, `` |
| `subtotals` | array or null | no |  |
| `showConnectorLines` | boolean or null | no |  |
| `regionLabels` | any | no | `none`, `bestFitOnly`, `showAll`, `` |
| `projection` | any | no | `automatic`, `mercator`, `miller`, `robinson`, `albers`, `` |
| `area` | any | no | `automatic`, `dataOnly`, `postalCode`, `county`, `state`, `countryRegion`, `countryRegionList`, `world`, `` |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartExOptions","target":"slide:256/shape:4/chart","binning":{"binCount":8}} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartExOptions","target":"slide:999999/shape:9999/chart","binning":{"binCount":8}} ] }
```

Result: `rejected` with `PSA3803`.

### setSeriesFormat

The Charts operation setSeriesFormat: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `fill` | any | no |  |
| `line` | any | no |  |
| `marker` | object or null | no |  |
| `smooth` | boolean or null | no |  |
| `invertIfNegative` | boolean or null | no |  |
| `invertedFill` | any | no |  |
| `explosion` | integer or null | no | at least 0; at most 400 |
| `shape` | any | no | `box`, `cylinder`, `cone`, `coneToMax`, `pyramid`, `pyramidToMax`, `` |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setSeriesFormat","target":"slide:256/shape:4/chart/series:0","fill":"accent2","line":{"width":"1pt","color":"tx1"}} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setSeriesFormat","target":"slide:999999/shape:9999/chart","fill":"accent2","line":{"width":"1pt","color":"tx1"}} ] }
```

Result: `rejected` with `PSA3803`.

### setPointFormat

The Charts operation setPointFormat: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `fill` | any | no |  |
| `line` | any | no |  |
| `marker` | object or null | no |  |
| `invertIfNegative` | boolean or null | no |  |
| `explosion` | integer or null | no | at least 0; at most 400 |
| `clear` | boolean | no |  |
| `expectValue` | any | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setPointFormat","target":"slide:256/shape:4/chart/series:0/point:1","fill":"#C00000"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setPointFormat","target":"slide:999999/shape:9999/chart","fill":"#C00000"} ] }
```

Result: `rejected` with `PSA3803`.

### addTrendline

The Charts operation addTrendline: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `type` | any | yes | `exponential`, `linear`, `logarithmic`, `movingAverage`, `polynomial`, `power` |
| `target` | string | yes |  |
| `order` | integer or null | no | at least 2; at most 6 |
| `period` | integer or null | no | at least 2; at most 255 |
| `forward` | number or null | no |  |
| `backward` | number or null | no |  |
| `intercept` | number or null | no |  |
| `displayEquation` | boolean or null | no |  |
| `displayRSquared` | boolean or null | no |  |
| `name` | string or null | no |  |
| `line` | any | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"addTrendline","target":"slide:256/shape:4/chart/series:0","type":"linear","displayEquation":true} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"addTrendline","target":"slide:999999/shape:9999/chart","type":"linear","displayEquation":true} ] }
```

Result: `rejected` with `PSA3803`.

### setTrendline

The Charts operation setTrendline: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `type` | any | no | `exponential`, `linear`, `logarithmic`, `movingAverage`, `polynomial`, `power`, `` |
| `target` | string | yes |  |
| `order` | integer or null | no | at least 2; at most 6 |
| `period` | integer or null | no | at least 2; at most 255 |
| `forward` | number or null | no |  |
| `backward` | number or null | no |  |
| `intercept` | number or null | no |  |
| `displayEquation` | boolean or null | no |  |
| `displayRSquared` | boolean or null | no |  |
| `name` | string or null | no |  |
| `line` | any | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setTrendline","target":"slide:256/shape:4/chart/series:0/trendline:0","forward":2} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setTrendline","target":"slide:999999/shape:9999/chart","forward":2} ] }
```

Result: `rejected` with `PSA3803`.

### removeTrendline

The Charts operation removeTrendline: destructive.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"removeTrendline","target":"slide:256/shape:4/chart/series:0/trendline:0"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"removeTrendline","target":"slide:999999/shape:9999/chart"} ] }
```

Result: `rejected` with `PSA3803`.

### setErrorBars

The Charts operation setErrorBars: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `direction` | any | no | `x`, `y`, `` |
| `type` | any | no | `both`, `minus`, `plus`, `` |
| `valueType` | any | no | `custom`, `fixed`, `percentage`, `standardDeviation`, `standardError`, `` |
| `value` | number or null | no |  |
| `plus` | array or null | no |  |
| `minus` | array or null | no |  |
| `noEndCap` | boolean or null | no |  |
| `line` | any | no |  |
| `remove` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setErrorBars","target":"slide:256/shape:4/chart/series:0","direction":"y","valueType":"percentage","value":5} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setErrorBars","target":"slide:999999/shape:9999/chart","direction":"y","valueType":"percentage","value":5} ] }
```

Result: `rejected` with `PSA3803`.

### setChartLines

The Charts operation setChartLines: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `group` | integer | no |  |
| `dropLines` | any | no |  |
| `highLowLines` | any | no |  |
| `seriesLines` | any | no |  |
| `upDownBars` | object or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartLines","target":"slide:256/shape:4/chart","dropLines":true} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartLines","target":"slide:999999/shape:9999/chart","dropLines":true} ] }
```

Result: `rejected` with `PSA3803`.

### setDataTable

The Charts operation setDataTable: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `visible` | boolean or null | no |  |
| `horizontalBorder` | boolean or null | no |  |
| `verticalBorder` | boolean or null | no |  |
| `outline` | boolean or null | no |  |
| `legendKeys` | boolean or null | no |  |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setDataTable","target":"slide:256/shape:4/chart","visible":true,"legendKeys":true} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setDataTable","target":"slide:999999/shape:9999/chart","visible":true,"legendKeys":true} ] }
```

Result: `rejected` with `PSA3803`.

### setView3D

The Charts operation setView3D: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `rotX` | integer or null | no | at least -90; at most 90 |
| `rotY` | integer or null | no | at least 0; at most 360 |
| `perspective` | integer or null | no | at least 0; at most 240 |
| `depthPercent` | integer or null | no | at least 20; at most 2000 |
| `heightPercent` | any | no |  |
| `rightAngleAxes` | boolean or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setView3D","target":"slide:256/shape:4/chart","rotX":15,"rotY":20} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setView3D","target":"slide:999999/shape:9999/chart","rotX":15,"rotY":20} ] }
```

Result: `rejected` with `PSA3803`.

### setChartLayout

The Charts operation setChartLayout: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `layout` | any | yes |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartLayout","target":"slide:256/shape:4/chart/plotArea","layout":{"x":0.1,"y":0.2,"width":0.8,"height":0.6}} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartLayout","target":"slide:999999/shape:9999/chart","layout":{"x":0.1,"y":0.2,"width":0.8,"height":0.6}} ] }
```

Result: `rejected` with `PSA3803`.

### setChartText

The Charts operation setChartText: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `fontFamily` | string or null | no |  |
| `fontSize` | number or null | no | at least 1; at most 400 |
| `color` | any | no |  |
| `bold` | boolean or null | no |  |
| `italic` | boolean or null | no |  |
| `clearOverrides` | boolean | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartText","target":"slide:256/shape:4/chart","fontFamily":"Calibri","fontSize":14} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartText","target":"slide:999999/shape:9999/chart","fontFamily":"Calibri","fontSize":14} ] }
```

Result: `rejected` with `PSA3803`.

### setChartOptions

The Charts operation setChartOptions: it changes the presentation and is not idempotent.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `group` | integer | no |  |
| `displayBlanksAs` | any | no | `gap`, `span`, `zero`, `` |
| `plotVisibleOnly` | boolean or null | no |  |
| `roundedCorners` | boolean or null | no |  |
| `showDataLabelsOverMax` | boolean or null | no |  |
| `varyColors` | boolean or null | no |  |
| `gapWidth` | integer or null | no | at least 0; at most 500 |
| `overlap` | integer or null | no | at least -100; at most 100 |
| `gapDepth` | integer or null | no | at least 0; at most 500 |
| `holeSize` | integer or null | no | at least 1; at most 90 |
| `firstSliceAngle` | integer or null | no | at least 0; at most 360 |
| `bubbleScale` | integer or null | no | at least 0; at most 300 |
| `showNegativeBubbles` | boolean or null | no |  |
| `sizeRepresents` | any | no | `area`, `width`, `` |
| `ofPie` | object or null | no |  |
| `radarStyle` | any | no | `standard`, `marker`, `filled`, `` |
| `scatterStyle` | any | no | `none`, `line`, `lineMarker`, `marker`, `smooth`, `smoothMarker`, `` |
| `wireframe` | boolean or null | no |  |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"setChartOptions","target":"slide:256/shape:4/chart","gapWidth":60,"overlap":-10} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"setChartOptions","target":"slide:999999/shape:9999/chart","gapWidth":60,"overlap":-10} ] }
```

Result: `rejected` with `PSA3803`.

### addChartShape

The Charts operation addChartShape: it changes the presentation and is not idempotent. It draws a shape above all elements of a classic chart. The shape moves and scales with the chart, and the result names its ref, such as `slide:256/shape:4/chart/shape:2`. A chart takes as many shapes as the limit `MaxChartUserShapes` allows.

| Parameter | Type | Required | Values |
|---|---|---|---|
| `target` | string | yes |  |
| `kind` | string | yes | `autoShape`, `textBox`, `line` |
| `from` | object | yes | `x` and `y`: fractions of the width and height of the chart, 0 to 1 |
| `to` | object | yes | as `from`; the opposite corner, or the end of a line |
| `preset` | string or null | no | a shape preset such as `ellipse`; only for `autoShape` (default `rect`) |
| `name` | string or null | no | 1 to 255 characters |
| `altText` | string or null | no | up to 4,000 characters |
| `text` | string, array, object or null | no | not for `line` |
| `id` | string or null | no |  |
| `as` | string or null | no |  |

A valid batch:

```json
{ "ops": [ {"op":"addChartShape","target":"slide:256/shape:4/chart","kind":"textBox","from":{"x":0.5,"y":0.1},"to":{"x":0.8,"y":0.2},"text":"Launch"} ] }
```

A batch whose ref names nothing, and its result:

```json
{ "ops": [ {"op":"addChartShape","target":"slide:999999/shape:9999/chart","kind":"textBox","from":{"x":0.5,"y":0.1},"to":{"x":0.8,"y":0.2},"text":"Launch"} ] }
```

Result: `rejected` with `PSA3803`.

## Error codes

| Code | Meaning |
|---|---|
| `PSA1601` | The type name is not a ChartType value; found lists close names. |
| `PSA1602` | The data does not fit the type (for example stock without three or four series, bubble without sizes, references not rectangular); the hint names the expected shape. |
| `PSA1603` | A combination rule was violated; found names the rule and the conflicting group. |
| `PSA1604` | Series, point, group, trendline or legend-entry index out of range; expected gives the valid range. |
| `PSA1605` | CSV or JSON input could not be read; row, column and reason are given. |
| `PSA1606` | The property does not apply to this chart or series kind; the hint lists kinds that support it. |
| `PSA1607` | No axis with that role exists; the hint suggests setSeriesType with a secondary axis group. |
| `PSA1608` | The number format code is invalid; the parser error is given. |
| `PSA1609` | The formula or reference text is invalid; the position is given. |
| `PSA1610` | The edit creates a circular reference; the cycle is given. |
| `PSA1611` | Unknown sheet or out-of-range cell. |
| `PSA1612` | Linked data needs an IResourceResolver that is not configured. |
| `PSA1613` | The data-label position is not allowed for the kind; allowed positions are listed. |
| `PSA1614` | Non-finite values, or inner on an element other than the plot area. |
| `PSA1615` | The chart is bound to a pivot table. |
| `PSA1616` | The workbook is not editable and recovery from caches is disabled. |
| `PSA1617` | The feature does not apply to extended charts (for example trendlines on treemaps). |
| `PSA1618` | The table shape is empty or has merged cells in the data area. |
| `PSA1619` | A limit of section 8.3 would be exceeded. |
| `PSA1620` | The style number or palette name is unknown. |
| `PSA1621` | The chart has only literals; pass createWorkbook: true. |
