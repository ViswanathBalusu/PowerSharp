// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Makes slides of an HTML document, and puts a piece of HTML into a text box.
// The first argument is the folder of the deck; without it a temporary folder is used and removed.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Formats;
using PowerSharp.Import.Html;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Samples.Import;
using PowerSharp.Shapes;

bool temporary = args.Length == 0;
string folder = temporary ? Directory.CreateTempSubdirectory("powersharp-html-").FullName : args[0];
try
{
    using var presentation = Presentation.Create(new CreateOptions { IdSeed = new Guid("2b8e4a10-7c1d-4f7b-8a35-94d0c6e1f273") });

    // Each h1 starts a slide and becomes its title. Lists, tables and links stay what they are.
    using (FileStream html = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "report.html")))
    {
        HtmlSlidesImportResult result = HtmlImporter.ImportSlides(presentation, html, new HtmlSlideImportOptions { SplitAtHeadingLevel = 1, Overflow = HtmlOverflow.Split });
        Console.WriteLine($"{result.Slides.Count} slides");
        foreach ((string code, int count) in result.Report.DiagnosticCounts.OrderBy(static item => item.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"{code}: {count}");
        }
    }

    // A piece of HTML in a text box. What the HTML does not format looks like the text around it.
    AutoShape box = presentation.Slides[0].Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(8), Length.FromInches(6), Length.FromInches(4), Length.FromInches(1)));
    HtmlImportResult note = HtmlImporter.ImportParagraphs(box.TextBody!, "<p>Figures are <i>preliminary</i>.</p><script>alert(1)</script>", new HtmlImportOptions { Insert = HtmlInsertMode.Replace });
    Console.WriteLine($"Note: {box.TextBody!.GetPlainText()} ({note.Paragraphs.Count} paragraph)");

    string path = Path.Combine(folder, "report.pptx");
    presentation.Save(path);
    Console.WriteLine($"report.pptx: content {DeckHash.Of(path)}");
}
finally
{
    if (temporary)
    {
        Directory.Delete(folder, recursive: true);
    }
}
