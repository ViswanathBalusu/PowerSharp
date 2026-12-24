# How a chart is drawn

This page is for people who want to know why a chart looks the way it does, or who need the places of its parts. Creating and editing charts is in [charts.md](../charts.md), the ranges and steps of the axes are in [axis-scaling.md](axis-scaling.md). The rules themselves are in [chapter 17 of the specification](../../spec/17-charts-rendering.md); `tests/PowerSharp.Rendering.Tests/Docs/ChartRenderingGuideSnippets.cs` compiles and runs the code of this page.

## From the file to the picture

A chart goes through five steps. Every output (PNG, PDF, SVG and the others) and `GetActualLayout` share the first four, so they agree.

```text
Chart (model)          what the file says; a value that is missing stays missing
   |  input            caches, effective formats, automatic colors, limits
   v
Plotted series         numbers and texts, ready to draw
   |  frame            title, legend, data table, axes: where is the plot area?
   v
Frame layout           rectangles in points
   |  family           bars, lines, slices, tiles, ...; then labels, trendlines, error bars
   v
Geometry               one shape for each point
   |--> ChartLayout    the public places (GetActualLayout)
   |  emit
   v
Display list           the drawing commands that a backend turns into a file
```

The renderer reads only the caches of the chart. It never opens the workbook and never follows a link; `chart.Data.Refresh()` brings the caches up to date after cells were edited.

## Read the places

`GetActualLayout` gives the result as data. All places are in the chart, from its top-left corner.

```csharp
ChartLayout layout = chart.Frame.GetActualLayout();
ChartBox plot = layout.PlotAreaInner;
Console.WriteLine($"The bars are drawn in {plot.Width.ToPoints():0} by {plot.Height.ToPoints():0} pt.");
foreach (DataPointLayout point in layout.Series[0].Points)
{
    Console.WriteLine($"Point {point.PointIndex}: {point.Kind} from {point.Bounds.X.ToPoints():0.0} to {point.Bounds.Right.ToPoints():0.0} pt");
}
```

| Member | What it is |
|---|---|
| `ChartArea` | The whole frame |
| `PlotAreaOuter` | The space for the axes with their labels and the bars |
| `PlotAreaInner` | The space between the axes, where the points are |
| `Title`, `Legend`, `DataTable` | The other parts, `null` when the chart has none |
| `Axes` | The scale, the band and the tick labels of each axis |
| `Series` | The points, trendlines and error bars of each series |
| `Notes` | What could not be drawn as the file says, with the code of the diagnostic |
| `Converged` | Whether the plot area came to rest within the allowed passes |
| `Trace` | With `IncludeTrace`, the reasons of the decisions, such as a turned label |

`HitTest` goes the other way, from a place to the smallest part there.

```csharp
ChartBox bar = layout.Series[0].Points[1].Bounds;
ChartHit? hit = layout.HitTest(bar.X + (bar.Width / 2), bar.Y + (bar.Height / 2));
Console.WriteLine(hit?.Steps.Count);
```

A layout is a picture of one moment. It is kept until the presentation changes; ask again after an edit.

## Bands

Each axis takes a band beside the plot area: the gap, its labels and its title. The bands make the inner plot area out of the outer one.

```text
+-- chart area ------------------------------------------+
|                        title                           |
|  +-- PlotAreaOuter ------------------------------+     |
|  | v |                                           |  l  |
|  | a |                                           |  e  |
|  | l |                                           |  g  |
|  | u |              PlotAreaInner                |  e  |
|  | e |                                           |  n  |
|  | s |                                           |  d  |
|  |   +-------------------------------------------+     |
|  |          band of the category axis            |     |
|  +-----------------------------------------------+     |
+--------------------------------------------------------+
```

The labels depend on the scale, the scale on the length of the axis, and that length on the bands. The engine repeats the calculation until no edge moves by more than 0.25 pt, at most four times.

## Slots

A category axis is divided into slots of equal width. A bar chart has its categories in the middle of the slots; a line chart whose value axis crosses at the categories (`midCat`) has the first and the last one at the ends.

```text
between                                   midCat

|   slot 0   |   slot 1   |   slot 2   |   |-----------|-----------|
|   ##  %%   |   ##  %%   |   ##  %%   |   0           1           2
|   ##  %%   |   ##  %%   |   ##  %%   |
+------------+------------+------------+
 g/2 w   w g/2
```

With k series, the gap g and the overlap o (both as shares of a bar), a bar is `slot / (k - (k - 1) * o + g)` wide, and half of the gap is on each side of the cluster.

## Two modes that PowerPoint does not have

Both are off, so that a chart looks as in PowerPoint. `RenderOptions.Charts` takes the same options for pictures.

```csharp
var modes = new ChartRenderOptions { ColorVisionSafe = true, ResolveLabelCollisions = true };
ChartLayout clear = chart.Frame.GetActualLayout(new ChartLayoutOptions { Charts = modes });
```

- `ColorVisionSafe` tells the series apart without color: each one also gets a pattern, a line dash and a marker symbol, and the legend keys show them. Pictures, the bands of a surface and the regions of a map get no pattern.
- `ResolveLabelCollisions` moves data labels that lie on other labels, titles or axis texts to the nearest free place. A label that finds none stays where it was. Labels that the file has moved are not touched.

## The same as PowerPoint, and where it is not

The renderer follows PowerPoint, also where the standard says something else or nothing. What was measured in PowerPoint is marked "measured" in [section 6.1 of the chapter](../../spec/17-charts-rendering.md); the other constants there are estimates that can change when a comparison shows better ones. A new constant moves lines and labels by a few points, so do not compare places with fixed numbers in your tests.

The constants are data: `ChartRenderParameters` holds them, and options take another set.

```csharp
ChartRenderParameters defaults = ChartRenderParameters.Default;
ChartRenderParameters airy = defaults with { Layout = defaults.Layout with { ChartAreaPadding = 20 } };
ChartLayout wide = chart.Frame.GetActualLayout(new ChartLayoutOptions { Parameters = airy });
```

Known differences:

- Text is as wide as the fonts of this computer make it. Without the font of the file another one takes its place, and labels can wrap or turn at another width.
- The outlines of a region map come from the map service of Office. A map is drawn when the file has them in the form that Microsoft describes (`cx:clear`); else the chart shows a note, or the picture that the file has for older programs, and `PS1706` is reported. Nothing is downloaded.
- Shapes that somebody drew into a chart (`Chart.UserShapes`) are read and written, but not drawn.
- Large charts have limits (`ChartRenderLimits`). What is left out is reported with `PS1707` and in `Notes`.
