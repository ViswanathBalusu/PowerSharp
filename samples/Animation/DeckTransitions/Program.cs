// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// One transition for the whole deck, and another one for the first slide of a section. The first argument is the folder of the deck; without it a temporary folder is used.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Transitions;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-transitions-").FullName;
string deck = Path.Combine(folder, "transitions.pptx");
using (var presentation = Presentation.Create())
{
    for (int i = 0; i < 4; i++)
    {
        Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
        SlideTransition transition = slide.GetOrCreateTransition();
        if (i == 2)
        {
            transition.Set(TransitionKind.Push, new SideDirectionOptions(SideDirection.Up));
        }
        else
        {
            transition.Set(TransitionKind.Fade);
        }

        transition.Duration = TimeSpan.FromMilliseconds(700);
        transition.AdvanceAfter = TimeSpan.FromSeconds(5);
    }

    presentation.Save(deck);
}

using var loaded = Presentation.Load(deck);
foreach (Slide slide in loaded.Slides)
{
    EffectiveTransition transition = slide.GetEffectiveTransition();
    Console.WriteLine($"slide {slide.Number}: {transition.Kind}, {transition.Duration.TotalMilliseconds} ms");
}
