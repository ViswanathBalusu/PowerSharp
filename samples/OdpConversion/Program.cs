// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Converts between PPTX and OpenDocument (ODP) and prints what each conversion changes (TR-ODP-011). The sample writes its own input files.
// The first argument is the folder of the files; without it a temporary folder is used and removed.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Odf;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-odp-").FullName : args[0];
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(0.5), Length.FromInches(8), Length.FromInches(1)), "Plan");
    SmartArtFrame steps = slide.Shapes.Shapes.AddSmartArt(new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(8), Length.FromInches(3)));
    steps.Name = "Steps";

    Console.WriteLine("PPTX to ODP");
    Print(PptConversion.Preview(presentation, DocumentFormat.Odp));
    string odp = Path.Combine(folder, "deck.odp");
    presentation.Save(odp, new SaveOptions { Odp = new OdpSaveOptions { Version = OdfVersion.Odf14 } });

    using var loaded = Presentation.Load(odp);
    Console.WriteLine($"ODP to PPTX, read as {loaded.SourceFormat}, slides {loaded.Slides.Count}");
    // What reading the ODP file could not keep. A save to PPTX has no preview: PPTX is the format of the model.
    Print(loaded.LoadReport.Conversion);
    loaded.Save(Path.Combine(folder, "from-odp.pptx"));
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}

static void Print(ConversionReport report)
{
    if (report.Losses.Count == 0)
    {
        Console.WriteLine("  no losses");
    }

    foreach (ConversionLoss loss in report.Losses)
    {
        Console.WriteLine($"  {loss.Code} {loss.Kind} {loss.Feature}");
    }
}
