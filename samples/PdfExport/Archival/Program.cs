// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// PDF for an archive: PDF/A-2b keeps the look, PDF/A-4 is the same for PDF 2.0 (IR-PDF-001). The first argument is the folder to write to; without it nothing is kept.
// The file says itself what it claims to be. A validator such as veraPDF checks the claim.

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

foreach ((string name, PdfCompliance compliance) in new[] { ("pdfa-2b.pdf", PdfCompliance.PdfA2b), ("pdfa-4.pdf", PdfCompliance.PdfA4) })
{
    using var file = new MemoryStream();
    PdfExportResult result = presentation.SaveAsPdf(file, new PdfExportOptions { Compliance = compliance });
    if (args.Length > 0)
    {
        File.WriteAllBytes(Path.Combine(args[0], name), file.ToArray());
    }

    string text = Encoding.Latin1.GetString(file.ToArray());
    Console.WriteLine($"{name}: header {text[..8]}, claims PDF/A part {result.Compliance.PdfA}: {text.Contains("<pdfaid:part>", StringComparison.Ordinal)}");
}
