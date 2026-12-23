# Views of 3D charts

The deck `charts-view3d` of the [visual corpus](../README.md): twelve views, each with a column, a surface and a pie chart. The columns go through the six shapes of bars twice. The variant in `manifest.json` gives `rotX`, `rotY` and either `right` (right-angle axes) or the perspective.

| Slides | View |
|---|---|
| 1 to 12 | Right-angle axes: 0/0, 15/20, 30/45, 45/70 |
| 13 to 18 | Perspective 0: 0/0, 15/20 |
| 19 to 24 | Perspective 30: 30/45, 45/135 |
| 25 to 30 | Perspective 60: 15/200, 60/290 |
| 31 to 33 | Perspective 100: 75/340 |
| 34 to 36 | From above, 90/20, perspective 30 |

Known differences, with what was measured, are in `tests/PowerSharp.Rendering.Tests/Charts/Visual/thresholds.json`: the box of the plot in the views 0/0 without perspective (PowerPoint stacks the names of the series letter by letter) and from above, and the unit of the values in 75/340.
