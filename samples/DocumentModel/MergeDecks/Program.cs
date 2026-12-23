// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// Sample for FR-DOM-001 (T07.27.02): the slides of a second deck are appended to a first one, in a section of their own.
using Presentation first = Make("Plan", "Scope");
using Presentation second = Make("Budget", "Timeline");

ImportResult result = first.Importer.ImportSlides(second, [.. second.Slides], first.Slides.Count);
_ = first.Sections.Add("Main", first.Slides[0]);
_ = first.Sections.Add("Appendix", result.Slides[0]);

using var output = new MemoryStream();
first.Save(output, DocumentFormat.Pptx);
output.Position = 0;
using var merged = Presentation.Load(output);
Console.WriteLine($"slides {merged.Slides.Count}, masters {merged.Masters.Count}, reused layouts {result.ReusedLayouts.Count}, copied layouts {result.CopiedLayouts.Count}, repairs {merged.LoadReport.Repairs.Count}");
foreach (Section section in merged.Sections)
{
    Console.WriteLine($"{section.Name}: {string.Join(", ", section.Slides.Select(static slide => slide.GetTitle()))}");
}

static Presentation Make(params string[] titles)
{
    var deck = Presentation.Create();
    SlideLayout layout = deck.Masters[0].Layouts.FindByName("Title Only")!;
    foreach (string title in titles)
    {
        Slide slide = deck.Slides.Add(layout);
        slide.Shapes.Shapes.OfType<AutoShape>().First(static shape => shape.Placeholder is not null).TextBody!.SetText(title);
    }

    return deck;
}
