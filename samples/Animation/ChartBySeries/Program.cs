// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// A chart whose series come in one after the other. The first argument is the folder of the deck; without it a temporary folder is used.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PowerSharp;
using PowerSharp.Animation;
using PowerSharp.Charts;
using PowerSharp.Primitives;
using PowerSharp.Primitives.Geometry;

string folder = args.Length > 0 ? args[0] : Directory.CreateTempSubdirectory("powersharp-chart-").FullName;
string deck = Path.Combine(folder, "chart.pptx");
using (var presentation = Presentation.Create())
{
    Slide slide = presentation.Slides.Add(presentation.Masters[0].Layouts[0]);

    // Without data the chart gets a sample, which has three series.
    ChartFrame chart = slide.Shapes.Shapes.AddChart(ChartType.ClusteredColumn, new Rect2D(Length.FromInches(1), Length.FromInches(1), Length.FromInches(8), Length.FromInches(5)));

    // The axes come in first, then each series with a click.
    IReadOnlyList<AnimationEffect> effects = slide.GetOrCreateTiming().MainSequence.AddEffects(chart, ChartBuildKind.Series, EffectPresets.Resolve(EffectType.Wipe, EffectSubtype.Bottom), EffectTrigger.OnClick);
    foreach (AnimationEffect effect in effects)
    {
        effect.Timing.Duration = TimeSpan.FromMilliseconds(400);
    }

    presentation.Save(deck);
}

using var loaded = Presentation.Load(deck);
Slide read = loaded.Slides[0];
Console.WriteLine($"series: {read.Shapes.Shapes.OfType<ChartFrame>().Single().Chart.Series.Count}");
foreach (AnimationEffect effect in read.Timing!.MainSequence.Effects)
{
    string part = effect.Target is ShapeTarget { Sub: ChartElementSubTarget { SeriesIndex: { } index } } ? $"series {index + 1}" : "grid and legend";
    Console.WriteLine($"{effect.Trigger}: {part}");
}
