// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// Sample for FR-TXT-141 (T11.27.02): a slide-number field in a text box, and footers and slide numbers on the slides.
DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-fields-");
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), "Page ").EnsureTextBody();
    _ = body.Paragraphs[0].AppendField(FieldType.SlideNumber);
    presentation.HeaderFooter.Apply(new HeaderFooterSettings(FooterVisible: true, FooterText: "Confidential", SlideNumberVisible: true));
    // The first argument keeps the deck under that name; without it the deck goes into a temporary directory that the sample removes.
    string path = args.Length > 0 ? args[0] : Path.Combine(directory.FullName, "deck.pptx");
    presentation.Save(path);
    using var reloaded = Presentation.Load(path);
    foreach (Shape shape in reloaded.Slides[0].Shapes.Descendants())
    {
        if (shape is AutoShape { TextBody: { } text })
        {
            Console.WriteLine($"{(shape.Placeholder is null ? "text box" : "placeholder")}: '{AgentText.GetText(text)}'");
        }
    }
}
finally
{
    directory.Delete(recursive: true);
}
