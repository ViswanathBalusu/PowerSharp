// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// Sample for FR-TXT-141 (T11.27.02): text is replaced across runs and every run keeps its formatting.
DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-replace-");
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(2)), "Revenue ").EnsureTextBody();
    Run year = body.Paragraphs[0].AppendRun("2025 and revenue 2026");
    year.Properties.Bold = true;

    TextReplaceResult result = presentation.ReplaceText("revenue", "income", replaceOptions: new ReplaceOptions { PreserveCase = true });
    Console.WriteLine($"replaced {result.Replaced}");
    // The first argument keeps the deck under that name; without it the deck goes into a temporary directory that the sample removes.
    string path = args.Length > 0 ? args[0] : Path.Combine(directory.FullName, "deck.pptx");
    presentation.Save(path);
    using var reloaded = Presentation.Load(path);
    foreach (Shape shape in reloaded.Slides[0].Shapes.Descendants())
    {
        if (shape is AutoShape { TextBody: { } text })
        {
            foreach (InlineItem item in text.Paragraphs[0].Items)
            {
                if (item is Run run)
                {
                    Console.WriteLine($"bold {run.GetEffective().Bold}: '{run.Text}'");
                }
            }
        }
    }
}
finally
{
    directory.Delete(recursive: true);
}
