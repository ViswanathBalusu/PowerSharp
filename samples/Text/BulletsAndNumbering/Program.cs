// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.RichText;
using PowerSharp.Shapes;

// Sample for FR-TXT-141 (T11.27.02): a list with bullets, a numbered list and nesting levels.
DirectoryInfo directory = Directory.CreateTempSubdirectory("powersharp-bullets-");
try
{
    using var presentation = Presentation.Create();
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    TextBody body = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5)), "x").EnsureTextBody();
    body.SetText("Markets\nEurope\nAsia\nSteps\nPlan\nBuild");

    foreach (int index in new[] { 0, 1, 2 })
    {
        body.Paragraphs[index].Properties.Bullet = new Bullet.Character("\u2022");
        body.Paragraphs[index].ApplyDefaultIndents();
    }

    body.Paragraphs[1].IncreaseLevel();
    body.Paragraphs[2].IncreaseLevel();
    foreach (int index in new[] { 4, 5 })
    {
        body.Paragraphs[index].Properties.Bullet = new Bullet.AutoNumber(AutoNumberScheme.ArabicPeriod);
        body.Paragraphs[index].ApplyDefaultIndents();
    }
    // The first argument keeps the deck under that name; without it the deck goes into a temporary directory that the sample removes.
    string path = args.Length > 0 ? args[0] : Path.Combine(directory.FullName, "deck.pptx");
    presentation.Save(path);
    using var reloaded = Presentation.Load(path);
    foreach (Shape shape in reloaded.Slides[0].Shapes.Descendants())
    {
        if (shape is AutoShape { Placeholder: null, TextBody: { } text })
        {
            foreach (Paragraph paragraph in text.Paragraphs)
            {
                Console.WriteLine($"level {paragraph.GetEffective().Level}, bulleted {paragraph.Properties.Bullet is not null}: {AgentText.GetText(paragraph)}");
            }
        }
    }
}
finally
{
    directory.Delete(recursive: true);
}
