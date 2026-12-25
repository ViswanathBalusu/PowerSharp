// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The work that a program usually does with a presentation library, written for PowerSharp: open a binary PPT file, read its text, replace a word, copy a slide
// and save as PPTX. What is different from many older libraries: a file is loaded with Presentation.Load and not with a constructor, lengths are Length values
// with a unit, and the format of a saved file is a DocumentFormat.

using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// The old file of the sample is made here; a program has one already.
using var old = new MemoryStream();
using (var made = Presentation.Create())
{
    Slide first = made.Slides.Add(made.Masters[0].Layouts[0]);
    _ = first.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Plan of the old year");
    made.Save(old, DocumentFormat.Ppt);
}

old.Position = 0;
using var presentation = Presentation.Load(old);
Console.WriteLine($"loaded {presentation.SourceFormat}, slides {presentation.Slides.Count}");

TextReplaceResult replaced = presentation.ReplaceText("old", "new");
Console.WriteLine($"replaced {replaced.Replaced}");

_ = presentation.Slides.AddClone(presentation.Slides[0]);
foreach (Slide slide in presentation.Slides)
{
    foreach (AutoShape shape in slide.Shapes.Descendants().OfType<AutoShape>())
    {
        if (shape.TextBody?.GetPlainText() is { Length: > 0 } text)
        {
            Console.WriteLine($"slide {slide.Number}: {text}");
        }
    }
}

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    // A name after the command keeps the file.
    File.WriteAllBytes(args[0], file.ToArray());
}

Console.WriteLine($"saved {file.Length > 0}");
