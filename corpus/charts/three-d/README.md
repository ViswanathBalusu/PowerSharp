# 3D charts

What PowerPoint 16.0 (build 20625) drew for 3D charts and contours (T17.13.02, S17.14, S17.15, TR-CHR-029). [Spec 17 §6.10](../../../docs/spec/17-charts-rendering.md) has the rules that follow from it.

Method: chart parts were written as text, most of them with a plot area of 400 × 240 points. PowerPoint exported pictures of 3 pixels per point and a PDF. The PDF has the texts and the rectangle of the plot area as vectors, but the 3D scene only as a picture, so corners, colors and lines were read from pixels.

| What was varied | Values |
|---|---|
| `c:rotX`, `c:rotY` | -20 to 90; 0 to 340 |
| `c:perspective` | 0, 30, 90, 120, 240 |
| `c:rAngAx` | on and off, for all kinds but the pie |
| `c:hPercent`, `c:depthPercent` | absent, 50, 100, 200; 50, 100, 200, 300 |
| Incomplete views | no `c:view3D`, an empty one, single members |
| Kinds | bars and columns in all groupings, the six shapes, lines, areas, pies with and without explosion, surfaces filled and as wireframe, contours |
| Series and categories | 1 to 6 series, 3 to 12 categories |
| Walls and floor | thickness 0, 20, 50 and 100, picture fills |
| Axes | automatic and fixed layout, titles, 10 and 20 points, reversed, crossing at a value and at the maximum, logarithmic, gridlines of all three axes |
| Line widths | 0.25 to 4.5 points |
| Picture fills | `stretch`, `stack`, `stackScale`, and which faces have the picture |

How close the renderer is: texts of the axes within 1 point with perspective and 2 points with right angles; labels of pies within 9 points, the last series name of some surfaces within 3.2 points.

What the renderer does not do yet:

- An empty `c:view3D` is drawn as if it were absent, because the model does not tell the two apart.
- A pie with labels outside does not get smaller with automatic layout. PowerPoint drew one at 0.87 of its width.
- A picture on a face is mapped without perspective.

Estimated, not measured: from which share of the width the values of a contour are outside of it (between 0.877 and 0.974), and the length that decides about their unit.

Author: PowerSharp team. License: CC0-1.0.
