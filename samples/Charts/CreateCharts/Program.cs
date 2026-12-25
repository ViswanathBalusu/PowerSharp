// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

// Sample for FR-CHM-230 (T16.30.03): one chart of each family on its own slide, saved and loaded again.
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5));
using var presentation = Presentation.Create();
ChartType[] families =
[
    ChartType.ClusteredColumn, ChartType.ClusteredBar, ChartType.Line, ChartType.Pie, ChartType.Doughnut, ChartType.Area, ChartType.ScatterWithMarkers,
    ChartType.Bubble, ChartType.Radar, ChartType.Surface3D, ChartType.HighLowClose, ChartType.Treemap, ChartType.Sunburst, ChartType.Waterfall, ChartType.Funnel,
    ChartType.Histogram, ChartType.BoxAndWhisker,
];
foreach (ChartType type in families)
{
    // Without data the chart gets a sample that shows what the type looks like.
    _ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(type, bounds);
}

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    // A name after the command keeps the file.
    File.WriteAllBytes(args[0], file.ToArray());
}

file.Position = 0;
using var loaded = Presentation.Load(file);
foreach (Slide slide in loaded.Slides)
{
    Chart chart = slide.Shapes.Shapes.OfType<ChartFrame>().Single().Chart;
    Console.WriteLine($"{chart.Type}: series {chart.Series.Count}");
}
