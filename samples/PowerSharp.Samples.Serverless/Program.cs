// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A handler for a serverless container (FR-ENH-321): a presentation comes in, a PDF goes out, and the process ends.
//
//   PowerSharp.Samples.Serverless <input|-> [<output|->]
//
// "-" is standard input or standard output, which is also the output when none is named. Messages go to standard error, so that standard output
// holds nothing but the PDF. Exit codes: 0 success, 1 the input could not be converted, 2 wrong arguments.
// Without arguments the handler converts a presentation of its own and says what came out, so that it can be tried without a file.

using System;
using System.IO;
using System.Text;
using PowerSharp;
using PowerSharp.Export.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;

if (args.Length == 0)
{
    RunDemonstration();
    return 0;
}

if (args.Length > 2 || args[0].Length == 0 || (args.Length == 2 && args[1].Length == 0))
{
    Console.Error.WriteLine("usage: PowerSharp.Samples.Serverless <input.pptx|-> [<output.pdf|->]");
    return 2;
}

try
{
    using Presentation presentation = args[0] == "-" ? Presentation.Load(Console.OpenStandardInput()) : Presentation.Load(args[0]);
    using var pdf = new MemoryStream();
    PdfExportResult result = presentation.SaveAsPdf(pdf);

    // The output is written only when the whole PDF exists: a failed conversion leaves no half file.
    if (args.Length == 1 || args[1] == "-")
    {
        using Stream output = Console.OpenStandardOutput();
        pdf.WriteTo(output);
    }
    else
    {
        File.WriteAllBytes(args[1], pdf.ToArray());
    }

    Console.Error.WriteLine($"pages {result.Summary.PageCount}");
    return 0;
}
catch (Exception exception) when (exception is PowerSharpException or IOException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 1;
}

static void RunDemonstration()
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Serverless");
    using var pptx = new MemoryStream();
    presentation.Save(pptx, DocumentFormat.Pptx);
    pptx.Position = 0;

    using var received = Presentation.Load(pptx);
    using var pdf = new MemoryStream();
    PdfExportResult result = received.SaveAsPdf(pdf);
    Console.WriteLine($"header {Encoding.Latin1.GetString(pdf.ToArray(), 0, 5)}");
    Console.WriteLine($"pages {result.Summary.PageCount}");
}
