// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// An equation is built node by node with MathBuilder and written into a slide (FR-MTH-090). The first argument is the file to write; without it nothing is kept.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Equations;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using var presentation = Presentation.Create();
Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
AutoShape box = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(3)), "Roots of a quadratic equation");

MathZone zone = MathBuilder.Zone(
    MathBuilder.Text("x="),
    MathBuilder.Fraction(
        MathBuilder.Zone(MathBuilder.Text("-b±"), MathBuilder.Sqrt(MathBuilder.Zone(MathBuilder.Sup("b", "2"), MathBuilder.Text("-4ac")))),
        "2a"));

// An item starts from any source; its content is then replaced by the built zone.
var item = MathItem.FromLatex("x", display: true);
item.SetContent(zone);
_ = box.TextBody!.InsertMathParagraph(1, item);

Console.WriteLine($"LaTeX: {item.ToLatex()}");
Console.WriteLine($"UnicodeMath: {item.ToUnicodeMath()}");

using var file = new MemoryStream();
presentation.Save(file, DocumentFormat.Pptx);
if (args.Length > 0)
{
    File.WriteAllBytes(args[0], file.ToArray());
}

file.Position = 0;
using var saved = Presentation.Load(file);
Console.WriteLine($"repairs when loading: {saved.LoadReport.Repairs.Count}");
