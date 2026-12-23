# Trendlines and error bars

What PowerPoint 16.0 (build 20625) drew for trendlines, their labels and error bars (T17.18.07, TR-CHR-023). [Spec 17 §6.7 and §6.8](../../../docs/spec/17-charts-rendering.md) have the rules that follow from it.

Method: chart parts were written as text, with a plot area of 400 × 240 points and a line around every label. PowerPoint saved them as PDF, and the texts, boxes and lines were read from the vectors, which are exact to 0.12 points. The renderer draws the lines within 0.05 points and the boxes of the labels within 1 point of them, except where the last section says otherwise.

| What was varied | Values |
|---|---|
| Type | linear, exponential, logarithmic, power, polynomial of the orders 2 to 6, moving average of 2 and 3 points |
| Kind of chart | scatter, clustered columns and bars, lines |
| Data of scatter charts | 1 to 8, values around 0.001 and 1,000,000, years, dates, negative X values, positive and negative values, exact data, equal values, only 0, equal X values, a blank, points that are not sorted |
| `c:intercept` | absent, 0 and 1.5 for linear, exponential and polynomial lines |
| `c:forward`, `c:backward` | 0 to 3, also with fractions, and 6 for the shorter of two series, in 27 charts with a category axis |
| Number format of the label | `General`, `0`, `0.00`, `0%`, `#,##0.0000`, `0.000E+00` |
| Axes | fixed bounds inside the data, a logarithmic value axis |
| Error bars | fixed, percentage, standard deviation, standard error and custom amounts; both sides, plus, minus; with and without caps; X and Y; negative, stacked and percent-stacked values, a logarithmic axis, one point |

The labels of the scatter charts are in `tests/PowerSharp.Rendering.Tests/Charts/Analytics/Reference/trendline-labels.json`, which the renderer has to meet character for character. The coefficients and R² in `trendline-reference.json` beside it do not come from PowerPoint: they were computed with exact 60-digit decimal arithmetic. No deck is needed to run the tests.

What the renderer leaves out on purpose:

- For exact data PowerPoint shows the rounding errors of its own fit, such as `y = 2x - 3E-14`; the renderer writes `y = 2x`. Labels whose numbers lie in the middle between two texts can differ in the last digit for the same reason. These 11 labels are not in the file.
- For an error amount of 0 the renderer writes a line without a length and its caps; PowerPoint leaves the line out.
- PowerPoint moved two labels of trendlines that touched each other apart by about 5 points; the rule is not known.

Not measured: lines that go on beyond the ends of a date axis or of a secondary category axis.

Author: PowerSharp team. License: CC0-1.0.
