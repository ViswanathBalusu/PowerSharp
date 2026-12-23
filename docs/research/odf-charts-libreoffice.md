# What LibreOffice writes for charts in ODP

Findings for the ODF chart reader and writer ([spec 23](../spec/23-odp-io.md) sections 4.12, 5.9 and 6.9, story S23.11), which is not begun. They come from 24 charts that
the programming interface of LibreOffice 26.8.3.1 made in an Impress file on 2026-12-23. No program was inspected.

## Where the reader starts

- `OdfObjectReader.ReadObject` returns no object for a subdocument of the kind `Chart`, so the frame shows its replacement image today. This is the place to call the reader.
- `content.FindSubdocument(href).OpenPart("content.xml")` gives the part. Its automatic styles belong to the subdocument, not to the presentation.
- `ChartFactory.Create(ChartType, NewChartData)` makes a chart with groups, axes, workbook and caches; formatting can be put on it afterwards.

## Structure

- `chart:chart` has the class; every `chart:series` repeats it in `chart:class`, and a combination has another class on some series (`chart:bar` with a `chart:line`).
- The class of the series of a ring chart is `chart:circle`, while the chart says `chart:ring`: the class of the chart counts.
- The series of a stock chart have no class and no style. Their order is low, high, close, or open, low, high, close with `chart:japanese-candle-stick="true"`. The model
  wants high before low. The look is in `chart:stock-gain-marker`, `chart:stock-loss-marker` and `chart:stock-range-line`.
- `chart:stacked`, `chart:percentage`, `chart:vertical`, `chart:three-dimensional` and `chart:interpolation` are in the style of `chart:plot-area`.
- The data is in `table:table` with the name `local-table`; addresses look like `local-table.$B$2:.$B$5`. The first row and the first column are headers.
- Series of a bubble chart hold the sizes in `chart:values-cell-range-address` and the Y values in `chart:domain`. X values come from the categories when there is one domain.
- Scatter series without a domain use the categories as X values. A scatter chart without lines has `draw:stroke="none"` on its series, not `chart:lines="false"`.
- `chart:data-point` stands once for each point or with `chart:repeated`. Pie and ring slices have their colors there, also when the user set none.
- Pie charts have `chart:reverse-direction="true"` on the category axis; it is not a setting of the user.

## Values

- `chart:symbol-type` is `none`, `automatic` or `named-symbol` with `chart:symbol-name` (`square`, `diamond`, `arrow-down` for the first three automatic symbols).
- Error bars are `chart:error-indicator` elements with a dimension; the style has `chart:error-category`, the limits, `chart:error-percentage` and one flag for each side.
  The style of the series repeats the category without the flags; only the element counts.
- Labels: `chart:data-label-number="value"`, `chart:data-label-text`, `chart:label-position`.
- The second value axis is `chart:axis` with the name `secondary-y`; a series refers to it with `chart:attached-axis`.
- `chart:legend-position` is `end`, `start`, `top` or `bottom`.
- Number styles are named by `style:data-style-name` of the axis or series style; `chart:link-data-style-to-source="true"` means that the format of the source counts.
- Walls and floors are written for every chart, with a gray fill by default (`#d9d9d9`).
- The text size of a title is on the title style and again on a `text:span`, and the span counts.

Regression curves were not written by the older chart interface that made the files; the next deck needs the `chart2` interface for them.
