# Pie of pie and bar of pie

What PowerPoint 16.0 (build 20625) drew for pies with a second plot (T17.12.03, TR-CHR-022). [Spec 17 §6.9.6](../../../docs/spec/17-charts-rendering.md) has the rules that follow from it.

Method: chart parts were written as text, each with one series, a plot area of 400 × 240 points and a line around every slice. PowerPoint saved them as PDF, and the centers, radii and angles were read from the vectors, which are exact to 0.12 points. The renderer draws all of these charts within 0.2 points of them, except where the last section says otherwise.

| What was varied | Values |
|---|---|
| Number of points, without `c:splitType` | 1 to 15 |
| `pos` | 0, 1, 4, 6, 9 and absent, with 6 points; absent with 2, 3, 4, 5, 8 and 9 points |
| `val` | 0, 3, 100 and absent |
| `percent` | 10, 11.2, 30 and absent |
| `cust` | two points; no list with 1, 2, 3, 4, 5, 6, 7, 8 and 9 points |
| `secondPieSize` | 5, 50, 75, 100, 150, 200; for bars also 90 to 175 |
| `gapWidth` | 0, 50, 100, 200, 500 |
| Explosion | the series, two points, the slice of the second plot |
| Shape of the chart | 300 × 500, 500 × 300 and 900 × 200 |

The splits, sizes and series lines are the expected values of `tests/PowerSharp.Rendering.Tests/Charts/Families/OfPieTests.cs`; no deck is needed to run them.

What the renderer leaves out on purpose:

- With no point for the second plot, PowerPoint draws a dark gray circle or bar with a line of 3 points in its place.
- With one point in the second pie, PowerPoint sometimes draws a line in place of the full circle.

PowerPoint does not open a file with `<c:splitType val="auto"/>`, which the schema allows; automatic is the element left out.

Author: PowerSharp team. License: CC0-1.0.