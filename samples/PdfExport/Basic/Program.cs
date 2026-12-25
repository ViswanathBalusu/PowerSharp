// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The default PDF export (IR-PDF-001). The first argument is the file to write; without it the PDF stays in memory.

using System;
using System.IO;
using System.Text;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

using var presentation = Presentation.Create();
presentation.Properties.Core.Title = "Annual report";
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
_ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Annual report");

using var file = new MemoryStream();
PdfExportResult result = presentation.SaveAsPdf(file);
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"header {Encoding.Latin1.GetString(file.ToArray(), 0, 8)}");
Console.WriteLine($"pages {result.Summary.PageCount}");
