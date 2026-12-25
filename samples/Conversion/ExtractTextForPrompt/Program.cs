// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// The text of a deck in a form for the prompt of a language model (FR-LOW-120). A change on a later slide leaves the text of the earlier slides byte for byte the same,
// so a prompt cache that works on prefixes keeps working. The first argument is a presentation; without it the sample makes one.

using System;
using PowerSharp;
using PowerSharp.Conversion;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

using Presentation presentation = args.Length > 0 ? Presentation.Load(args[0]) : Presentation.Create();
if (args.Length == 0)
{
    foreach (string name in new[] { "Goals", "Plan", "Risks" })
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[^1]);
        _ = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(1)), name);
    }
}

var options = new PromptTextOptions(IncludeDeckBlock: false);
string before = PresentationText.Extract(presentation).ToPromptText(options);
Console.Write(before);

if (args.Length == 0)
{
    ((AutoShape)presentation.Slides[^1].Shapes.Shapes[^1]).TextBody!.SetText("Risks and open questions");
    string after = PresentationText.Extract(presentation).ToPromptText(options);
    int same = 0;
    while (same < Math.Min(before.Length, after.Length) && before[same] == after[same])
    {
        same++;
    }

    Console.WriteLine($"the text of the first two slides is unchanged: {same >= before.IndexOf("Risks", StringComparison.Ordinal)}");
}
