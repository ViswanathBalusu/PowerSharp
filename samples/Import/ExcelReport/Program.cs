// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Makes a report of a workbook: a range as a table and a chart that can be edited. Excel is not needed.
// The first argument is the folder of the deck; without it a temporary folder is used and removed.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Samples.Import;
using PowerSharp.Shapes;
using PowerSharp.Spreadsheet.Import;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-excel-").FullName : args[0];
try
{
    using FileStream file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "sales.xlsx"));
    using var workbook = Workbook.Open(file);
    foreach (WorkbookSheetView sheet in workbook.Describe().Sheets)
    {
        Console.WriteLine($"{sheet.Name}: {sheet.UsedRange}, {sheet.Charts.Count} chart");
    }

    using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("91c7de0b-53fa-4d26-b1c8-0e7a65f2d348") });
    ShapeCollection shapes = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]).Shapes.Shapes;

    // The cells with their formats, fitted into the left half.
    WorkbookTableImportResult table = WorkbookImporter.ImportTable(shapes, workbook, "Sales!A1:B4", new WorkbookTableImportOptions
    {
        Bounds = new Rect2D(Length.FromInches(0.5), Length.FromInches(1), Length.FromInches(5.5), Length.FromInches(4)),
        FirstRowIsHeader = true,
        RecordProvenance = true,
    });
    Console.WriteLine($"Table with {table.Table.Rows.Count} rows");

    // The chart keeps only the cells that it shows, so nothing else of the workbook goes along.
    WorkbookChartImportResult chart = WorkbookImporter.ImportChart(shapes, workbook, new WorkbookChartSelector("Sales", Index: 0), new WorkbookChartImportOptions
    {
        Bounds = new Rect2D(Length.FromInches(6.5), Length.FromInches(1), Length.FromInches(6), Length.FromInches(4)),
        EmbedWorkbook = EmbeddedWorkbookPolicy.ReferencedRangesOnly,
        RecordProvenance = true,
    });
    Console.WriteLine($"Chart: {chart.Chart.Chart.Type}, {chart.Chart.Chart.Series.Count} series");

    string path = Path.Combine(folder, "sales.pptx");
    presentation.Save(path);
    Console.WriteLine($"sales.pptx: content {DeckHash.Of(path)}");
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}
