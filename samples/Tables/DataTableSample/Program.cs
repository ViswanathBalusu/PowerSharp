// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A styled data table with a merged header: rows come from data, the columns fit their content, and the slide is written as PPTX and PNG.

using System;
using System.Globalization;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Rendering;
using PowerSharp.Rendering.Raster;
using PowerSharp.Rendering.Tables;
using PowerSharp.Tables;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-table-").FullName;
(string Region, int Units, decimal Revenue)[] sales = [("North", 1200, 48.5m), ("South", 950, 37.25m), ("East", 1430, 61m), ("West", 780, 29.75m)];

using var presentation = Presentation.Create();
_ = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
Table table = presentation.Slides[0].Shapes.Shapes.AddTable(2, 3, BuiltInTableStyle.MediumStyle2Accent1);
table.SetText(0, 0, "Sales by region");
_ = table.MergeCells(new TableRange(0, 0, 1, 3));
table.SetText(1, 0, "Region");
table.SetText(1, 1, "Units");
table.SetText(1, 2, "Revenue (million)");

_ = table.InsertRows(2, sales.Length);
for (int i = 0; i < sales.Length; i++)
{
    table.SetText(i + 2, 0, sales[i].Region);
    table.SetText(i + 2, 1, sales[i].Units.ToString("N0", CultureInfo.InvariantCulture));
    table.SetText(i + 2, 2, sales[i].Revenue.ToString("F2", CultureInfo.InvariantCulture));
}

ColumnFitResult fit = TableAutoFit.AutoFitColumns(table);

string deck = Path.Combine(folder, "sales.pptx");
presentation.Save(deck);
using (RenderedImage image = presentation.Slides[0].RenderToImage())
{
    image.Save(Path.Combine(folder, "sales.png"));
}

using var reopened = Presentation.Load(deck);
Table read = reopened.Slides[0].Shapes.Shapes.OfType<Table>().Single();
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"rows: {read.Rows.Count}, columns: {read.Columns.Count}, header spans: {read[0, 0].ColumnSpan}"));
Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"cells that overflow: {fit.OverflowingCells.Count}"));
Console.WriteLine(new FileInfo(Path.Combine(folder, "sales.png")).Length > 0 ? "picture written" : "picture missing");
