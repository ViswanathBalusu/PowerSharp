// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

// Sample for FR-CHM-397 (T16.30.03): a chart is filled from CSV text, a series is edited, and the caches are written from the workbook.
var bounds = new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5));
using var presentation = Presentation.Create();
Chart chart = presentation.Slides.Add(presentation.Masters[0].Layouts[0]).Shapes.Shapes.AddChart(ChartType.ClusteredColumn, bounds).Chart;

ChartBindingResult bound = chart.Data.Bind(ChartDataBinding.FromCsv("Month,North,South\r\nJan,10,7\r\nFeb,12,9\r\nMar,15,11", new CsvBindingOptions { RemoveExtraSeries = true }));
Console.WriteLine($"bound {bound.IsApplied}, series {chart.Series.Count}");

chart.Series[0].SetValues([11, 13, 16]);
_ = chart.Data.Refresh();
foreach (ChartSeries series in chart.Series)
{
    Console.WriteLine($"{series.GetEffectiveName()}: {string.Join(' ', Enumerable.Range(0, series.Values.PointCount).Select(i => series.Values[i].Number.ToString(CultureInfo.InvariantCulture)))}");
}

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    // A name after the command keeps the file.
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"saved {file.Length > 0}");
