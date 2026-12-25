// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A deck becomes a PDF for an archive: PDF/A-2a, which is tagged, so that a screen reader can read it too.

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
PdfExportResult result = presentation.SaveAsPdf(file, new PdfExportOptions { Compliance = PdfCompliance.PdfA2a, Metadata = new PdfMetadataOptions { Language = "en-US" } });
if (args.Length > 0)
{
    // A name after the command keeps the file.
    File.WriteAllBytes(args[0], file.ToArray());
}

// The file says itself what it claims to be. A validator such as veraPDF checks the claim.
string text = Encoding.Latin1.GetString(file.ToArray());
Console.WriteLine($"compliance {result.Compliance}");
Console.WriteLine($"header {text[..5]}");
Console.WriteLine($"claims PDF/A part 2: {text.Contains("<pdfaid:part>2<", StringComparison.Ordinal)}");
Console.WriteLine($"claims conformance A, which needs tags: {text.Contains("<pdfaid:conformance>A<", StringComparison.Ordinal)}");
