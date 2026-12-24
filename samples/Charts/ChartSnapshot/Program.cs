// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A chart without its slide as PNG, EMF and SVG files. The first argument is the folder of the files; without it a temporary folder is used.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Export.Svg;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Charts;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-snapshot-").FullName;
using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
ChartFrame frame = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5)));
Chart chart = frame.Chart;
_ = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9\r\nMar,17,11", new CsvBindingOptions { RemoveExtraSeries = true }));
_ = chart.SetTitle("Sales by region");
_ = chart.ShowLegend(LegendPosition.Bottom);

// EMF and SVG come from the package PowerSharp.Export.Svg; PNG needs only PowerSharp.Rendering.
ChartSnapshotService service = new ChartSnapshotService().WithVectorFormats();
foreach (ChartSnapshotFormat format in Enum.GetValues<ChartSnapshotFormat>())
{
    PowerSharp.Rendering.Charts.ChartSnapshot picture = service.Render(frame, new ChartSnapshotRequest(format, Dpi: 144));
    File.WriteAllBytes(Path.Combine(folder, "chart." + format.ToString().ToLowerInvariant()), picture.Bytes.ToArray());

    // The bytes depend on the fonts of the computer, the size does not.
    Console.WriteLine($"{format}: {picture.PixelWidth} x {picture.PixelHeight}, written {picture.Bytes.Length > 1000}");
}
