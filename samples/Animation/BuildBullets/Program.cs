// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Bullets that come in one after the other, each with a click. The first argument is the folder of the deck; without it a temporary folder is used.

using System;
using System.IO;
using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Shapes;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-bullets-").FullName;
string deck = Path.Combine(folder, "bullets.pptx");
using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);
    AutoShape list = slide.Shapes.Shapes.AddTextBox(new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(4)), "Plan");
    list.EnsureTextBody().SetText("Plan\nBuild\nMeasure");

    // One effect for the text, which is then split: every paragraph gets an effect of its own.
    AnimationEffect effect = slide.GetOrCreateTiming().MainSequence.AddEffect(list, EffectPresets.Resolve(EffectType.Fade), EffectTrigger.OnClick);
    effect.TextBuild!.ShowByLevel();
    presentation.Save(deck);
}

using var loaded = Presentation.Load(deck);
var timeline = SlideTimeline.Compile(loaded.Slides[0]);
Console.WriteLine($"effects: {loaded.Slides[0].Timing!.MainSequence.Effects.Count}");
Console.WriteLine($"clicks: {timeline.ClickCount}");
