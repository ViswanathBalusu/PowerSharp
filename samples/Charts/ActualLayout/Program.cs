// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// What the layout engine made of a chart: the boxes of its parts and the scales of its axes. The numbers depend on the fonts, so the sample brings its own; without
// ChartLayoutOptions.Fonts they are those of the fonts of the computer. The first argument is a folder for the output as a text file.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;
using PowerSharp.Samples.Fonts;

const string Family = "Sample Sans";
var fonts = new FontOptions { Sources = new FontSources { MemoryFonts = [SampleFont.Create(Family)], IncludeSystemFonts = false }, DefaultRegularFont = Family };
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5)));
Chart chart = frame.Chart;
_ = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9\r\nMar,17,11", new CsvBindingOptions { RemoveExtraSeries = true }));
_ = chart.SetTitle("Sales by region");
_ = chart.ShowLegend(LegendPosition.Bottom);

ChartLayout layout = frame.GetActualLayout(new ChartLayoutOptions { Fonts = fonts });
using var output = new StringWriter(CultureInfo.InvariantCulture);
output.WriteLine($"title: {Box(layout.Title!.Bounds)}");
output.WriteLine($"legend: {Box(layout.Legend!.Bounds)}, {layout.Legend.Entries.Count} entries");
output.WriteLine($"plot area: {Box(layout.PlotAreaInner)}");
foreach (AxisLayout axis in layout.Axes)
{
    // An axis of categories counts them from 1.
    AxisScale scale = axis.Scale;
    output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{axis.Role}: {scale.Minimum} to {scale.Maximum} in steps of {scale.MajorUnit}, labels {string.Join(' ', axis.TickLabels.Select(static label => label.Text))}"));
}

foreach (SeriesLayout series in layout.Series)
{
    output.WriteLine($"{chart.Series[series.SeriesIndex].GetEffectiveName()}: first column {Box(series.Points[0].Bounds)}");
}

// The part of the chart at a point, for example under the pointer.
ChartBox first = layout.Series[0].Points[0].Bounds;
ChartHit hit = layout.HitTest(first.X + (first.Width / 2), first.Y + (first.Height / 2))!;
output.WriteLine($"in the middle of this column: {string.Join('/', hit.Steps)}");

Console.Write(output);
if (args.Length > 0)
{
    File.WriteAllText(Path.Combine(args[0], "layout.txt"), output.ToString());
}

// Whole points, from the top-left corner of the chart.
static string Box(ChartBox box)
{
    return string.Create(CultureInfo.InvariantCulture, $"{box.X.ToPoints():0},{box.Y.ToPoints():0} {box.Width.ToPoints():0}x{box.Height.ToPoints():0}");
}
