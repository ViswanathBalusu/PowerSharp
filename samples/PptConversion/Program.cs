// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Converts between PPTX and the binary PPT format and prints what each conversion changes (IR-PPT-003). The sample writes its own input files.
// The first argument is the folder of the files; without it a temporary folder is used and removed.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Formats.Conversion;
using PowerSharp.Formats.Ppt;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.SmartArt;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-ppt-").FullName : args[0];
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
    _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(0.5), Length.FromInches(8), Length.FromInches(1)), "Plan");
    SmartArtFrame steps = slide.Shapes.Shapes.AddSmartArt(new Rect2D(Length.FromInches(1), Length.FromInches(2), Length.FromInches(8), Length.FromInches(3)));
    steps.Name = "Steps";

    // PPTX to PPT: first ask what the save would lose, then save.
    ConversionReport preview = PptConversion.Preview(presentation, DocumentFormat.Ppt);
    Console.WriteLine("PPTX to PPT");
    Print(preview);
    string ppt = Path.Combine(folder, "deck.ppt");
    presentation.Save(ppt);

    // PPT to PPTX.
    using (var old = Presentation.Load(ppt))
    {
        Console.WriteLine($"PPT to PPTX, read as {old.SourceFormat}");
        // What reading the PPT file could not keep. A save to PPTX has no preview: PPTX is the format of the model.
        Print(old.LoadReport.Conversion);
        old.Save(Path.Combine(folder, "from-ppt.pptx"));
    }

    // With the policy Fail a save that would lose something does not happen.
    try
    {
        presentation.Save(Path.Combine(folder, "strict.ppt"), new SaveOptions { Ppt = new PptSaveOptions { LossPolicy = ConversionLossPolicy.Fail } });
        Console.WriteLine("Fail: nothing would be lost, saved");
    }
    catch (PowerSharpException exception)
    {
        Console.WriteLine($"Fail: refused with {exception.Code}, file written: {File.Exists(Path.Combine(folder, "strict.ppt"))}");
    }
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
