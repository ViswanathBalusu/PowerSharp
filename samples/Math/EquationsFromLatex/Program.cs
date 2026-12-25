// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Equations written as LaTeX become editable PowerPoint equations (OMML), not pictures (FR-MTH-110). The first argument is the file to write; without it nothing is kept.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(10), Length.FromInches(5)), "Equations");

string[] sources =
[
    @"x = \frac{-b \pm \sqrt{b^2 - 4ac}}{2a}",
    @"\sum_{k=1}^{n} k = \frac{n(n+1)}{2}",
    @"\int_{0}^{\infty} e^{-x^2} dx = \frac{\sqrt{\pi}}{2}",
];
foreach (string latex in sources)
{
    _ = box.TextBody!.InsertMathParagraph(box.TextBody.Paragraphs.Count, MathItem.FromLatex(latex, display: true));
}

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

// Read the saved file again: the equations are still equations.
file.Position = 0;
using var saved = Presentation.Load(file);
var text = (AutoShape)saved.Slides[0].Shapes.Shapes[^1];
foreach (PowerSharp.RichText.Paragraph paragraph in text.TextBody!.Paragraphs)
{
    foreach (object item in paragraph.Items)
    {
        if (item is MathItem math)
        {
            Console.WriteLine(math.ToLatex());
        }
    }
}
