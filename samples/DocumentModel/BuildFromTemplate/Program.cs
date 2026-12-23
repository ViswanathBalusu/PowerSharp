// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// Sample for FR-DOM-001 (T07.27.02): a template is saved, loaded and filled, slide by slide, through the placeholders of its layouts.
using var template = new MemoryStream();
using (var blank = Presentation.Create())
{
    blank.Save(template, DocumentFormat.Potx);
}

template.Position = 0;
using var deck = Presentation.Load(template);
SlideMaster master = deck.Masters[0];
foreach ((string layout, string title, string body) in new[] { ("Title Slide", "Annual review", "The year in three slides"), ("Title and Content", "Results", "Revenue grew\nCosts fell"), ("Title Only", "Thank you", "") })
{
    Slide slide = deck.Slides.Add(master.Layouts.FindByName(layout)!);
    AutoShape[] texts = slide.Shapes.Shapes.OfType<AutoShape>().Where(static shape => shape.Placeholder is not null).ToArray();
    texts[0].TextBody!.SetText(title);
    if (body.Length > 0)
    {
        texts[1].TextBody!.SetText(body);
    }
}

_ = master.Layouts.RemoveUnused();
deck.Properties.Core.Title = "Annual review";

using var output = new MemoryStream();
deck.Save(output, DocumentFormat.Pptx);
output.Position = 0;
using var reloaded = Presentation.Load(output);
Console.WriteLine($"slides {reloaded.Slides.Count}, layouts {reloaded.Masters[0].Layouts.Count}, repairs {reloaded.LoadReport.Repairs.Count}");
foreach (Slide slide in reloaded.Slides)
{
    Console.WriteLine($"{slide.Layout!.Name}: {slide.GetTitle()}");
}
