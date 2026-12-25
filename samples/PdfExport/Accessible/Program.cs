// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// PDF for screen readers: PDF/UA-1 (PDF 1.7) and PDF/UA-2 (PDF 2.0) (IR-PDF-001). Both need a language and a title of the document. The first argument is the folder to write to.
// A validator such as veraPDF checks the claim of the file. A validator cannot check whether the alternative texts are good.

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
// The layout has a title placeholder; a slide without a title has no heading, and PDF/UA export would refuse it.
var title = (PowerSharp.Shapes.AutoShape)slide.Shapes.Shapes[0];
title.TextBody!.SetText("Annual report");

foreach ((string name, PdfCompliance compliance) in new[] { ("pdfua-1.pdf", PdfCompliance.PdfUa1), ("pdfua-2.pdf", PdfCompliance.PdfUa2) })
{
    using var file = new MemoryStream();
    PdfExportResult result = presentation.SaveAsPdf(file, new PdfExportOptions { Compliance = compliance, Metadata = new PdfMetadataOptions { Language = "en-US" } });
    if (args.Length > 0)
    {
        File.WriteAllBytes(Path.Combine(args[0], name), file.ToArray());
    }

    string text = Encoding.Latin1.GetString(file.ToArray());
    Console.WriteLine($"{name}: header {text[..8]}, claims PDF/UA part {result.Compliance.PdfUa}: {text.Contains("<pdfuaid:part>", StringComparison.Ordinal)}");
}
