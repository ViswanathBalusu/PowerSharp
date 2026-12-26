// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Makes a deck of a PDF file: looks at the file, imports its pages as shapes and text that can be edited, and adds one page to another deck.
// The first argument is the folder of the decks; without it a temporary folder is used and removed.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Fonts;
using PowerSharp.Samples.Import;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-pdf-").FullName : args[0];
string input = Path.Combine(AppContext.BaseDirectory, "report.pdf");

// Without the fonts of the system the deck is the same on every computer. Leave this out to get the fonts that stand best for those of the file.
var fonts = new FontOptions { Sources = new FontSources { IncludeSystemFonts = false } };
try
{
    // Look at the file first: its pages, and whether they have text.
    using (FileStream pdf = File.OpenRead(input))
    {
        PdfSourceInfo info = PdfImporter.Inspect(pdf);
        Console.WriteLine($"PDF {info.PdfVersion}, {info.PageCount} pages, title: {info.Info.Title}");
        Console.WriteLine($"Pages with text: {info.Pages.Count(static page => page.HasText)}");
    }

    // A presentation with a slide for each page, of the size of the first page.
    using (FileStream pdf = File.OpenRead(input))
    using (Presentation deck = PdfImporter.CreatePresentation(pdf, new PdfImportOptions { DetectTables = true, RecordProvenance = true, Fonts = fonts }))
    {
        string path = Path.Combine(folder, "report.pptx");
        deck.Save(path);
        Console.WriteLine($"report.pptx: {deck.Slides.Count} slides, {deck.Slides.Sum(static slide => slide.Shapes.Shapes.Count)} shapes, content {DeckHash.Of(path)}");
    }

    // One page in a deck that exists, with a report of what became of it.
    using var target = Presentation.Create(new CreateOptions { IdSeed = new Guid("6f1d3c55-0a5e-4b0e-9d5b-3f1c2a7e8b90") });
    PdfImportResult result = PdfImporter.ImportPages(target, input, new PdfImportOptions { Pages = PageSelection.Parse("2"), TextGrouping = TextGrouping.Paragraphs, Fonts = fonts });
    foreach (ImportedUnitReport unit in result.Report.Units)
    {
        Console.WriteLine($"{unit.Unit}: shapes {unit.Shapes}, text boxes {unit.TextBoxes}");
    }

    foreach (FontSubstitution font in result.Report.FontSubstitutions)
    {
        Console.WriteLine($"The file does not hold the font {font.RequestedFont}.");
    }
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}
