// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A slide with a chart as a PNG file. The first argument is the folder of the file; without it a temporary folder is used.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-chart-").FullName;
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5)));
Chart chart = frame.Chart;
_ = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9\r\nMar,17,11", new CsvBindingOptions { RemoveExtraSeries = true }));
_ = chart.SetTitle("Sales by region");
_ = chart.ShowLegend(LegendPosition.Bottom);

string file = Path.Combine(folder, "slide.png");
using RenderedImage image = slide.RenderToImage();
image.Save(file);

Console.WriteLine($"the picture is wider than high: {image.Width > image.Height}");
Console.WriteLine($"the file is written: {new FileInfo(file).Length > 1000}");
